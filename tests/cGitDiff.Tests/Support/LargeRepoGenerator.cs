using System.Text;

namespace cGitDiff.Tests.Support;

/// <summary>Builds a deterministic, realistic `git fast-import` stream: a trunk, merged feature branches, long-lived branches and tags.</summary>
public sealed class LargeRepoGenerator
{
    private const int FileAreas = 6;
    private const int FileModules = 5;
    private const int FilesPerModule = 10;
    private const int RecentMainWindow = 300;
    private const int MainCommitPercent = 55;
    private const int FeaturePercent = 95;
    private const int KeptFeatureOneIn = 25;
    private const int StaleFeatureOneIn = 2;
    private const int OldForkPercent = 30;
    private const int MinFeatureCommits = 2;
    private const int FeatureCommitSpread = 6;
    private const int MaxExtraMainCommits = 4;
    private const int LongLivedMergeOneIn = 4;
    private const int LightweightTagPercent = 70;
    private const int FirstTime = 1_577_836_800;
    private const int MinStepSeconds = 60;
    private const int StepSpreadSeconds = 1800;
    private const string MainRef = "refs/heads/main";
    private const string WorkRef = "refs/tmp/work";

    private static readonly string[] Verbs =
    [
        "Fix", "Add", "Remove", "Refactor", "Improve", "Update", "Rename", "Simplify", "Handle", "Support", "Optimize", "Document", "Extract", "Tidy",
    ];

    private static readonly string[] Nouns =
    [
        "null check in the parser", "retry logic for uploads", "caching of tree lookups", "layout of the settings page", "unit tests for the scheduler",
        "error message for missing files", "timeout of the sync worker", "logging of failed requests", "validation of user input", "build script for the installer",
        "shortcut handling in the editor", "memory use of the index", "ordering of search results", "dark theme colors", "export of the report",
        "migration of old settings", "handling of empty folders", "progress reporting", "cancellation of long jobs", "naming of temporary files",
    ];

    private static readonly string[] People =
    [
        "Alice Nguyen", "Bob Martin", "Carla Gomez", "Dmitri Ivanov", "Elena Rossi", "Farid Khan", "Grace Lee", "Hiro Tanaka",
        "Ines Costa", "Jonas Berg", "Kofi Mensah", "Lena Fischer", "Mateo Silva", "Nora Haddad", "Omar Said", "Priya Nair",
        "Quinn Murphy", "Rosa Alvarez", "Sven Larsen", "Tara Singh", "Umar Bello", "Vera Novak", "Wen Zhao", "Zoe Baker",
    ];

    private readonly LargeRepoOptions options;
    private readonly MemoryStream output = new();
    private readonly List<int> recentMain = [];
    private readonly List<string> longLived = [];
    private readonly HashSet<string> branches = [];
    private ulong rngState;
    private int markCounter;
    private long clock = FirstTime;
    private int mainTip;
    private int commits;
    private int merges;
    private int tags;
    private int keptFeatures;
    private int featureCounter;
    private int lastTagAt;

    private LargeRepoGenerator(LargeRepoOptions options)
    {
        this.options = options;
        rngState = (ulong)options.Seed * 6364136223846793005UL + 1442695040888963407UL;
    }

    public static LargeRepoPlan Generate(LargeRepoOptions options)
    {
        var generator = new LargeRepoGenerator(options);
        generator.Run();
        return new LargeRepoPlan(generator.output.ToArray(), generator.commits, generator.merges, generator.branches.Count, generator.tags);
    }

    private static string PathOf(int index)
    {
        int file = index % FilesPerModule;
        int module = index / FilesPerModule % FileModules;
        int area = index / (FilesPerModule * FileModules) % FileAreas;
        return $"src/area{area:D2}/module{module:D2}/File{file:D2}.txt";
    }

    private void Run()
    {
        EmitRoot();

        while (commits < options.Commits)
        {
            int roll = Next(100);

            if (roll < MainCommitPercent)
            {
                EmitMainCommit();
            }
            else if (roll < FeaturePercent)
            {
                EmitFeature();
            }
            else
            {
                EmitLongLivedActivity();
            }

            CreateLongLivedBranchIfDue();
            TagIfDue();
        }
    }

    private void EmitRoot()
    {
        int fileCount = FileAreas * FileModules * FilesPerModule;
        EmitCommit(MainRef, null, null, "Initial import", Enumerable.Range(0, fileCount), People[0]);
        mainTip = markCounter;
        recentMain.Add(mainTip);
        branches.Add(MainRef);
    }

    private void EmitMainCommit()
    {
        EmitCommit(MainRef, null, null, Subject(), RandomFiles(), RandomPerson());
        mainTip = markCounter;
        RememberMain();
    }

