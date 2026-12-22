using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace ClippyJobs.Common.TokenExchange;

public static class TokenExchangeExtensions
{
    /// <summary>Registers <see cref="TokenExchangeClient"/>. The host gives its <paramref name="defaults"/>, sets the time-outs and adds its resilience to the returned builder.</summary>
    public static IHttpClientBuilder AddTokenExchangeClient(
        this IServiceCollection services,
        IConfiguration configuration,
        Action<TokenExchangeSettings> defaults)
    {
        services.TryAddSingleton(TimeProvider.System);
        services.AddOptions<TokenExchangeSettings>()
            .Configure(defaults)
            .Bind(configuration.GetSection(TokenExchangeSettings.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();

        return services.AddHttpClient<TokenExchangeClient>(client => client.MaxResponseContentBufferSize = TokenExchangeClient.MaxResponseBytes)
            // A redirect would send the client secret and the subject token somewhere else
            .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler { AllowAutoRedirect = false })
            .RemoveAllLoggers();
    }
}
