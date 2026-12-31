using System.Net;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http.Resilience;
using Microsoft.Extensions.Options;
using Polly;
using Polly.Retry;
using Polly.Timeout;

namespace OmniCard.CardNexus;

public static class CardNexusServices
{
    /// <summary>The API client with its retries, and the connection's settings.</summary>
    public static IServiceCollection AddCardNexus(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<CardNexusApiOptions>(configuration.GetSection(CardNexusApiOptions.Section));
        services.AddHttpClient(CardNexusApiClient.HttpClientName).AddResilienceHandler("retry", (pipeline, context) =>
        {
            var o = context.ServiceProvider.GetRequiredService<IOptions<CardNexusApiOptions>>().Value;
            // Polly takes no fewer than one.
            if (o.MaxRetries > 0)
                pipeline.AddRetry(new HttpRetryStrategyOptions
                {
                    MaxRetryAttempts = o.MaxRetries,
                    Delay = o.RetryDelay,
                    BackoffType = DelayBackoffType.Exponential,
                    UseJitter = true,
                    ShouldRetryAfterHeader = true,
                    ShouldHandle = args => ValueTask.FromResult(ShouldRetry(args, o.MaxRetryAfter)),
                });
            pipeline.AddTimeout(o.AttemptTimeout);
        });
        services.AddSingleton<CardNexusApiClient>();
        services.AddSingleton<CardNexusSecretProtector>();
        services.AddSingleton<CardNexusSettingsService>();
        return services;
    }

    private static bool ShouldRetry(RetryPredicateArguments<HttpResponseMessage> args, TimeSpan maxWait)
    {
        var repeatSafe = args.Context.GetRequestMessage()?.Options.TryGetValue(CardNexusApiClient.RepeatSafe, out var safe) == true && safe;
        if (args.Outcome.Result is not { } response)
            return repeatSafe && args.Outcome.Exception is (HttpRequestException or TimeoutRejectedException);

        var wait = CardNexusApiException.RetryAfterOf(response.Headers, DateTimeOffset.UtcNow);
        if (wait > maxWait) return false;
        return response.StatusCode switch
        {
            HttpStatusCode.TooManyRequests => true,
            // The same operation is still running there (or the stock is locked): it says when to come back.
            HttpStatusCode.Conflict => repeatSafe && wait is not null,
            >= HttpStatusCode.InternalServerError => repeatSafe,
            _ => false,
        };
    }
}
