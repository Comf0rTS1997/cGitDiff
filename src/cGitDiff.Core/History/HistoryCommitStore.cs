using cGitDiff.Core.Git;

namespace cGitDiff.Core.History;

/// <summary>Compact, append-only storage for 100k+ commits; owned by one thread, other threads read a CreateSnapshot copy.</summary>
public sealed partial class HistoryCommitStore
{
    public const int InitialCapacity = 1024;

    /// <summary>Marks a parent that is not in the store, yet or ever.</summary>
    public const int MissingParent = -1;

    private const int NoSlot = -1;

    private readonly Dictionary<GitObjectId, int> indexById = [];
    private readonly Dictionary<GitObjectId, int> pendingChildSlots = [];
    private readonly Dictionary<(string Name, string Email), int> authorKeys = [];
    private readonly List<string> authorNames = [];
    private readonly List<string> authorEmails = [];

    private GitObjectId[] ids = new GitObjectId[InitialCapacity];
    private long[] authorTimes = new long[InitialCapacity];
    private long[] committerTimes = new long[InitialCapacity];
    private int[] authorKeyOfCommit = new int[InitialCapacity];
    private int[] committerKeyOfCommit = new int[InitialCapacity];
    private string[] subjects = new string[InitialCapacity];
    private int[] parentStart = new int[InitialCapacity + 1];
    private int[] firstChildSlot = new int[InitialCapacity];

    private GitObjectId[] slotParentIds = new GitObjectId[InitialCapacity];
    private int[] slotParentIndex = new int[InitialCapacity];
    private int[] slotOwner = new int[InitialCapacity];
    private int[] slotNextSibling = new int[InitialCapacity];

    private int count;
    private int slotCount;
    private int unresolvedSlots;

    /// <summary>Raised on the appending thread after each batch that added commits.</summary>
    public event EventHandler<HistoryStoreAppendedEventArgs>? Appended;

    public int Count => count;

    /// <summary>Grows with every batch that added commits, so a reader can tell whether what it computed is stale.</summary>
    public int Version { get; private set; }

    /// <summary>The number of parent links whose parent is not in the store.</summary>
    public int UnresolvedParentCount => unresolvedSlots;

    public int DistinctAuthorCount => authorNames.Count;

    /// <summary>Adds the commits that are not stored yet and returns how many that was; a parent that arrives later is linked then.</summary>
    public int Append(ReadOnlySpan<HistoryCommitHeader> batch)
    {
        int first = count;

        foreach (HistoryCommitHeader header in batch)
        {
            AppendOne(header);
        }

        int added = count - first;

        if (added > 0)
        {
            Version++;
            Appended?.Invoke(this, new HistoryStoreAppendedEventArgs(first, added));
        }

        return added;
    }

    public bool TryGetIndex(GitObjectId id, out int index)
    {
        return indexById.TryGetValue(id, out index);
    }

    public bool Contains(GitObjectId id)
    {
        return indexById.ContainsKey(id);
    }

    public GitObjectId IdOf(int index)
    {
        return ids[CheckIndex(index)];
    }

    public string SubjectOf(int index)
    {
        return subjects[CheckIndex(index)];
    }

    public long AuthorTimeOf(int index)
    {
        return authorTimes[CheckIndex(index)];
    }

    public long CommitterTimeOf(int index)
    {
        return committerTimes[CheckIndex(index)];
    }

    public int AuthorKeyOf(int index)
    {
        return authorKeyOfCommit[CheckIndex(index)];
    }

    public string AuthorNameOf(int index)
    {
        return authorNames[authorKeyOfCommit[CheckIndex(index)]];
    }

    public string AuthorEmailOf(int index)
    {
        return authorEmails[authorKeyOfCommit[CheckIndex(index)]];
    }

    public string CommitterNameOf(int index)
    {
        return authorNames[committerKeyOfCommit[CheckIndex(index)]];
    }

    public string CommitterEmailOf(int index)
    {
        return authorEmails[committerKeyOfCommit[CheckIndex(index)]];
    }

    /// <summary>The name of a distinct author or committer key, for filters that list authors.</summary>
    public string NameOfKey(int key)
    {
        return authorNames[key];
    }

    /// <summary>The parents' store indices in git order; MissingParent where a parent is not loaded.</summary>
    public ReadOnlySpan<int> ParentsOf(int index)
    {
        CheckIndex(index);
        return slotParentIndex.AsSpan(parentStart[index], ParentCountOf(index));
    }

    public ReadOnlySpan<GitObjectId> ParentIdsOf(int index)
    {
        CheckIndex(index);
        return slotParentIds.AsSpan(parentStart[index], ParentCountOf(index));
    }

    public int ParentCountOf(int index)
    {
        CheckIndex(index);
        return parentStart[index + 1] - parentStart[index];
    }

    /// <summary>The loaded children of a commit, newest-appended first.</summary>
    public ChildEnumerable ChildrenOf(int index)
    {
        return new ChildEnumerable(this, firstChildSlot[CheckIndex(index)]);
    }

    public HistoryCommitHeader GetHeader(int index)
    {
        CheckIndex(index);
        ReadOnlySpan<GitObjectId> parents = ParentIdsOf(index);
        return new HistoryCommitHeader(
            ids[index],
            [.. parents],
            authorNames[authorKeyOfCommit[index]],
            authorEmails[authorKeyOfCommit[index]],
            authorNames[committerKeyOfCommit[index]],
            authorEmails[committerKeyOfCommit[index]],
            authorTimes[index],
            committerTimes[index],
            subjects[index]);
    }

    private int CheckIndex(int index)
    {
        if ((uint)index >= (uint)count)
        {
            throw new ArgumentOutOfRangeException(nameof(index), index, $"The store holds {count} commits.");
        }

        return index;
    }

    /// <summary>The children of one commit as a struct enumerator, so walking them allocates nothing.</summary>
    public readonly struct ChildEnumerable
    {
        private readonly HistoryCommitStore store;
        private readonly int firstSlot;

        internal ChildEnumerable(HistoryCommitStore store, int firstSlot)
        {
            this.store = store;
            this.firstSlot = firstSlot;
        }

        public Enumerator GetEnumerator()
        {
            return new Enumerator(store, firstSlot);
        }

        /// <summary>Walks the sibling chain of parent-link slots that point at one commit.</summary>
        public struct Enumerator
        {
            private readonly HistoryCommitStore store;
            private int nextSlot;

            internal Enumerator(HistoryCommitStore store, int firstSlot)
            {
                this.store = store;
                nextSlot = firstSlot;
                Current = MissingParent;
            }

            public int Current { get; private set; }

            public bool MoveNext()
            {
                if (nextSlot == NoSlot)
                {
                    return false;
                }

                Current = store.slotOwner[nextSlot];
                nextSlot = store.slotNextSibling[nextSlot];
                return true;
            }
        }
    }
}
