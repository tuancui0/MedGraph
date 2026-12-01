using System.Net;
using System.Net.Http.Json;
using MedGraph.Infrastructure.Seeding;
using MedGraph.Modules.Identity.Application;
using MedGraph.Shared;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace MedGraph.IntegrationTests;

public class IdentityTests(ApiFixture api) : IClassFixture<ApiFixture>
{
    private static HttpRequestMessage CookiePost(string url, string? cookie, bool clientHeader = true, string? origin = null)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, url);
        if (cookie is not null) request.Headers.Add("Cookie", cookie);
        if (clientHeader) request.Headers.Add("X-MedGraph-Client", "web");
        if (origin is not null) request.Headers.Add("Origin", origin);
        return request;
    }

    [Fact]
    public async Task Register_creates_a_student_with_a_hardened_cookie_and_hashed_secrets()
    {
        var client = api.NewClient();
        var email = ApiFixture.NewEmail();

        var response = await client.PostAsJsonAsync("/api/v1/auth/register",
            new { email, password = ApiFixture.Password, displayName = "New Student" });

        await response.ShouldBe(HttpStatusCode.Created);
        var session = await response.ReadAsync<SessionDto>();
        Assert.Equal([Roles.Student], session.User.Roles);
        Assert.False(session.User.IsMedicalReviewer);

        var setCookie = response.Headers.GetValues("Set-Cookie").Single().ToLowerInvariant();
        Assert.Contains("httponly", setCookie);
        Assert.Contains("secure", setCookie);
        Assert.Contains("samesite=strict", setCookie);
        Assert.Contains("path=/api/v1/auth", setCookie);

        var raw = response.RefreshCookie()!.Split('=', 2)[1];
        var user = await api.QueryAsync(db => db.Users.SingleAsync(u => u.Id == session.User.Id));
        Assert.NotEqual(ApiFixture.Password, user.PasswordHash);
        Assert.False(await api.QueryAsync(db => db.RefreshTokens.AnyAsync(t => t.TokenHash == raw)));
    }

    [Fact]
    public async Task Register_ignores_requested_roles_and_rejects_duplicates_and_weak_passwords()
    {
        var student = await api.RegisterAsync();
        var client = api.NewClient();

        var sneaky = await client.PostAsJsonAsync("/api/v1/auth/register", new
        {
            email = ApiFixture.NewEmail(), password = ApiFixture.Password, displayName = "x",
            roles = new[] { "Admin" }, isMedicalReviewer = true,
        });
        await sneaky.ShouldBe(HttpStatusCode.Created);
        var created = await sneaky.ReadAsync<SessionDto>();
        Assert.Equal([Roles.Student], created.User.Roles);
        Assert.False(created.User.IsMedicalReviewer);

        var duplicate = await client.PostAsJsonAsync("/api/v1/auth/register",
            new { email = student.Email.ToUpperInvariant(), password = ApiFixture.Password, displayName = "x" });
        await duplicate.ShouldBe(HttpStatusCode.Conflict);
        Assert.Equal("email_in_use", await duplicate.ErrorCodeAsync());

        var weak = await client.PostAsJsonAsync("/api/v1/auth/register",
            new { email = ApiFixture.NewEmail(), password = "password", displayName = "x" });
        await weak.ShouldBe(HttpStatusCode.BadRequest);
        Assert.Equal("validation_failed", await weak.ErrorCodeAsync());

        var invalid = await client.PostAsJsonAsync("/api/v1/auth/register",
            new { email = "not-an-email", password = ApiFixture.Password, displayName = "" });
        await invalid.ShouldBe(HttpStatusCode.BadRequest);
        var body = await invalid.Content.ReadAsStringAsync();
        Assert.Contains("\"email\"", body);
        Assert.Contains("\"displayName\"", body);
        Assert.Contains("traceId", body);
    }

    [Fact]
    public async Task Wrong_password_and_unknown_email_look_the_same()
    {
        var student = await api.RegisterAsync();
        var client = api.NewClient();

        var wrong = await client.PostAsJsonAsync("/api/v1/auth/login", new { email = student.Email, password = "Wrong-Passw0rd" });
        var unknown = await client.PostAsJsonAsync("/api/v1/auth/login",
            new { email = ApiFixture.NewEmail(), password = "Wrong-Passw0rd" });

        await wrong.ShouldBe(HttpStatusCode.Unauthorized);
        await unknown.ShouldBe(HttpStatusCode.Unauthorized);
        Assert.Equal(await wrong.ErrorCodeAsync(), await unknown.ErrorCodeAsync());
    }

    [Fact]
    public async Task Repeated_failures_lock_the_account()
    {
        var student = await api.RegisterAsync();
        var client = api.NewClient();
        for (var i = 0; i < 5; i++)
        {
            await client.PostAsJsonAsync("/api/v1/auth/login", new { email = student.Email, password = "Wrong-Passw0rd" });
        }

        var correct = await client.PostAsJsonAsync("/api/v1/auth/login",
            new { email = student.Email, password = ApiFixture.Password });

        await correct.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Parallel_failures_are_all_counted_towards_the_lockout()
    {
        var student = await api.RegisterAsync();

        var attempts = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => api.NewClient()
            .PostAsJsonAsync("/api/v1/auth/login", new { email = student.Email, password = "Wrong-Passw0rd" })));

        Assert.All(attempts, a => Assert.Equal(HttpStatusCode.Unauthorized, a.StatusCode));
        var user = await api.QueryAsync(db => db.Users.SingleAsync(u => u.Id == student.Id));
        Assert.True(user.LockoutEnd > DateTimeOffset.UtcNow);
        await (await api.NewClient().PostAsJsonAsync("/api/v1/auth/login",
            new { email = student.Email, password = ApiFixture.Password })).ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Refresh_rotates_the_token_and_reuse_revokes_the_whole_family()
    {
        var student = await api.RegisterAsync();
        var client = api.NewClient();

        var first = await client.SendAsync(CookiePost("/api/v1/auth/refresh", student.RefreshCookie));
        await first.ShouldBe(HttpStatusCode.OK);
        var rotated = first.RefreshCookie()!;
        Assert.NotEqual(student.RefreshCookie, rotated);

        var reuse = await client.SendAsync(CookiePost("/api/v1/auth/refresh", student.RefreshCookie));
        await reuse.ShouldBe(HttpStatusCode.Unauthorized);

        var descendant = await client.SendAsync(CookiePost("/api/v1/auth/refresh", rotated));
        await descendant.ShouldBe(HttpStatusCode.Unauthorized);

        Assert.True(await api.QueryAsync(db => db.AuditLogs.AnyAsync(a =>
            a.Action == "auth.refresh_token_reuse" && a.EntityId == student.Id)));
    }

    [Fact]
    public async Task Concurrent_refreshes_never_yield_two_usable_tokens()
    {
        var student = await api.RegisterAsync();

        var responses = await Task.WhenAll(Enumerable.Range(0, 5)
            .Select(_ => api.NewClient().SendAsync(CookiePost("/api/v1/auth/refresh", student.RefreshCookie))));

        Assert.True(responses.Count(r => r.IsSuccessStatusCode) <= 1);
        var live = await api.QueryAsync(db => db.RefreshTokens.CountAsync(t =>
            t.UserId == student.Id && t.UsedAt == null && t.RevokedAt == null));
        Assert.True(live <= 1, $"{live} live tokens");
    }

    [Fact]
    public async Task Cookie_endpoints_require_the_client_header_and_a_trusted_origin()
    {
        var student = await api.RegisterAsync();
        var client = api.NewClient();

        await (await client.SendAsync(CookiePost("/api/v1/auth/refresh", student.RefreshCookie, clientHeader: false)))
            .ShouldBe(HttpStatusCode.Forbidden);
        await (await client.SendAsync(CookiePost("/api/v1/auth/refresh", student.RefreshCookie, origin: "https://evil.example")))
            .ShouldBe(HttpStatusCode.Forbidden);
        await (await client.SendAsync(CookiePost("/api/v1/auth/refresh", student.RefreshCookie, origin: "http://localhost:5173")))
            .ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Logout_ends_the_session()
    {
        var student = await api.RegisterAsync();
        var client = api.NewClient();

        await (await client.SendAsync(CookiePost("/api/v1/auth/logout", student.RefreshCookie)))
            .ShouldBe(HttpStatusCode.NoContent);

        await (await client.SendAsync(CookiePost("/api/v1/auth/refresh", student.RefreshCookie)))
            .ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Protected_endpoints_reject_anonymous_forged_and_underprivileged_callers()
    {
        var student = await api.RegisterAsync();
        var teacher = await api.TeacherAsync();
        var anonymous = api.NewClient();

        var denied = await anonymous.GetAsync("/api/v1/users/me");
        await denied.ShouldBe(HttpStatusCode.Unauthorized);
        Assert.Equal("unauthorized", await denied.ErrorCodeAsync());

        var forged = api.NewClient();
        forged.DefaultRequestHeaders.Add("Authorization", "Bearer " + student.Session.AccessToken[..^6] + "AAAAAA");
        await (await forged.GetAsync("/api/v1/users/me")).ShouldBe(HttpStatusCode.Unauthorized);

        await (await student.Client.GetAsync("/api/v1/users/me")).ShouldBe(HttpStatusCode.OK);
        await (await student.Client.GetAsync("/api/v1/admin/users")).ShouldBe(HttpStatusCode.Forbidden);
        await (await teacher.Client.GetAsync("/api/v1/admin/users")).ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Admin_manages_roles_reviewers_and_status_with_audit()
    {
        var admin = await api.AdminAsync();
        var student = await api.RegisterAsync();

        var rejected = await admin.Client.PutAsJsonAsync($"/api/v1/admin/users/{student.Id}/reviewer",
            new { isMedicalReviewer = true });
        await rejected.ShouldBe(HttpStatusCode.UnprocessableEntity);

        await (await admin.Client.PutAsJsonAsync($"/api/v1/admin/users/{student.Id}/roles", new { roles = new[] { "Teacher" } }))
            .ShouldBe(HttpStatusCode.OK);
        await (await api.NewClient().SendAsync(CookiePost("/api/v1/auth/refresh", student.RefreshCookie)))
            .ShouldBe(HttpStatusCode.Unauthorized);

        await (await admin.Client.PutAsJsonAsync($"/api/v1/admin/users/{student.Id}/reviewer", new { isMedicalReviewer = true }))
            .ShouldBe(HttpStatusCode.OK);
        var demoted = await (await admin.Client.PutAsJsonAsync($"/api/v1/admin/users/{student.Id}/roles",
            new { roles = new[] { "Student" } })).ReadAsync<AdminUserDto>();
        Assert.False(demoted.IsMedicalReviewer);

        await (await admin.Client.PutAsJsonAsync($"/api/v1/admin/users/{student.Id}/status", new { isActive = false }))
            .ShouldBe(HttpStatusCode.OK);
        await (await api.NewClient().PostAsJsonAsync("/api/v1/auth/login",
            new { email = student.Email, password = ApiFixture.Password })).ShouldBe(HttpStatusCode.Unauthorized);

        var actions = await api.QueryAsync(db => db.AuditLogs.Where(a => a.EntityId == student.Id)
            .Select(a => a.Action).ToListAsync());
        Assert.Contains("user.roles_changed", actions);
        Assert.Contains("user.reviewer_changed", actions);
        Assert.Contains("user.status_changed", actions);
    }

    [Fact]
    public async Task Last_administrator_cannot_be_demoted_and_cannot_disable_themselves()
    {
        var admin = await api.AdminAsync();

        var demote = await admin.Client.PutAsJsonAsync($"/api/v1/admin/users/{admin.Id}/roles", new { roles = new[] { "Student" } });
        await demote.ShouldBe(HttpStatusCode.UnprocessableEntity);
        Assert.Equal("last_administrator", await demote.ErrorCodeAsync());

        var disable = await admin.Client.PutAsJsonAsync($"/api/v1/admin/users/{admin.Id}/status", new { isActive = false });
        await disable.ShouldBe(HttpStatusCode.UnprocessableEntity);
    }

    [Fact]
    public async Task Admin_user_list_filters_and_paginates()
    {
        var admin = await api.AdminAsync();
        var student = await api.RegisterAsync("listed");

        var page = await admin.Client.GetOkAsync<PagedResult<AdminUserDto>>(
            $"/api/v1/admin/users?q={Uri.EscapeDataString(student.Email)}&role=Student&pageSize=1");

        Assert.Equal(1, page.TotalCount);
        Assert.Equal(student.Id, page.Items.Single().Id);
        await (await admin.Client.GetAsync("/api/v1/admin/users?pageSize=500")).ShouldBe(HttpStatusCode.BadRequest);
        await (await admin.Client.GetAsync("/api/v1/admin/users?sort=passwordHash")).ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Changing_the_password_ends_other_sessions()
    {
        var student = await api.RegisterAsync();

        var wrong = await student.Client.PostAsJsonAsync("/api/v1/users/me/password",
            new { currentPassword = "Wrong-Passw0rd", newPassword = "Another-Passw0rd-2" });
        await wrong.ShouldBe(HttpStatusCode.BadRequest);

        var changed = await student.Client.PostAsJsonAsync("/api/v1/users/me/password",
            new { currentPassword = ApiFixture.Password, newPassword = "Another-Passw0rd-2" });
        await changed.ShouldBe(HttpStatusCode.OK);

        await (await api.NewClient().SendAsync(CookiePost("/api/v1/auth/refresh", student.RefreshCookie)))
            .ShouldBe(HttpStatusCode.Unauthorized);
        await api.LoginAsync(student.Email, "Another-Passw0rd-2");
    }

    [Fact]
    public async Task Migrate_step_is_idempotent_and_the_runtime_role_cannot_rewrite_the_audit_log()
    {
        await api.ExecuteSqlAsync(
            "DO $$ BEGIN CREATE ROLE medgraph_app LOGIN PASSWORD 'app-test-only'; EXCEPTION WHEN duplicate_object THEN NULL; END $$;");

        await using (var scope = api.Services.CreateAsyncScope())
        {
            scope.ServiceProvider.GetRequiredService<IConfiguration>()["Database:ApplicationRole"] = "medgraph_app";
            await scope.ServiceProvider.GetRequiredService<DatabaseInitializer>().RunAsync(CancellationToken.None);
        }

        var connectionString = new NpgsqlConnectionStringBuilder(api.ConnectionString)
        {
            Username = "medgraph_app", Password = "app-test-only",
        }.ConnectionString;
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();

        await using (var read = new NpgsqlCommand("select count(*) from audit_logs", connection))
        {
            await read.ExecuteScalarAsync();
        }

        foreach (var sql in new[] { "delete from audit_logs", "update audit_logs set action = 'x'", "drop table audit_logs" })
        {
            await using var command = new NpgsqlCommand(sql, connection);
            var error = await Assert.ThrowsAsync<PostgresException>(() => command.ExecuteNonQueryAsync());
            Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, error.SqlState);
        }

        Assert.Equal(1, await api.QueryAsync(db => db.UsersInRole(Roles.Admin).CountAsync()));
    }
}

public class DatabaseOutageTests(DatabaseOutageTests.OutageApi api) : IClassFixture<DatabaseOutageTests.OutageApi>
{
    /// <summary>Its own database, because the test takes it away.</summary>
    public class OutageApi : ApiFixture;

    [Fact]
    public async Task An_unreachable_database_is_reported_as_temporarily_unavailable()
    {
        var client = api.NewClient();
        await api.StopDatabaseAsync();

        var response = await client.PostAsJsonAsync("/api/v1/auth/login",
            new { email = ApiFixture.AdminEmail, password = ApiFixture.Password });

        await response.ShouldBe(HttpStatusCode.ServiceUnavailable);
        Assert.Equal("service_unavailable", await response.ErrorCodeAsync());
        Assert.NotNull(response.Headers.RetryAfter);
        Assert.DoesNotContain("Npgsql", await response.Content.ReadAsStringAsync());
        await (await client.GetAsync("/health/ready")).ShouldBe(HttpStatusCode.ServiceUnavailable);
        await (await client.GetAsync("/health/live")).ShouldBe(HttpStatusCode.OK);
    }
}

public class RateLimitTests(RateLimitTests.LimitedApi api) : IClassFixture<RateLimitTests.LimitedApi>
{
    public class LimitedApi : ApiFixture
    {
        protected override int AuthRequestsPerMinute => 3;
    }

    [Fact]
    public async Task Authentication_endpoints_are_rate_limited()
    {
        var client = api.NewClient();
        HttpResponseMessage? last = null;
        for (var i = 0; i < 4; i++)
        {
            last = await client.PostAsJsonAsync("/api/v1/auth/login",
                new { email = "nobody@example.test", password = "Wrong-Passw0rd" });
        }

        await last!.ShouldBe(HttpStatusCode.TooManyRequests);

        // Restoring a session on page load has its own, larger allowance.
        var refresh = new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/refresh");
        refresh.Headers.Add("X-MedGraph-Client", "web");
        await (await client.SendAsync(refresh)).ShouldBe(HttpStatusCode.Unauthorized);
    }
}
