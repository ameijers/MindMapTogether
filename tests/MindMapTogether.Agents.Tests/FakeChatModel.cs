using System.Runtime.CompilerServices;
using Microsoft.Extensions.AI;
using MindMapTogether.Application.Agents;

namespace MindMapTogether.Agents.Tests;

/// <summary>What the fake model was asked in one call.</summary>
/// <param name="Speaker">An agent, <see cref="FakeChatModel.Chooser"/> or <see cref="FakeChatModel.Recap"/>.</param>
internal sealed record ModelCall(
    string Speaker, string Deployment, IReadOnlyList<ChatMessage> Messages, ChatOptions Options)
{
    public string Input => string.Join('\n', Messages.Select(message => message.Text));

    /// <summary>What the tools have answered, as far as the model has seen.</summary>
    public IReadOnlyList<string> ToolResults =>
        [.. Messages.SelectMany(message => message.Contents).OfType<FunctionResultContent>()
            .Select(content => content.Result?.ToString() ?? string.Empty)];
}

/// <summary>
/// Takes the place of Foundry. A test says in advance what each agent answers, one step per model
/// call. A call that a test did not expect fails.
/// </summary>
internal sealed class FakeChatModel : IChatModelFactory
{
    /// <summary>The call that decides who speaks.</summary>
    public const string Chooser = "chooser";

    /// <summary>The call that writes a recap.</summary>
    public const string Recap = "recap";

    /// <summary>The call that searches the internet.</summary>
    public const string Search = "search";

    /// <summary>The call that plans a round of a run.</summary>
    public const string Planner = "planner";

    /// <summary>The call that writes the message at the end of a run.</summary>
    public const string Checkpoint = "checkpoint";

    /// <summary>The call that suggests what a new link means.</summary>
    public const string Relation = "relation";

    private readonly Lock _lock = new();
    private readonly Dictionary<string, Queue<Step>> _steps = [];
    private readonly List<ModelCall> _calls = [];

    public delegate Task<IReadOnlyList<AIContent>> Step(ModelCall call, CancellationToken cancellationToken);

    public bool IsAvailable { get; init; } = true;

    public IReadOnlyList<ModelCall> Calls
    {
        get
        {
            lock (_lock)
            {
                return [.. _calls];
            }
        }
    }

    public IReadOnlyList<ModelCall> CallsOf(string speaker) => [.. Calls.Where(call => call.Speaker == speaker)];

    public static Step Text(params string[] pieces) =>
        (_, _) => Task.FromResult<IReadOnlyList<AIContent>>([.. pieces.Select(piece => new TextContent(piece))]);

    /// <summary>Calls tools. The argument is an object with the parameters of the tool.</summary>
    public static Step Use(params (string Tool, object Arguments)[] tools) => (_, _) =>
        Task.FromResult<IReadOnlyList<AIContent>>([.. tools.Select(tool => new FunctionCallContent(
            Guid.NewGuid().ToString("N"), tool.Tool,
            tool.Arguments.GetType().GetProperties().ToDictionary(
                property => property.Name, property => property.GetValue(tool.Arguments))))]);

    /// <summary>What the web search finds: one line per finding, with its page cited at the end.</summary>
    public static Step Found(params (string Text, string Title, string Url)[] findings) => (call, _) =>
    {
        var text = new System.Text.StringBuilder();
        var citations = new List<AIAnnotation>();
        foreach (var (line, title, url) in findings)
        {
            text.Append(text.Length > 0 ? "\n" : null).Append("- **").Append(line).Append("** ");
            var start = text.Length;
            text.Append("([site](").Append(url).Append("))");
            citations.Add(new CitationAnnotation
            {
                Title = title,
                Url = new Uri(url),
                AnnotatedRegions = [new TextSpanAnnotatedRegion { StartIndex = start, EndIndex = text.Length }],
            });
        }

        return Task.FromResult<IReadOnlyList<AIContent>>(
        [
            new WebSearchToolCallContent("ws") { Queries = [call.Messages[^1].Text, "another way to ask it"] },
            new TextContent(text.ToString()) { Annotations = citations },
        ]);
    };

