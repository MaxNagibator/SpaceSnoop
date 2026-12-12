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

public sealed record DockerCompactStep(string Name, bool Succeeded, string Detail)
{
    internal bool StopsDocker { get; init; }
}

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

    public bool DockerStopped => Steps.Any(step => step is { Succeeded: true, StopsDocker: true });

    public long? FreedAllocatedBytes => Before is { } before && After is { } after
        ? before.AllocatedBytes - after.AllocatedBytes
        : null;

    public string Summary
    {
        get
        {
            if (Status == DockerCompactStatus.RequiresWslShutdownConfirmation)
            {
                return Strings.Docker_Summary_RequiresWsl;
            }

            if (Status == DockerCompactStatus.Canceled)
            {
                return DockerStopped
                    ? Strings.Docker_Summary_CancelledStopped
                    : Strings.Docker_Summary_Cancelled;
            }

            if (!Succeeded)
            {
                var failure = Steps.FirstOrDefault(step => !step.Succeeded)?.Detail
                    ?? Strings.Docker_Summary_FailedDefault;

                return DockerStopped ? Strings.Format_Docker_Summary_FailedStopped(failure) : failure;
            }

            if (After is null)
            {
                return Strings.Docker_Summary_DoneNoMeasure;
            }

            return FreedAllocatedBytes is { } freed && freed > 0
                ? Strings.Format_Docker_Summary_DoneFreed(SizeFormatter.Format(freed))
                : Strings.Docker_Summary_DoneNoFreed;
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
            lines.Add(Strings.Format_Docker_Display_Image(VhdxPath));
        }

        if (Before is { } before)
        {
            lines.Add(Strings.Format_Docker_Display_Before(before.LogicalText, before.AllocatedText));
        }

        if (After is { } after)
        {
            lines.Add(Strings.Format_Docker_Display_After(after.LogicalText, after.AllocatedText));
        }

        lines.Add(string.Empty);
        lines.AddRange(Steps.Select(step => $"{(step.Succeeded ? "OK" : Strings.Docker_Display_StepError)}: {step.Name} – {step.Detail}"));

        return string.Join(Environment.NewLine, lines);
    }
}
