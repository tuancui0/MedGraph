using FluentValidation;
using MedGraph.Modules.Administration.Contracts;
using MedGraph.Modules.Knowledge.Contracts;
using MedGraph.Modules.Specialties.Contracts;
using MedGraph.Modules.Specialties.Domain;
using MedGraph.Shared;
using Microsoft.EntityFrameworkCore;

namespace MedGraph.Modules.Specialties.Application;

public record SetTopicKnowledgeRequest(IReadOnlyList<Guid> KnowledgeItemIds);

public record TopicLesson(Guid Id, string Slug, string Title, string Summary);

public record TopicEntry(Guid Id, string Name, bool IsPublished);

/// <summary><c>Entries</c> is the full ordered list including unpublished concepts, shown to authors only.</summary>
public record TopicDetail(TopicDto Topic, IReadOnlyList<TopicLesson> Lessons, IReadOnlyList<TopicEntry>? Entries);

public class SetTopicKnowledgeRequestValidator : AbstractValidator<SetTopicKnowledgeRequest>
{
    public SetTopicKnowledgeRequestValidator()
    {
        RuleFor(x => x.KnowledgeItemIds).NotNull()
            .Must(ids => ids is null || ids.Count <= 200).WithMessage("A topic holds at most 200 lessons.")
            .Must(ids => ids is null || ids.Distinct().Count() == ids.Count).WithMessage("Ids must not repeat.");
    }
}

public class TopicContents(ISpecialtiesDbContext db) : ITopicContents
{
    public async Task<IReadOnlyList<Guid>> GetKnowledgeIdsAsync(Guid topicId, CancellationToken ct) =>
        await db.TopicKnowledgeItems
            .Where(x => x.TopicId == topicId && db.Topics.Any(t => t.Id == topicId))
            .OrderBy(x => x.SortOrder).Select(x => x.KnowledgeItemId).ToListAsync(ct);
}

public class TaxonomyOutline(ISpecialtiesDbContext db) : ITaxonomyOutline
{
    public async Task<IReadOnlyList<TopicOutline>> TopicsAsync(CancellationToken ct)
    {
        var topics = await (
            from topic in db.Topics
            join chapter in db.Chapters on topic.ChapterId equals chapter.Id
            join subject in db.Subjects on chapter.SubjectId equals subject.Id
            join specialty in db.Specialties on subject.SpecialtyId equals specialty.Id
            orderby specialty.SortOrder, subject.SortOrder, chapter.SortOrder, topic.SortOrder
            select new
            {
                SpecialtyId = specialty.Id, SpecialtyName = specialty.Name, ChapterName = chapter.Name,
                TopicId = topic.Id, TopicName = topic.Name,
            }).ToListAsync(ct);
        var links = (await db.TopicKnowledgeItems.OrderBy(x => x.SortOrder).ToListAsync(ct))
            .ToLookup(x => x.TopicId, x => x.KnowledgeItemId);
        return topics.Select(t => new TopicOutline(t.SpecialtyId, t.SpecialtyName, t.ChapterName, t.TopicId, t.TopicName,
            links[t.TopicId].ToList())).ToList();
    }

    public Task<bool> TopicExistsAsync(Guid topicId, CancellationToken ct) => db.Topics.AnyAsync(t => t.Id == topicId, ct);
}

public class TopicLessonService(
    ISpecialtiesDbContext db,
    ITopicContents contents,
    IKnowledgeLookup knowledge,
    IAuditWriter audit,
    ICurrentUser user,
    TimeProvider clock)
{
    public async Task<Versioned<TopicDetail>> GetAsync(Guid topicId, CancellationToken ct)
    {
        var topic = await db.Topics.AsNoTracking().FirstOrDefaultAsync(t => t.Id == topicId, ct)
            ?? throw AppException.NotFound("Topic");
        var ids = await contents.GetKnowledgeIdsAsync(topicId, ct);
        var found = await knowledge.FindAsync(ids, ct);
        var ordered = ids.Where(found.ContainsKey).Select(id => found[id]).ToList();

        var detail = new TopicDetail(
            new TopicDto(topic.Id, topic.ChapterId, topic.Name, topic.Slug, topic.Description, topic.SortOrder),
            ordered.Where(k => k.IsPublished).Select(k => new TopicLesson(k.Id, k.Slug, k.Title!, k.Summary!)).ToList(),
            user.IsAuthor() ? ordered.Select(k => new TopicEntry(k.Id, k.Name, k.IsPublished)).ToList() : null);
        return new(detail, topic.Version);
    }

    public async Task<Versioned<TopicDetail>> SetAsync(Guid topicId, SetTopicKnowledgeRequest request, uint version,
        CancellationToken ct)
    {
        var topic = await db.Topics.FirstOrDefaultAsync(t => t.Id == topicId, ct) ?? throw AppException.NotFound("Topic");
        Concurrency.Ensure(topic, version);
        if ((await knowledge.FindAsync(request.KnowledgeItemIds, ct)).Count != request.KnowledgeItemIds.Count)
        {
            throw AppException.Invalid("knowledgeItemIds", "A concept was not found or is archived.");
        }

        var existing = await db.TopicKnowledgeItems.Where(x => x.TopicId == topicId).ToListAsync(ct);
        var byItem = existing.ToDictionary(x => x.KnowledgeItemId);
        db.TopicKnowledgeItems.RemoveRange(existing.Where(x => !request.KnowledgeItemIds.Contains(x.KnowledgeItemId)));
        for (var i = 0; i < request.KnowledgeItemIds.Count; i++)
        {
            var id = request.KnowledgeItemIds[i];
            if (byItem.TryGetValue(id, out var link)) link.SortOrder = i;
            else db.TopicKnowledgeItems.Add(new TopicKnowledgeItem { TopicId = topicId, KnowledgeItemId = id, SortOrder = i });
        }

        topic.UpdatedAt = clock.GetUtcNow();
        audit.Record("topic.lessons_changed", "topic", topicId, new { count = request.KnowledgeItemIds.Count });
        await db.SaveChangesAsync(ct);
        return await GetAsync(topicId, ct);
    }
}
