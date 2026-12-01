using MedGraph.Modules.Assessment.Application;
using MedGraph.Modules.Assessment.Domain;
using Microsoft.EntityFrameworkCore;

namespace MedGraph.Infrastructure.Persistence;

public partial class MedGraphDbContext : IAssessmentDbContext
{
    public DbSet<Quiz> Quizzes => Set<Quiz>();
    public DbSet<Question> Questions => Set<Question>();
    public DbSet<QuizOption> QuizOptions => Set<QuizOption>();
    public DbSet<QuizAttempt> QuizAttempts => Set<QuizAttempt>();
    public DbSet<QuizAttemptAnswer> QuizAttemptAnswers => Set<QuizAttemptAnswer>();
}
