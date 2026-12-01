using MedGraph.Modules.References.Application;
using MedGraph.Modules.References.Domain;
using Microsoft.EntityFrameworkCore;

namespace MedGraph.Infrastructure.Persistence;

public partial class MedGraphDbContext : IReferencesDbContext
{
    public DbSet<ReferenceSource> ReferenceSources => Set<ReferenceSource>();
    public DbSet<KnowledgeReference> KnowledgeReferences => Set<KnowledgeReference>();
}
