using System.Data;
using MedGraph.Modules.Administration.Contracts;
using MedGraph.Modules.Identity.Contracts;
using MedGraph.Modules.Identity.Domain;
using MedGraph.Shared;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace MedGraph.Modules.Identity.Application;

public class UserService(
    UserManager<User> users,
    IIdentityDbContext db,
    AuthService auth,
    ITransactionRunner transactions,
    IAuditWriter audit,
    ICurrentUser currentUser,
    TimeProvider clock) : IUserDirectory
{
    public async Task<UserDto> GetMeAsync(CancellationToken ct)
    {
        var user = await RequireActiveSelfAsync(ct);
        return ToDto(user, await users.GetRolesAsync(user));
    }

    public async Task<UserDto> UpdateMeAsync(UpdateProfileRequest request, CancellationToken ct)
    {
        var user = await RequireActiveSelfAsync(ct);
        user.DisplayName = request.DisplayName.Trim();
        (await users.UpdateAsync(user)).ThrowIfFailed("displayName");
        return ToDto(user, await users.GetRolesAsync(user));
    }

    /// <summary>Changes the password, ends every other session and returns a fresh one.</summary>
    public async Task<IssuedSession> ChangePasswordAsync(ChangePasswordRequest request, string? userAgent, CancellationToken ct)
    {
        var user = await RequireActiveSelfAsync(ct);
        return await transactions.RunAsync(async token =>
        {
            var result = await users.ChangePasswordAsync(user, request.CurrentPassword, request.NewPassword);
            if (result.Errors.Any(e => e.Code == "PasswordMismatch"))
            {
                throw AppException.Invalid("currentPassword", "The current password is incorrect.");
            }
            result.ThrowIfFailed("newPassword");
            await RevokeSessionsAsync(user.Id, token);
            audit.Record("user.password_changed", "user", user.Id);
            return await auth.IssueAsync(user, Guid.CreateVersion7(), userAgent, token);
        }, ct);
    }

    public async Task<PagedResult<AdminUserDto>> ListAsync(UserListQuery query, CancellationToken ct)
    {
        var source = query.Role is null ? db.Users : db.UsersInRole(query.Role);
        if (query.IsActive is { } active) source = source.Where(u => u.IsActive == active);
        if (!string.IsNullOrWhiteSpace(query.Q))
        {
            var term = query.Q.Trim().ToUpperInvariant();
            source = source.Where(u => u.NormalizedEmail!.Contains(term) || u.DisplayName.ToUpper().Contains(term));
        }

        var (field, descending) = query.ParseSort("displayName", "displayName", "email", "createdAt");
        source = field switch
        {
            "email" => descending ? source.OrderByDescending(u => u.NormalizedEmail) : source.OrderBy(u => u.NormalizedEmail),
            "createdAt" => descending ? source.OrderByDescending(u => u.CreatedAt) : source.OrderBy(u => u.CreatedAt),
            _ => descending ? source.OrderByDescending(u => u.DisplayName) : source.OrderBy(u => u.DisplayName),
        };

        var total = await source.CountAsync(ct);
        var page = await ((IOrderedQueryable<User>)source).ThenBy(u => u.Id)
            .Skip(query.Skip).Take(query.PageSize).AsNoTracking().ToListAsync(ct);
        var roles = await db.GetRolesAsync(page.Select(u => u.Id).ToList(), ct);
        return new PagedResult<AdminUserDto>(
            page.Select(u => ToAdminDto(u, roles.GetValueOrDefault(u.Id, []))).ToList(),
            query.Page, query.PageSize, total);
    }

    public async Task<AdminUserDto> GetAsync(Guid id, CancellationToken ct)
    {
        var user = await FindAsync(id, ct);
        return ToAdminDto(user, await users.GetRolesAsync(user));
    }

    public Task<AdminUserDto> SetRolesAsync(Guid id, SetRolesRequest request, CancellationToken ct) =>
        // Serializable so two admins cannot demote each other at once and leave no administrator.
        transactions.RunAsync(async token =>
        {
            var user = await FindAsync(id, token);
            var before = await users.GetRolesAsync(user);
            var after = request.Roles.Distinct().OrderBy(r => r).ToList();

            if (before.Contains(Roles.Admin) && !after.Contains(Roles.Admin))
            {
                await EnsureAnotherActiveAdminAsync(user.Id, token);
            }

            var removed = before.Except(after).ToList();
            var added = after.Except(before).ToList();
            if (removed.Count > 0) (await users.RemoveFromRolesAsync(user, removed)).ThrowIfFailed("roles");
            if (added.Count > 0) (await users.AddToRolesAsync(user, added)).ThrowIfFailed("roles");

            if (!after.Contains(Roles.Teacher) && !after.Contains(Roles.Admin)) user.IsMedicalReviewer = false;
            user.UpdatedAt = clock.GetUtcNow();
            (await users.UpdateAsync(user)).ThrowIfFailed("roles");

            await RevokeSessionsAsync(user.Id, token);
            audit.Record("user.roles_changed", "user", user.Id, new { before, after });
            await db.SaveChangesAsync(token);
            return ToAdminDto(user, after);
        }, ct, IsolationLevel.Serializable);

    public Task<AdminUserDto> SetReviewerAsync(Guid id, SetReviewerRequest request, CancellationToken ct) =>
        transactions.RunAsync(async token =>
        {
            var user = await FindAsync(id, token);
            var roles = await users.GetRolesAsync(user);
            if (request.IsMedicalReviewer && !roles.Contains(Roles.Teacher) && !roles.Contains(Roles.Admin))
            {
                throw AppException.Rule("reviewer_requires_author_role",
                    "Only a Teacher or Administrator can be a medical reviewer.");
            }

            user.IsMedicalReviewer = request.IsMedicalReviewer;
            (await users.UpdateAsync(user)).ThrowIfFailed("isMedicalReviewer");
            await RevokeSessionsAsync(user.Id, token);
            audit.Record("user.reviewer_changed", "user", user.Id, new { request.IsMedicalReviewer });
            await db.SaveChangesAsync(token);
            return ToAdminDto(user, roles);
        }, ct);

    public Task<AdminUserDto> SetStatusAsync(Guid id, SetStatusRequest request, CancellationToken ct)
    {
        if (id == currentUser.RequireUserId())
        {
            throw AppException.Rule("cannot_change_own_status", "You cannot change the status of your own account.");
        }

        return transactions.RunAsync(async token =>
        {
            var user = await FindAsync(id, token);
            var roles = await users.GetRolesAsync(user);
            if (!request.IsActive && roles.Contains(Roles.Admin)) await EnsureAnotherActiveAdminAsync(user.Id, token);

            user.IsActive = request.IsActive;
            (await users.UpdateAsync(user)).ThrowIfFailed("isActive");
            if (!request.IsActive) await RevokeSessionsAsync(user.Id, token);
            audit.Record("user.status_changed", "user", user.Id, new { request.IsActive });
            await db.SaveChangesAsync(token);
            return ToAdminDto(user, roles);
        }, ct, IsolationLevel.Serializable);
    }

    public async Task<IReadOnlyDictionary<Guid, string>> GetDisplayNamesAsync(IEnumerable<Guid> userIds, CancellationToken ct)
    {
        var ids = userIds.Distinct().ToList();
        return await db.Users.Where(u => ids.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.DisplayName, ct);
    }

    private async Task EnsureAnotherActiveAdminAsync(Guid excluding, CancellationToken ct)
    {
        if (!await db.UsersInRole(Roles.Admin).AnyAsync(u => u.IsActive && u.Id != excluding, ct))
        {
            throw AppException.Rule("last_administrator", "At least one active administrator is required.");
        }
    }

    private Task<int> RevokeSessionsAsync(Guid userId, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        return db.RefreshTokens.Where(t => t.UserId == userId && t.RevokedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.RevokedAt, now).SetProperty(t => t.UpdatedAt, now), ct);
    }

    private async Task<User> RequireActiveSelfAsync(CancellationToken ct)
    {
        var id = currentUser.RequireUserId();
        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == id, ct);
        return user is { IsActive: true }
            ? user
            : throw new AppException(ErrorKind.Unauthorized, "invalid_session", "Your session has ended. Sign in again.");
    }

    private async Task<User> FindAsync(Guid id, CancellationToken ct) =>
        await db.Users.FirstOrDefaultAsync(u => u.Id == id, ct) ?? throw AppException.NotFound("User");

    private static UserDto ToDto(User u, IEnumerable<string> roles) =>
        new(u.Id, u.Email!, u.DisplayName, roles.OrderBy(r => r).ToList(), u.IsMedicalReviewer);

    private static AdminUserDto ToAdminDto(User u, IEnumerable<string> roles) =>
        new(u.Id, u.Email!, u.DisplayName, roles.OrderBy(r => r).ToList(), u.IsMedicalReviewer,
            u.IsActive, u.CreatedAt, u.LastLoginAt);
}
