using MedGraph.Modules.Specialties.Application;
using MedGraph.Modules.Specialties.Domain;
using Microsoft.EntityFrameworkCore;

namespace MedGraph.Infrastructure.Persistence;

public partial class MedGraphDbContext : ISpecialtiesDbContext
{
    public DbSet<Specialty> Specialties => Set<Specialty>();
    public DbSet<Subject> Subjects => Set<Subject>();
    public DbSet<Chapter> Chapters => Set<Chapter>();
    public DbSet<Topic> Topics => Set<Topic>();
    public DbSet<TopicKnowledgeItem> TopicKnowledgeItems => Set<TopicKnowledgeItem>();
}
