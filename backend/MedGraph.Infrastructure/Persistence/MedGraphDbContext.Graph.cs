using MedGraph.Modules.KnowledgeGraph.Application;
using MedGraph.Modules.KnowledgeGraph.Domain;
using Microsoft.EntityFrameworkCore;

namespace MedGraph.Infrastructure.Persistence;

public partial class MedGraphDbContext : IKnowledgeGraphDbContext
{
    public DbSet<RelationType> RelationTypes => Set<RelationType>();
    public DbSet<KnowledgeRelation> KnowledgeRelations => Set<KnowledgeRelation>();
    public DbSet<RelationReference> RelationReferences => Set<RelationReference>();
}
