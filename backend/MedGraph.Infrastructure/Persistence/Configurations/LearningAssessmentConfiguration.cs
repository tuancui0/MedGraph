using MedGraph.Modules.Assessment.Domain;
using MedGraph.Modules.Identity.Domain;
using MedGraph.Modules.Knowledge.Domain;
using MedGraph.Modules.Learning.Domain;
using MedGraph.Modules.Specialties.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MedGraph.Infrastructure.Persistence.Configurations;

internal static class ForeignKeys
{
    public static void ToUser<T>(this EntityTypeBuilder<T> b, string property, string column,
        DeleteBehavior delete = DeleteBehavior.Restrict) where T : class =>
        b.HasOne<User>().WithMany().HasForeignKey(property).OnDelete(delete)
            .HasConstraintName($"fk_{b.Metadata.GetTableName()}_users_{column}");

    public static void ToConcept<T>(this EntityTypeBuilder<T> b, string property = "KnowledgeItemId") where T : class =>
        b.HasOne<KnowledgeItem>().WithMany().HasForeignKey(property).OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName($"fk_{b.Metadata.GetTableName()}_knowledge_items");
}

internal class QuizConfiguration : IEntityTypeConfiguration<Quiz>
{
    public void Configure(EntityTypeBuilder<Quiz> b)
    {
        b.ToTable("quizzes", t =>
        {
            t.HasCheckConstraint("ck_quizzes_status", Sql.OneOf<QuizStatus>("status"));
            t.HasCheckConstraint("ck_quizzes_pass_score", "pass_score_percent BETWEEN 1 AND 100");
            t.HasCheckConstraint("ck_quizzes_independent_publication",
                "published_by IS NULL OR NOT (published_by = ANY (contributor_ids))");
        });
        b.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.Title).HasMaxLength(200);
        b.Property(x => x.Description).HasMaxLength(2000);
        b.HasIndex(x => new { x.TopicId, x.Status });
        b.HasOne<Topic>().WithMany().HasForeignKey(x => x.TopicId).OnDelete(DeleteBehavior.Restrict);
        b.HasMany(x => x.Questions).WithOne().HasForeignKey(x => x.QuizId).OnDelete(DeleteBehavior.Cascade);
        b.ToUser("CreatedBy", "created_by");
        b.ToUser("PublishedBy", "published_by");
        b.HasMany<ContentReview>().WithOne().HasForeignKey(x => x.QuizId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal class QuestionConfiguration : IEntityTypeConfiguration<Question>
{
    public void Configure(EntityTypeBuilder<Question> b)
    {
        b.ToTable("questions", t =>
        {
            t.HasCheckConstraint("ck_questions_type", Sql.OneOf<QuestionType>("type"));
            t.HasCheckConstraint("ck_questions_points", "points > 0");
        });
        b.Property(x => x.Type).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.Prompt).HasMaxLength(2000);
        b.Property(x => x.Explanation).HasMaxLength(4000);
        b.HasIndex(x => new { x.QuizId, x.SortOrder });
        b.HasIndex(x => x.KnowledgeItemId);
        b.ToConcept();
        b.HasMany(x => x.Options).WithOne().HasForeignKey(x => x.QuestionId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal class QuizOptionConfiguration : IEntityTypeConfiguration<QuizOption>
{
    public void Configure(EntityTypeBuilder<QuizOption> b)
    {
        b.ToTable("quiz_options");
        b.Property(x => x.Text).HasMaxLength(500);
        b.Property(x => x.MatchText).HasMaxLength(500);
        b.HasIndex(x => x.MatchId).IsUnique();
    }
}

internal class QuizAttemptConfiguration : IEntityTypeConfiguration<QuizAttempt>
{
    public void Configure(EntityTypeBuilder<QuizAttempt> b)
    {
        b.ToTable("quiz_attempts", t => t.HasCheckConstraint("ck_quiz_attempts_status", Sql.OneOf<AttemptStatus>("status")));
        b.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.Snapshot).HasColumnType("jsonb");
        b.Property(x => x.Score).HasPrecision(9, 2);
        b.Property(x => x.MaxScore).HasPrecision(9, 2);
        b.HasIndex(x => new { x.UserId, x.QuizId }, "ix_quiz_attempts_one_open").IsUnique().HasFilter("status = 'InProgress'")
            .HasDatabaseName("ix_quiz_attempts_one_open");
        b.HasIndex(x => new { x.UserId, x.StartedAt }).IsDescending(false, true);
        b.HasOne<Quiz>().WithMany().HasForeignKey(x => x.QuizId).OnDelete(DeleteBehavior.Restrict);
        b.ToUser("UserId", "user_id");
    }
}

internal class QuizAttemptAnswerConfiguration : IEntityTypeConfiguration<QuizAttemptAnswer>
{
    public void Configure(EntityTypeBuilder<QuizAttemptAnswer> b)
    {
        b.ToTable("quiz_attempt_answers");
        b.Property(x => x.Response).HasColumnType("jsonb");
        b.Property(x => x.PointsAwarded).HasPrecision(9, 2);
        b.HasIndex(x => new { x.QuizAttemptId, x.QuestionId }).IsUnique();
        b.HasOne<QuizAttempt>().WithMany().HasForeignKey(x => x.QuizAttemptId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal class LearningProgressConfiguration : IEntityTypeConfiguration<LearningProgress>
{
    public void Configure(EntityTypeBuilder<LearningProgress> b)
    {
        b.ToTable("learning_progress", t =>
            t.HasCheckConstraint("ck_learning_progress_status", Sql.OneOf<ProgressStatus>("status")));
        b.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
        b.HasIndex(x => new { x.UserId, x.KnowledgeItemId }).IsUnique();
        b.ToUser("UserId", "user_id", DeleteBehavior.Cascade);
        b.ToConcept();
        b.HasOne<KnowledgeVersion>().WithMany().HasForeignKey(x => x.CompletedVersionId).OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("fk_learning_progress_completed_version");
    }
}

internal class LearningActivityConfiguration : IEntityTypeConfiguration<LearningActivity>
{
    public void Configure(EntityTypeBuilder<LearningActivity> b)
    {
        b.ToTable("learning_activities", t =>
            t.HasCheckConstraint("ck_learning_activities_type", Sql.OneOf<ActivityType>("type")));
        b.Property(x => x.Type).HasConversion<string>().HasMaxLength(30);
        b.HasIndex(x => new { x.UserId, x.OccurredAt }).IsDescending(false, true);
        b.ToUser("UserId", "user_id", DeleteBehavior.Cascade);
        b.ToConcept();
        b.HasOne<QuizAttempt>().WithMany().HasForeignKey(x => x.QuizAttemptId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal class BookmarkConfiguration : IEntityTypeConfiguration<Bookmark>
{
    public void Configure(EntityTypeBuilder<Bookmark> b)
    {
        b.ToTable("bookmarks");
        b.HasIndex(x => new { x.UserId, x.KnowledgeItemId }).IsUnique();
        b.ToUser("UserId", "user_id", DeleteBehavior.Cascade);
        b.ToConcept();
    }
}

internal class NoteConfiguration : IEntityTypeConfiguration<Note>
{
    public void Configure(EntityTypeBuilder<Note> b)
    {
        b.ToTable("notes");
        b.Property(x => x.Body).HasMaxLength(10_000);
        b.HasQueryFilter(x => x.DeletedAt == null);
        b.HasIndex(x => new { x.UserId, x.KnowledgeItemId });
        b.ToUser("UserId", "user_id", DeleteBehavior.Cascade);
        b.ToConcept();
    }
}

internal class HighlightConfiguration : IEntityTypeConfiguration<Highlight>
{
    public void Configure(EntityTypeBuilder<Highlight> b)
    {
        b.ToTable("highlights", t => t.HasCheckConstraint("ck_highlights_range", "end_offset > start_offset"));
        b.Property(x => x.Field).HasMaxLength(20);
        b.Property(x => x.QuotedText).HasMaxLength(2000);
        b.Property(x => x.Color).HasMaxLength(10);
        b.Property(x => x.Comment).HasMaxLength(1000);
        b.HasIndex(x => new { x.UserId, x.KnowledgeVersionId });
        b.ToUser("UserId", "user_id", DeleteBehavior.Cascade);
        b.HasOne<KnowledgeVersion>().WithMany().HasForeignKey(x => x.KnowledgeVersionId).OnDelete(DeleteBehavior.Restrict);
    }
}
