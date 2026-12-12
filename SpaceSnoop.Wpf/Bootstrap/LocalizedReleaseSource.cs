using System.IO;
using KeepShell.Updates;

namespace SpaceSnoop.Wpf.Bootstrap;

internal sealed class LocalizedReleaseSource(GitHubReleaseSource source) : IReleaseSource
{
    private static readonly Lazy<IReadOnlyDictionary<Version, string>> EnglishNotes = new(ReadEnglishNotes);

    public async Task<ReleaseInfo?> GetLatestReleaseAsync(CancellationToken cancellationToken)
    {
        var release = await source.GetLatestReleaseAsync(cancellationToken).ConfigureAwait(false);
        return release is null ? null : AddEnglishNotes(release);
    }

    public async Task<IReadOnlyList<ReleaseInfo>> GetReleasesAsync(int limit, CancellationToken cancellationToken)
    {
        var releases = await source.GetReleasesAsync(limit, cancellationToken).ConfigureAwait(false);
        return releases.Select(AddEnglishNotes).ToArray();
    }

    public Task<string?> DownloadTextAsync(string url, CancellationToken cancellationToken) =>
        source.DownloadTextAsync(url, cancellationToken);

    public Task DownloadFileAsync(string url, string destinationPath, IProgress<int>? progress, CancellationToken cancellationToken) =>
        source.DownloadFileAsync(url, destinationPath, progress, cancellationToken);

    internal static ReleaseInfo AddEnglishNotes(ReleaseInfo release)
    {
        if (release.Draft || release.Prerelease || !IsSpaceSnoopRelease(release.HtmlUrl) ||
            !UpdateVersioning.TryParseTag(release.TagName, out var version) ||
            !EnglishNotes.Value.TryGetValue(version, out var notes) ||
            release.Body.Split('\n').Any(line => line.TrimEnd().Equals("## Changes", StringComparison.OrdinalIgnoreCase) ||
                                                  line.TrimEnd().Equals("## Changes [en]", StringComparison.OrdinalIgnoreCase)))
        {
            return release;
        }

        return release with { Body = $"## Changes\n\n{notes}\n\n{release.Body}" };
    }

    private static bool IsSpaceSnoopRelease(string url) =>
        url.StartsWith($"https://github.com/{AppInfo.RepoSlug}/releases/", StringComparison.OrdinalIgnoreCase) ||
        url.StartsWith("https://github.com/TheVSAKeeper/SpaceSnoop/releases/", StringComparison.OrdinalIgnoreCase);

    private static IReadOnlyDictionary<Version, string> ReadEnglishNotes()
    {
        using var stream = typeof(LocalizedReleaseSource).Assembly.GetManifestResourceStream("SpaceSnoop.CHANGELOG.en.md")!;
        using var reader = new StreamReader(stream);
        var sections = reader.ReadToEnd().Replace("\r\n", "\n", StringComparison.Ordinal).Split("\n## ");
        var notes = new Dictionary<Version, string>();
        foreach (var section in sections.Skip(1))
        {
            var newline = section.IndexOf('\n');
            if (newline > 0 && UpdateVersioning.TryParseTag(section[..newline], out var version) &&
                section[(newline + 1)..].Trim() is { Length: > 0 } content)
            {
                notes.Add(version, content);
            }
        }

        return notes;
    }
}
