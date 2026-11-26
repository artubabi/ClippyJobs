using ClippyJobs.SyntheticData.Seeding;
using Microsoft.Extensions.DependencyInjection;

namespace ClippyJobs.SyntheticData;

public static class DependencyInjection
{
    public static IServiceCollection AddSyntheticData(this IServiceCollection services)
    {
        services.AddScoped<ISeedStep, JobPostingSeedStep>();
        services.AddScoped<ISeedStep, CvRegistrationSeedStep>();
        services.AddScoped<ISeedStep, ApplicationSeedStep>();
        services.AddScoped<SyntheticDataSeeder>();
        return services;
    }
}
