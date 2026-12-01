using MedGraph.Infrastructure.Persistence;
using MedGraph.Modules.Administration.Application;
using MedGraph.Modules.Administration.Contracts;
using MedGraph.Modules.Assessment.Application;
using MedGraph.Modules.Assessment.Contracts;
using MedGraph.Modules.Identity.Application;
using MedGraph.Modules.Learning.Application;
using MedGraph.Modules.Learning.Contracts;
using MedGraph.Modules.Knowledge.Application;
using MedGraph.Modules.Knowledge.Contracts;
using MedGraph.Modules.KnowledgeGraph.Application;
using MedGraph.Modules.References.Application;
using MedGraph.Modules.References.Contracts;
using MedGraph.Modules.Specialties.Application;
using MedGraph.Modules.Specialties.Contracts;
using Microsoft.Extensions.DependencyInjection;

namespace MedGraph.Infrastructure;

public static partial class DependencyInjection
{
    static partial void AddContentModules(IServiceCollection services)
    {
        // Specialties
        services.AddScoped<ISpecialtiesDbContext>(p => p.GetRequiredService<MedGraphDbContext>());
        services.AddScoped<TaxonomyService>();
        services.AddScoped<ISpecialtyLookup, SpecialtyLookup>();

        // References
        services.AddScoped<IReferencesDbContext>(p => p.GetRequiredService<MedGraphDbContext>());
        services.AddScoped<ReferenceService>();
        services.AddScoped<ICitationService, CitationService>();

        // Specialties: lessons within topics
        services.AddScoped<ITopicContents, TopicContents>();
        services.AddScoped<TopicLessonService>();

        // Knowledge
        services.AddScoped<IKnowledgeDbContext>(p => p.GetRequiredService<MedGraphDbContext>());
        services.AddScoped<IKnowledgeSearch, KnowledgeSearch>();
        services.AddScoped<IKnowledgeLookup, KnowledgeLookup>();
        services.AddScoped<IVersionVisibility, PublishedVersionCheck>();
        services.AddScoped<CatalogService>();
        services.AddScoped<VersionService>();
        services.AddScoped<UnreviewedService>();
        services.AddScoped<IUnreviewedContent>(p => p.GetRequiredService<UnreviewedService>());
        services.AddScoped<IGraphNodes, GraphNodes>();
        services.AddScoped<IReviewLog, ReviewLog>();

        // Knowledge graph
        services.AddScoped<IKnowledgeGraphDbContext>(p => p.GetRequiredService<MedGraphDbContext>());
        services.AddScoped<GraphQueryService>();
        services.AddScoped<RelationService>();
        services.AddScoped<IReferenceUsage, RelationReferenceUsage>();
        services.AddScoped<ITaxonomyOutline, TaxonomyOutline>();
        services.AddScoped<IPublishedCatalogue, PublishedCatalogue>();

        // Assessment
        services.AddScoped<IAssessmentDbContext>(p => p.GetRequiredService<MedGraphDbContext>());
        services.AddScoped<QuizService>();
        services.AddScoped<AttemptService>();
        services.AddScoped<IAssessmentResults, AssessmentResults>();

        // Learning
        services.AddScoped<ILearningDbContext>(p => p.GetRequiredService<MedGraphDbContext>());
        services.AddScoped<LearningService>();
        services.AddScoped<ILearningRecorder, LearningRecorder>();

        // Administration
        services.AddScoped<AdministrationService>();
        services.AddScoped<IDashboardContributor, IdentityMetrics>();
        services.AddScoped<IDashboardContributor, KnowledgeMetrics>();
        services.AddScoped<IDashboardContributor, GraphMetrics>();
        services.AddScoped<IDashboardContributor, AssessmentMetrics>();
    }
}
