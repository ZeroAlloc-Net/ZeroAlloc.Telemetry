using System.Diagnostics;
using System.Diagnostics.Metrics;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using ZeroAlloc.Telemetry.Generated.Tests.GenAiExamples;

namespace ZeroAlloc.Telemetry.Generated.Tests;

/// <summary>
/// The examples of docs/genai-conventions.md through the real generator (#272): each GenAI span
/// type emits the name and attributes the page states, and the duration is recorded in seconds.
/// </summary>
/// <remarks>The class is the only user of its source and meter, so its tests run sequentially.</remarks>
public sealed class GenAiConventionExamplesTests : IDisposable
{
    private const string Source = "MyApp.GenAi";
    private const string Duration = "gen_ai.client.operation.duration";
    private const string TokenUsage = "gen_ai.client.token.usage";

    private readonly List<Activity> _spans = [];
    private readonly ActivityListener _listener;

    public GenAiConventionExamplesTests()
    {
        _listener = new ActivityListener
        {
            ShouldListenTo = source => string.Equals(source.Name, Source, StringComparison.Ordinal),
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded,
            ActivityStopped = _spans.Add,
        };
        ActivitySource.AddActivityListener(_listener);
    }

    public void Dispose() => _listener.Dispose();

    [Fact]
    public async Task AnAgentRun_IsAnInvokeAgentSpan()
    {
        var agent = new AgentInstrumented(new Fakes(null));

        await agent.InvokeAsync(new AgentInfo("planner"), "secret prompt", CancellationToken.None).ConfigureAwait(true);

        ShouldBeSpan("invoke_agent planner", ActivityKind.Internal, new(StringComparer.Ordinal)
        {
            ["gen_ai.operation.name"] = "invoke_agent",
            ["gen_ai.agent.name"] = "planner",
        });
    }

    [Fact]
    public async Task AFailedAgentRun_IsAnErrorSpan_WithItsErrorType()
    {
        var agent = new AgentInstrumented(new Fakes("budget_exceeded"));

        await agent.InvokeAsync(new AgentInfo("planner"), "secret prompt", CancellationToken.None).ConfigureAwait(true);

        var span = _spans.Should().ContainSingle().Subject;
        span.Status.Should().Be(ActivityStatusCode.Error);
        span.GetTagItem("error.type").Should().Be("budget_exceeded");
    }

