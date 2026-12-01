using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using PlexInk.Core.Notifications;
using Testcontainers.PostgreSql;

namespace PlexInk.Tests.Integration;

[CollectionDefinition(Name)]
public sealed class ApiCollection : ICollectionFixture<ApiFixture>
{
    public const string Name = "api";
}

/// <summary>One Postgres container shared by all integration tests; tests isolate themselves by creating unique artists.</summary>
public sealed class ApiFixture : IAsyncLifetime
{
    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder("postgres:17-alpine")
        .WithDatabase("plexink").WithUsername("plexink").WithPassword("integration-tests").Build();

    private readonly string _storagePath = Path.Combine(Path.GetTempPath(), "plexink-it-" + Guid.NewGuid().ToString("N"));

    public PlexInkApiFactory Factory { get; private set; } = null!;

    public async Task InitializeAsync()
    {
        await _postgres.StartAsync();

        // Program.cs reads settings right after CreateBuilder, so configuration must come from the process environment.
        var env = new Dictionary<string, string>
        {
            ["ASPNETCORE_ENVIRONMENT"] = "Development",
            ["DATABASE_CONNECTION_STRING"] = _postgres.GetConnectionString(),
            ["AUTH_TOKEN_SIGNING_KEY"] = "integration-tests-signing-key-0123456789abcdef",
            ["DEV_SIGN_IN"] = "true",
            ["STORAGE_PROVIDER"] = "filesystem",
            ["STORAGE_LOCAL_PATH"] = _storagePath,
            ["EMAIL_PROVIDER"] = "log",
            ["MIGRATE_ON_STARTUP"] = "true",
            ["SECURE_COOKIES"] = "false",
            ["PUBLIC_FRONTEND_URL"] = "http://localhost:5174",
            ["ALLOWED_ORIGINS"] = "http://localhost:5174",
            ["Serilog__MinimumLevel__Default"] = "Warning",
        };
        foreach (var (key, value) in env)
        {
            Environment.SetEnvironmentVariable(key, value);
        }

        Factory = new PlexInkApiFactory();
        _ = Factory.Services;
    }

    public async Task DisposeAsync()
    {
        await Factory.DisposeAsync();
        await _postgres.DisposeAsync();
        try
        {
            Directory.Delete(_storagePath, recursive: true);
        }
        catch (IOException)
        {
        }
    }

    /// <summary>Runs every due background job (what the worker does), returning how many ran.</summary>
    public async Task<int> RunDueJobsAsync()
    {
        var count = 0;
        while (count < 500)
        {
            await using var scope = Factory.Services.CreateAsyncScope();
            if (!await scope.ServiceProvider.GetRequiredService<JobRunner>().RunNextAsync("tests", CancellationToken.None))
            {
                return count;
            }

            count++;
        }

        return count;
    }
}

public sealed class PlexInkApiFactory : WebApplicationFactory<Program>
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");
        builder.ConfigureTestServices(services => services.AddSingleton<IStartupFilter, FakeRemoteIpStartupFilter>());
    }

    /// <summary>TestServer has no remote IP; give one so X-Forwarded-For (a per-client rate-limit partition) applies.</summary>
    private sealed class FakeRemoteIpStartupFilter : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            app.Use((ctx, nxt) =>
            {
                ctx.Connection.RemoteIpAddress ??= IPAddress.Loopback;
                return nxt(ctx);
            });
            next(app);
        };
    }
}

/// <summary>A browser-like client: keeps cookies, sends the CSRF header and has its own client IP.</summary>
public sealed class TestClient : IDisposable
{
    private static int _ipCounter;

    public TestClient(PlexInkApiFactory factory)
    {
        Http = factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = true, AllowAutoRedirect = false, BaseAddress = new Uri("http://localhost") });
        var n = Interlocked.Increment(ref _ipCounter);
        Http.DefaultRequestHeaders.Add("X-Forwarded-For", $"10.{(n >> 16) & 255}.{(n >> 8) & 255}.{n & 255}");
        Http.DefaultRequestHeaders.Add("X-Requested-With", "PlexInk");
        Http.DefaultRequestHeaders.Add("Origin", "http://localhost:5174");
    }

    public HttpClient Http { get; }

    public Task<HttpResponseMessage> SendAsync(HttpMethod method, string path, object? body = null) =>
        Http.SendAsync(new HttpRequestMessage(method, path) { Content = body is null ? null : JsonContent.Create(body) });

    public async Task<JsonNode> JsonAsync(HttpMethod method, string path, object? body = null, HttpStatusCode expected = HttpStatusCode.OK) =>
        await ExpectAsync(await SendAsync(method, path, body), expected);

    public Task<JsonNode> GetAsync(string path, HttpStatusCode expected = HttpStatusCode.OK) => JsonAsync(HttpMethod.Get, path, null, expected);

    public Task<JsonNode> PostAsync(string path, object? body = null, HttpStatusCode expected = HttpStatusCode.OK) => JsonAsync(HttpMethod.Post, path, body ?? new { }, expected);

    public Task<JsonNode> PutAsync(string path, object body, HttpStatusCode expected = HttpStatusCode.OK) => JsonAsync(HttpMethod.Put, path, body, expected);

    public async Task<JsonNode> PostMultipartAsync(string path, MultipartFormDataContent content, HttpStatusCode expected = HttpStatusCode.OK) =>
        await ExpectAsync(await Http.PostAsync(path, content), expected);

    public static async Task<JsonNode> ExpectAsync(HttpResponseMessage response, HttpStatusCode expected)
    {
        var text = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == expected, $"{response.RequestMessage?.Method} {response.RequestMessage?.RequestUri} → {(int)response.StatusCode}, expected {(int)expected}: {text}");
        return string.IsNullOrEmpty(text) ? new JsonObject() : JsonNode.Parse(text)!;
    }

    public static StringContent Json(object value) => new(JsonSerializer.Serialize(value, JsonSerializerOptions.Web), Encoding.UTF8, "application/json");

    public static ByteArrayContent File(byte[] data, string contentType)
    {
        var content = new ByteArrayContent(data);
        content.Headers.ContentType = new MediaTypeHeaderValue(contentType);
        return content;
    }

    public void Dispose() => Http.Dispose();
}
