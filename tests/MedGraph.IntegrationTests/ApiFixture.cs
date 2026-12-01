using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using MedGraph.Infrastructure.Persistence;
using MedGraph.Infrastructure.Seeding;
using MedGraph.Modules.Identity.Application;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Testcontainers.PostgreSql;

namespace MedGraph.IntegrationTests;

/// <summary>Hosts the real API against a throwaway PostgreSQL 18 container.</summary>
public class ApiFixture : WebApplicationFactory<Program>, IAsyncLifetime
{
    public const string Password = "Test-Passw0rd-1";
    public const string AdminEmail = "root.admin@example.test";

    private readonly PostgreSqlContainer _database =
        new PostgreSqlBuilder("pgvector/pgvector:pg18").WithDatabase("medgraph_tests").Build();

    public static readonly JsonSerializerOptions Json =
        new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    protected virtual int AuthRequestsPerMinute => 100_000;

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");
        builder.UseSetting("ConnectionStrings:Database", _database.GetConnectionString());
        builder.UseSetting("Jwt:SigningKey", "integration-tests-only-signing-key-0123456789");
        builder.UseSetting("Seed:AdminEmail", AdminEmail);
        builder.UseSetting("Seed:AdminPassword", Password);
        builder.UseSetting("RateLimiting:AuthRequestsPerMinute", AuthRequestsPerMinute.ToString());
        builder.UseSetting("Serilog:MinimumLevel:Default", "Warning");
    }

    public virtual async Task InitializeAsync()
    {
        await _database.StartAsync();
        await using var scope = Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<DatabaseInitializer>().RunAsync(CancellationToken.None);
    }

    async Task IAsyncLifetime.DisposeAsync()
    {
        await base.DisposeAsync();
        await _database.DisposeAsync();
    }

    public async Task<T> QueryAsync<T>(Func<MedGraphDbContext, Task<T>> query)
    {
        await using var scope = Services.CreateAsyncScope();
        return await query(scope.ServiceProvider.GetRequiredService<MedGraphDbContext>());
    }

    public Task<int> ExecuteSqlAsync(string sql) => QueryAsync(db => db.Database.ExecuteSqlRawAsync(sql));

    public string ConnectionString => _database.GetConnectionString();

    public Task StopDatabaseAsync() => _database.StopAsync();

    /// <summary>HTTPS base address so that Secure cookies round-trip.</summary>
    public HttpClient NewClient() => CreateClient(new WebApplicationFactoryClientOptions
    {
        BaseAddress = new Uri("https://localhost"),
        HandleCookies = false,
    });

    public static string NewEmail(string prefix = "user") => $"{prefix}-{Guid.NewGuid():N}@example.test";

    public async Task<TestUser> RegisterAsync(string prefix = "student")
    {
        var client = NewClient();
        var email = NewEmail(prefix);
        var response = await client.PostAsJsonAsync("/api/v1/auth/register",
            new { email, password = Password, displayName = prefix });
        await response.ShouldBe(HttpStatusCode.Created);
        var session = await response.ReadAsync<SessionDto>();
        client.Authorize(session);
        return new TestUser(client, session, email, response.RefreshCookie()!);
    }

    public async Task<TestUser> LoginAsync(string email, string password = Password)
    {
        var client = NewClient();
        var response = await client.PostAsJsonAsync("/api/v1/auth/login", new { email, password });
        await response.ShouldBe(HttpStatusCode.OK);
        var session = await response.ReadAsync<SessionDto>();
        client.Authorize(session);
        return new TestUser(client, session, email, response.RefreshCookie()!);
    }

    public Task<TestUser> AdminAsync() => LoginAsync(AdminEmail);

    public async Task<TestUser> TeacherAsync(bool reviewer = false)
    {
        var user = await RegisterAsync(reviewer ? "reviewer" : "teacher");
        var admin = await AdminAsync();
        var id = user.Session.User.Id;
        await (await admin.Client.PutAsJsonAsync($"/api/v1/admin/users/{id}/roles", new { roles = new[] { "Teacher" } }))
            .ShouldBe(HttpStatusCode.OK);
        if (reviewer)
        {
            await (await admin.Client.PutAsJsonAsync($"/api/v1/admin/users/{id}/reviewer", new { isMedicalReviewer = true }))
                .ShouldBe(HttpStatusCode.OK);
        }

        // Role changes end existing sessions, so sign in again to receive the new claims.
        return await LoginAsync(user.Email);
    }
}

public record TestUser(HttpClient Client, SessionDto Session, string Email, string RefreshCookie)
{
    public Guid Id => Session.User.Id;
}

public static class HttpExtensions
{
    public static void Authorize(this HttpClient client, SessionDto session) =>
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", session.AccessToken);

    public static async Task ShouldBe(this HttpResponseMessage response, HttpStatusCode expected)
    {
        if (response.StatusCode == expected) return;
        var body = await response.Content.ReadAsStringAsync();
        Assert.Fail($"{response.RequestMessage?.Method} {response.RequestMessage?.RequestUri?.PathAndQuery} "
            + $"returned {(int)response.StatusCode}, expected {(int)expected}. Body: {body}");
    }

    public static async Task<T> ReadAsync<T>(this HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<T>(ApiFixture.Json))!;

    public static async Task<string> ErrorCodeAsync(this HttpResponseMessage response)
    {
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return document.RootElement.GetProperty("code").GetString()!;
    }

    /// <summary>The refresh cookie as a name=value pair ready for a Cookie header.</summary>
    public static string? RefreshCookie(this HttpResponseMessage response) =>
        response.Headers.TryGetValues("Set-Cookie", out var values)
            ? values.FirstOrDefault(v => v.StartsWith("medgraph_refresh=", StringComparison.Ordinal))?.Split(';')[0]
            : null;

    public static async Task<T> GetOkAsync<T>(this HttpClient client, string url)
    {
        var response = await client.GetAsync(url);
        await response.ShouldBe(HttpStatusCode.OK);
        return await response.ReadAsync<T>();
    }

    public static async Task<(T Body, string ETag)> PostCreatedAsync<T>(this HttpClient client, string url, object body)
    {
        var response = await client.PostAsJsonAsync(url, body);
        await response.ShouldBe(HttpStatusCode.Created);
        return (await response.ReadAsync<T>(), response.Headers.ETag?.Tag ?? "");
    }

    public static Task<HttpResponseMessage> SendWithETagAsync(this HttpClient client, HttpMethod method, string url,
        string? etag, object? body = null)
    {
        var request = new HttpRequestMessage(method, url);
        if (etag is not null) request.Headers.TryAddWithoutValidation("If-Match", etag);
        if (body is not null) request.Content = JsonContent.Create(body, options: ApiFixture.Json);
        return client.SendAsync(request);
    }
}
