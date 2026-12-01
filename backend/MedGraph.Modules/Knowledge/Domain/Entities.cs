using MedGraph.Shared;

namespace MedGraph.Modules.Knowledge.Domain;

/// <summary>A configurable classification such as concept, organ or procedure.</summary>
public class KnowledgeType : Entity, IVersioned
{
    public string Code { get; set; } = "";
    public string NormalizedCode { get; set; } = "";
    public string Name { get; set; } = "";
    public string? Description { get; set; }
    public string ColorToken { get; set; } = "slate";
    public string Icon { get; set; } = "circle";
    public bool IsActive { get; set; } = true;
    public uint Version { get; set; }
}

/// <summary>The canonical identity of one concept. Its content lives in versions.</summary>
public class KnowledgeItem : Entity, IVersioned
{
    public Guid KnowledgeTypeId { get; set; }
    public string Slug { get; set; } = "";
    public string CanonicalName { get; set; } = "";
    public string NormalizedName { get; set; } = "";
    public Guid? CurrentPublishedVersionId { get; set; }
    public DateTimeOffset? ArchivedAt { get; set; }
    public Guid CreatedBy { get; set; }
    public uint Version { get; set; }
    public List<KnowledgeAlias> Aliases { get; set; } = [];
    public List<KnowledgeSpecialty> Specialties { get; set; } = [];

    public void EnsureNotArchived()
    {
        if (ArchivedAt is not null) throw AppException.Rule("knowledge_archived", "This concept has been archived.");
    }
}

public class KnowledgeAlias : Entity
{
    public Guid KnowledgeItemId { get; set; }
    public string Alias { get; set; } = "";
    public string NormalizedAlias { get; set; } = "";
}

public class KnowledgeSpecialty : Entity
{
    public Guid KnowledgeItemId { get; set; }
    public Guid SpecialtyId { get; set; }
    public bool IsPrimary { get; set; }
}

/// <summary>Site-wide choices about content; a single row, absent until first changed.</summary>
public class ContentSettings : Entity
{
    public static readonly Guid SingletonId = new("00000000-0000-0000-0000-000000000001");

    /// <summary>Whether signed-in users may read lessons that are still waiting for medical review.</summary>
    public bool ShowUnreviewed { get; set; }
}

public enum ReviewDecision { Claimed, ChangesRequested, Rejected, Approved, Published, Reopened, Retired }

/// <summary>Permanent record of a review step.</summary>
public class ContentReview : Entity
{
    /// <summary>Exactly one of the three targets is set.</summary>
    public Guid? KnowledgeVersionId { get; set; }
    public Guid? KnowledgeRelationId { get; set; }
    public Guid? QuizId { get; set; }
    public Guid ReviewerId { get; set; }
    public ReviewDecision Decision { get; set; }
    public string? Comment { get; set; }
}
