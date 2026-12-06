namespace SpaceSnoop.Core.Docker;

public enum DockerCompactStatus
{
    None = 0,
    Succeeded = 1,
    Failed = 2,
    RequiresWslShutdownConfirmation = 3,
    Canceled = 4,
}

public enum DockerCompactStage
{
    None = 0,
    Preparing = 1,
    Stopping = 2,
    Compacting = 3,
}

public readonly record struct DockerCompactMeasurement(long LogicalBytes, long AllocatedBytes)
{
    public string LogicalText => SizeFormatter.Format(LogicalBytes);

    public string AllocatedText => SizeFormatter.Format(AllocatedBytes);
}

public sealed record DockerCompactStep(string Name, bool Succeeded, string Detail);

public sealed record DockerCompactResult(
    DockerCompactStatus Status,
    string? VhdxPath,
    DockerCompactMeasurement? Before,
    DockerCompactMeasurement? After,
    IReadOnlyList<DockerCompactStep> Steps,
    IReadOnlyList<string> WslDistributions)
{
    public bool Succeeded => Status == DockerCompactStatus.Succeeded;

    public bool RequiresWslShutdownConfirmation => Status == DockerCompactStatus.RequiresWslShutdownConfirmation;

    public bool DockerStopped => Steps.Any(step => step.Succeeded
        && (step.Name == CoreLoc.Get("Docker.Step.StopDesktop")
            || step.Name == CoreLoc.Get("Docker.Step.StopWsl")
            || step.Name is "Остановка Docker Desktop" or "Остановка WSL" or "Stop Docker Desktop" or "Stop WSL"));

    public long? FreedAllocatedBytes => Before is { } before && After is { } after
        ? before.AllocatedBytes - after.AllocatedBytes
        : null;

    public string Summary
    {
        get
        {
            if (Status == DockerCompactStatus.RequiresWslShutdownConfirmation)
            {
                return CoreLoc.Get("Docker.Summary.RequiresWsl");
            }

            if (Status == DockerCompactStatus.Canceled)
            {
                return DockerStopped
                    ? CoreLoc.Get("Docker.Summary.CancelledStopped")
                    : CoreLoc.Get("Docker.Summary.Cancelled");
            }

            if (!Succeeded)
            {
                var failure = Steps.FirstOrDefault(step => !step.Succeeded)?.Detail
                    ?? CoreLoc.Get("Docker.Summary.FailedDefault");

                return DockerStopped ? CoreLoc.Format("Docker.Summary.FailedStopped", failure) : failure;
            }

            if (After is null)
            {
                return CoreLoc.Get("Docker.Summary.DoneNoMeasure");
            }

            return FreedAllocatedBytes is { } freed && freed > 0
                ? CoreLoc.Format("Docker.Summary.DoneFreed", SizeFormatter.Format(freed))
                : CoreLoc.Get("Docker.Summary.DoneNoFreed");
        }
    }

    public string ToDisplayText()
    {
        var lines = new List<string>
        {
            Summary,
        };

        if (VhdxPath is not null)
        {
            lines.Add(CoreLoc.Format("Docker.Display.Image", VhdxPath));
        }

        if (Before is { } before)
        {
            lines.Add(CoreLoc.Format("Docker.Display.Before", before.LogicalText, before.AllocatedText));
        }

        if (After is { } after)
        {
            lines.Add(CoreLoc.Format("Docker.Display.After", after.LogicalText, after.AllocatedText));
        }

        lines.Add(string.Empty);
        var okLabel = CoreLoc.Get("Docker.Display.StepOk");
        var errLabel = CoreLoc.Get("Docker.Display.StepError");
        lines.AddRange(Steps.Select(step => $"{(step.Succeeded ? okLabel : errLabel)}: {step.Name} – {step.Detail}"));

        return string.Join(Environment.NewLine, lines);
    }
}
