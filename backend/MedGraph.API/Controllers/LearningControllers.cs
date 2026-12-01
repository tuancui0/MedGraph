using MedGraph.API.Common;
using MedGraph.Modules.Administration.Application;
using MedGraph.Modules.Assessment.Application;
using MedGraph.Modules.Assessment.Contracts;
using MedGraph.Modules.Learning.Application;
using MedGraph.Shared;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace MedGraph.API.Controllers;

/// <summary>The signed-in user's own study data.</summary>
[Route("api/v1/learning")]
public class LearningController(LearningService learning) : ApiController
{
    [HttpGet("dashboard")]
    public Task<Dashboard> Dashboard(CancellationToken ct) => learning.DashboardAsync(ct);

    [HttpGet("progress")]
    public Task<IReadOnlyList<SpecialtyProgress>> Progress(CancellationToken ct) => learning.ProgressBySpecialtyAsync(ct);

    [HttpGet("history")]
    public Task<PagedResult<HistoryEntry>> History([FromQuery] PageQuery query, CancellationToken ct) =>
        learning.HistoryAsync(query, ct);

    [HttpGet("review-topics")]
    public Task<IReadOnlyList<ReviewItem>> ReviewTopics(CancellationToken ct) => learning.ReviewItemsAsync(ct);

    [HttpGet("knowledge/{id:guid}")]
    public Task<ViewerState> State(Guid id, CancellationToken ct) => learning.StateAsync(id, ct);

    [HttpPut("knowledge/{id:guid}/view")]
    public Task<ViewerState> View(Guid id, CancellationToken ct) => learning.RecordViewAsync(id, ct);

    [HttpPut("knowledge/{id:guid}/completion")]
    public Task<ViewerState> Complete(Guid id, CancellationToken ct) => learning.SetCompletionAsync(id, true, ct);

    [HttpDelete("knowledge/{id:guid}/completion")]
    public Task<ViewerState> Reopen(Guid id, CancellationToken ct) => learning.SetCompletionAsync(id, false, ct);
}

[Route("api/v1/bookmarks")]
public class BookmarksController(LearningService learning) : ApiController
{
    [HttpGet]
    public Task<PagedResult<BookmarkDto>> List([FromQuery] PageQuery query, CancellationToken ct) =>
        learning.BookmarksAsync(query, ct);

