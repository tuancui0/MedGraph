using MedGraph.Modules.Administration.Contracts;
using MedGraph.Modules.Identity.Domain;
using MedGraph.Shared;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace MedGraph.Modules.Identity.Application;

public class AuthService(
    UserManager<User> users,
    IIdentityDbContext db,
    ITokenService tokens,
    ITransactionRunner transactions,
    IAuditWriter audit,
    TimeProvider clock)
{
    private static readonly User PasswordTimingUser = new();
    private static string? _timingHash;

    public async Task<IssuedSession> RegisterAsync(RegisterRequest request, string? userAgent, CancellationToken ct)
    {
        var email = request.Email.Trim();
        return await transactions.RunAsync(async token =>
        {
            var user = new User
            {
                Email = email,
                UserName = email,
                DisplayName = request.DisplayName.Trim(),
            };
            (await users.CreateAsync(user, request.Password)).ThrowIfFailed("password");
            (await users.AddToRoleAsync(user, Roles.Student)).ThrowIfFailed("role");
            return await IssueAsync(user, Guid.CreateVersion7(), userAgent, token);
        }, ct);
    }

    public async Task<IssuedSession> LoginAsync(LoginRequest request, string? userAgent, CancellationToken ct)
    {
        var user = await users.FindByEmailAsync(request.Email.Trim());
        if (user is null)
        {
            // Spend the same hashing time as for a real account so responses do not reveal which emails exist.
            _timingHash ??= users.PasswordHasher.HashPassword(PasswordTimingUser, Guid.NewGuid().ToString());
            users.PasswordHasher.VerifyHashedPassword(PasswordTimingUser, _timingHash, request.Password);
            throw InvalidCredentials();
        }

        if (await users.IsLockedOutAsync(user)) throw InvalidCredentials();

        if (!await users.CheckPasswordAsync(user, request.Password))
        {
            await CountFailedAttemptAsync(user.Id, ct);
            throw InvalidCredentials();
        }

        if (!user.IsActive) throw InvalidCredentials();

        // One statement, not a read-and-write of the account, so simultaneous sign-ins do not collide.
        var now = clock.GetUtcNow();
        await db.Users.Where(u => u.Id == user.Id).ExecuteUpdateAsync(s => s
            .SetProperty(u => u.AccessFailedCount, 0)
            .SetProperty(u => u.LastLoginAt, now)
            .SetProperty(u => u.UpdatedAt, now), ct);
        return await IssueAsync(user, Guid.CreateVersion7(), userAgent, ct);
    }

    public async Task<IssuedSession> RefreshAsync(string? refreshToken, string? userAgent, CancellationToken ct)
    {
        var current = await FindAsync(refreshToken, ct) ?? throw InvalidSession();
        var now = clock.GetUtcNow();

        if (current.UsedAt is not null || current.RevokedAt is not null)
        {
            await RevokeReusedFamilyAsync(current, ct);
            throw InvalidSession();
        }

        if (current.ExpiresAt <= now) throw InvalidSession();

        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == current.UserId, ct);
        if (user is null || !user.IsActive)
        {
            await RevokeFamilyAsync(current.FamilyId, ct);
            throw InvalidSession();
        }

        var issued = await transactions.RunAsync<IssuedSession?>(async token =>
        {
            // Claim the token atomically; a concurrent request with the same token claims nothing.
            var claimed = await db.RefreshTokens
                .Where(t => t.Id == current.Id && t.UsedAt == null && t.RevokedAt == null)
                .ExecuteUpdateAsync(s => s.SetProperty(t => t.UsedAt, now).SetProperty(t => t.UpdatedAt, now), token);
            if (claimed == 0) return null;

            var next = await IssueAsync(user, current.FamilyId, userAgent, token);
            var nextHash = tokens.HashRefreshToken(next.RefreshToken);
            var nextId = await db.RefreshTokens.Where(t => t.TokenHash == nextHash).Select(t => t.Id).SingleAsync(token);
            await db.RefreshTokens.Where(t => t.Id == current.Id)
                .ExecuteUpdateAsync(s => s.SetProperty(t => t.ReplacedById, nextId), token);
            return next;
        }, ct);

        if (issued is not null) return issued;

        await RevokeReusedFamilyAsync(current, ct);
        throw InvalidSession();
    }

    public async Task LogoutAsync(string? refreshToken, CancellationToken ct)
    {
        var current = await FindAsync(refreshToken, ct);
        if (current is not null) await RevokeFamilyAsync(current.FamilyId, ct);
    }

    internal async Task<IssuedSession> IssueAsync(User user, Guid familyId, string? userAgent, CancellationToken ct)
    {
        var roles = (await users.GetRolesAsync(user)).OrderBy(r => r).ToList();
        var access = tokens.CreateAccessToken(user, roles);
        var refresh = tokens.CreateRefreshToken();
        var expires = clock.GetUtcNow() + tokens.RefreshTokenLifetime;

        db.RefreshTokens.Add(new RefreshToken
        {
            UserId = user.Id,
            TokenHash = tokens.HashRefreshToken(refresh),
            FamilyId = familyId,
            ExpiresAt = expires,
            UserAgent = userAgent is { Length: > 300 } ? userAgent[..300] : userAgent,
        });
        await db.SaveChangesAsync(ct);

        var dto = new UserDto(user.Id, user.Email!, user.DisplayName, roles, user.IsMedicalReviewer);
        return new IssuedSession(new SessionDto(access.Value, access.ExpiresAt, dto), refresh, expires);
    }

    /// <summary>
    /// Counts in one database statement. Reading the count and writing it back would let parallel guesses
    /// overwrite each other and never reach the lockout limit.
    /// </summary>
    private Task<int> CountFailedAttemptAsync(Guid userId, CancellationToken ct)
    {
        var limit = users.Options.Lockout.MaxFailedAccessAttempts;
        DateTimeOffset? lockedUntil = clock.GetUtcNow() + users.Options.Lockout.DefaultLockoutTimeSpan;
        return db.Users.Where(u => u.Id == userId && u.LockoutEnabled).ExecuteUpdateAsync(s => s
            .SetProperty(u => u.LockoutEnd, u => u.AccessFailedCount + 1 >= limit ? lockedUntil : u.LockoutEnd)
            .SetProperty(u => u.AccessFailedCount, u => u.AccessFailedCount + 1 >= limit ? 0 : u.AccessFailedCount + 1), ct);
    }

    private async Task<RefreshToken?> FindAsync(string? refreshToken, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(refreshToken)) return null;
        var hash = tokens.HashRefreshToken(refreshToken);
        return await db.RefreshTokens.AsNoTracking().FirstOrDefaultAsync(t => t.TokenHash == hash, ct);
    }

    private async Task RevokeReusedFamilyAsync(RefreshToken reused, CancellationToken ct)
    {
        await RevokeFamilyAsync(reused.FamilyId, ct);
        audit.Record("auth.refresh_token_reuse", "user", reused.UserId);
        await db.SaveChangesAsync(ct);
    }

    private Task<int> RevokeFamilyAsync(Guid familyId, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        return db.RefreshTokens.Where(t => t.FamilyId == familyId && t.RevokedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.RevokedAt, now).SetProperty(t => t.UpdatedAt, now), ct);
    }

    private static AppException InvalidCredentials() =>
        new(ErrorKind.Unauthorized, "invalid_credentials", "The email or password is incorrect.");

    private static AppException InvalidSession() =>
        new(ErrorKind.Unauthorized, "invalid_session", "Your session has ended. Sign in again.");
}

internal static class IdentityResultExtensions
{
    public static void ThrowIfFailed(this IdentityResult result, string field)
    {
        if (result.Succeeded) return;

        if (result.Errors.Any(e => e.Code is "DuplicateEmail" or "DuplicateUserName"))
        {
            throw AppException.Conflict("email_in_use", "An account with this email already exists.");
        }

        if (result.Errors.Any(e => e.Code == "ConcurrencyFailure"))
        {
            throw new AppException(ErrorKind.Conflict, "concurrent_change", "The account changed at the same time. Try again.");
        }

        throw new AppException(ErrorKind.Validation, "validation_failed", "One or more fields are invalid.",
            new Dictionary<string, string[]> { [field] = result.Errors.Select(e => e.Description).ToArray() });
    }
}
