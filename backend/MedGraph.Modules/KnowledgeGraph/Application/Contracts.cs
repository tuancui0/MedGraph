using FluentValidation;
using MedGraph.Modules.KnowledgeGraph.Domain;
using MedGraph.Modules.References.Contracts;
using MedGraph.Shared;
using Microsoft.EntityFrameworkCore;

namespace MedGraph.Modules.KnowledgeGraph.Application;

public interface IKnowledgeGraphDbContext
{
    DbSet<RelationType> RelationTypes { get; }
    DbSet<KnowledgeRelation> KnowledgeRelations { get; }
    DbSet<RelationReference> RelationReferences { get; }
    Task<int> SaveChangesAsync(CancellationToken ct = default);
}

// ----- graph queries -----

public enum GraphDirection { Both, In, Out }

public class GraphFilterQuery
{
    public string[]? NodeTypes { get; set; }
    public string[]? RelationTypes { get; set; }

    /// <summary>Preview drafts. Honoured only for teachers and administrators.</summary>
    public bool IncludeUnpublished { get; set; }
}

public class GraphQuery : GraphFilterQuery
{
    public const int MaxNodes = 300;

    public Guid? RootId { get; set; }
    public Guid? SpecialtyId { get; set; }
    public int Depth { get; set; } = 1;
    public int Limit { get; set; } = 100;
}

public class NeighborQuery : GraphFilterQuery
{
    /// <summary>Bounded so that the ids still fit in a request line.</summary>
    public const int MaxExclude = 150;

    public GraphDirection Direction { get; set; } = GraphDirection.Both;
    public Guid[]? Exclude { get; set; }

    /// <summary>
    /// Skips this many candidates, for neighbourhoods with more shown concepts than <see cref="Exclude"/> can name.
    /// </summary>
    public int Offset { get; set; }

    public int Limit { get; set; } = 50;
}

public class GraphSearchQuery
{
    public string? Q { get; set; }
    public string[]? NodeTypes { get; set; }
    public Guid? SpecialtyId { get; set; }
    public bool IncludeUnpublished { get; set; }
    public int Limit { get; set; } = 10;
}

public class PathQuery
{
    public Guid From { get; set; }
    public Guid To { get; set; }
    public int MaxLength { get; set; } = 4;
    public string[]? RelationTypes { get; set; }
    public bool Directed { get; set; }
    public bool IncludeUnpublished { get; set; }
}

public record GraphNode(Guid Id, string Slug, string Label, string TypeCode, string Summary, int Degree,
    IReadOnlyList<Guid> SpecialtyIds, bool IsPublished);

public record GraphEdge(Guid Id, Guid SourceId, Guid TargetId, string TypeCode, string Label, bool Directed,
    Certainty Certainty, string? Context, RelationStatus Status);

public record GraphResponse(Guid? RootId, IReadOnlyList<GraphNode> Nodes, IReadOnlyList<GraphEdge> Edges,
    bool Truncated, int? TotalAvailable);

public record NodeRef(Guid Id, string Slug, string Label, string TypeCode);

public record RelatedConcept(Guid RelationId, string TypeCode, string Label, string Direction, Certainty Certainty,
    string? Context, NodeRef Node, IReadOnlyList<Citation> References);

public record GraphNodeDetail(GraphNode Node, IReadOnlyList<RelatedConcept> Related, bool RelatedTruncated,
    IReadOnlyList<Citation> References);

public record GraphPath(bool Found, int? Length, IReadOnlyList<GraphNode> Nodes, IReadOnlyList<GraphEdge> Edges,
    bool Truncated);

// ----- management -----

public record RelationTypeRequest(string Code, string Label, string InverseLabel, string? Description, bool IsSymmetric,
    Guid? CanonicalTypeId, string ColorToken, bool IsActive = true);

public record RelationTypeDto(Guid Id, string Code, string Label, string InverseLabel, string? Description,
    bool IsSymmetric, Guid? CanonicalTypeId, string ColorToken, bool IsActive, uint Version);

public record RelationRequest(Guid SourceItemId, Guid TargetItemId, Guid RelationTypeId, string? Context,
    Certainty Certainty, string? EvidenceNote, IReadOnlyList<CitationInput>? References, Guid? ReplacesRelationId);

