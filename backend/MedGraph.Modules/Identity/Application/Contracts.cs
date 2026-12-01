using FluentValidation;
using MedGraph.Modules.Identity.Domain;
using MedGraph.Shared;
using Microsoft.EntityFrameworkCore;

namespace MedGraph.Modules.Identity.Application;

public interface IIdentityDbContext
{
    DbSet<User> Users { get; }
    DbSet<RefreshToken> RefreshTokens { get; }
    Task<int> SaveChangesAsync(CancellationToken ct = default);

    /// <summary>Users that hold the role, as a composable query.</summary>
    IQueryable<User> UsersInRole(string roleName);

    Task<IReadOnlyDictionary<Guid, string[]>> GetRolesAsync(IReadOnlyCollection<Guid> userIds, CancellationToken ct);
}

public record AccessToken(string Value, DateTimeOffset ExpiresAt);

public interface ITokenService
{
    AccessToken CreateAccessToken(User user, IEnumerable<string> roles);
    string CreateRefreshToken();
    string HashRefreshToken(string token);
    TimeSpan RefreshTokenLifetime { get; }
}

public record RegisterRequest(string Email, string Password, string DisplayName);
public record LoginRequest(string Email, string Password);
public record UpdateProfileRequest(string DisplayName);
public record ChangePasswordRequest(string CurrentPassword, string NewPassword);
public record SetRolesRequest(IReadOnlyList<string> Roles);
public record SetReviewerRequest(bool IsMedicalReviewer);
public record SetStatusRequest(bool IsActive);

public record UserDto(Guid Id, string Email, string DisplayName, IReadOnlyList<string> Roles, bool IsMedicalReviewer);

public record AdminUserDto(Guid Id, string Email, string DisplayName, IReadOnlyList<string> Roles,
    bool IsMedicalReviewer, bool IsActive, DateTimeOffset CreatedAt, DateTimeOffset? LastLoginAt);

public record SessionDto(string AccessToken, DateTimeOffset ExpiresAt, UserDto User);

/// <summary>A session plus the refresh token that must travel only in a cookie.</summary>
public record IssuedSession(SessionDto Session, string RefreshToken, DateTimeOffset RefreshExpiresAt);

public class UserListQuery : PageQuery
{
    public string? Role { get; set; }
    public bool? IsActive { get; set; }
}

public class RegisterRequestValidator : AbstractValidator<RegisterRequest>
{
    public RegisterRequestValidator()
    {
        RuleFor(x => x.Email).NotEmpty().EmailAddress().MaximumLength(256);
        RuleFor(x => x.Password).NotEmpty().MaximumLength(128);
        RuleFor(x => x.DisplayName).NotEmpty().MaximumLength(100);
    }
}

public class LoginRequestValidator : AbstractValidator<LoginRequest>
{
    public LoginRequestValidator()
    {
        RuleFor(x => x.Email).NotEmpty().MaximumLength(256);
        RuleFor(x => x.Password).NotEmpty().MaximumLength(128);
    }
}

public class UpdateProfileRequestValidator : AbstractValidator<UpdateProfileRequest>
{
    public UpdateProfileRequestValidator() => RuleFor(x => x.DisplayName).NotEmpty().MaximumLength(100);
}

public class ChangePasswordRequestValidator : AbstractValidator<ChangePasswordRequest>
{
    public ChangePasswordRequestValidator()
    {
        RuleFor(x => x.CurrentPassword).NotEmpty().MaximumLength(128);
        RuleFor(x => x.NewPassword).NotEmpty().MaximumLength(128)
            .NotEqual(x => x.CurrentPassword).WithMessage("The new password must differ from the current one.");
    }
}

public class SetRolesRequestValidator : AbstractValidator<SetRolesRequest>
{
    public SetRolesRequestValidator()
    {
        RuleFor(x => x.Roles).NotEmpty();
        RuleForEach(x => x.Roles).Must(r => Roles.All.Contains(r))
            .WithMessage($"Role must be one of: {string.Join(", ", Roles.All)}.");
    }
}
