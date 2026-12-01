using MedGraph.API.Common;
using MedGraph.Modules.Identity.Application;
using MedGraph.Shared;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace MedGraph.API.Controllers;

internal static class RefreshCookie
{
    public const string Name = "medgraph_refresh";
    private const string Path = "/api/v1/auth";

    public static void Append(HttpResponse response, IssuedSession issued) =>
        response.Cookies.Append(Name, issued.RefreshToken, Options(issued.RefreshExpiresAt));

    public static void Delete(HttpResponse response) => response.Cookies.Delete(Name, Options(null));

    private static CookieOptions Options(DateTimeOffset? expires) => new()
    {
        HttpOnly = true,
        Secure = true,
        SameSite = SameSiteMode.Strict,
        Path = Path,
        Expires = expires,
        IsEssential = true,
    };
}

[Route("api/v1/auth")]
public class AuthController(AuthService auth, UserService users) : ApiController
{
    [HttpPost("register"), AllowAnonymous, EnableRateLimiting(Policies.AuthRateLimit)]
    [ProducesResponseType<SessionDto>(StatusCodes.Status201Created)]
    public async Task<ActionResult<SessionDto>> Register(RegisterRequest request, CancellationToken ct)
    {
        var issued = await auth.RegisterAsync(request, Request.Headers.UserAgent, ct);
        RefreshCookie.Append(Response, issued);
        return Created("/api/v1/auth/me", issued.Session);
    }

    [HttpPost("login"), AllowAnonymous, EnableRateLimiting(Policies.AuthRateLimit)]
    public async Task<ActionResult<SessionDto>> Login(LoginRequest request, CancellationToken ct)
    {
        var issued = await auth.LoginAsync(request, Request.Headers.UserAgent, ct);
        RefreshCookie.Append(Response, issued);
        return issued.Session;
    }

    [HttpPost("refresh"), AllowAnonymous, RequireTrustedClient, EnableRateLimiting(Policies.SessionRateLimit)]
    public async Task<ActionResult<SessionDto>> Refresh(CancellationToken ct)
    {
        var issued = await auth.RefreshAsync(Request.Cookies[RefreshCookie.Name], Request.Headers.UserAgent, ct);
        RefreshCookie.Append(Response, issued);
        return issued.Session;
    }

    [HttpPost("logout"), AllowAnonymous, RequireTrustedClient]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Logout(CancellationToken ct)
    {
        await auth.LogoutAsync(Request.Cookies[RefreshCookie.Name], ct);
        RefreshCookie.Delete(Response);
        return NoContent();
    }

    [HttpGet("me")]
    public Task<UserDto> Me(CancellationToken ct) => users.GetMeAsync(ct);
}

[Route("api/v1/users")]
public class UsersController(UserService users) : ApiController
{
    [HttpGet("me")]
    public Task<UserDto> Get(CancellationToken ct) => users.GetMeAsync(ct);

    [HttpPut("me")]
    public Task<UserDto> Update(UpdateProfileRequest request, CancellationToken ct) => users.UpdateMeAsync(request, ct);

    [HttpPost("me/password"), EnableRateLimiting(Policies.AuthRateLimit)]
    public async Task<ActionResult<SessionDto>> ChangePassword(ChangePasswordRequest request, CancellationToken ct)
    {
        var issued = await users.ChangePasswordAsync(request, Request.Headers.UserAgent, ct);
        RefreshCookie.Append(Response, issued);
        return issued.Session;
    }
}

[Route("api/v1/admin/users"), Authorize(Policies.AdminOnly)]
public class AdminUsersController(UserService users) : ApiController
{
    [HttpGet]
    public Task<PagedResult<AdminUserDto>> List([FromQuery] UserListQuery query, CancellationToken ct) =>
        users.ListAsync(query, ct);

    [HttpGet("{id:guid}")]
    public Task<AdminUserDto> Get(Guid id, CancellationToken ct) => users.GetAsync(id, ct);

    [HttpPut("{id:guid}/roles")]
    public Task<AdminUserDto> SetRoles(Guid id, SetRolesRequest request, CancellationToken ct) =>
        users.SetRolesAsync(id, request, ct);

    [HttpPut("{id:guid}/reviewer")]
    public Task<AdminUserDto> SetReviewer(Guid id, SetReviewerRequest request, CancellationToken ct) =>
        users.SetReviewerAsync(id, request, ct);

    [HttpPut("{id:guid}/status")]
    public Task<AdminUserDto> SetStatus(Guid id, SetStatusRequest request, CancellationToken ct) =>
        users.SetStatusAsync(id, request, ct);
}
