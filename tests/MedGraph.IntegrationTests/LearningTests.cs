using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using MedGraph.Modules.Administration.Application;
using MedGraph.Modules.Assessment.Application;
using MedGraph.Modules.Assessment.Domain;
using MedGraph.Modules.Knowledge.Application;
using MedGraph.Modules.Learning.Application;
using MedGraph.Modules.References.Application;
using MedGraph.Modules.Specialties.Application;
using MedGraph.Shared;
using Microsoft.EntityFrameworkCore;

namespace MedGraph.IntegrationTests;

public class LearningTests(ApiFixture api) : IClassFixture<ApiFixture>
{
    private sealed record Lesson(Guid ItemId, Guid VersionId);

    private static async Task<HttpResponseMessage> StepAsync(TestUser user, string url, string etag, object? body = null,
        HttpMethod? method = null)
    {
        var response = await user.Client.SendWithETagAsync(method ?? HttpMethod.Post, url, etag, body);
        await response.ShouldBe(HttpStatusCode.OK);
        return response;
    }

    private async Task<Lesson> PublishLessonAsync(TestUser author, TestUser reviewer)
    {
        var types = await author.Client.GetOkAsync<List<KnowledgeTypeDto>>("/api/v1/knowledge-types");
        var (source, _) = await author.Client.PostCreatedAsync<ReferenceDto>("/api/v1/references",
            new { type = "Website", title = $"Fixture {Guid.NewGuid():N}", url = "https://example.test/l" });
        var (item, _) = await author.Client.PostCreatedAsync<ManageKnowledgeDto>("/api/v1/knowledge",
            new { typeId = types[0].Id, name = $"Lesson {Guid.NewGuid():N}" });
        var url = $"/api/v1/knowledge/{item.Id}/versions/{item.LatestVersion.Id}";
        var etag = (await author.Client.GetAsync(url)).Headers.ETag!.Tag;
        var response = await StepAsync(author, url, etag, new
        {
            title = "Synthetic lesson", summary = "Synthetic summary.",
            content = new { mainTheory = new { type = "doc", content = new[] { new { type = "paragraph", content = new[] { new { type = "text", text = "Synthetic text." } } } } } },
        }, HttpMethod.Put);
        response = await StepAsync(author, url + "/references", response.Headers.ETag!.Tag,
            new { references = new[] { new { referenceId = source.Id } } }, HttpMethod.Put);
        response = await StepAsync(author, url + "/submit", response.Headers.ETag!.Tag);
        foreach (var action in new[] { "claim", "approve", "publish" })
        {
            response = await StepAsync(reviewer, $"{url}/{action}", response.Headers.ETag!.Tag);
        }
        return new Lesson(item.Id, item.LatestVersion.Id);
    }

    private static object[] Questions(Guid? concept) =>
    [
        new { type = "SingleChoice", prompt = "Pick A", explanation = "Because A.", points = 2, knowledgeItemId = concept,
            options = new[] { new { text = "A", isCorrect = true }, new { text = "B", isCorrect = false } } },
        new { type = "Matching", prompt = "Match", explanation = "Pairs.", points = 2, knowledgeItemId = concept,
            options = new[] { new { text = "one", matchText = "uno", isCorrect = true }, new { text = "two", matchText = "dos", isCorrect = true } } },
        new { type = "FillBlank", prompt = "Type it", explanation = "Secret explanation.", points = 1, knowledgeItemId = concept,
            options = new[] { new { text = "hidden-answer", isCorrect = true } } },
    ];

    private async Task<ManageQuiz> PublishQuizAsync(TestUser author, TestUser reviewer, Guid? concept,
        int? maxAttempts = null, int? seconds = null)
    {
        var (quiz, etag) = await author.Client.PostCreatedAsync<ManageQuiz>("/api/v1/quizzes", new
        {
            title = $"Quiz {Guid.NewGuid():N}", passScorePercent = 60, maxAttempts, timeLimitSeconds = seconds,
        });
        var url = $"/api/v1/quizzes/{quiz.Id}";
        var response = await StepAsync(author, url + "/questions", etag, new { questions = Questions(concept) }, HttpMethod.Put);
        response = await StepAsync(author, url + "/submit", response.Headers.ETag!.Tag);
        response = await StepAsync(reviewer, url + "/publish", response.Headers.ETag!.Tag);
        return await response.ReadAsync<ManageQuiz>();
    }

    private static async Task<AttemptView> StartAsync(TestUser user, Guid quizId)
    {
        var response = await user.Client.PostAsync($"/api/v1/quizzes/{quizId}/attempts", null);
        await response.ShouldBe(HttpStatusCode.OK);
        return await response.ReadAsync<AttemptView>();
    }

