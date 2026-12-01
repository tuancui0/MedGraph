using MedGraph.Shared;

namespace MedGraph.Modules.KnowledgeGraph.Domain;

public class RelationType : Entity, IVersioned
{
    public string Code { get; set; } = "";
    public string Label { get; set; } = "";
    public string InverseLabel { get; set; } = "";
    public string? Description { get; set; }
    public bool IsSymmetric { get; set; }

    /// <summary>When set, relations of this type are stored as the canonical type with their ends swapped.</summary>
    public Guid? CanonicalTypeId { get; set; }

    public string ColorToken { get; set; } = "slate";
    public bool IsActive { get; set; } = true;
    public uint Version { get; set; }
}

public enum RelationStatus { Draft, Submitted, UnderReview, Approved, Published, Rejected, Retired }

public enum Certainty { Established, ContextDependent, Uncertain }

/// <summary>A reviewed statement connecting two concepts. Immutable once published.</summary>
public class KnowledgeRelation : Entity, IVersioned
{
    public Guid SourceItemId { get; set; }
    public Guid TargetItemId { get; set; }
    public Guid RelationTypeId { get; set; }
    public string? Context { get; set; }

    /// <summary>Normalised context, part of the uniqueness rule.</summary>
    public string ContextKey { get; set; } = "";

    public Certainty Certainty { get; set; }
    public string? EvidenceNote { get; set; }
    public RelationStatus Status { get; private set; } = RelationStatus.Draft;
    public Guid CreatedBy { get; set; }
    public List<Guid> ContributorIds { get; set; } = [];
    public DateTimeOffset? SubmittedAt { get; private set; }
    public Guid? ApprovedBy { get; private set; }
    public DateTimeOffset? ApprovedAt { get; private set; }
    public DateTimeOffset? PublishedAt { get; private set; }
    public Guid? ReplacesRelationId { get; set; }
    public uint Version { get; set; }

    public void EnsureEditable() => Require(RelationStatus.Draft, "edited");

    public void AddContributor(Guid userId)
    {
        EnsureEditable();
        if (!ContributorIds.Contains(userId)) ContributorIds = [.. ContributorIds, userId];
    }

    public void Submit(DateTimeOffset now)
    {
        Require(RelationStatus.Draft, "submitted");
        Status = RelationStatus.Submitted;
        SubmittedAt = now;
    }

    public void Withdraw()
    {
        Require(RelationStatus.Submitted, "withdrawn");
        BackToDraft();
    }

    public void Claim(Guid reviewer) => Review(reviewer, RelationStatus.Submitted, "claimed", RelationStatus.UnderReview);

    public void RequestChanges(Guid reviewer)
    {
        Review(reviewer, RelationStatus.UnderReview, "returned for changes", RelationStatus.Draft);
        SubmittedAt = null;
    }

    public void Reject(Guid reviewer) => Review(reviewer, RelationStatus.UnderReview, "rejected", RelationStatus.Rejected);

    public void Approve(Guid reviewer, DateTimeOffset now)
    {
        Review(reviewer, RelationStatus.UnderReview, "approved", RelationStatus.Approved);
        ApprovedBy = reviewer;
        ApprovedAt = now;
    }

    public void Reopen()
    {
        Require(RelationStatus.Approved, "reopened");
        BackToDraft();
    }

    public void EnsurePublishable() => Require(RelationStatus.Approved, "published");

    public void Publish(DateTimeOffset now)
    {
        EnsurePublishable();
        Status = RelationStatus.Published;
        PublishedAt = now;
    }

    public void Retire()
    {
        Require(RelationStatus.Published, "retired");
        Status = RelationStatus.Retired;
    }

    private void BackToDraft()
    {
        Status = RelationStatus.Draft;
        SubmittedAt = null;
        ApprovedBy = null;
        ApprovedAt = null;
    }

    private void Review(Guid reviewer, RelationStatus from, string action, RelationStatus to)
    {
        Require(from, action);
        ReviewRules.EnsureIndependent(ContributorIds, reviewer);
        Status = to;
    }

    private void Require(RelationStatus expected, string action) =>
        ReviewRules.RequireStatus(Status, expected, "relationship", action);
}

public class RelationReference : Entity
{
    public Guid KnowledgeRelationId { get; set; }
    public Guid ReferenceSourceId { get; set; }
    public string? Locator { get; set; }
    public string? Note { get; set; }
}
