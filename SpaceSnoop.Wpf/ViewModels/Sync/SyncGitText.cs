using SpaceSnoop.Core.Git;

namespace SpaceSnoop.Wpf.ViewModels.Sync;

internal static class SyncGitText
{
    internal static string NoCommits => Strings.Sync_Git_NoCommits;

    internal static string FormatBranch(GitRepoState? git)
    {
        if (git is null)
        {
            return string.Empty;
        }

        return git.IsDetached ? "detached" : git.Branch;
    }

    internal static string FormatHead(GitRepoState? git)
    {
        if (git is null)
        {
            return string.Empty;
        }

        if (!git.HasCommits)
        {
            return NoCommits;
        }

        return string.IsNullOrEmpty(git.Subject) ? git.ShortHash : $"{git.ShortHash} · {git.Subject}";
    }

    internal static string FormatDirty(GitRepoState? git)
    {
        if (git is null)
        {
            return string.Empty;
        }

        return git.IsDirty ? Strings.Format_Sync_Git_Dirty(git.DirtyCount) : Strings.Sync_Git_Clean;
    }

    internal static string FormatUpstream(GitRepoState? git)
    {
        if (git is null || !git.HasUpstream)
        {
            return string.Empty;
        }

        var parts = new List<string>(2);

        if (git.Ahead > 0)
        {
            parts.Add($"↑{git.Ahead}");
        }

        if (git.Behind > 0)
        {
            parts.Add($"↓{git.Behind}");
        }

        return string.Join(" ", parts);
    }
}
