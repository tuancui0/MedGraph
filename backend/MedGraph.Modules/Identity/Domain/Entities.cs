using MedGraph.Shared;
using Microsoft.AspNetCore.Identity;

namespace MedGraph.Modules.Identity.Domain;

public class User : IdentityUser<Guid>, ITimestamped
{
    public User() => Id = Guid.CreateVersion7();

    public string DisplayName { get; set; } = "";
    public bool IsActive { get; set; } = true;

    /// <summary>Permission to approve medical content. Only meaningful for Teachers and Admins.</summary>
    public bool IsMedicalReviewer { get; set; }

    public DateTimeOffset? LastLoginAt { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}

public class Role : IdentityRole<Guid>, ITimestamped
{
    public Role() => Id = Guid.CreateVersion7();
    public Role(string name) : this() => Name = name;

    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}

/// <summary>One link in a rotating refresh-token chain. Only the hash of the token is stored.</summary>
public class RefreshToken : Entity
{
    public Guid UserId { get; set; }
    public required string TokenHash { get; set; }

    /// <summary>Shared by every token descended from one sign-in.</summary>
    public Guid FamilyId { get; set; }

    public DateTimeOffset ExpiresAt { get; set; }
    public DateTimeOffset? UsedAt { get; set; }
    public DateTimeOffset? RevokedAt { get; set; }
    public Guid? ReplacedById { get; set; }
    public string? UserAgent { get; set; }
}