    [HttpPut("{knowledgeItemId:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Add(Guid knowledgeItemId, CancellationToken ct)
    {
        await learning.SetBookmarkAsync(knowledgeItemId, true, ct);
        return NoContent();
    }

    [HttpDelete("{knowledgeItemId:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Remove(Guid knowledgeItemId, CancellationToken ct)
    {
        await learning.SetBookmarkAsync(knowledgeItemId, false, ct);
        return NoContent();
    }
}

[Route("api/v1/notes")]
public class NotesController(LearningService learning) : ApiController
{
    [HttpGet]
    public Task<PagedResult<NoteDto>> List([FromQuery] NoteQuery query, CancellationToken ct) => learning.NotesAsync(query, ct);

    [HttpPost]
    [ProducesResponseType<NoteDto>(StatusCodes.Status201Created)]
    public async Task<ActionResult<NoteDto>> Create(CreateNoteRequest request, CancellationToken ct)
    {
        var note = await learning.CreateNoteAsync(request, ct);
        return Created($"/api/v1/notes/{note.Id}", note);
    }

    [HttpPut("{id:guid}")]
    public Task<NoteDto> Update(Guid id, UpdateNoteRequest request, CancellationToken ct) =>
        learning.UpdateNoteAsync(id, request, ct);

    [HttpDelete("{id:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct)
    {
        await learning.DeleteNoteAsync(id, ct);
        return NoContent();
    }
}

[Route("api/v1/highlights")]
public class HighlightsController(LearningService learning) : ApiController
{
    [HttpGet]
    public Task<IReadOnlyList<HighlightDto>> List([FromQuery] Guid knowledgeItemId, CancellationToken ct) =>
        learning.HighlightsAsync(knowledgeItemId, ct);

    [HttpPost]
    [ProducesResponseType<HighlightDto>(StatusCodes.Status201Created)]
    public async Task<ActionResult<HighlightDto>> Create(CreateHighlightRequest request, CancellationToken ct)
    {
        var highlight = await learning.CreateHighlightAsync(request, ct);
        return Created($"/api/v1/highlights/{highlight.Id}", highlight);
    }

    [HttpPut("{id:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Update(Guid id, UpdateHighlightRequest request, CancellationToken ct)
    {
        await learning.UpdateHighlightAsync(id, request, ct);
        return NoContent();
    }

    [HttpDelete("{id:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct)
    {
        await learning.DeleteHighlightAsync(id, ct);
        return NoContent();
    }
}

public record QuizComment(string? Comment);

[Route("api/v1/quizzes")]
public class QuizzesController(QuizService quizzes, AttemptService attempts) : ApiController
{
    [HttpGet]
    public Task<PagedResult<QuizOverview>> List([FromQuery] QuizListQuery query, CancellationToken ct) =>
        quizzes.ListPublishedAsync(query, ct);

    /// <summary>Overview only; questions are delivered by an attempt.</summary>
    [HttpGet("{id:guid}")]
    public Task<QuizOverview> Get(Guid id, CancellationToken ct) => quizzes.GetPublishedAsync(id, ct);

    [HttpPost("{id:guid}/attempts")]
    public Task<AttemptView> Start(Guid id, CancellationToken ct) => attempts.StartAsync(id, ct);

    [HttpGet("attempts")]
    public Task<PagedResult<AttemptSummary>> History([FromQuery] PageQuery query, CancellationToken ct) =>
        attempts.HistoryAsync(query, ct);

    [HttpGet("attempts/{attemptId:guid}")]
    public Task<AttemptView> Attempt(Guid attemptId, CancellationToken ct) => attempts.GetAsync(attemptId, ct);

    [HttpPut("attempts/{attemptId:guid}/answers/{questionId:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Answer(Guid attemptId, Guid questionId, AnswerResponse response, CancellationToken ct)
    {
        await attempts.SaveAnswerAsync(attemptId, questionId, response, ct);
        return NoContent();
    }

    [HttpPost("attempts/{attemptId:guid}/submit")]
    public Task<AttemptView> Submit(Guid attemptId, CancellationToken ct) => attempts.SubmitAsync(attemptId, ct);

    // ----- authoring -----

    [HttpGet("manage"), Authorize(Policies.ContentAuthor)]
    public Task<PagedResult<QuizRow>> Manage([FromQuery] ManageQuizQuery query, CancellationToken ct) =>
        quizzes.ListForManagementAsync(query, ct);

    [HttpGet("{id:guid}/manage"), Authorize(Policies.ContentAuthor)]
    public async Task<ManageQuiz> GetForManagement(Guid id, CancellationToken ct) =>
        WithETag(await quizzes.GetForManagementAsync(id, ct));

    [HttpPost, Authorize(Policies.ContentAuthor)]
    [ProducesResponseType<ManageQuiz>(StatusCodes.Status201Created)]
    public async Task<ActionResult<ManageQuiz>> Create(QuizRequest request, CancellationToken ct)
    {
        var quiz = WithETag(await quizzes.CreateAsync(request, ct));
        return Created($"/api/v1/quizzes/{quiz.Id}/manage", quiz);
    }

    [HttpPut("{id:guid}"), Authorize(Policies.ContentAuthor)]
    public async Task<ManageQuiz> Update(Guid id, QuizRequest request, CancellationToken ct) =>
        WithETag(await quizzes.UpdateAsync(id, request, this.RequireIfMatch(), ct));

    [HttpPut("{id:guid}/questions"), Authorize(Policies.ContentAuthor)]
    public async Task<ManageQuiz> SetQuestions(Guid id, SetQuestionsRequest request, CancellationToken ct) =>
        WithETag(await quizzes.SetQuestionsAsync(id, request, this.RequireIfMatch(), ct));

    [HttpPost("{id:guid}/submit"), Authorize(Policies.ContentAuthor)]
    public Task<ManageQuiz> SubmitForReview(Guid id, CancellationToken ct) => Act(id, QuizAction.Submit, null, ct);

    [HttpPost("{id:guid}/withdraw"), Authorize(Policies.ContentAuthor)]
    public Task<ManageQuiz> Withdraw(Guid id, CancellationToken ct) => Act(id, QuizAction.Withdraw, null, ct);

    [HttpPost("{id:guid}/request-changes"), Authorize(Policies.MedicalReviewer)]
    public Task<ManageQuiz> RequestChanges(Guid id, QuizComment body, CancellationToken ct) =>
        Act(id, QuizAction.RequestChanges, body.Comment, ct);

    [HttpPost("{id:guid}/publish"), Authorize(Policies.MedicalReviewer)]
    public Task<ManageQuiz> Publish(Guid id,
        [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] QuizComment? body, CancellationToken ct) =>
        Act(id, QuizAction.Publish, body?.Comment, ct);

    [HttpPost("{id:guid}/unpublish"), Authorize(Policies.ContentAuthor)]
    public Task<ManageQuiz> Unpublish(Guid id, CancellationToken ct) => Act(id, QuizAction.Unpublish, null, ct);

    [HttpPost("{id:guid}/archive"), Authorize(Policies.ContentAuthor)]
    public Task<ManageQuiz> Archive(Guid id, CancellationToken ct) => Act(id, QuizAction.Archive, null, ct);

    private async Task<ManageQuiz> Act(Guid id, QuizAction action, string? comment, CancellationToken ct) =>
        WithETag(await quizzes.ActAsync(id, action, comment, this.RequireIfMatch(), ct));

    private ManageQuiz WithETag(MedGraph.Modules.Assessment.Application.Versioned<ManageQuiz> result)
    {
        this.SetETag(result.Version);
        return result.Value;
    }
}

[Route("api/v1/admin"), Authorize(Policies.AdminOnly)]
public class AdministrationController(AdministrationService administration) : ApiController
{
    [HttpGet("dashboard")]
    public Task<AdminDashboard> Dashboard(CancellationToken ct) => administration.DashboardAsync(ct);

    [HttpGet("audit-logs")]
    public Task<PagedResult<AuditEntry>> AuditLogs([FromQuery] AuditQuery query, CancellationToken ct) =>
        administration.AuditAsync(query, ct);
}