    private void EmitFeature()
    {
        string person = RandomPerson();
        int baseMark = Next(100) < OldForkPercent ? recentMain[Next(recentMain.Count)] : mainTip;
        bool kept = keptFeatures < options.KeptFeatureBranches && Next(KeptFeatureOneIn) == 0;
        featureCounter++;
        string name = $"feature/work-{featureCounter:D5}";
        string reference = kept ? $"refs/heads/{name}" : WorkRef;

        int count = MinFeatureCommits + Next(FeatureCommitSpread);
        int tip = baseMark;

        for (int i = 0; i < count; i++)
        {
            EmitCommit(reference, i == 0 ? baseMark : null, null, Subject(), RandomFiles(), person);
            tip = markCounter;
        }

        if (kept)
        {
            keptFeatures++;
            branches.Add(reference);
        }

        if (kept && Next(StaleFeatureOneIn) == 0)
        {
            return;
        }

        for (int i = Next(MaxExtraMainCommits); i > 0; i--)
        {
            EmitMainCommit();
        }

        EmitMerge(MainRef, tip, $"Merge branch '{name}' into main", person);
        mainTip = markCounter;
        RememberMain();
    }

    private void EmitLongLivedActivity()
    {
        if (longLived.Count == 0)
        {
            EmitMainCommit();
            return;
        }

        string reference = longLived[Next(longLived.Count)];
        string person = RandomPerson();
        int count = 1 + Next(3);

        for (int i = 0; i < count; i++)
        {
            EmitCommit(reference, null, null, $"Backport: {Subject()}", RandomFiles(), person);
        }

        if (Next(LongLivedMergeOneIn) != 0)
        {
            return;
        }

        EmitMerge(MainRef, markCounter, $"Merge branch '{reference["refs/heads/".Length..]}' into main", person);
        mainTip = markCounter;
        RememberMain();
    }

    private void CreateLongLivedBranchIfDue()
    {
        int spacing = options.Commits / (options.LongLivedBranches + 1);

        if (longLived.Count >= options.LongLivedBranches || commits < spacing * (longLived.Count + 1))
        {
            return;
        }

        string reference = $"refs/heads/release/1.{longLived.Count}";
        Line($"reset {reference}");
        Line($"from :{mainTip}");
        Line(string.Empty);
        longLived.Add(reference);
        branches.Add(reference);
    }

    private void TagIfDue()
    {
        if (commits - lastTagAt < options.TagInterval)
        {
            return;
        }

        lastTagAt = commits;
        tags++;
        string name = $"v{1 + (tags / 100)}.{tags % 100}.0";

        if (Next(100) < LightweightTagPercent)
        {
            Line($"reset refs/tags/{name}");
            Line($"from :{mainTip}");
            Line(string.Empty);
            return;
        }

        string person = RandomPerson();
        Line($"tag {name}");
        Line($"from :{mainTip}");
        Line($"tagger {person} <{EmailOf(person)}> {Advance()} +0000");
        Data($"Release {name}");
    }

    private void EmitCommit(string reference, int? fromMark, int? mergeMark, string subject, IEnumerable<int> files, string person)
    {
        markCounter++;
        commits++;
        long when = Advance();
        Line($"commit {reference}");
        Line($"mark :{markCounter}");
        Line($"author {person} <{EmailOf(person)}> {when} +0000");
        Line($"committer {person} <{EmailOf(person)}> {when} +0000");
        Data(subject);

        if (fromMark is { } from)
        {
            Line($"from :{from}");
        }

        if (mergeMark is { } merge)
        {
            Line($"merge :{merge}");
        }

        foreach (int file in files)
        {
            Line($"M 100644 inline {PathOf(file)}");
            Data($"Revision {markCounter}\nsalt {Next(1_000_000)}");
        }

        Line(string.Empty);
    }

    private void EmitMerge(string reference, int mergeMark, string subject, string person)
    {
        EmitCommit(reference, mainTip, mergeMark, subject, [], person);
        merges++;
    }

    private IEnumerable<int> RandomFiles()
    {
        int total = FileAreas * FileModules * FilesPerModule;
        int count = 1 + Next(3);
        return Enumerable.Range(0, count).Select(_ => Next(total)).Distinct().ToList();
    }

    private string Subject()
    {
        string verb = Verbs[Next(Verbs.Length)];
        string noun = Nouns[Next(Nouns.Length)];
        return Next(4) == 0 ? $"{verb} {noun} (TRK-{Next(9000) + 100})" : $"{verb} {noun}";
    }

    private string RandomPerson()
    {
        return People[Next(People.Length)];
    }

    private static string EmailOf(string person)
    {
        return person.ToLowerInvariant().Replace(' ', '.') + "@example.com";
    }

    private void RememberMain()
    {
        recentMain.Add(mainTip);

        if (recentMain.Count > RecentMainWindow)
        {
            recentMain.RemoveAt(0);
        }
    }

    private long Advance()
    {
        clock += MinStepSeconds + Next(StepSpreadSeconds);
        return clock;
    }

    private int Next(int exclusiveMax)
    {
        rngState ^= rngState << 13;
        rngState ^= rngState >> 7;
        rngState ^= rngState << 17;
        return (int)(rngState % (ulong)exclusiveMax);
    }

    private void Line(string text)
    {
        output.Write(Encoding.UTF8.GetBytes(text + "\n"));
    }

    private void Data(string text)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(text);
        Line($"data {bytes.Length}");
        output.Write(bytes);
        output.WriteByte((byte)'\n');
    }
}
