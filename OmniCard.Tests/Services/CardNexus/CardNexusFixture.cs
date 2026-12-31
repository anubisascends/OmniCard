using System.Net;
using System.Text;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using OmniCard.CardNexus;
using OmniCard.Data;

namespace OmniCard.Tests.Services.CardNexus;

/// <summary>The real registration (retries included) over a scripted CardNexus and an in-memory store.</summary>
internal sealed class CardNexusFixture : IDisposable
{
    public const string Key = "cnk_live_abcdefghijkl1234";
    public const string WebhookSecret = "whsec_abcdefghijkl9876";

    private readonly SqliteConnection _conn = new("Data Source=:memory:");
    private readonly ServiceProvider _services;
    private readonly DbContextOptions<OmniCardDbContext> _options;

    public CardNexusFixture()
    {
        _conn.Open();
        _options = new DbContextOptionsBuilder<OmniCardDbContext>().UseSqlite(_conn).Options;
        using (var ctx = Db()) ctx.Database.EnsureCreated();
        var services = new ServiceCollection().AddLogging();
        services.AddSingleton<IDbContextFactory<OmniCardDbContext>>(new Contexts(_options));
        services.AddSingleton<IDataProtectionProvider>(_ => Protection);
        services.AddCardNexus(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["CardNexus:BaseUrl"] = "https://cardnexus.test/v1/",
            ["CardNexus:RetryDelay"] = "00:00:00.001",
        }).Build());
        services.AddHttpClient(CardNexusApiClient.HttpClientName).ConfigurePrimaryHttpMessageHandler(() => Http);
        _services = services.BuildServiceProvider();
    }

    public IDataProtectionProvider Protection { get; } = new EphemeralDataProtectionProvider();
    public Script Http { get; } = new();
    public CardNexusApiClient Api => _services.GetRequiredService<CardNexusApiClient>();
    public CardNexusSettingsService Settings => _services.GetRequiredService<CardNexusSettingsService>();
    public OmniCardDbContext Db() => new(_options);
    public IDbContextFactory<OmniCardDbContext> Factory => new Contexts(_options);

    public void Dispose()
    {
        _services.Dispose();
        _conn.Dispose();
    }

    public const string Account = """
        {"id":"65f3","username":"alphabay_cards","email":"a@b.example","imageUrl":"","createdAt":"2024-08-14T10:23:11.000Z",
         "seller":{"type":"pro","country":"FR","currency":"EUR","available":true,"status":"live","shippingManagedByCardNexus":true},
         "scopes":["account:read","inventory:read"]}
        """;

    public static string Error(string code, int status, string message = "No.", string data = "{}") =>
        $$"""{"code":"{{code}}","status":{{status}},"message":"{{message}}","data":{{data}}}""";

    private sealed class Contexts(DbContextOptions<OmniCardDbContext> options) : IDbContextFactory<OmniCardDbContext>
    {
        public OmniCardDbContext CreateDbContext() => new(options);
    }

    /// <summary>Gives the scripted answers in order (the last one again and again) and keeps what was sent.</summary>
    internal sealed class Script : HttpMessageHandler
    {
        private readonly Queue<Func<HttpResponseMessage>> _answers = new();
        public List<(HttpMethod Method, string Url, string? Authorization, string? IdempotencyKey, string? Body)> Sent { get; } = [];
        public Action? BeforeAnswer { get; set; }
        /// <summary>Answers by request instead of in order.</summary>
        public Func<HttpRequestMessage, (HttpStatusCode Status, string Body)>? Respond { get; set; }

        public Script Answer(HttpStatusCode status, string body, string? retryAfter = null)
        {
            _answers.Enqueue(() =>
            {
                var response = new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
                if (retryAfter is not null) response.Headers.TryAddWithoutValidation("Retry-After", retryAfter);
                response.Headers.Add("X-Request-Id", "req-1");
                return response;
            });
            return this;
        }

        public Script Fail()
        {
            _answers.Enqueue(() => throw new HttpRequestException("no route"));
            return this;
        }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Sent.Add((request.Method, request.RequestUri!.ToString(), request.Headers.Authorization?.ToString(),
                request.Headers.TryGetValues(CardNexusApiClient.IdempotencyHeader, out var keys) ? keys.Single() : null,
                request.Content is null ? null : await request.Content.ReadAsStringAsync(ct)));
            BeforeAnswer?.Invoke();
            if (Respond is not null)
            {
                var (status, body) = Respond(request);
                return new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
            }
            return (_answers.Count > 1 ? _answers.Dequeue() : _answers.Peek())();
        }
    }
}
