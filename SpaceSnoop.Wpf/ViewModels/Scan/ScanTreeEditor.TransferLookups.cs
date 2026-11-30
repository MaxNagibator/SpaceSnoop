namespace SpaceSnoop.Wpf.ViewModels.Scan;

internal static partial class ScanTreeEditor
{
    private sealed class TransferLookups
    {
        private readonly HashSet<DirectorySpace> _seenDirs = new(ReferenceEqualityComparer.Instance);
        private readonly HashSet<DirectorySpace> _seenFiles = new(ReferenceEqualityComparer.Instance);
        private Dictionary<DirectorySpace, ILookup<string, DirectorySpace>>? _dirLookups;
        private Dictionary<DirectorySpace, ILookup<string, int>>? _fileLookups;

        public SpaceBase? FindChild(DirectorySpace dir, SpaceBase step)
        {
            SpaceBase? candidate = step is DirectorySpace
                ? FindSubDirectory(dir, step.Name)
                : FindFile(dir, step.Name);

            return FilterByIdentity(step, candidate);
        }

        private static SpaceBase? FilterByIdentity(SpaceBase previous, SpaceBase? candidate)
        {
            if (candidate is null)
            {
                return null;
            }

            return TryGetIdentity(previous, out var prevId)
                && TryGetIdentity(candidate, out var freshId)
                && prevId != freshId
                ? null
                : candidate;
        }

        private static bool TryGetIdentity(SpaceBase item, out ulong identity)
        {
            switch (item)
            {
                case FileSpace file:
                    return file.TryGetIdentity(out identity);

                case DirectorySpace dir:
                    return dir.TryGetIdentity(out identity);

                default:
                    identity = 0;
                    return false;
            }
        }

        private DirectorySpace? FindSubDirectory(DirectorySpace dir, string stepName)
        {
            var subs = dir.SubDirectoriesArray;

            if (subs.Length == 0)
            {
                return null;
            }

            if (subs.Length > 16 && !_seenDirs.Add(dir))
            {
                return FindSubDirectoryIndexed(dir, stepName);
            }

            DirectorySpace? firstInsensitive = null;

            for (var i = 0; i < subs.Length; i++)
            {
                var sub = subs[i];

                if (sub.NameEquals(stepName, StringComparison.Ordinal))
                {
                    return sub;
                }

                if (firstInsensitive is null && sub.NameEquals(stepName, StringComparison.OrdinalIgnoreCase))
                {
                    firstInsensitive = sub;
                }
            }

            return firstInsensitive is not null && !PathCase.IsCaseSensitive(dir.AbsolutePath)
                ? firstInsensitive
                : null;
        }

        private DirectorySpace? FindSubDirectoryIndexed(DirectorySpace dir, string stepName)
        {
            _dirLookups ??= new(ReferenceEqualityComparer.Instance);

            if (!_dirLookups.TryGetValue(dir, out var lookup))
            {
                lookup = dir.SubDirectoriesArray.ToLookup(static sub => sub.Name, StringComparer.OrdinalIgnoreCase);
                _dirLookups[dir] = lookup;
            }

            DirectorySpace? firstInsensitive = null;

            foreach (var sub in lookup[stepName])
            {
                if (sub.NameEquals(stepName, StringComparison.Ordinal))
                {
                    return sub;
                }

                firstInsensitive ??= sub;
            }

            return firstInsensitive is not null && !PathCase.IsCaseSensitive(dir.AbsolutePath)
                ? firstInsensitive
                : null;
        }

        private FileSpace? FindFile(DirectorySpace dir, string stepName)
        {
            var files = dir.FileEntries;

            if (files.Length == 0)
            {
                return null;
            }

            if (files.Length > 16 && !_seenFiles.Add(dir))
            {
                return FindFileIndexed(dir, stepName);
            }

            var firstInsensitive = -1;

            for (var i = 0; i < files.Length; i++)
            {
                if (dir.FileNameEquals(i, stepName, StringComparison.Ordinal))
                {
                    return dir.GetFile(i);
                }

                if (firstInsensitive < 0 && dir.FileNameEquals(i, stepName, StringComparison.OrdinalIgnoreCase))
                {
                    firstInsensitive = i;
                }
            }

            return firstInsensitive >= 0 && !PathCase.IsCaseSensitive(dir.AbsolutePath)
                ? dir.GetFile(firstInsensitive)
                : null;
        }

        private FileSpace? FindFileIndexed(DirectorySpace dir, string stepName)
        {
            _fileLookups ??= new(ReferenceEqualityComparer.Instance);

            if (!_fileLookups.TryGetValue(dir, out var lookup))
            {
                lookup = Enumerable.Range(0, dir.FileCount).ToLookup(dir.GetFileName, StringComparer.OrdinalIgnoreCase);
                _fileLookups[dir] = lookup;
            }

            var firstInsensitive = -1;

            foreach (var index in lookup[stepName])
            {
                if (dir.FileNameEquals(index, stepName, StringComparison.Ordinal))
                {
                    return dir.GetFile(index);
                }

                if (firstInsensitive < 0)
                {
                    firstInsensitive = index;
                }
            }

            return firstInsensitive >= 0 && !PathCase.IsCaseSensitive(dir.AbsolutePath)
                ? dir.GetFile(firstInsensitive)
                : null;
        }
    }
}
