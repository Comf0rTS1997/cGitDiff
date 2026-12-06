namespace cGitDiff.Core.Rebase;

/// <summary>One run of git's rebase machinery with the app as its editors: answers the todo list and commit message requests git makes while that run goes on.</summary>
public sealed class RebaseEditorSession : IAsyncDisposable
{
    private const string SequenceEditorVariable = "GIT_SEQUENCE_EDITOR";
    private const string MessageEditorVariable = "GIT_EDITOR";
    private const string DoneFileName = "done";
    private const string LineEnding = "\n";

    private readonly IRebaseTodoService todos;
    private readonly IRebaseEditorResponder responder;
    private readonly RebaseEditorOptions options;
    private readonly RebaseCommentSyntax comments;
    private readonly string rebaseDirectory;
    private readonly RebaseRewordStore rewords;
    private readonly RebaseEditorServer server;

    public RebaseEditorSession(
        IRebaseTodoService todos,
        IRebaseEditorResponder responder,
        RebaseEditorOptions options,
        RebaseCommentSyntax comments,
        string rebaseDirectory)
    {
        this.todos = todos;
        this.responder = responder;
        this.options = options;
        this.comments = comments;
        this.rebaseDirectory = rebaseDirectory;
        rewords = new RebaseRewordStore(rebaseDirectory);
        server = new RebaseEditorServer(RebaseEditorProtocol.PipePrefix + Guid.NewGuid().ToString("N"), HandleAsync);
    }

    /// <summary>True once the user cancelled the todo list or a message, so the failure that follows is not an error.</summary>
    public bool WasCancelled { get; private set; }

    /// <summary>An exception thrown while answering git's editor, or null.</summary>
    public Exception? Failure => server.Failure;

    /// <summary>The variables to give the git process so its editors reach this session.</summary>
    public IReadOnlyDictionary<string, string?> Environment => new Dictionary<string, string?>
    {
        [SequenceEditorVariable] = options.SequenceEditorCommand,
        [MessageEditorVariable] = options.MessageEditorCommand,
        [RebaseEditorProtocol.PipeVariable] = server.PipeName,
    };

    public void Start()
    {
        server.Start();
    }

    public ValueTask DisposeAsync()
    {
        return server.DisposeAsync();
    }

    public Task<RebaseEditorResponse> HandleAsync(RebaseEditorRequest request, CancellationToken cancellationToken)
    {
        return request.Kind switch
        {
            RebaseEditorProtocol.TodoKind => HandleTodoAsync(request, cancellationToken),
            RebaseEditorProtocol.MessageKind => HandleMessageAsync(request, cancellationToken),
            _ => throw new InvalidDataException($"The editor asked for an unknown kind of file: '{request.Kind}'."),
        };
    }

    private RebaseEditorResponse Cancel()
    {
        WasCancelled = true;
        return new RebaseEditorResponse(false, string.Empty);
    }

    private async Task<RebaseEditorResponse> HandleTodoAsync(RebaseEditorRequest request, CancellationToken cancellationToken)
    {
        var prefix = comments.PrefixFor(request.Content);
        var edited = await responder.EditTodoAsync(todos.Parse(request.Content, prefix), cancellationToken).ConfigureAwait(false);

        if (edited is null)
        {
            return Cancel();
        }

        if (todos.Validate(edited) is { } problem)
        {
            throw new InvalidDataException(problem);
        }

        var messages = edited
            .OfType<RebaseTodoCommit>()
            .Where(commit => commit.Action == RebaseTodoAction.Reword && commit.NewMessage is not null)
            .ToDictionary(commit => commit.CommitId, commit => commit.NewMessage!.TrimEnd() + LineEnding, StringComparer.OrdinalIgnoreCase);
        rewords.Save(messages);
        return new RebaseEditorResponse(true, todos.Serialize(edited));
    }

    /// <summary>A reword is answered with the message stored for the commit git is applying; every other message, such as the joined message of a squash, goes to the user.</summary>
    private async Task<RebaseEditorResponse> HandleMessageAsync(RebaseEditorRequest request, CancellationToken cancellationToken)
    {
        if (CurrentCommit() is { Action: RebaseTodoAction.Reword } current && rewords.Find(current.CommitId) is { } stored)
        {
            return new RebaseEditorResponse(true, stored);
        }

        var message = RebaseCommentSyntax.StripComments(request.Content, comments.PrefixFor(request.Content));
        var edited = await responder.EditMessageAsync(message, cancellationToken).ConfigureAwait(false);
        return edited is null ? Cancel() : new RebaseEditorResponse(true, edited.TrimEnd() + LineEnding);
    }

    /// <summary>The command git is working on is the last line of the done file; null when that file is missing or the line is not a commit.</summary>
    private RebaseTodoCommit? CurrentCommit()
    {
        var done = Path.Combine(rebaseDirectory, DoneFileName);

        if (!File.Exists(done))
        {
            return null;
        }

        var text = File.ReadAllText(done);
        return todos.Parse(text, comments.PrefixFor(text)).LastOrDefault() as RebaseTodoCommit;
    }
}
