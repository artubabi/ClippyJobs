using ClippyJobs.SyntheticData.Seeding;
using Microsoft.Extensions.DependencyInjection;

namespace ClippyJobs.SyntheticData;

public static class DependencyInjection
{
    public static IServiceCollection AddSyntheticData(this IServiceCollection services)
    {
        services.AddScoped<ISeedStep, JobPostingSeedStep>();
        services.AddScoped<SyntheticDataSeeder>();
        return services;
    }
}
