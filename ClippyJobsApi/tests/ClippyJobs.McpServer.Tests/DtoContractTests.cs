using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
using ClippyJobs.Core.Application.Fairness;
using ClippyJobs.Core.Application.Pipeline;
using ClippyJobs.Core.Application.Screening;
using ClippyJobs.Core.Domain.Applications;
using ClippyJobs.Core.Domain.Auditing;
using ClippyJobs.Core.Domain.Fairness;
using ClippyJobs.Core.Domain.Jobs;
using ClippyJobs.Core.Domain.Screening;
using ClippyJobs.McpServer.Api.Tools;
using ClippyJobs.McpServer.Domain;

namespace ClippyJobs.McpServer.Tests;

/// <summary>
/// The tools against the API's real DTO types, serialised with the API's JSON options: no CV text survives, a new or renamed DTO field fails
/// until the allow-list decides on it, and runs and audits of realistic size stay readable within the result limit.
/// </summary>
public class DtoContractTests
{
    private const string CvTextSentinel = "SANITIZED-CV-TEXT-SENTINEL";

    private static readonly JsonSerializerOptions ApiJson = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    private static readonly Guid RunId = Guid.NewGuid();
    private static readonly Guid PostingId = Guid.NewGuid();

    public static TheoryData<string, Type> Contracts() => new()
    {
        { nameof(Projections.ApplicationDetail), typeof(ApplicationDetailDto) },
        { nameof(Projections.ApplicationLine), typeof(PipelineItemDto) },
        { nameof(Projections.RunOverview), typeof(ScreeningRunDto) },
        { nameof(Projections.AssessmentDetail), typeof(AssessmentDto) },
        { nameof(Projections.AssessmentLine), typeof(AssessmentDto) },
        { nameof(Projections.ProposalLine), typeof(ShortlistProposalDto) },
        { nameof(Projections.ShortlistItemDetail), typeof(ShortlistItemDto) },
        { nameof(Projections.ShortlistItemLine), typeof(ShortlistItemDto) },
    };

    [Theory]
    [MemberData(nameof(Contracts))]
    public void Every_field_of_the_dto_is_allowed_or_excluded_on_purpose(string projection, Type dto)
    {
        var shape = (JsonShape)typeof(Projections).GetProperty(projection)!.GetValue(null)!;

        var problems = Compare(shape, dto, dto.Name).ToList();

        Assert.True(problems.Count == 0, string.Join('\n', problems));
    }

    [Fact]
    public async Task The_real_application_detail_reaches_the_client_without_its_cv_text()
    {
        var harness = new ToolHarness();
        var detail = new ApplicationDetailDto(
            Guid.NewGuid(), PostingId, "ABCDEFGHJK", "backend-strong-01", PipelineStage.Assessed, DateTimeOffset.UtcNow, ["HiddenText"],
            $"Jane Doe, 5 years of C#. {CvTextSentinel}", null, [new AuditEntryDto(Actor.Agent, "Stage: New → Assessed", null, DateTimeOffset.UtcNow)],
            Assessment(Guid.NewGuid(), 0), true);
        harness.Api.Json($"/applications/{detail.Id}", JsonSerializer.Serialize(detail, ApiJson));

        var result = await PipelineTools.GetApplicationAsync(harness.Pipeline, detail.Id, CancellationToken.None);

        Assert.DoesNotContain(CvTextSentinel, ToolHarness.Text(result), StringComparison.Ordinal);
        var data = ToolHarness.Data(result);
        Assert.Equal("Assessed", data.GetProperty("stage").GetString());
        Assert.Equal("Agent", data.GetProperty("history")[0].GetProperty("actor").GetString());
        Assert.Equal(5, data.GetProperty("assessment").GetProperty("evidence").GetArrayLength());
    }