    public static Step Fail(string message = "The model is down.") =>
        (_, _) => throw new InvalidOperationException(message);

    public static Step Choice(params (string Agent, string Task)[] speakers) => Text(
        $$"""{"speakers":[{{string.Join(',', speakers.Select(item =>
            $$"""{"agent":"{{item.Agent}}","task":"{{item.Task}}"}"""))}}]}""");

    public static Step Plan(params (string Agent, string Task)[] speakers) => Text(
        $$"""{"isEnough":false,"reason":"The plan.","speakers":[{{string.Join(',', speakers.Select(item =>
            $$"""{"agent":"{{item.Agent}}","task":"{{item.Task}}"}"""))}}]}""");

    public static Step Enough(string reason) => Text($$"""{"isEnough":true,"reason":"{{reason}}","speakers":[]}""");

    public static Step Ending(string text, bool isPhaseFinished = false) => Text(
        $$"""{"text":"{{text}}","isPhaseFinished":{{(isPhaseFinished ? "true" : "false")}}}""");

    public FakeChatModel Script(string speaker, params Step[] steps)
    {
        lock (_lock)
        {
            if (!_steps.TryGetValue(speaker, out var queue))
            {
                _steps.Add(speaker, queue = new Queue<Step>());
            }

            foreach (var step in steps)
            {
                queue.Enqueue(step);
            }
        }

        return this;
    }

    public IChatClient Create(string deployment) => new Client(this, deployment);

    private (ModelCall Call, Step Step) Next(
        string deployment, IEnumerable<ChatMessage> messages, ChatOptions? options)
    {
        var list = messages.ToList();
        var instructions = options?.Instructions ?? list.First(message => message.Role == ChatRole.System).Text;
        const string role = "# Your role: ";
        var start = instructions.IndexOf(role, StringComparison.Ordinal);
        var speaker = start >= 0 ? instructions[(start + role.Length)..].Split('\n')[0].ToLowerInvariant()
            : instructions.Contains("You write a recap", StringComparison.Ordinal) ? Recap
            : instructions.Contains("what you find on the internet", StringComparison.Ordinal) ? Search
            : instructions.Contains("You plan one round at a time", StringComparison.Ordinal) ? Planner
            : instructions.Contains("Now the people come back", StringComparison.Ordinal) ? Checkpoint
            : instructions.Contains("drew a link", StringComparison.Ordinal) ? Relation
            : Chooser;
        var call = new ModelCall(speaker, deployment, list, options!);
        lock (_lock)
        {
            _calls.Add(call);
            return _steps.TryGetValue(speaker, out var queue) && queue.TryDequeue(out var step)
                ? (call, step)
                : throw new InvalidOperationException($"The test did not expect a call for {speaker}.");
        }
    }

    private sealed class Client(FakeChatModel model, string deployment) : IChatClient
    {
        public async Task<ChatResponse> GetResponseAsync(
            IEnumerable<ChatMessage> messages,
            ChatOptions? options = null,
            CancellationToken cancellationToken = default) =>
            await GetStreamingResponseAsync(messages, options, cancellationToken)
                .ToChatResponseAsync(cancellationToken);

        public async IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
            IEnumerable<ChatMessage> messages,
            ChatOptions? options = null,
            [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            var (call, step) = model.Next(deployment, messages, options);
            foreach (var content in await step(call, cancellationToken))
            {
                await Task.Yield();
                yield return new ChatResponseUpdate(ChatRole.Assistant, [content]);
            }

            yield return new ChatResponseUpdate(ChatRole.Assistant, [new UsageContent(new UsageDetails
            {
                InputTokenCount = 100,
                CachedInputTokenCount = 40,
                OutputTokenCount = 20,
                ReasoningTokenCount = 5,
            })]);
        }

        public object? GetService(Type serviceType, object? serviceKey = null) =>
            serviceKey is null && serviceType.IsInstanceOfType(this) ? this : null;

        public void Dispose()
        {
        }
    }
}