public class RelationListQuery : PageQuery
{
    public Guid? ItemId { get; set; }
    public Guid? TypeId { get; set; }
    public RelationStatus? Status { get; set; }
}

public record RelationRow(Guid Id, NodeRef Source, NodeRef Target, Guid RelationTypeId, string TypeCode, string TypeLabel,
    Certainty Certainty, string? Context, RelationStatus Status, Guid CreatedBy, DateTimeOffset UpdatedAt);

public record RelationReview(string Decision, string? Comment, string ReviewerName, DateTimeOffset At);

public record RelationDto(RelationRow Relation, string? EvidenceNote, Guid? ReplacesRelationId, RelationRow? Replaces,
    IReadOnlyList<Citation> References, IReadOnlyList<RelationReview> Reviews, bool CanReview);

public record Versioned<T>(T Value, uint Version);

// ----- validators -----

public class GraphQueryValidator : AbstractValidator<GraphQuery>
{
    public GraphQueryValidator()
    {
        RuleFor(x => x.Depth).InclusiveBetween(1, 3);
        RuleFor(x => x.Limit).InclusiveBetween(2, GraphQuery.MaxNodes);
        RuleFor(x => x.RootId).Must((q, root) => root is not null || q.SpecialtyId is not null)
            .WithMessage("Provide rootId or specialtyId.");
    }
}

public class NeighborQueryValidator : AbstractValidator<NeighborQuery>
{
    public NeighborQueryValidator()
    {
        RuleFor(x => x.Limit).InclusiveBetween(1, 100);
        RuleFor(x => x.Direction).IsInEnum();
        RuleFor(x => x.Offset).InclusiveBetween(0, 100_000);
        RuleFor(x => x.Exclude).Must(e => e is null || e.Length <= NeighborQuery.MaxExclude)
            .WithMessage($"At most {NeighborQuery.MaxExclude} ids can be excluded.");
    }
}

public class GraphSearchQueryValidator : AbstractValidator<GraphSearchQuery>
{
    public GraphSearchQueryValidator()
    {
        RuleFor(x => x.Q).NotEmpty().MinimumLength(2).MaximumLength(200);
        RuleFor(x => x.Limit).InclusiveBetween(1, 25);
    }
}

public class PathQueryValidator : AbstractValidator<PathQuery>
{
    public PathQueryValidator()
    {
        RuleFor(x => x.From).NotEmpty();
        RuleFor(x => x.To).NotEmpty().NotEqual(x => x.From).WithMessage("Choose two different concepts.");
        RuleFor(x => x.MaxLength).InclusiveBetween(1, 6);
    }
}

public class RelationTypeRequestValidator : AbstractValidator<RelationTypeRequest>
{
    public RelationTypeRequestValidator()
    {
        RuleFor(x => x.Code).NotEmpty().Matches("^[A-Z][A-Z0-9_]{1,39}$")
            .WithMessage("Use capital letters, digits and underscores.");
        RuleFor(x => x.Label).NotEmpty().MaximumLength(80);
        RuleFor(x => x.InverseLabel).NotEmpty().MaximumLength(80);
        RuleFor(x => x.Description).MaximumLength(500);
        RuleFor(x => x.ColorToken).NotEmpty().MaximumLength(40);
    }
}

public class RelationRequestValidator : AbstractValidator<RelationRequest>
{
    public RelationRequestValidator()
    {
        RuleFor(x => x.SourceItemId).NotEmpty();
        RuleFor(x => x.TargetItemId).NotEmpty().NotEqual(x => x.SourceItemId)
            .WithMessage("A concept cannot be related to itself.");
        RuleFor(x => x.RelationTypeId).NotEmpty();
        RuleFor(x => x.Context).MaximumLength(500);
        RuleFor(x => x.Certainty).IsInEnum();
        RuleFor(x => x.EvidenceNote).MaximumLength(2000);
        RuleFor(x => x.References).Must(r => r is null || r.Count <= 50).WithMessage("At most 50 citations.");
        RuleForEach(x => x.References).NotNull().ChildRules(citation =>
        {
            citation.RuleFor(c => c.ReferenceId).NotEmpty();
            citation.RuleFor(c => c.Locator).MaximumLength(200);
            citation.RuleFor(c => c.Note).MaximumLength(1000);
        });
    }
}
