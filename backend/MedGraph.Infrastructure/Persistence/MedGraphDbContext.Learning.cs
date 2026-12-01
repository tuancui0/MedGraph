using MedGraph.Modules.Learning.Application;
using MedGraph.Modules.Learning.Domain;
using Microsoft.EntityFrameworkCore;

namespace MedGraph.Infrastructure.Persistence;

public partial class MedGraphDbContext : ILearningDbContext
{
    public DbSet<LearningProgress> LearningProgress => Set<LearningProgress>();
    public DbSet<LearningActivity> LearningActivities => Set<LearningActivity>();
    public DbSet<Bookmark> Bookmarks => Set<Bookmark>();
    public DbSet<Note> Notes => Set<Note>();
    public DbSet<Highlight> Highlights => Set<Highlight>();
}
