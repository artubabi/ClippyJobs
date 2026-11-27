using ClippyJobs.Core.Domain.Abstractions;
using ClippyJobs.Core.Domain.Applications;
using ClippyJobs.Core.Domain.Auditing;
using ClippyJobs.Core.Domain.Candidates;
using ClippyJobs.Core.Domain.Jobs;
using ClippyJobs.Core.Domain.Screening;
using ClippyJobs.Core.Infrastructure.Auditing;
using ClippyJobs.Core.Infrastructure.Cv;
using ClippyJobs.Core.Infrastructure.Persistence;
using ClippyJobs.Core.Infrastructure.Time;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace ClippyJobs.Core.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddClippyJobsInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddHttpContextAccessor();
        services.AddSingleton<IClock, SystemClock>();
        services.AddScoped<ICurrentActorAccessor, CurrentActorAccessor>();
        services.AddScoped<AuditSaveChangesInterceptor>();

        services.AddDbContext<ClippyJobsDbContext>((serviceProvider, options) => options
            .UseSqlServer(configuration.GetConnectionString("ClippyJobs"))
            .AddInterceptors(serviceProvider.GetRequiredService<AuditSaveChangesInterceptor>()));

        services.AddScoped<IUnitOfWork>(serviceProvider => serviceProvider.GetRequiredService<ClippyJobsDbContext>());
        services.AddScoped(typeof(IRepository<>), typeof(EfRepository<>));
        services.AddScoped<IJobPostingRepository, JobPostingRepository>();
        services.AddScoped<ICandidateRepository, CandidateRepository>();
        services.AddScoped<IApplicationRepository, ApplicationRepository>();
        services.AddScoped<IPipelineReader, PipelineReader>();
        services.AddScoped<IScreeningRunRepository, ScreeningRunRepository>();
        services.AddScoped<IScreeningCvReader, ScreeningCvReader>();
        services.AddScoped<IAuditTrailReader, AuditTrailReader>();

        services.Configure<CvLimits>(configuration.GetSection("CvLimits"));
        services.AddSingleton<ICvTextExtractor, PdfCvTextExtractor>();
        services.AddSingleton<ICvSanitizer, RuleBasedCvSanitizer>();

        return services;
    }
}
