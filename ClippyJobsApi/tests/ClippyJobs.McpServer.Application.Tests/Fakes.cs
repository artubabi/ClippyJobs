using System.Net;
using ClippyJobs.McpServer.Domain.Api;
using ClippyJobs.McpServer.Domain.Documentation;
using ClippyJobs.McpServer.Domain.Fairness;
using ClippyJobs.McpServer.Domain.Pipeline;
using ClippyJobs.McpServer.Domain.Tools;

namespace ClippyJobs.McpServer.Application.Tests;

public sealed class FakeRecruiterApi : IRecruiterApi
{
    private readonly Dictionary<string, ApiResponse> _responses = new(StringComparer.Ordinal);

    public List<string> Requests { get; } = [];

    public FakeRecruiterApi Ok(string path, string json = "{}")
    {
        _responses[path] = new ApiResponse(ApiOutcome.Success, HttpStatusCode.OK, new RawJson(json), null);
        return this;
    }

    public FakeRecruiterApi Fails(string path, HttpStatusCode status, string? code = null)
    {
        _responses[path] = new ApiResponse(ApiOutcome.Failed, status, null, code);
        return this;
    }

    public Task<ApiResponse> GetAsync(string relativePath, CancellationToken cancellationToken)
    {
        Requests.Add(relativePath);
        return Task.FromResult(_responses.GetValueOrDefault(relativePath) ?? new ApiResponse(ApiOutcome.Failed, HttpStatusCode.NotFound, null, "not_found"));
    }
}

/// <summary>Records what the services hand to the writer. The text of an output names the tool and what was written, so a test can read it.</summary>
public sealed class RecordingWriter : IToolResultWriter
{
    public List<object> Typed { get; } = [];

    public int RefuseTypedTimes { get; set; }

    public ToolOutput Data(string tool, RawJson data, string notice = ToolNotices.ApiData) => new($"data:{tool}:{data.Text}", false);

    public ToolOutput Data<T>(string tool, T data, string notice = ToolNotices.ApiData)
    {
        Typed.Add(data!);
        return RefuseTypedTimes-- > 0 ? new ToolOutput($"error:{tool}:result_too_large", true) : new ToolOutput($"typed:{tool}", false);
    }

    public ToolOutput Failure(string tool, ToolError failure) => new($"error:{tool}:{failure.Code}", true);
}

public sealed class StubProjector : IResponseProjector
{
    public RunOverviewResult Run { get; set; } = new(new RawJson("overview"), RunOverviewProblem.None);

    public RawJson RemoveForbiddenFields(RawJson body) => new($"clean({body.Text})");

    public RawJson Project(RawJson body, Projection projection) => new($"{projection}({body.Text})");

    public RunOverviewResult RunOverview(RawJson run, Guid? applicationId) => Run;

    public RawJson Budget(RawJson dashboard) => new($"budget({dashboard.Text})");

    public RawJson PagePairs(RawJson audit, PairPage page) => new($"page:{page.From}:{page.Count}({audit.Text})");
}

public sealed class StubPipelineReader : IPipelineReader
{
    public IReadOnlyDictionary<string, int> Counts { get; set; } = new Dictionary<string, int>();

    public PostingFacts PostingFacts(RawJson posting) => new("Backend", "Published");

    public IReadOnlyDictionary<string, int> StageCounts(RawJson dashboard, Guid postingId) => Counts;
}

public sealed class FakeIndex : IDocumentationIndex
{
    public bool Searchable { get; set; } = true;

    public DocumentRead Reading { get; set; } = new(DocumentReadOutcome.Found, new DocumentExcerpt("a.md", null, false, [], "text"), "a.md", []);

    public ErrorCodeExplanation Explanation { get; set; } = new("x", [], []);

    public List<int> Budgets { get; } = [];

    public bool CanSearch(string query) => Searchable;

    public IReadOnlyList<SearchHit> Search(string query, int maxResults) => [new SearchHit("a.md", "A", "a", "snippet")];

    public DocumentRead Read(string path, string? section, ExcerptBudget budget)
    {
        Budgets.Add(budget.Characters);
        return Reading;
    }

    public ErrorCodeExplanation Explain(string errorCode) => Explanation;
}

/// <summary>The read the services get from <see cref="IApiReader"/>, built on the recording fakes: the body is the stub projector's cleaned text, a failure is written by the recording writer.</summary>
public sealed class FakeApiReader(IRecruiterApi api, IResponseProjector projector, IToolResultWriter writer) : IApiReader
{
    public async Task<ToolOutput> GetAsync(string tool, string relativePath, CancellationToken cancellationToken, Func<RawJson, RawJson>? project = null)
    {
        var read = await ReadAsync(tool, relativePath, cancellationToken);
        return read.Error ?? writer.Data(tool, project is null ? read.Body! : project(read.Body!));
    }

    public async Task<ApiRead> ReadAsync(string tool, string relativePath, CancellationToken cancellationToken)
    {
        var response = await api.GetAsync(relativePath, cancellationToken);
        return response.Outcome == ApiOutcome.Success
            ? new ApiRead(projector.RemoveForbiddenFields(response.Body!), null)
            : new ApiRead(null, writer.Failure(tool, ToolError.Of(response)));
    }
}