    [Theory]
    [InlineData("call-1")]
    [InlineData(null)]
    public async Task AToolCall_IsAnExecuteToolSpan_WithItsCallIdWhenThereIsOne(string? callId)
    {
        var tools = new ToolRunnerInstrumented(new Fakes(null));

        await tools.RunAsync(new ToolCall("search", callId, "secret arguments"), CancellationToken.None).ConfigureAwait(true);

        var expected = new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            ["gen_ai.operation.name"] = "execute_tool",
            ["gen_ai.tool.name"] = "search",
        };
        if (callId is not null)
            expected["gen_ai.tool.call.id"] = callId;
        ShouldBeSpan("execute_tool search", ActivityKind.Internal, expected);
    }

    [Fact]
    public async Task AChatCall_IsAChatSpan_WithItsDurationInSecondsAndItsTokens()
    {
        using var metrics = new MetricCapture(Source);
        var model = new ModelClientInstrumented(new Fakes(null));

        await model.ChatAsync(new ChatRequest("gpt-4", "secret prompt"), CancellationToken.None).ConfigureAwait(true);

        ShouldBeSpan("chat gpt-4", ActivityKind.Client, new(StringComparer.Ordinal)
        {
            ["gen_ai.operation.name"] = "chat",
            ["gen_ai.provider.name"] = "openai",
            ["gen_ai.request.model"] = "gpt-4",
            ["gen_ai.response.model"] = "gpt-4-0613",
        });
        ShouldHaveDurationInSeconds(metrics, new(StringComparer.Ordinal)
        {
            ["gen_ai.operation.name"] = "chat",
            ["gen_ai.provider.name"] = "openai",
            ["gen_ai.request.model"] = "gpt-4",
            ["gen_ai.response.model"] = "gpt-4-0613",
        });
        metrics.Published(TokenUsage).Unit.Should().Be("{token}");
        metrics.ValuesOf(TokenUsage).Should().Equal(12d, 34d);
        metrics.TagsOf(TokenUsage).Select(tags => tags["gen_ai.token.type"]).Should().Equal("input", "output");
        metrics.TagsOf(TokenUsage).Should().AllSatisfy(tags => tags.Keys.Should().BeEquivalentTo(
            "gen_ai.operation.name", "gen_ai.provider.name", "gen_ai.request.model", "gen_ai.response.model", "gen_ai.token.type"));
    }

    [Fact]
    public async Task AFailedChatResult_PutsItsErrorTypeOnTheSpanAndTheDuration()
    {
        using var metrics = new MetricCapture(Source);
        var model = new ModelClientInstrumented(new Fakes("rate_limited"));

        await model.ChatAsync(new ChatRequest("gpt-4", "secret prompt"), CancellationToken.None).ConfigureAwait(true);

        var span = _spans.Should().ContainSingle().Subject;
        span.Status.Should().Be(ActivityStatusCode.Error);
        span.GetTagItem("error.type").Should().Be("rate_limited");
        metrics.TagsOf(Duration).Should().ContainSingle().Which["error.type"].Should().Be("rate_limited");
        metrics.ValuesOf(TokenUsage).Should().BeEmpty();
    }

    [Fact]
    public async Task AThrowingModelCall_PutsTheExceptionTypeOnTheSpanAndTheDuration()
    {
        using var metrics = new MetricCapture(Source);
        var model = new ModelClientInstrumented(new Fakes("throw"));

        var call = async () => await model.ChatAsync(new ChatRequest("gpt-4", "secret prompt"), CancellationToken.None).ConfigureAwait(true);
        await call.Should().ThrowAsync<InvalidOperationException>().ConfigureAwait(true);

        var expected = typeof(InvalidOperationException).FullName;
        _spans.Should().ContainSingle().Which.GetTagItem("error.type").Should().Be(expected);
        metrics.TagsOf(Duration).Should().ContainSingle().Which["error.type"].Should().Be(expected);
    }

    [Fact]
    public async Task AnEmbeddingCall_IsAnEmbeddingsSpan_WithItsDurationInSeconds()
    {
        using var metrics = new MetricCapture(Source);
        var model = new ModelClientInstrumented(new Fakes(null));

        await model.EmbedAsync("text-embedding-3-small", "secret text", CancellationToken.None).ConfigureAwait(true);

        ShouldBeSpan("embeddings text-embedding-3-small", ActivityKind.Client, new(StringComparer.Ordinal)
        {
            ["gen_ai.operation.name"] = "embeddings",
            ["gen_ai.provider.name"] = "openai",
            ["gen_ai.request.model"] = "text-embedding-3-small",
        });
        ShouldHaveDurationInSeconds(metrics, new(StringComparer.Ordinal)
        {
            ["gen_ai.operation.name"] = "embeddings",
            ["gen_ai.provider.name"] = "openai",
            ["gen_ai.request.model"] = "text-embedding-3-small",
        });
    }

    [Fact]
    public async Task ASearch_IsARetrievalSpan()
    {
        var retriever = new RetrieverInstrumented(new Fakes(null));

        await retriever.SearchAsync("product-docs", "secret query", CancellationToken.None).ConfigureAwait(true);

        ShouldBeSpan("retrieval product-docs", ActivityKind.Client, new(StringComparer.Ordinal)
        {
            ["gen_ai.operation.name"] = "retrieval",
            ["gen_ai.data_source.id"] = "product-docs",
        });
    }

    [Fact]
    public void EveryCSharpBlockOfThePage_IsTheCompiledSourceOfItsTypes()
    {
        var tests = Path.GetDirectoryName(ThisFile())!;
        var page = Read(Path.Combine(tests, "..", "..", "docs", "genai-conventions.md"));
        var timeout = TimeSpan.FromSeconds(1);
        var options = RegexOptions.Multiline | RegexOptions.Singleline | RegexOptions.ExplicitCapture;

        var blocks = Regex.Matches(page, "^```csharp\n(?<code>.*?)\n^```", options, timeout);

        var shown = new List<string>();
        foreach (Match block in blocks)
        {
            var code = block.Groups["code"].Value;
            var types = TypesDeclaredBy(code);
            shown.AddRange(types);
            code.Should().Be(SourceOf(tests, types));
        }

        var compiled = Directory.GetFiles(Path.Combine(tests, "GenAiExamples"), "*.cs").Select(Path.GetFileNameWithoutExtension);
        shown.Should().BeEquivalentTo(compiled);
    }

    private static string[] TypesDeclaredBy(string code) =>
        Regex.Matches(code, "^public (sealed record|interface) (?<name>\\w+)", RegexOptions.Multiline | RegexOptions.ExplicitCapture, TimeSpan.FromSeconds(1))
            .Select(m => m.Groups["name"].Value)
            .ToArray();

    private static string SourceOf(string tests, string[] types) =>
        string.Join("\n\n", Array.ConvertAll(types, type => Declaration(tests, type)));

    /// <summary>An example file without its usings and namespace.</summary>
    private static string Declaration(string tests, string type)
    {
        const string Namespace = "namespace ZeroAlloc.Telemetry.Generated.Tests.GenAiExamples;\n\n";
        var source = Read(Path.Combine(tests, "GenAiExamples", type + ".cs"));
        return source[(source.IndexOf(Namespace, StringComparison.Ordinal) + Namespace.Length)..].TrimEnd();
    }

    private static string Read(string path) => File.ReadAllText(path).Replace("\r\n", "\n", StringComparison.Ordinal);

    private static string ThisFile([CallerFilePath] string path = "") => path;

    private void ShouldBeSpan(string name, ActivityKind kind, Dictionary<string, object?> tags)
    {
        var span = _spans.Should().ContainSingle().Subject;
        span.DisplayName.Should().Be(name);
        span.Kind.Should().Be(kind);
        span.Status.Should().Be(ActivityStatusCode.Unset);
        span.TagObjects.ToDictionary(t => t.Key, t => t.Value, StringComparer.Ordinal).Should().Equal(tags);
    }

    private static void ShouldHaveDurationInSeconds(MetricCapture metrics, Dictionary<string, object?> tags)
    {
        metrics.Published(Duration).Unit.Should().Be("s");
        // The fake takes 30 ms: 0.03 s. In milliseconds it would be at least 30.
        metrics.ValuesOf(Duration).Should().ContainSingle().Which.Should().BeInRange(0.02, 5);
        metrics.TagsOf(Duration).Should().ContainSingle().Which.Should().Equal(tags);
    }

    private sealed class Fakes(string? error) : IAgent, IToolRunner, IModelClient, IRetriever
    {
        public ValueTask<AgentReply> InvokeAsync(AgentInfo agent, string prompt, CancellationToken ct) =>
            new(new AgentReply("done", error));

        public ValueTask<string> RunAsync(ToolCall call, CancellationToken ct) => new("done");

        public async ValueTask<ChatReply> ChatAsync(ChatRequest request, CancellationToken ct)
        {
            await Task.Delay(30, ct).ConfigureAwait(false);
            return error switch
            {
                null => new ChatReply("gpt-4-0613", [new TokenCount("input", 12), new TokenCount("output", 34)]),
                "throw" => throw new InvalidOperationException("boom"),
                _ => new ChatReply(null, [], error),
            };
        }

        public async ValueTask<float[]> EmbedAsync(string model, string text, CancellationToken ct)
        {
            await Task.Delay(30, ct).ConfigureAwait(false);
            return [];
        }

        public ValueTask<string[]> SearchAsync(string dataSourceId, string query, CancellationToken ct) => new([]);
    }
}
