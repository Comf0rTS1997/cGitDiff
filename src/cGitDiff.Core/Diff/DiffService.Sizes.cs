using cGitDiff.Core.Repo;

namespace cGitDiff.Core.Diff;

public sealed partial class DiffService
{
    private async Task<IReadOnlyList<DiffFileChange>> AttachBinarySizesAsync(RepoContext repo, DiffTarget target, IReadOnlyList<DiffChangeEntry> entries, CancellationToken cancellationToken)
    {
        var specs = new List<string>();
        var slots = new List<(int Entry, bool IsOld)>();
        bool newIsDisk = DiffTargetRevisions.NewSideIsWorkingTree(target);
        var changes = new DiffFileChange[entries.Count];

        for (int i = 0; i < entries.Count; i++)
        {
            changes[i] = entries[i].Change;

            if (!entries[i].Change.IsBinary)
            {
                continue;
            }

            CollectSpec(entries[i].OldBlob, i, true, specs, slots);

            if (!newIsDisk)
            {
                CollectSpec(entries[i].NewBlob, i, false, specs, slots);
            }
        }

        long?[] sizes = await blobs.ReadObjectSizesAsync(repo, specs, cancellationToken).ConfigureAwait(false);

        for (int s = 0; s < slots.Count; s++)
        {
            changes[slots[s].Entry] = WithSize(changes[slots[s].Entry], slots[s].IsOld, sizes[s]);
        }

        return newIsDisk ? AttachDiskSizes(repo, changes) : changes;
    }

    private static void CollectSpec(string blob, int entry, bool isOld, List<string> specs, List<(int Entry, bool IsOld)> slots)
    {
        if (IsZeroBlob(blob))
        {
            return;
        }

        specs.Add(blob);
        slots.Add((entry, isOld));
    }

    private static IReadOnlyList<DiffFileChange> AttachDiskSizes(RepoContext repo, DiffFileChange[] changes)
    {
        for (int i = 0; i < changes.Length; i++)
        {
            if (changes[i].IsBinary && changes[i].Status != DiffFileChangeStatus.Deleted)
            {
                changes[i] = changes[i] with { NewSize = DiffBlobReader.ReadDiskSize(repo, changes[i].Path) };
            }
        }

        return changes;
    }

    private static DiffFileChange WithSize(DiffFileChange change, bool isOld, long? size)
    {
        return isOld ? change with { OldSize = size } : change with { NewSize = size };
    }

    private static bool IsZeroBlob(string blob)
    {
        return blob.All(c => c == '0');
    }
}
