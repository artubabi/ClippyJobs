using ClippyJobs.Core.Application.JobPostings;
using Microsoft.Extensions.DependencyInjection;

namespace ClippyJobs.Core.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddClippyJobsApplication(this IServiceCollection services)
    {
        services.AddScoped<JobPostingService>();
        return services;
    }
}
