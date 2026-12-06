namespace SpaceSnoop.Core.Docker;

public static class DockerText
{
    private const int ShortIdLength = 12;
    private const int AnonymousVolumeLength = 64;

    private static readonly string[] Seconds = Strings.Docker_Unit_Second.Split('|');
    private static readonly string[] Minutes = Strings.Docker_Unit_Minute.Split('|');
    private static readonly string[] Hours = Strings.Docker_Unit_Hour.Split('|');
    private static readonly string[] Days = Strings.Docker_Unit_Day.Split('|');
    private static readonly string[] Weeks = Strings.Docker_Unit_Week.Split('|');
    private static readonly string[] Months = Strings.Docker_Unit_Month.Split('|');
    private static readonly string[] Years = Strings.Docker_Unit_Year.Split('|');

    public static string Category(string type)
    {
        return type.Trim() switch
        {
            "Images" => Strings.Docker_Category_Images,
            "Containers" => Strings.Docker_Category_Containers,
            "Local Volumes" => Strings.Docker_Category_Volumes,
            "Build Cache" => Strings.Docker_Category_BuildCache,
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

        return duration is null ? value : Strings.Format_Docker_Status_Ago(duration);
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
            "Created" => Strings.Docker_Status_Created,
            "Dead" => Strings.Docker_Status_Dead,
            "Paused" => Strings.Docker_Status_Paused,
            "Removal In Progress" => Strings.Docker_Status_RemovalInProgress,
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
            return Strings.Docker_Status_Running;
        }

        var note = string.Empty;
        var open = rest.LastIndexOf('(');

        if (open >= 0 && rest.EndsWith(')'))
        {
            note = Health(rest[(open + 1)..^1]);
            rest = rest[..open].Trim();
        }

        var duration = Duration(rest);
        var head = duration is null ? Strings.Docker_Status_Running : Strings.Format_Docker_Status_RunningFor(duration);

        return note.Length == 0 ? head : $"{head}, {note}";
    }

    private static string? Stopped(string value)
    {
        string prefix;
        string verb;

        if (value.StartsWith("Exited", StringComparison.OrdinalIgnoreCase))
        {
            prefix = "Exited";
            verb = Strings.Docker_Status_Stopped;
        }
        else if (value.StartsWith("Restarting", StringComparison.OrdinalIgnoreCase))
        {
            prefix = "Restarting";
            verb = Strings.Docker_Status_Restarting;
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

        return duration is null ? head : $"{head}, {Strings.Format_Docker_Status_Ago(duration)}";
    }

    private static string Health(string note)
    {
        return note.Trim().ToLowerInvariant() switch
        {
            "healthy" => Strings.Docker_Health_Healthy,
            "unhealthy" => Strings.Docker_Health_Unhealthy,
            "health: starting" => Strings.Docker_Health_Starting,
            "paused" => Strings.Docker_Health_Paused,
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
            return Strings.Docker_Duration_LessThanSecond;
        }

        if (value.Equals("About a minute", StringComparison.OrdinalIgnoreCase))
        {
            return Strings.Docker_Duration_AboutMinute;
        }

        if (value.Equals("About an hour", StringComparison.OrdinalIgnoreCase))
        {
            return Strings.Docker_Duration_AboutHour;
        }

        var space = value.IndexOf(' ');

        if (space <= 0 || !int.TryParse(value[..space], out var count))
        {
            return null;
        }

        var forms = Forms(value[(space + 1)..].Trim().TrimEnd('s'));

        return forms is null ? null : $"{count} {Plural(count, forms)}";
    }

    private static string[]? Forms(string unit)
    {
        return unit.ToLowerInvariant() switch
        {
            "second" => Seconds,
            "minute" => Minutes,
            "hour" => Hours,
            "day" => Days,
            "week" => Weeks,
            "month" => Months,
            "year" => Years,
            _ => null,
        };
    }

    private static string Plural(int count, string[] forms)
    {
        if (forms.Length == 2)
        {
            return count == 1 ? forms[0] : forms[1];
        }

        if (count % 100 is >= 11 and <= 14)
        {
            return forms[2];
        }

        return (count % 10) switch
        {
            1 => forms[0],
            2 or 3 or 4 => forms[1],
            _ => forms[2],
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
