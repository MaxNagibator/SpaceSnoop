namespace SpaceSnoop.Wpf.Bootstrap;

public static class Plural
{
    public static string Word(long count, string forms)
    {
        var words = forms.Split('|');
        return KeepShell.Localization.UiLanguage.Culture.TwoLetterISOLanguageName == "ru"
            ? Word(count, words[0], words[1], words[2])
            : words[count is 1 or -1 ? 0 : 1];
    }

    public static string Format(int count, string one, string few, string many)
    {
        return $"{count} {Word(count, one, few, many)}";
    }

    public static string Format(int count, string forms)
    {
        return $"{count} {Word(count, forms)}";
    }

    public static string Word(long count, string one, string few, string many)
    {
        var tail = Math.Abs(count) % 100;

        if (tail is >= 11 and <= 14)
        {
            return many;
        }

        return (tail % 10) switch
        {
            1 => one,
            2 or 3 or 4 => few,
            _ => many,
        };
    }
}
