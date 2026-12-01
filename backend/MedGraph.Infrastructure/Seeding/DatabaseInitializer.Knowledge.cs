using MedGraph.Modules.Knowledge.Domain;
using MedGraph.Modules.KnowledgeGraph.Domain;
using Microsoft.EntityFrameworkCore;

namespace MedGraph.Infrastructure.Seeding;

public partial class DatabaseInitializer
{
    private static readonly (string Code, string Name, string Color, string Icon)[] DefaultTypes =
    [
        ("Concept", "Concept", "blue", "circle"),
        ("Organ", "Organ", "teal", "hexagon"),
        ("Disease", "Disease", "red", "diamond"),
        ("Symptom", "Symptom", "amber", "triangle"),
        ("Drug", "Drug", "violet", "capsule"),
        ("AnatomyStructure", "Anatomy structure", "green", "square"),
        ("PhysiologicalProcess", "Physiological process", "plum", "cycle"),
        ("Procedure", "Procedure", "brown", "pentagon"),
        ("Other", "Other", "slate", "circle"),
    ];

    private static readonly (string Code, string Label, string Inverse, bool Symmetric, string Color)[] DefaultRelations =
    [
        ("PART_OF", "part of", "contains", false, "blue"),
        ("CONTAINS", "contains", "part of", false, "blue"),
        ("CAUSES", "causes", "caused by", false, "red"),
        ("ASSOCIATED_WITH", "associated with", "associated with", true, "slate"),
        ("REGULATES", "regulates", "regulated by", false, "plum"),
        ("TREATS", "treats", "treated by", false, "green"),
        ("HAS_SYMPTOM", "has symptom", "symptom of", false, "amber"),
        ("LOCATED_IN", "located in", "location of", false, "teal"),
        ("CONTRAINDICATED_FOR", "contraindicated for", "has contraindication", false, "brown"),
    ];

    partial void AddReferenceSeeders(List<Func<CancellationToken, Task>> seeders)
    {
        seeders.Add(SeedKnowledgeTypesAsync);
        seeders.Add(SeedRelationTypesAsync);
    }

    private async Task SeedRelationTypesAsync(CancellationToken ct)
    {
        var existing = await db.RelationTypes.ToDictionaryAsync(t => t.Code, ct);
        foreach (var (code, label, inverse, symmetric, color) in DefaultRelations)
        {
            if (existing.ContainsKey(code)) continue;
            var type = new RelationType
            {
                Code = code, Label = label, InverseLabel = inverse, IsSymmetric = symmetric, ColorToken = color,
                // "A contains B" is stored as "B part of A".
                CanonicalTypeId = code == "CONTAINS" ? existing["PART_OF"].Id : null,
            };
            existing[code] = type;
            db.RelationTypes.Add(type);
        }
        await db.SaveChangesAsync(ct);
    }

    private async Task SeedKnowledgeTypesAsync(CancellationToken ct)
    {
        // Existing rows are left alone so that administrators' edits survive later runs.
        var existing = await db.KnowledgeTypes.Select(t => t.NormalizedCode).ToListAsync(ct);
        foreach (var (code, name, color, icon) in DefaultTypes)
        {
            if (existing.Contains(code.ToLowerInvariant())) continue;
            db.KnowledgeTypes.Add(new KnowledgeType
            {
                Code = code, NormalizedCode = code.ToLowerInvariant(), Name = name, ColorToken = color, Icon = icon,
            });
        }
        await db.SaveChangesAsync(ct);
    }
}