    private static Task<HttpResponseMessage> AnswerAsync(TestUser user, Guid attempt, Guid question, object body) =>
        user.Client.PutAsJsonAsync($"/api/v1/quizzes/attempts/{attempt}/answers/{question}", body);

    [Fact]
    public async Task Answers_stay_hidden_until_submission_and_scores_are_correct()
    {
        var author = await api.TeacherAsync();
        var reviewer = await api.TeacherAsync(reviewer: true);
        var student = await api.RegisterAsync();
        var lesson = await PublishLessonAsync(author, reviewer);
        var quiz = await PublishQuizAsync(author, reviewer, lesson.ItemId);

        var start = await student.Client.PostAsync($"/api/v1/quizzes/{quiz.Id}/attempts", null);
        var raw = await start.Content.ReadAsStringAsync();
        foreach (var secret in new[] { "isCorrect", "Secret explanation", "hidden-answer", "Because A", "\"correct\"" })
        {
            Assert.DoesNotContain(secret, raw);
        }
        var overview = await (await student.Client.GetAsync($"/api/v1/quizzes/{quiz.Id}")).Content.ReadAsStringAsync();
        Assert.DoesNotContain("Pick A", overview);
        await (await student.Client.GetAsync($"/api/v1/quizzes/{quiz.Id}/manage")).ShouldBe(HttpStatusCode.Forbidden);

        var attempt = await start.ReadAsync<AttemptView>();
        Assert.Equal(attempt.AttemptId, (await StartAsync(student, quiz.Id)).AttemptId);
        var single = attempt.Questions!.Single(q => q.Type == QuestionType.SingleChoice);
        var matching = attempt.Questions!.Single(q => q.Type == QuestionType.Matching);
        var blank = attempt.Questions!.Single(q => q.Type == QuestionType.FillBlank);
        Assert.Null(blank.Options);

        await (await AnswerAsync(student, attempt.AttemptId, single.Id, new { optionIds = new[] { Guid.NewGuid() } }))
            .ShouldBe(HttpStatusCode.BadRequest);
        await (await AnswerAsync(student, attempt.AttemptId, single.Id,
            new { optionIds = new[] { single.Options!.Single(o => o.Text == "A").Id } })).ShouldBe(HttpStatusCode.NoContent);
        var uno = matching.MatchChoices!.Single(c => c.Text == "uno").Id;
        var one = matching.Options!.Single(o => o.Text == "one").Id;
        await (await AnswerAsync(student, attempt.AttemptId, matching.Id,
            new { pairs = new[] { new { optionId = one, matchId = uno } } })).ShouldBe(HttpStatusCode.NoContent);

        var other = await api.RegisterAsync();
        await (await other.Client.GetAsync($"/api/v1/quizzes/attempts/{attempt.AttemptId}")).ShouldBe(HttpStatusCode.NotFound);
        await (await AnswerAsync(other, attempt.AttemptId, blank.Id, new { texts = new[] { "x" } })).ShouldBe(HttpStatusCode.NotFound);

        var submits = await Task.WhenAll(Enumerable.Range(0, 3).Select(_ =>
            student.Client.PostAsync($"/api/v1/quizzes/attempts/{attempt.AttemptId}/submit", null)));
        Assert.All(submits, r => Assert.Equal(HttpStatusCode.OK, r.StatusCode));
        var result = (await submits[0].ReadAsync<AttemptView>()).Result!;
        var settled = (await student.Client.GetOkAsync<AttemptView>($"/api/v1/quizzes/attempts/{attempt.AttemptId}")).Result!;
        // 2 (choice) + 1 (one of two pairs) + 0 (blank) of 5 points: exactly the 60 % pass mark.
        Assert.Equal((3m, 5m, true), (settled.Score, settled.MaxScore, settled.Passed));
        Assert.Equal(["hidden-answer"], settled.Questions.Single(q => q.Id == blank.Id).AcceptedTexts);
        await (await AnswerAsync(student, attempt.AttemptId, blank.Id, new { texts = new[] { "hidden-answer" } }))
            .ShouldBe(HttpStatusCode.Conflict);
        Assert.Equal(1, await api.QueryAsync(db => db.LearningActivities.CountAsync(a => a.QuizAttemptId == attempt.AttemptId)));

        // 3 of 5 points on the concept is below the 70 % review threshold.
        var review = await student.Client.GetOkAsync<List<ReviewItem>>("/api/v1/learning/review-topics");
        Assert.Equal((lesson.ItemId, 60), (review.Single().Lesson.Id, review.Single().Percent));
        var dashboard = await student.Client.GetOkAsync<Dashboard>("/api/v1/learning/dashboard");
        Assert.Equal(attempt.AttemptId, dashboard.RecentAttempts.Single().AttemptId);
        Assert.Equal(0, dashboard.CompletedLessons);
    }

