using MedGraph.Modules.Knowledge.Application;
using MedGraph.Modules.Knowledge.Domain;
using Microsoft.EntityFrameworkCore;

namespace MedGraph.Infrastructure.Persistence;

public partial class MedGraphDbContext : IKnowledgeDbContext
{
    public DbSet<KnowledgeType> KnowledgeTypes => Set<KnowledgeType>();
    public DbSet<KnowledgeItem> KnowledgeItems => Set<KnowledgeItem>();
    public DbSet<KnowledgeAlias> KnowledgeAliases => Set<KnowledgeAlias>();
    public DbSet<KnowledgeSpecialty> KnowledgeSpecialties => Set<KnowledgeSpecialty>();
    public DbSet<KnowledgeVersion> KnowledgeVersions => Set<KnowledgeVersion>();
    public DbSet<ContentReview> ContentReviews => Set<ContentReview>();
    public DbSet<ContentSettings> ContentSettings => Set<ContentSettings>();
}
