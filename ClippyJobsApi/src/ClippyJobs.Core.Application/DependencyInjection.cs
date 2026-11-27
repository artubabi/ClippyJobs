using ClippyJobs.Core.Application.Applications;
using ClippyJobs.Core.Application.Candidates;
using ClippyJobs.Core.Application.JobPostings;
using ClippyJobs.Core.Application.Pipeline;
using Microsoft.Extensions.DependencyInjection;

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
        return services;
    }
}