    [Fact]
    public async Task Attempt_limits_and_deadlines_are_enforced()
    {
        var author = await api.TeacherAsync();
        var reviewer = await api.TeacherAsync(reviewer: true);
        var student = await api.RegisterAsync();
        var quiz = await PublishQuizAsync(author, reviewer, null, maxAttempts: 1, seconds: 60);

        var attempt = await StartAsync(student, quiz.Id);
        await api.ExecuteSqlAsync(
            $"UPDATE quiz_attempts SET deadline_at = now() - interval '1 minute' WHERE id = '{attempt.AttemptId}'");

        await (await AnswerAsync(student, attempt.AttemptId, attempt.Questions![0].Id, new { optionIds = Array.Empty<Guid>() }))
            .ShouldBe(attempt.Questions[0].Type is QuestionType.SingleChoice ? HttpStatusCode.Conflict : HttpStatusCode.BadRequest);
        var view = await student.Client.GetOkAsync<AttemptView>($"/api/v1/quizzes/attempts/{attempt.AttemptId}");
        Assert.True(view.Result!.TimedOut);
        Assert.Equal(0, view.Result.Score);

        var again = await student.Client.PostAsync($"/api/v1/quizzes/{quiz.Id}/attempts", null);
        await again.ShouldBe(HttpStatusCode.UnprocessableEntity);
        Assert.Equal("no_attempts_left", await again.ErrorCodeAsync());
    }

