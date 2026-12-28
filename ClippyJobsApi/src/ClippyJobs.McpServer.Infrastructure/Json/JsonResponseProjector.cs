using System.Text.Json.Nodes;
using ClippyJobs.McpServer.Domain.Api;
using ClippyJobs.McpServer.Domain.Tools;

namespace ClippyJobs.McpServer.Infrastructure.Json;

public sealed class JsonResponseProjector : IResponseProjector
{
    public RawJson RemoveForbiddenFields(RawJson body) => Write(ForbiddenFieldFilter.Remove(Parse(body)));

    public RawJson Project(RawJson body, Projection projection) =>
        Write((projection == Projection.ApplicationLine ? Projections.ApplicationLine : Projections.ApplicationDetail).Apply(Parse(body)));

    public RunOverviewResult RunOverview(RawJson run, Guid? applicationId)
    {
        var node = Parse(run);
        if (Projections.RunOverview.Apply(node) is not JsonObject overview)
        {
            return new RunOverviewResult(null, RunOverviewProblem.UnexpectedShape);
        }

        if (applicationId is null)
        {
            return new RunOverviewResult(Write(overview), RunOverviewProblem.None);
        }

        var assessment = OfApplication(node?["assessments"], applicationId.Value);
        var item = OfApplication(node?["proposal"]?["items"], applicationId.Value);
        if (assessment is null && item is null)
        {
            return new RunOverviewResult(null, RunOverviewProblem.ApplicationNotInRun);
        }

        overview["application"] = new JsonObject
        {
            ["assessment"] = Projections.AssessmentDetail.Apply(assessment),
            ["proposalItem"] = Projections.ShortlistItemDetail.Apply(item),
        };
        return new RunOverviewResult(Write(overview), RunOverviewProblem.None);
    }

    public RawJson Budget(RawJson dashboard) => Write(Parse(dashboard)?["budget"]?.DeepClone());

    private static JsonNode? Parse(RawJson json) => JsonNode.Parse(json.Text);

    private static RawJson Write(JsonNode? node) => new(node?.ToJsonString() ?? "null");

    private static JsonNode? OfApplication(JsonNode? list, Guid applicationId) =>
        (list as JsonArray ?? []).FirstOrDefault(entry => Guid.TryParse(entry?["applicationId"]?.GetValue<string>(), out var value) && value == applicationId);
}
