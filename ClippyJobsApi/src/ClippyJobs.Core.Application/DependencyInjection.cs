using ClippyJobs.Core.Application.Applications;
using ClippyJobs.Core.Application.Assistant;
using ClippyJobs.Core.Application.Candidates;
using ClippyJobs.Core.Application.Dashboard;
using ClippyJobs.Core.Application.Fairness;
using ClippyJobs.Core.Application.JobPostings;
using ClippyJobs.Core.Application.Pipeline;
using ClippyJobs.Core.Application.Screening;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace ClippyJobs.Core.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddClippyJobsApplication(this IServiceCollection services)
    {
        services.AddScoped<JobPostingService>();
        services.AddScoped<CvRegistrationService>();
        services.AddScoped<ApplicationSubmissionService>();
        services.AddScoped<PublicJobBoardQueryService>();
        services.AddScoped<PipelineService>();
        services.AddScoped<AgentToolService>();
        services.AddScoped<DailyBudgetService>();
        services.AddScoped<AgentStatusService>();
        services.AddScoped<ScreeningRunService>();
        services.AddScoped<IStaleRunTimeouts>(serviceProvider => serviceProvider.GetRequiredService<ScreeningRunService>());
        services.AddScoped<ScreeningRunQueryService>();
        services.AddScoped<ShortlistReviewService>();
        services.AddScoped<FairnessAuditQueryService>();
        services.AddScoped<FairnessAuditService>();
        services.AddSingleton<FairnessAuditDispatcher>();
        services.AddTransient<FairnessAuditRunner>();
        services.AddTransient<AssessmentCollector>();
        services.TryAddSingleton(TimeProvider.System);
        services.AddScoped<DashboardQueryService>();
        services.AddScoped<AssistantService>();
        return services;
    }
}