    [Fact]
    public async Task Quizzes_need_valid_questions_and_independent_publication()
    {
        var reviewer = await api.TeacherAsync(reviewer: true);
        var student = await api.RegisterAsync();
        var (quiz, etag) = await reviewer.Client.PostCreatedAsync<ManageQuiz>("/api/v1/quizzes",
            new { title = "Own quiz", passScorePercent = 50 });
        var url = $"/api/v1/quizzes/{quiz.Id}";

        await (await reviewer.Client.SendWithETagAsync(HttpMethod.Post, url + "/submit", etag))
            .ShouldBe(HttpStatusCode.UnprocessableEntity);
        await (await reviewer.Client.SendWithETagAsync(HttpMethod.Put, url + "/questions", etag, new
        {
            questions = new[] { new { type = "SingleChoice", prompt = "p", explanation = "e", points = 1,
                options = new[] { new { text = "A", isCorrect = true }, new { text = "B", isCorrect = true } } } },
        })).ShouldBe(HttpStatusCode.BadRequest);

        var saved = await StepAsync(reviewer, url + "/questions", etag, new { questions = Questions(null) }, HttpMethod.Put);
        var submitted = await StepAsync(reviewer, url + "/submit", saved.Headers.ETag!.Tag);
        var self = await reviewer.Client.SendWithETagAsync(HttpMethod.Post, url + "/publish", submitted.Headers.ETag!.Tag);
        await self.ShouldBe(HttpStatusCode.UnprocessableEntity);
        await (await student.Client.GetAsync(url)).ShouldBe(HttpStatusCode.NotFound);
        await (await student.Client.PostAsync(url + "/attempts", null)).ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Progress_bookmarks_notes_and_highlights_persist_and_stay_private()
    {
        var author = await api.TeacherAsync();
        var reviewer = await api.TeacherAsync(reviewer: true);
        var admin = await api.AdminAsync();
        var student = await api.RegisterAsync();
        var other = await api.RegisterAsync();
        var lesson = await PublishLessonAsync(author, reviewer);

        var (specialty, _) = await admin.Client.PostCreatedAsync<SpecialtyDto>("/api/v1/specialties", new { name = $"P {Guid.NewGuid():N}" });
        var (subject, _) = await admin.Client.PostCreatedAsync<SubjectDto>("/api/v1/subjects", new { specialtyId = specialty.Id, name = "S" });
        var (chapter, _) = await author.Client.PostCreatedAsync<ChapterDto>("/api/v1/chapters", new { subjectId = subject.Id, name = "C" });
        var (topic, etag) = await author.Client.PostCreatedAsync<TopicDto>("/api/v1/topics", new { chapterId = chapter.Id, name = "T" });
        await StepAsync(author, $"/api/v1/topics/{topic.Id}/knowledge", etag, new { knowledgeItemIds = new[] { lesson.ItemId } }, HttpMethod.Put);

        var url = $"/api/v1/learning/knowledge/{lesson.ItemId}";
        await (await student.Client.PutAsync(url + "/view", null)).ShouldBe(HttpStatusCode.OK);
        await (await student.Client.PutAsync(url + "/completion", null)).ShouldBe(HttpStatusCode.OK);
        await (await student.Client.PutAsync($"/api/v1/bookmarks/{lesson.ItemId}", null)).ShouldBe(HttpStatusCode.NoContent);
        await (await student.Client.PutAsync($"/api/v1/bookmarks/{lesson.ItemId}", null)).ShouldBe(HttpStatusCode.NoContent);
        var (note, _) = await student.Client.PostCreatedAsync<NoteDto>("/api/v1/notes",
            new { knowledgeItemId = lesson.ItemId, body = "My private note" });
        var (highlight, _) = await student.Client.PostCreatedAsync<HighlightDto>("/api/v1/highlights", new
        {
            knowledgeItemId = lesson.ItemId, knowledgeVersionId = lesson.VersionId, field = "mainTheory",
            blockId = Guid.NewGuid(), startOffset = 0, endOffset = 4, quotedText = "Synt", color = "yellow",
        });

        var fresh = await api.LoginAsync(student.Email);
        var state = await fresh.Client.GetOkAsync<ViewerState>(url);
        Assert.Equal((true, "Completed", false), (state.IsBookmarked, state.Progress, state.UpdatedSinceCompletion));
        Assert.Single((await fresh.Client.GetOkAsync<PagedResult<BookmarkDto>>("/api/v1/bookmarks")).Items);
        var progress = await fresh.Client.GetOkAsync<List<SpecialtyProgress>>("/api/v1/learning/progress");
        var mine = progress.Single(p => p.Id == specialty.Id);
        Assert.Equal((1, 1), (mine.Completed, mine.Total));
        var history = await fresh.Client.GetOkAsync<PagedResult<HistoryEntry>>("/api/v1/learning/history");
        Assert.Equal(3, history.TotalCount);

        foreach (var intruder in new[] { other, admin })
        {
            Assert.Empty((await intruder.Client.GetOkAsync<PagedResult<NoteDto>>($"/api/v1/notes?knowledgeItemId={lesson.ItemId}")).Items);
            Assert.Empty(await intruder.Client.GetOkAsync<List<HighlightDto>>($"/api/v1/highlights?knowledgeItemId={lesson.ItemId}"));
            await (await intruder.Client.PutAsJsonAsync($"/api/v1/notes/{note.Id}", new { body = "x" })).ShouldBe(HttpStatusCode.NotFound);
            await (await intruder.Client.DeleteAsync($"/api/v1/notes/{note.Id}")).ShouldBe(HttpStatusCode.NotFound);
            await (await intruder.Client.DeleteAsync($"/api/v1/highlights/{highlight.Id}")).ShouldBe(HttpStatusCode.NotFound);
        }

        await (await student.Client.DeleteAsync($"/api/v1/notes/{note.Id}")).ShouldBe(HttpStatusCode.NoContent);
        await (await student.Client.DeleteAsync(url + "/completion")).ShouldBe(HttpStatusCode.OK);
        Assert.Equal("InProgress", (await student.Client.GetOkAsync<ViewerState>(url)).Progress);
        await (await student.Client.PutAsync($"/api/v1/learning/knowledge/{Guid.NewGuid()}/completion", null))
            .ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Admin_dashboard_and_audit_log_report_real_records()
    {
        var admin = await api.AdminAsync();
        var student = await api.RegisterAsync();
        var before = await admin.Client.GetOkAsync<AdminDashboard>("/api/v1/admin/dashboard");
        await api.RegisterAsync();
        var after = await admin.Client.GetOkAsync<AdminDashboard>("/api/v1/admin/dashboard");
        int Total(AdminDashboard d) => d.Metrics.Single(m => m is { Group: "users", Key: "Total" }).Value;
        Assert.Equal(Total(before) + 1, Total(after));

        await admin.Client.PutAsJsonAsync($"/api/v1/admin/users/{student.Id}/status", new { isActive = false });
        var log = await admin.Client.GetOkAsync<PagedResult<AuditEntry>>(
            $"/api/v1/admin/audit-logs?entityId={student.Id}&action=status");
        var entry = Assert.Single(log.Items);
        Assert.Equal(admin.Id, entry.ActorId);
        Assert.Contains("isActive", JsonDocument.Parse(entry.Summary).RootElement.GetRawText());

        var teacher = await api.TeacherAsync();
        await (await teacher.Client.GetAsync("/api/v1/admin/dashboard")).ShouldBe(HttpStatusCode.Forbidden);
        await (await teacher.Client.GetAsync("/api/v1/admin/audit-logs")).ShouldBe(HttpStatusCode.Forbidden);
    }
}
