using MedGraph.Shared;

namespace MedGraph.Modules.References.Domain;

public enum ReferenceType { Book, JournalArticle, Guideline, Website, Other }

/// <summary>Whether the source's terms allow its text to be processed by AI features.</summary>
public enum AiUsePermission { Unknown, Permitted, Prohibited }

public class ReferenceSource : Entity, ISoftDeletable, IVersioned
{
    public ReferenceType Type { get; set; }
    public string Title { get; set; } = "";
    public string NormalizedTitle { get; set; } = "";
    public List<string> Authors { get; set; } = [];
    public string? ContainerTitle { get; set; }
    public string? Publisher { get; set; }
    public int? PublicationYear { get; set; }
    public string? Edition { get; set; }
    public string? Volume { get; set; }
    public string? Issue { get; set; }
    public string? Pages { get; set; }
    public string? Doi { get; set; }
    public string? NormalizedDoi { get; set; }
    public string? Isbn { get; set; }
    public string? Url { get; set; }
    public DateOnly? AccessedOn { get; set; }
    public string? LicenseName { get; set; }
    public string? LicenseUrl { get; set; }
    public string? UsageNotes { get; set; }
    public AiUsePermission AiUse { get; set; }
    public Guid CreatedBy { get; set; }
    public Guid? VerifiedBy { get; set; }
    public DateTimeOffset? VerifiedAt { get; set; }
    public DateTimeOffset? DeletedAt { get; set; }
    public uint Version { get; set; }
}

/// <summary>Cites a source from one version of a knowledge item.</summary>
public class KnowledgeReference : Entity
{
    public Guid KnowledgeVersionId { get; set; }
    public Guid ReferenceSourceId { get; set; }

    /// <summary>Where in the source, for example a chapter or page range.</summary>
    public string? Locator { get; set; }

    public string? Note { get; set; }
    public int SortOrder { get; set; }
}
