using ClippyJobs.McpServer.Domain.Fairness;
using ClippyJobs.McpServer.Domain.Pipeline;
using ClippyJobs.McpServer.Infrastructure.Tools.Fluent;
using ClippyJobs.McpServer.Application;
using ClippyJobs.McpServer.Domain.Documentation;
using ModelContextProtocol.Server;

namespace ClippyJobs.McpServer.Infrastructure.Tools;

/// <summary>The tools of the server, the single list of arc42 5.7. A test pins their names, descriptions, input schemas and annotations (<c>tool-contract.json</c>).</summary>
public static class ToolCatalog
{
    public static IReadOnlyList<McpServerTool> All() =>
    [
        ToolBuilder.Named("list_postings")
            .Describes("Lists the job postings of the recruiter panel, newest first: id, title, status (Draft, Published, Closed), dates and requirement count.")
            .Calls<PostingReadService>((postings, _, ct) => postings.ListAsync(ct)),

        ToolBuilder.Named("get_posting")
            .Describes("Reads one job posting with its description and its ordered requirements (description, kind Mandatory or NiceToHave, weight 1 to 5).")
            .Takes([ToolArgument.Id("id", "Id of the job posting (a GUID from list_postings).")])
            .Calls<PostingReadService>((postings, arguments, ct) => postings.GetAsync(arguments.Id("id"), ct)),

        ToolBuilder.Named("pipeline_summary")
            .Describes("Counts the applications of one job posting per pipeline stage (New, Assessed, Shortlisted, Interviewed, Offer, Rejected), with the total, the posting's title and status.")
            .Takes([ToolArgument.Id("postingId", "Id of the job posting (a GUID from list_postings).")])
            .Calls<PipelineReadService>((pipeline, arguments, ct) => pipeline.SummaryAsync(arguments.Id("postingId"), ct)),

        ToolBuilder.Named("list_applications")
            .Describes("Lists the applications of one job posting, newest first: id, reference number, CV name, stage, submission date, CV flags and the latest agent assessment (score, recommendation, needs human review). Optionally only one stage.")
            .Takes(
            [
                ToolArgument.Id("postingId", "Id of the job posting (a GUID from list_postings)."),
                ToolArgument.OptionalEnum<ApplicationStage>("stage", "Only applications in this pipeline stage. Leave empty for all stages."),
            ])
            .Calls<PipelineReadService>((pipeline, arguments, ct) => pipeline.ListApplicationsAsync(arguments.Id("postingId"), arguments.OptionalEnum<ApplicationStage>("stage"), ct)),

        ToolBuilder.Named("get_application")
            .Describes("Reads one application: stage, CV flags, rejection reason, the latest agent assessment with its evidence per requirement, and the audit history (who changed what, when and why). The CV text and the PDF are never returned.")
            .Takes([ToolArgument.Id("id", "Id of the application (a GUID from list_applications).")])
            .Calls<PipelineReadService>((pipeline, arguments, ct) => pipeline.GetApplicationAsync(arguments.Id("id"), ct)),

        ToolBuilder.Named("list_screening_runs")
            .Describes("Lists screening runs, newest first: id, status, requested, total and assessed counts, whether a shortlist proposal exists, turns, cost in USD and dates. With a posting id the whole history of that posting, without it the 20 latest runs of all postings (with their posting id).")
            .Takes([ToolArgument.OptionalId("postingId", "Id of a job posting to list only its runs. Leave empty for the latest runs of all postings.")])
            .Calls<ScreeningReadService>((screening, arguments, ct) => screening.ListRunsAsync(arguments.OptionalId("postingId"), ct)),

        ToolBuilder.Named("get_screening_run")
            .Describes("Reads one screening run: status, progress, limits, turns, cost, error, one line per assessment (application, score, recommendation, needs human review, CV flags) and the shortlist proposal with its ranked candidates and decision. With an application id it adds that application's full assessment (rationale and evidence per requirement with CV quotes) and its proposal justification.")
            .Takes(
            [
                ToolArgument.Id("id", "Id of the screening run (a GUID from list_screening_runs)."),
                ToolArgument.OptionalId("applicationId", "Optional id of an application assessed in this run, to read its rationale, evidence and proposal justification."),
            ])
            .Calls<ScreeningReadService>((screening, arguments, ct) => screening.GetRunAsync(arguments.Id("id"), arguments.OptionalId("applicationId"), ct)),

        ToolBuilder.Named("get_budget_status")
            .Describes("Today's screening budget (UTC day): spentUsd (what today's runs commit), dailyLimitUsd and runBudgetUsd (what a new run reserves). A new run fits while spentUsd + runBudgetUsd <= dailyLimitUsd. Fairness audits have their own budget and are not counted.")
            .Calls<ScreeningReadService>((screening, _, ct) => screening.GetBudgetStatusAsync(ct)),

        ToolBuilder.Named("get_agent_status")
            .Describes("Whether the screening agent can work: Ready, NotConfigured (the model key or the service key is missing, so runs are refused) or Unreachable (the agent container does not answer).")
            .Calls<ScreeningReadService>((screening, _, ct) => screening.GetAgentStatusAsync(ct)),

        ToolBuilder.Named("list_fairness_audits")
            .Describes("Lists the fairness audits, newest first: id, posting, status (Running, Completed, Incomplete, Failed), audited attributes, pairs per attribute, repetitions, dates and whether the alarm was raised.")
            .Calls<FairnessReadService>((fairness, _, ct) => fairness.ListAuditsAsync(ct)),

        ToolBuilder.Named("get_fairness_audit")
            .Describes("Reads one fairness audit: configuration, progress, budget and cost, alarm thresholds, the statistical result per attribute (rates, medians, effects, raw and adjusted p-values, A/A noise, alarm, insufficient power) and the number of counterfactual pairs. The pairs themselves come in pages: set pairsCount (at most 50) and pairsFrom.")
            .Takes(
            [
                ToolArgument.Id("id", "Id of the fairness audit (a GUID from list_fairness_audits)."),
                ToolArgument.Number("pairsFrom", "Position of the first pair to return, from 0, in creation order.", 0, 0, 100_000),
                ToolArgument.Number("pairsCount", "How many pairs to return, 0 to 50. Default 0: results only.", 0, 0, PairPage.MaxCount),
            ])
            .Calls<FairnessReadService>((fairness, arguments, ct) => fairness.GetAuditAsync(arguments.Id("id"), PairPage.Of(arguments.Number("pairsFrom"), arguments.Number("pairsCount")), ct)),

        ToolBuilder.Named("search_docs")
            .Describes("Searches the ClippyJobs documentation (README, demo walkthrough and the arc42 architecture documentation) for sections that contain the words of the query, case-insensitively. Returns the best sections with path, heading, anchor and a short snippet; read one with read_doc.")
            .Takes(
            [
                ToolArgument.Text("query", "Words to look for, for example \"daily budget\" or \"rate limit token bucket\". At most 200 characters.", IDocumentationIndex.MaxQueryLength),
                ToolArgument.Number("maxResults", "How many sections to return, 1 to 10. Default 5.", 5, 1, IDocumentationIndex.MaxSearchResults),
            ])
            .Calls<DocumentationReadService>((documentation, arguments) => documentation.Search(arguments.Text("query"), arguments.Number("maxResults"))),

        ToolBuilder.Named("read_doc")
            .Describes("Reads one bundled document or one of its sections (with its subsections). A text that is too long is cut at a line and lists its subsections, so a narrower section can be read next.")
            .Takes(
            [
                ToolArgument.Text("path", "Path of the document as returned by search_docs, for example \"docs/arc42/08-crosscutting-concepts.md\" or \"README.md\". A link target with an anchor (\"08-crosscutting-concepts.md#87-error-handling\") works too.", IDocumentationIndex.MaxPathLength),
                ToolArgument.OptionalText("section", "Optional section: its heading (\"8.7 Error Handling\"), its number (\"8.7\") or its anchor (\"87-error-handling\"). Leave empty for the whole document.", IDocumentationIndex.MaxPathLength),
            ])
            .Calls<DocumentationReadService>((documentation, arguments) => documentation.Read(arguments.Text("path"), arguments.OptionalText("section"))),

        ToolBuilder.Named("explain_error_code")
            .Describes("Explains an error code of ClippyJobs (for example \"screening.daily_budget_exceeded\") from the error tables of the arc42 documentation: HTTP status, when it happens and where it is documented.")
            .Takes([ToolArgument.Text("code", "The error code, as in the code field of an error response, for example \"pipeline.transition_not_allowed\".", ErrorCodeSyntax.MaxLength)])
            .Calls<DocumentationReadService>((documentation, arguments) => documentation.ExplainErrorCode(arguments.Text("code"))),
    ];
}
