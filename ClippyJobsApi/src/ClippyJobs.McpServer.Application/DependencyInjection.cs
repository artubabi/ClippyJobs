using Microsoft.Extensions.DependencyInjection;

namespace ClippyJobs.McpServer.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddMcpServerApplication(this IServiceCollection services)
    {
        services.AddSingleton<ToolOutputFactory>();
        services.AddTransient<ApiReader>();
        services.AddTransient<PostingReadService>();
        services.AddTransient<PipelineReadService>();
        services.AddTransient<ScreeningReadService>();
        services.AddTransient<FairnessReadService>();
        services.AddTransient<DocumentationReadService>();
        return services;
    }
}
