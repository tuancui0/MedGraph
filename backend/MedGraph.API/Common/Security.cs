using System.Diagnostics;
using System.Security.Claims;
using System.Threading.RateLimiting;
using MedGraph.Infrastructure.Security;
using MedGraph.Shared;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace MedGraph.API.Common;

public static class Policies
{
    public const string ContentAuthor = nameof(ContentAuthor);
    public const string MedicalReviewer = nameof(MedicalReviewer);
    public const string ReviewerOrAdmin = nameof(ReviewerOrAdmin);
    public const string AdminOnly = nameof(AdminOnly);
    public const string AuthRateLimit = "auth";
    public const string SessionRateLimit = "session";
}

public class HttpCurrentUser(IHttpContextAccessor accessor) : ICurrentUser
{
    private HttpContext? Context => accessor.HttpContext;
    private ClaimsPrincipal? Principal => Context?.User;

    public Guid? UserId =>
        Guid.TryParse(Principal?.FindFirstValue(JwtRegisteredClaimNames.Sub), out var id) ? id : null;

    public bool IsInRole(string role) => Principal?.IsInRole(role) ?? false;
    public bool IsMedicalReviewer => Principal?.HasClaim(MedGraphClaims.MedicalReviewer, "true") ?? false;
    public string? IpAddress => Context?.Connection.RemoteIpAddress?.ToString();
    public string TraceId => Activity.Current?.Id ?? Context?.TraceIdentifier ?? "system";
}

public static class SecuritySetup
{
    public static IServiceCollection AddMedGraphSecurity(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddHttpContextAccessor();
        services.AddScoped<ICurrentUser, HttpCurrentUser>();

        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer();
        services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
            .Configure<IOptions<JwtOptions>>((bearer, jwtOptions) =>
            {
                var jwt = jwtOptions.Value;
                bearer.MapInboundClaims = false;
                bearer.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidIssuer = jwt.Issuer,
                    ValidAudience = jwt.Audience,
                    IssuerSigningKey = jwt.Key(),
                    ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
                    NameClaimType = JwtRegisteredClaimNames.Sub,
                    RoleClaimType = MedGraphClaims.Role,
                    ClockSkew = TimeSpan.FromSeconds(30),
                };
            });

        var signedIn = new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build();
        services.AddAuthorizationBuilder()
            // Anything without an explicit [AllowAnonymous] needs a signed-in user.
            .SetFallbackPolicy(signedIn)
            .AddPolicy(Policies.ContentAuthor, p => p.RequireRole(Roles.Teacher, Roles.Admin))
            .AddPolicy(Policies.MedicalReviewer, p => p
                .RequireRole(Roles.Teacher, Roles.Admin)
                .RequireClaim(MedGraphClaims.MedicalReviewer, "true"))
            .AddPolicy(Policies.ReviewerOrAdmin, p => p.RequireAssertion(c =>
                c.User.IsInRole(Roles.Admin)
                || (c.User.IsInRole(Roles.Teacher) && c.User.HasClaim(MedGraphClaims.MedicalReviewer, "true"))))
            .AddPolicy(Policies.AdminOnly, p => p.RequireRole(Roles.Admin));

        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.OnRejected = (context, _) =>
            {
                if (context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retry))
                {
                    context.HttpContext.Response.Headers.RetryAfter = ((int)retry.TotalSeconds).ToString();
                }
                return ValueTask.CompletedTask;
            };
            // Both limits are per client address; a classroom behind one address shares them.
            PerClient(Policies.AuthRateLimit, "RateLimiting:AuthRequestsPerMinute", 20);
            PerClient(Policies.SessionRateLimit, "RateLimiting:SessionRequestsPerMinute", 300);

            void PerClient(string policy, string setting, int fallback) => options.AddPolicy(policy, context =>
            {
                var limit = context.RequestServices.GetRequiredService<IConfiguration>().GetValue(setting, fallback);
                return RateLimitPartition.GetFixedWindowLimiter(
                    context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                    _ => new FixedWindowRateLimiterOptions { PermitLimit = limit, Window = TimeSpan.FromMinutes(1) });
            });
        });

        return services;
    }
}

/// <summary>
/// Protects endpoints authenticated by the refresh cookie against cross-site requests: a custom header forces a
/// CORS preflight, and a browser-supplied Origin must be trusted.
/// </summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class RequireTrustedClientAttribute : Attribute, IAuthorizationFilter
{
    public const string Header = "X-MedGraph-Client";

    public void OnAuthorization(AuthorizationFilterContext context)
    {
        var request = context.HttpContext.Request;
        var trusted = context.HttpContext.RequestServices.GetRequiredService<IConfiguration>()
            .GetSection("Cors:AllowedOrigins").Get<string[]>() ?? [];
        var origin = request.Headers.Origin.ToString();
        var sameOrigin = $"{request.Scheme}://{request.Host}";

        var allowed = request.Headers[Header] == "web"
            && (origin.Length == 0
                || origin.Equals(sameOrigin, StringComparison.OrdinalIgnoreCase)
                || trusted.Contains(origin, StringComparer.OrdinalIgnoreCase));

        if (!allowed) throw new AppException(ErrorKind.Forbidden, "untrusted_client", "The request origin is not allowed.");
    }
}
