namespace SpaceSnoop.Core.Docker;

public static class DockerText
{
    private const int ShortIdLength = 12;
    private const int AnonymousVolumeLength = 64;

    public static string Category(string type)
    {
        return type.Trim() switch
        {
            "Images" => CoreLoc.Get("Docker.Category.Images"),
            "Containers" => CoreLoc.Get("Docker.Category.Containers"),
            "Local Volumes" => CoreLoc.Get("Docker.Category.Volumes"),
            "Build Cache" => CoreLoc.Get("Docker.Category.BuildCache"),
            _ => type,
        };
    }

    public static string Age(string createdSince)
    {
        var value = createdSince.Trim();

        if (value.Length == 0)
        {
            return string.Empty;
        }

        var duration = Duration(StripAgo(value));

        return duration is null ? value : CoreLoc.Format("Docker.Status.Ago", duration);
    }

    public static string Status(string status)
    {
        var value = status.Trim();

        if (value.Length == 0)
        {
            return string.Empty;
        }

        return value switch
        {
            "Created" => CoreLoc.Get("Docker.Status.Created"),
            "Dead" => CoreLoc.Get("Docker.Status.Dead"),
            "Paused" => CoreLoc.Get("Docker.Status.Paused"),
            "Removal In Progress" => CoreLoc.Get("Docker.Status.RemovalInProgress"),
            _ => Running(value) ?? Stopped(value) ?? value,
        };
    }

    public static string ShortName(string name)
    {
        var value = name.Trim();

        return value.Length >= AnonymousVolumeLength && IsHex(value) ? value[..ShortIdLength] : value;
    }

    private static string? Running(string value)
    {
        if (!value.StartsWith("Up", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var rest = value[2..].Trim();

        if (rest.Length == 0)
        {
            return CoreLoc.Get("Docker.Status.Running");
        }

        var note = string.Empty;
        var open = rest.LastIndexOf('(');

        if (open >= 0 && rest.EndsWith(')'))
        {
            note = Health(rest[(open + 1)..^1]);
            rest = rest[..open].Trim();
        }

        var duration = Duration(rest);
        var head = duration is null
            ? CoreLoc.Get("Docker.Status.Running")
            : CoreLoc.Format("Docker.Status.RunningFor", duration);

        return note.Length == 0 ? head : $"{head}, {note}";
    }

    private static string? Stopped(string value)
    {
        string prefix;
        string verb;

        if (value.StartsWith("Exited", StringComparison.OrdinalIgnoreCase))
        {
            prefix = "Exited";
            verb = CoreLoc.Get("Docker.Status.Stopped");
        }
        else if (value.StartsWith("Restarting", StringComparison.OrdinalIgnoreCase))
        {
            prefix = "Restarting";
            verb = CoreLoc.Get("Docker.Status.Restarting");
        }
        else
        {
            return null;
        }

        var rest = value[prefix.Length..].Trim();
        var code = string.Empty;

        if (rest.StartsWith('('))
        {
            var close = rest.IndexOf(')');

            if (close < 0)
            {
                return null;
            }

            code = rest[1..close].Trim();
            rest = rest[(close + 1)..].Trim();
        }

        var duration = Duration(StripAgo(rest));
        var head = code.Length == 0 ? verb : $"{verb} ({code})";

        return duration is null ? head : $"{head}, {CoreLoc.Format("Docker.Status.Ago", duration)}";
    }

    private static string Health(string note)
    {
        return note.Trim().ToLowerInvariant() switch
        {
            "healthy" => CoreLoc.Get("Docker.Health.Healthy"),
            "unhealthy" => CoreLoc.Get("Docker.Health.Unhealthy"),
            "health: starting" => CoreLoc.Get("Docker.Health.Starting"),
            "paused" => CoreLoc.Get("Docker.Health.Paused"),
            _ => note.Trim(),
        };
    }

    private static string? Duration(string text)
    {
        var value = text.Trim();

        if (value.Length == 0)
        {
            return null;
        }

        if (value.Equals("Less than a second", StringComparison.OrdinalIgnoreCase))
        {
            return CoreLoc.Get("Docker.Duration.LessThanSecond");
        }

        if (value.Equals("About a minute", StringComparison.OrdinalIgnoreCase))
        {
            return CoreLoc.Get("Docker.Duration.AboutMinute");
        }

        if (value.Equals("About an hour", StringComparison.OrdinalIgnoreCase))
        {
            return CoreLoc.Get("Docker.Duration.AboutHour");
        }

        var space = value.IndexOf(' ');

        if (space <= 0 || !int.TryParse(value[..space], out var count))
        {
            return null;
        }

        var unitKey = UnitKey(value[(space + 1)..].Trim().TrimEnd('s'));

        return unitKey is null ? null : CoreLoc.PluralFormat(count, unitKey);
    }

    private static string? UnitKey(string unit)
    {
        return unit.ToLowerInvariant() switch
        {
            "second" => "Docker.Unit.Second",
            "minute" => "Docker.Unit.Minute",
            "hour" => "Docker.Unit.Hour",
            "day" => "Docker.Unit.Day",
            "week" => "Docker.Unit.Week",
            "month" => "Docker.Unit.Month",
            "year" => "Docker.Unit.Year",
            _ => null,
        };
    }

    private static string StripAgo(string value)
    {
        return value.EndsWith(" ago", StringComparison.OrdinalIgnoreCase) ? value[..^4].Trim() : value;
    }

    private static bool IsHex(string value)
    {
        foreach (var symbol in value)
        {
            if (!char.IsAsciiHexDigit(symbol))
            {
                return false;
            }
        }

        return true;
    }
}