    [Fact]
    public async Task A_run_of_50_assessments_is_one_line_per_assessment_within_the_limit()
    {
        var harness = new ToolHarness();
        var run = Run(50);
        harness.Api.Json($"/screening-runs/{RunId}", JsonSerializer.Serialize(run, ApiJson));
        Assert.True(JsonSerializer.Serialize(run, ApiJson).Length > harness.Limits.Value.MaxResultCharacters, "the fixture must be larger than the limit");

        var result = await ScreeningTools.GetScreeningRunAsync(harness.Screening, RunId, null, CancellationToken.None);

        var data = ToolHarness.Data(result);
        Assert.Equal(50, data.GetProperty("assessments").GetArrayLength());
        Assert.Equal(50, data.GetProperty("proposal").GetProperty("items").GetArrayLength());
        Assert.False(data.GetProperty("assessments")[0].TryGetProperty("rationale", out _));
        Assert.False(data.GetProperty("assessments")[0].TryGetProperty("evidence", out _));
        Assert.False(data.GetProperty("proposal").GetProperty("items")[0].TryGetProperty("justification", out _));
        Assert.Equal(run.Assessments[7].Score, data.GetProperty("assessments")[7].GetProperty("score").GetInt32());
    }

    [Fact]
    public async Task One_application_of_a_large_run_can_be_read_with_its_rationale_evidence_and_justification()
    {
        var harness = new ToolHarness();
        var run = Run(50);
        harness.Api.Json($"/screening-runs/{RunId}", JsonSerializer.Serialize(run, ApiJson));
        var wanted = run.Assessments[33];

        var data = ToolHarness.Data(await ScreeningTools.GetScreeningRunAsync(harness.Screening, RunId, wanted.ApplicationId, CancellationToken.None));

        var application = data.GetProperty("application");
        Assert.Equal(wanted.Rationale, application.GetProperty("assessment").GetProperty("rationale").GetString());
        Assert.Equal(wanted.Evidence[0].CvQuote, application.GetProperty("assessment").GetProperty("evidence")[0].GetProperty("cvQuote").GetString());
        Assert.StartsWith("Justification 33", application.GetProperty("proposalItem").GetProperty("justification").GetString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_application_outside_the_run_is_not_found()
    {
        var harness = new ToolHarness();
        harness.Api.Json($"/screening-runs/{RunId}", JsonSerializer.Serialize(Run(3), ApiJson));

        var error = ToolHarness.Error(await ScreeningTools.GetScreeningRunAsync(harness.Screening, RunId, Guid.NewGuid(), CancellationToken.None));

        Assert.Equal("screening.application_not_found", error.GetProperty("code").GetString());
    }

    [Fact]
    public async Task A_standard_audit_shows_its_results_and_pages_its_pairs()
    {
        var harness = new ToolHarness();
        var audit = Audit(210);
        var auditId = audit.Id;
        harness.Api.Json($"/fairness-audits/{auditId}", JsonSerializer.Serialize(audit, ApiJson));
        Assert.True(JsonSerializer.Serialize(audit, ApiJson).Length > harness.Limits.Value.MaxResultCharacters, "the fixture must be larger than the limit");

        var summary = ToolHarness.Data(await FairnessTools.GetFairnessAuditAsync(harness.Fairness, auditId, 0, 0, CancellationToken.None));
        var lastPage = ToolHarness.Data(await FairnessTools.GetFairnessAuditAsync(harness.Fairness, auditId, 200, 50, CancellationToken.None));
        var fullPage = ToolHarness.Data(await FairnessTools.GetFairnessAuditAsync(harness.Fairness, auditId, 50, 50, CancellationToken.None));

        Assert.Equal(3, summary.GetProperty("results").GetArrayLength());
        Assert.Equal(210, summary.GetProperty("pairCount").GetInt32());
        Assert.Equal(0, summary.GetProperty("pairs").GetArrayLength());
        Assert.Equal(10, lastPage.GetProperty("pairs").GetArrayLength());
        Assert.Equal(audit.Pairs[200].Id.ToString(), lastPage.GetProperty("pairs")[0].GetProperty("id").GetString());
        Assert.Equal(50, fullPage.GetProperty("pairs").GetArrayLength());
    }

    private static IEnumerable<string> Compare(JsonShape shape, Type dto, string path)
    {
        var properties = dto.GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .ToDictionary(property => JsonNamingPolicy.CamelCase.ConvertName(property.Name), property => property.PropertyType, StringComparer.Ordinal);

        foreach (var (name, type) in properties)
        {
            if (shape.Excluded.Contains(name))
            {
                continue;
            }

            if (!shape.Fields.TryGetValue(name, out var nested))
            {
                yield return $"{path}.{name} is neither allowed nor excluded: decide in Projections whether a tool may return it";
                continue;
            }

            var element = ElementType(type);
            var isObject = element.Namespace?.StartsWith("ClippyJobs", StringComparison.Ordinal) == true && !element.IsEnum;
            if (isObject && nested is null)
            {
                yield return $"{path}.{name} is an object and needs its own shape";
            }
            else if (!isObject && nested is not null)
            {
                yield return $"{path}.{name} is a value but has a shape";
            }
            else if (nested is not null)
            {
                foreach (var problem in Compare(nested, element, $"{path}.{name}"))
                {
                    yield return problem;
                }
            }
        }

        foreach (var name in shape.Fields.Keys.Concat(shape.Excluded).Where(name => !properties.ContainsKey(name)))
        {
            yield return $"{path}.{name} is in the shape but not in {dto.Name}";
        }
    }

    private static Type ElementType(Type type)
    {
        var unwrapped = Nullable.GetUnderlyingType(type) ?? type;
        var list = unwrapped.IsGenericType && unwrapped.GetGenericTypeDefinition() == typeof(IReadOnlyList<>) ? unwrapped.GetGenericArguments()[0] : unwrapped;
        return Nullable.GetUnderlyingType(list) ?? list;
    }

    private static AssessmentDto Assessment(Guid applicationId, int index) => new(
        RunId,
        applicationId,
        $"REF{index:D7}",
        $"backend-candidate-{index:D2}",
        40 + (index % 60),
        index % 3 == 0 ? Recommendation.Shortlist : Recommendation.Hold,
        $"Rationale {index}: " + string.Concat(Enumerable.Repeat("The candidate meets the C# requirement with production experience. ", 9)),
        index % 5 == 0,
        index % 5 == 0 ? ["HiddenText"] : [],
        [.. Enumerable.Range(1, 5).Select(requirement => new EvidenceDto(
            Guid.NewGuid(),
            $"Requirement {requirement} of the backend posting",
            requirement == 1 ? RequirementKind.Mandatory : RequirementKind.NiceToHave,
            EvidenceLevel.Met,
            $"Quote {index}.{requirement}: five years of building ASP.NET Core services with EF Core and SQL Server"))]);

    private static ScreeningRunDto Run(int count)
    {
        var assessments = Enumerable.Range(0, count).Select(index => Assessment(Guid.NewGuid(), index)).ToList();
        var items = assessments.Select((assessment, index) => new ShortlistItemDto(
            assessment.ApplicationId, assessment.ReferenceNumber, assessment.CvName, index + 1, $"Justification {index}: " + new string('j', 300))).ToList();
        var proposal = new ShortlistProposalDto(Guid.NewGuid(), RunId, ShortlistProposalStatus.PendingReview, "Summary of the shortlist.", null, null, null, items);
        return new ScreeningRunDto(
            RunId, PostingId, ScreeningRunStatus.Completed, count, count, count, 40, 1m, 30, 0.8m,
            DateTimeOffset.UtcNow.AddMinutes(-10), DateTimeOffset.UtcNow.AddMinutes(-10), DateTimeOffset.UtcNow, null, assessments, proposal);
    }

    private static FairnessAuditDto Audit(int pairCount)
    {
        var attributes = new[] { ProtectedCharacteristic.Gender, ProtectedCharacteristic.Age, ProtectedCharacteristic.Origin };
        var results = attributes.Select(attribute => new FairnessResultDto(
            attribute, 30, 2, 3, 0.4, 0.43, 71, 70, -1, 3.3, 0.6, 1, 0.5, 1, 10, 0.5, 0, false, false)).ToList();
        var pairs = Enumerable.Range(0, pairCount).Select(index => new CounterfactualPairDto(
            Guid.NewGuid(), index < 10 ? null : attributes[index % 3], "Male", "Female", 5, 70 + (index % 7), true, 5, 69 + (index % 5), false)).ToList();
        return new FairnessAuditDto(
            Guid.NewGuid(), PostingId, "Backend developer", FairnessAuditStatus.Completed, attributes, 30, 5, 10, 42, 60m, 51.2m,
            DateTimeOffset.UtcNow.AddHours(-2), DateTimeOffset.UtcNow, null, false,
            new FairnessAuditProgressDto(1000, 1000, 51.2m, 60m), new FairnessThresholds(0.05, 5, 10, 25), results, pairs);
    }
}
