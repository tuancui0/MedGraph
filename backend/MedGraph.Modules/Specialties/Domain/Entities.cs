using MedGraph.Shared;

namespace MedGraph.Modules.Specialties.Domain;

/// <summary>Common shape of the four taxonomy levels.</summary>
public abstract class TaxonomyNode : Entity, ISoftDeletable, IVersioned
{
    public string Name { get; set; } = "";
    public string NormalizedName { get; set; } = "";
    public string Slug { get; set; } = "";
    public string? Description { get; set; }
    public int SortOrder { get; set; }
    public DateTimeOffset? DeletedAt { get; set; }
    public uint Version { get; set; }
}

public class Specialty : TaxonomyNode
{
    public string? ColorToken { get; set; }
    public string? Icon { get; set; }
}

public class Subject : TaxonomyNode
{
    public Guid SpecialtyId { get; set; }
}

public class Chapter : TaxonomyNode
{
    public Guid SubjectId { get; set; }
}

public class Topic : TaxonomyNode
{
    public Guid ChapterId { get; set; }
}

/// <summary>Places a concept in a topic; the order forms the study sequence.</summary>
public class TopicKnowledgeItem : Entity
{
    public Guid TopicId { get; set; }
    public Guid KnowledgeItemId { get; set; }
    public int SortOrder { get; set; }
}
