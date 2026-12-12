using Serilog;
using Serilog.Context;

namespace ClippyJobs.Api.Authentication;

public static class DelegatedTokenLogging
{
    /// <summary>Adds <c>DelegatedBy</c> (the client in <c>act</c>) to every log event of a request with a delegated token, the request log line included. Runs after authentication.</summary>
    public static IApplicationBuilder UseDelegatedTokenLogging(this IApplicationBuilder app) =>
        app.Use(async (context, next) =>
        {
            if (DelegatedToken.ActorOf(context.User) is not { } actor)
            {
                await next(context);
                return;
            }

            context.RequestServices.GetRequiredService<IDiagnosticContext>().Set(DelegatedToken.DelegatedByLogProperty, actor);
            using (LogContext.PushProperty(DelegatedToken.DelegatedByLogProperty, actor))
            {
                await next(context);
            }
        });
}
