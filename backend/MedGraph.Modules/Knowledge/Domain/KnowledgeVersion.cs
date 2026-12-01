using MedGraph.Shared;

namespace MedGraph.Modules.Knowledge.Domain;

public enum VersionStatus { Draft, Submitted, UnderReview, Approved, Published, Rejected, Superseded }

public enum ContentOrigin { Human, Import, Ai }

/// <summary>
/// One revision of a concept's content and the state machine that governs it:
/// Draft → Submitted → UnderReview → Approved → Published → Superseded.
/// Status changes only through the methods here.
/// </summary>
public class KnowledgeVersion : Entity, IVersioned
{
    public Guid KnowledgeItemId { get; set; }
    public int VersionNumber { get; set; }
    public VersionStatus Status { get; private set; } = VersionStatus.Draft;

    public string Title { get; set; } = "";
    public string Summary { get; set; } = "";
    public string Content { get; set; } = "{}";
    public int ContentSchemaVersion { get; set; } = 1;
    public string? ChangeNote { get; set; }
    public ContentOrigin Origin { get; set; } = ContentOrigin.Human;

    public string SearchTitle { get; set; } = "";
    public string SearchSummary { get; set; } = "";
    public string SearchBody { get; set; } = "";

    public Guid CreatedBy { get; set; }

    /// <summary>Everyone who wrote or edited this version. None of them may approve it.</summary>
    public List<Guid> ContributorIds { get; set; } = [];

    public DateTimeOffset? SubmittedAt { get; private set; }
    public Guid? ApprovedBy { get; private set; }
    public DateTimeOffset? ApprovedAt { get; private set; }
    public Guid? PublishedBy { get; private set; }
    public DateTimeOffset? PublishedAt { get; private set; }
    public DateTimeOffset? ReviewDueAt { get; private set; }
    public uint Version { get; set; }

    public static KnowledgeVersion NewDraft(Guid itemId, int number, Guid author) => new()
    {
        KnowledgeItemId = itemId,
        VersionNumber = number,
        CreatedBy = author,
        ContributorIds = [author],
    };

    public void EnsureEditable() => Require(VersionStatus.Draft, "edited");

    public void AddContributor(Guid userId)
    {
        EnsureEditable();
        if (!ContributorIds.Contains(userId)) ContributorIds = [.. ContributorIds, userId];
    }

    public void Submit(DateTimeOffset now)
    {
        Require(VersionStatus.Draft, "submitted");
        Status = VersionStatus.Submitted;
        SubmittedAt = now;
    }

    public void Withdraw()
    {
        Require(VersionStatus.Submitted, "withdrawn");
        Status = VersionStatus.Draft;
        SubmittedAt = null;
    }

    public void Claim(Guid reviewer)
    {
        Require(VersionStatus.Submitted, "claimed for review");
        EnsureIndependent(reviewer);
        Status = VersionStatus.UnderReview;
    }

    public void RequestChanges(Guid reviewer)
    {
        Require(VersionStatus.UnderReview, "returned for changes");
        EnsureIndependent(reviewer);
        Status = VersionStatus.Draft;
        SubmittedAt = null;
    }

    public void Reject(Guid reviewer)
    {
        Require(VersionStatus.UnderReview, "rejected");
        EnsureIndependent(reviewer);
        Status = VersionStatus.Rejected;
    }

    public void Approve(Guid reviewer, DateTimeOffset now)
    {
        Require(VersionStatus.UnderReview, "approved");
        EnsureIndependent(reviewer);
        Status = VersionStatus.Approved;
        ApprovedBy = reviewer;
        ApprovedAt = now;
    }

    public void Reopen()
    {
        Require(VersionStatus.Approved, "reopened");
        Status = VersionStatus.Draft;
        SubmittedAt = null;
        ApprovedBy = null;
        ApprovedAt = null;
    }

    public void EnsurePublishable() => Require(VersionStatus.Approved, "published");

    public void Publish(Guid publisher, DateTimeOffset now, DateTimeOffset? reviewDueAt)
    {
        EnsurePublishable();
        if (reviewDueAt is { } due && due <= now)
        {
            throw AppException.Invalid("reviewDueAt", "The next review date must be in the future.");
        }
        Status = VersionStatus.Published;
        PublishedBy = publisher;
        PublishedAt = now;
        ReviewDueAt = reviewDueAt?.ToUniversalTime();
    }

    public void Supersede()
    {
        Require(VersionStatus.Published, "superseded");
        Status = VersionStatus.Superseded;
    }

    private void Require(VersionStatus expected, string action)
    {
        if (Status != expected)
        {
            throw AppException.Conflict("invalid_state_transition",
                $"A version in status {Status} cannot be {action}.");
        }
    }

    private void EnsureIndependent(Guid reviewer)
    {
        if (ContributorIds.Contains(reviewer))
        {
            throw AppException.Rule("self_approval_forbidden", "You cannot review content you wrote or edited.");
        }
    }
}
