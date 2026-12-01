namespace MedGraph.Shared;

/// <summary>Entities whose creation and update times are maintained when saved.</summary>
public interface ITimestamped
{
    DateTimeOffset CreatedAt { get; set; }
    DateTimeOffset UpdatedAt { get; set; }
}

public abstract class Entity : ITimestamped
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}

/// <summary>Rows that are hidden instead of removed.</summary>
public interface ISoftDeletable
{
    DateTimeOffset? DeletedAt { get; set; }
}

/// <summary>Aggregates protected by optimistic concurrency. Mapped to the PostgreSQL xmin column.</summary>
public interface IVersioned
{
    uint Version { get; set; }
    DateTimeOffset UpdatedAt { get; set; }
}

public static class Roles
{
    public const string Student = "Student";
    public const string Teacher = "Teacher";
    public const string Admin = "Admin";
    public static readonly IReadOnlyList<string> All = [Student, Teacher, Admin];
}
