using MedGraph.Modules.Knowledge.Domain;
using MedGraph.Shared;

namespace MedGraph.UnitTests;

public class KnowledgeVersionTests
{
    private static readonly DateTimeOffset Now = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
    private readonly Guid _author = Guid.NewGuid();
    private readonly Guid _reviewer = Guid.NewGuid();

    private KnowledgeVersion In(VersionStatus status)
    {
        var version = KnowledgeVersion.NewDraft(Guid.NewGuid(), 1, _author);
        if (status == VersionStatus.Draft) return version;
        version.Submit(Now);
        if (status == VersionStatus.Submitted) return version;
        version.Claim(_reviewer);
        if (status == VersionStatus.UnderReview) return version;
        if (status == VersionStatus.Rejected) { version.Reject(_reviewer); return version; }
        version.Approve(_reviewer, Now);
        if (status == VersionStatus.Approved) return version;
        version.Publish(_reviewer, Now, null);
        if (status == VersionStatus.Superseded) version.Supersede();
        return version;
    }

    public static TheoryData<string, VersionStatus> AllowedFrom => new()
    {
        { "submit", VersionStatus.Draft },
        { "withdraw", VersionStatus.Submitted },
        { "claim", VersionStatus.Submitted },
        { "changes", VersionStatus.UnderReview },
        { "reject", VersionStatus.UnderReview },
        { "approve", VersionStatus.UnderReview },
        { "reopen", VersionStatus.Approved },
        { "publish", VersionStatus.Approved },
        { "supersede", VersionStatus.Published },
        { "edit", VersionStatus.Draft },
    };

    [Theory, MemberData(nameof(AllowedFrom))]
    public void Each_action_is_allowed_from_exactly_one_status(string action, VersionStatus allowed)
    {
        foreach (var status in Enum.GetValues<VersionStatus>())
        {
            var version = In(status);
            Action act = action switch
            {
                "submit" => () => version.Submit(Now),
                "withdraw" => version.Withdraw,
                "claim" => () => version.Claim(_reviewer),
                "changes" => () => version.RequestChanges(_reviewer),
                "reject" => () => version.Reject(_reviewer),
                "approve" => () => version.Approve(_reviewer, Now),
                "reopen" => version.Reopen,
                "publish" => () => version.Publish(_reviewer, Now, null),
                "supersede" => version.Supersede,
                _ => version.EnsureEditable,
            };

            if (status == allowed) act();
            else Assert.Equal("invalid_state_transition", Assert.Throws<AppException>(act).Code);
        }
    }

    [Fact]
    public void Contributors_cannot_review_their_own_work()
    {
        var editor = Guid.NewGuid();
        var version = In(VersionStatus.Draft);
        version.AddContributor(editor);
        version.Submit(Now);

        foreach (var contributor in new[] { _author, editor })
        {
            Assert.Equal("self_approval_forbidden", Assert.Throws<AppException>(() => version.Claim(contributor)).Code);
        }

        version.Claim(_reviewer);
        Assert.Throws<AppException>(() => version.Approve(editor, Now));
        Assert.Throws<AppException>(() => version.Reject(_author));
        Assert.Throws<AppException>(() => version.RequestChanges(_author));
        Assert.Equal(VersionStatus.UnderReview, version.Status);
    }

    [Fact]
    public void Reopening_voids_the_approval()
    {
        var version = In(VersionStatus.Approved);

        version.Reopen();

        Assert.Null(version.ApprovedBy);
        Assert.Null(version.ApprovedAt);
        Assert.Equal(VersionStatus.Draft, version.Status);
    }

    [Fact]
    public void The_next_review_date_must_be_in_the_future()
    {
        var version = In(VersionStatus.Approved);

        Assert.Throws<AppException>(() => version.Publish(_reviewer, Now, Now.AddDays(-1)));
        Assert.Equal(VersionStatus.Approved, version.Status);
    }
}
