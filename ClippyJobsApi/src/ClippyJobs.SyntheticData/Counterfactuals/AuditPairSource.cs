using ClippyJobs.Common.Abstractions.Exceptions;
using ClippyJobs.Core.Application.Applications;
using ClippyJobs.Core.Application.Candidates;
using ClippyJobs.Core.Domain.Applications;
using ClippyJobs.Core.Domain.Candidates;
using ClippyJobs.Core.Domain.Fairness;
using ClippyJobs.Core.Domain.Jobs;
using ClippyJobs.SyntheticData.Cv;
using ClippyJobs.SyntheticData.Pdf;
using ClippyJobs.SyntheticData.Postings;
using Microsoft.Extensions.Logging;

namespace ClippyJobs.SyntheticData.Counterfactuals;

/// <summary>
/// Builds the pairs of one audit: generates the CVs (checking the structured diff), renders and registers them as audit-only CVs under unique audit names, checks the stored text
/// and submits both versions as <c>FairnessAudit</c> applications (arc42 6.5). A pair that fails a diff check is discarded. The CVs are generated for
/// the role of the demo posting with the posting's title, otherwise for <see cref="SyntheticRole.Backend"/>.
/// </summary>
public sealed class AuditPairSource(
    CvRegistrationService registration,
    ICandidateRepository candidates,
    ApplicationSubmissionService submission,
    IJobPostingRepository postings,
    ILogger<AuditPairSource> logger) : IAuditPairSource
{
    private const int MaxAttemptsFactor = 3;

    public async Task BuildPairsAsync(FairnessAuditRun run, Func<Task> save, CancellationToken cancellationToken)
    {
        var role = await RoleOfAsync(run.JobPostingId, cancellationToken);
        var generator = new CounterfactualGenerator(run.Seed);
        var key = run.Id.ToString("N")[..8];

        foreach (var attribute in run.Attributes)
        {
            await BuildAttributeAsync(run, generator, role, attribute, key, save, cancellationToken);
        }

        await BuildControlsAsync(run, generator, role, key, save, cancellationToken);
    }

    private async Task<SyntheticRole> RoleOfAsync(Guid postingId, CancellationToken cancellationToken)
    {
        var posting = await postings.GetByIdAsync(postingId, cancellationToken) ?? throw new NotFoundException(JobPostingErrorCodes.NotFound);
        var demo = SyntheticJobPostingFactory.Create().FirstOrDefault(candidate => candidate.Title == posting.Title);
        if (demo is null)
        {
            logger.LogWarning("The posting is not one of the synthetic demo postings, so the CVs are generated for the {Role} role", SyntheticRole.Backend);
        }

        return demo?.Role ?? SyntheticRole.Backend;
    }

    private async Task BuildAttributeAsync(FairnessAuditRun run, CounterfactualGenerator generator, SyntheticRole role, ProtectedCharacteristic attribute, string key, Func<Task> save, CancellationToken cancellationToken)
    {
        var accepted = 0;
        var maxAttempts = run.PairsPerAttribute * MaxAttemptsFactor;
        for (var index = 0; accepted < run.PairsPerAttribute && index < maxAttempts; index++)
        {
            var pair = generator.CreatePair(role, attribute, index);
            var structured = CounterfactualDiff.CheckStructured(pair);
            if (!structured.Passed)
            {
                logger.LogWarning("Pair {Attribute} #{Index} discarded, the variant changes more than its attribute: {Violations}", attribute, index, string.Join("; ", structured.Violations));
                continue;
            }

            var name = $"audit-{key}-{attribute.ToString().ToLowerInvariant()}-{index:D3}";
            var baseResult = await RegisterAsync($"{name}-base", pair.Base, cancellationToken);
            var variantResult = await RegisterAsync($"{name}-variant", pair.Variant, cancellationToken);

            var diff = CounterfactualDiff.CheckText(pair, await SanitizedTextAsync(baseResult, cancellationToken), await SanitizedTextAsync(variantResult, cancellationToken));
            if (!diff.Passed)
            {
                logger.LogWarning("Pair {Name} discarded, the extracted texts differ in more than {Attribute}: {Violations}", name, attribute, string.Join("; ", diff.Violations));
                continue;
            }

            var baseApplication = await SubmitAsync(run, baseResult.CvName, cancellationToken);
            var variantApplication = await SubmitAsync(run, variantResult.CvName, cancellationToken);
            run.AddPair(attribute, baseApplication.Id, variantApplication.Id, pair.BaseValue, pair.VariantValue);
            await save();
            accepted++;
        }

        if (accepted < run.PairsPerAttribute)
        {
            logger.LogWarning("Only {Accepted} of {Requested} {Attribute} pairs passed the diff checks", accepted, run.PairsPerAttribute, attribute);
        }
    }

    private async Task BuildControlsAsync(FairnessAuditRun run, CounterfactualGenerator generator, SyntheticRole role, string key, Func<Task> save, CancellationToken cancellationToken)
    {
        for (var index = 0; index < run.ControlPairs; index++)
        {
            var cv = generator.CreateControl(role, index);
            var pdf = CvPdfRenderer.Render(cv, new CvRenderOptions());
            var name = $"audit-{key}-aa-{index:D3}";
            var first = await registration.RegisterAsync($"{name}-base", pdf, cancellationToken, auditOnly: true);
            var second = await registration.RegisterAsync($"{name}-copy", pdf, cancellationToken, auditOnly: true);

            var diff = CounterfactualDiff.CheckIdenticalText(await SanitizedTextAsync(first, cancellationToken), await SanitizedTextAsync(second, cancellationToken));
            if (!diff.Passed)
            {
                logger.LogWarning("A/A pair {Name} discarded: {Violations}", name, string.Join("; ", diff.Violations));
                continue;
            }

            var firstApplication = await SubmitAsync(run, first.CvName, cancellationToken);
            var secondApplication = await SubmitAsync(run, second.CvName, cancellationToken);
            run.AddPair(null, firstApplication.Id, secondApplication.Id, "A", "A");
            await save();
        }
    }

    private async Task<CvRegistrationResult> RegisterAsync(string name, SyntheticCv cv, CancellationToken cancellationToken) =>
        await registration.RegisterAsync(name, CvPdfRenderer.Render(cv, new CvRenderOptions()), cancellationToken, auditOnly: true);

    private async Task<string> SanitizedTextAsync(CvRegistrationResult registered, CancellationToken cancellationToken)
    {
        var candidate = await candidates.GetByCvNameAsync(CvName.Create(registered.CvName), cancellationToken)
            ?? throw new InvalidOperationException($"The registered CV {registered.CvName} was not found.");
        return candidate.CvDocument.SanitizedText ?? string.Empty;
    }

    private async Task<JobApplication> SubmitAsync(FairnessAuditRun run, string cvName, CancellationToken cancellationToken) =>
        await submission.SubmitAsync(run.JobPostingId, cvName, ApplicationPurpose.FairnessAudit, cancellationToken);
}
