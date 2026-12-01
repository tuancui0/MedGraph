using MedGraph.Modules.Knowledge.Contracts;
using MedGraph.Modules.KnowledgeGraph.Domain;
using MedGraph.Modules.References.Contracts;
using MedGraph.Shared;
using Microsoft.EntityFrameworkCore;

namespace MedGraph.Modules.KnowledgeGraph.Application;

/// <summary>
/// Read side of the graph. Every response is bounded: traversal is breadth-first with one query per level, and
/// node, edge and visit caps are enforced here rather than trusted to the client.
/// </summary>
public class GraphQueryService(
    IKnowledgeGraphDbContext db,
    IGraphNodes nodes,
    ICitationService citations,
    IUnreviewedContent unreviewed,
    ICurrentUser user)
{
    public const int MaxEdges = 1500;
    public const int MaxRelated = 100;
    private const int MaxPathVisits = 5000;
    private const int MaxFrontierEdges = 10_000;

    public async Task<GraphResponse> GetAsync(GraphQuery query, CancellationToken ct)
    {
        var preview = Preview(query.IncludeUnpublished);
        var filter = new NodeFilter(query.NodeTypes, query.SpecialtyId);
        var matching = nodes.VisibleIds(preview, filter);
        var edges = Edges(preview, await TypeIdsAsync(query.RelationTypes, ct));

        List<Guid> selected;
        var truncated = false;
        int? total = null;

        if (query.RootId is { } root)
        {
            await EnsureVisibleAsync(root, preview, ct);
            selected = [root];
            List<Guid> frontier = [root];
            for (var level = 0; level < query.Depth && frontier.Count > 0; level++)
            {
                var room = query.Limit - selected.Count;
                var next = await NeighborsOf(edges, frontier, selected, matching, GraphDirection.Both)
                    .Take(room + 1).ToListAsync(ct);
                if (next.Count > room)
                {
                    truncated = true;
                    next = next.Take(room).ToList();
                }
                selected.AddRange(next);
                frontier = next;
            }
        }
        else
        {
            total = await matching.CountAsync(ct);
            // The most connected concepts first, so a capped view shows the backbone of the specialty.
            selected = await matching
                .OrderByDescending(id => edges.Count(e => e.SourceItemId == id || e.TargetItemId == id))
                .ThenBy(id => id).Take(query.Limit).ToListAsync(ct);
            truncated = total > selected.Count;
        }

        var (resultEdges, edgesCut) = await EdgesAmongAsync(edges, selected, ct);
        return new GraphResponse(query.RootId, await BuildNodesAsync(selected, preview, ct), resultEdges,
            truncated || edgesCut, total);
    }

    public async Task<GraphResponse> NeighborsAsync(Guid id, NeighborQuery query, CancellationToken ct)
    {
        var preview = Preview(query.IncludeUnpublished);
        await EnsureVisibleAsync(id, preview, ct);
        var edges = Edges(preview, await TypeIdsAsync(query.RelationTypes, ct));
        var matching = nodes.VisibleIds(preview, new NodeFilter(query.NodeTypes));
        List<Guid> known = [id, .. query.Exclude ?? []];

        var candidates = NeighborsOf(edges, [id], known, matching, query.Direction);
        var total = await candidates.CountAsync(ct);
        var added = await candidates.Skip(query.Offset).Take(query.Limit).ToListAsync(ct);

        // Edges may also join the new nodes to ones the caller already has.
        var onScreen = known.Concat(added).Distinct().ToList();
        var visible = await nodes.VisibleIds(preview).Where(v => onScreen.Contains(v)).ToListAsync(ct);
        var fresh = added.Append(id).ToList();
        var rows = await Project(edges.Where(e =>
                visible.Contains(e.SourceItemId) && visible.Contains(e.TargetItemId)
                && (fresh.Contains(e.SourceItemId) || fresh.Contains(e.TargetItemId))))
            .Take(MaxEdges + 1).ToListAsync(ct);

        return new GraphResponse(id, await BuildNodesAsync(fresh, preview, ct), rows.Take(MaxEdges).ToList(),
            total > query.Offset + added.Count || rows.Count > MaxEdges, total);
    }

    public async Task<GraphNodeDetail> NodeAsync(Guid id, bool includeUnpublished, CancellationToken ct)
    {
        var preview = Preview(includeUnpublished);
        await EnsureVisibleAsync(id, preview, ct);
        var visible = nodes.VisibleIds(preview);
        var edges = Edges(preview, null).Where(e =>
            (e.SourceItemId == id && visible.Contains(e.TargetItemId))
            || (e.TargetItemId == id && visible.Contains(e.SourceItemId)));

        var rows = await (from edge in edges
                          join type in db.RelationTypes on edge.RelationTypeId equals type.Id
                          orderby type.Code, edge.Id
                          select new { edge, type }).Take(MaxRelated + 1).ToListAsync(ct);
        var cut = rows.Count > MaxRelated;
        rows = rows.Take(MaxRelated).ToList();

        var others = rows.Select(r => r.edge.SourceItemId == id ? r.edge.TargetItemId : r.edge.SourceItemId).Distinct().ToList();
        var info = await nodes.GetAsync(others, ct);
        var relationIds = rows.Select(r => r.edge.Id).ToList();
        var links = await db.RelationReferences.AsNoTracking()
            .Where(r => relationIds.Contains(r.KnowledgeRelationId)).ToListAsync(ct);
        var sources = await citations.GetSourcesAsync(links.Select(l => l.ReferenceSourceId).Distinct().ToList(), ct);
        var byRelation = links.ToLookup(l => l.KnowledgeRelationId);

        var related = rows.Select(r =>
        {
            var outgoing = r.edge.SourceItemId == id;
            var other = info[outgoing ? r.edge.TargetItemId : r.edge.SourceItemId];
            var direction = r.type.IsSymmetric ? "both" : outgoing ? "out" : "in";
            return new RelatedConcept(r.edge.Id, r.type.Code,
                outgoing || r.type.IsSymmetric ? r.type.Label : r.type.InverseLabel,
                direction, r.edge.Certainty, r.edge.Context,
                new NodeRef(other.Id, other.Slug, other.Label, other.TypeCode),
                byRelation[r.edge.Id].Where(l => sources.ContainsKey(l.ReferenceSourceId))
                    .Select(l => sources[l.ReferenceSourceId] with { Locator = l.Locator, Note = l.Note }).ToList());
        }).ToList();

        var node = (await BuildNodesAsync([id], preview, ct)).Single();
        return new GraphNodeDetail(node, related, cut, await citations.GetForPublishedItemAsync(id, ct));
    }

    public async Task<IReadOnlyList<GraphNode>> SearchAsync(GraphSearchQuery query, CancellationToken ct)
    {
        var preview = Preview(query.IncludeUnpublished);
        var ids = await nodes.SearchAsync(query.Q!, preview, new NodeFilter(query.NodeTypes, query.SpecialtyId),
            query.Limit, ct);
        return await BuildNodesAsync(ids, preview, ct);
    }

    public async Task<GraphPath> PathAsync(PathQuery query, CancellationToken ct)
    {
        var preview = Preview(query.IncludeUnpublished);
        await EnsureVisibleAsync(query.From, preview, ct);
        await EnsureVisibleAsync(query.To, preview, ct);
        var visible = nodes.VisibleIds(preview);
        var edges = Edges(preview, await TypeIdsAsync(query.RelationTypes, ct))
            .Where(e => visible.Contains(e.SourceItemId) && visible.Contains(e.TargetItemId));
        var symmetric = (await db.RelationTypes.Where(t => t.IsSymmetric).Select(t => t.Id).ToListAsync(ct)).ToHashSet();

        // Breadth-first search finds a shortest path; 'cameFrom' remembers the edge used to reach each node.
        var cameFrom = new Dictionary<Guid, (Guid Previous, Guid Edge)> { [query.From] = default };
        List<Guid> frontier = [query.From];
        var truncated = false;
        for (var length = 1; length <= query.MaxLength && frontier.Count > 0 && !cameFrom.ContainsKey(query.To); length++)
        {
            var current = frontier;
            var step = await edges
                .Where(e => current.Contains(e.SourceItemId) || current.Contains(e.TargetItemId))
                .OrderBy(e => e.Id)
                .Select(e => new { e.Id, e.SourceItemId, e.TargetItemId, e.RelationTypeId })
                .Take(MaxFrontierEdges + 1).ToListAsync(ct);
            truncated |= step.Count > MaxFrontierEdges;

            var members = current.ToHashSet();
            var next = new List<Guid>();
            foreach (var edge in step)
            {
                var anyDirection = !query.Directed || symmetric.Contains(edge.RelationTypeId);
                if (members.Contains(edge.SourceItemId)) Visit(edge.SourceItemId, edge.TargetItemId, edge.Id);
                if (anyDirection && members.Contains(edge.TargetItemId)) Visit(edge.TargetItemId, edge.SourceItemId, edge.Id);
            }
            frontier = next;
            if (cameFrom.Count >= MaxPathVisits) { truncated = true; break; }

            void Visit(Guid from, Guid to, Guid edgeId)
            {
                if (cameFrom.ContainsKey(to)) return;
                cameFrom[to] = (from, edgeId);
                next.Add(to);
            }
        }

        if (!cameFrom.ContainsKey(query.To)) return new GraphPath(false, null, [], [], truncated);

        var nodeIds = new List<Guid> { query.To };
        var edgeIds = new List<Guid>();
        for (var at = query.To; at != query.From; at = cameFrom[at].Previous)
        {
            edgeIds.Add(cameFrom[at].Edge);
            nodeIds.Add(cameFrom[at].Previous);
        }
        nodeIds.Reverse();
        edgeIds.Reverse();

        var pathEdges = await Project(edges.Where(e => edgeIds.Contains(e.Id))).ToListAsync(ct);
        return new GraphPath(true, edgeIds.Count, await BuildNodesAsync(nodeIds, preview, ct),
            edgeIds.Select(id => pathEdges.Single(e => e.Id == id)).ToList(), false);
    }

    /// <summary>
    /// The separate graph of material waiting for review: submitted or under-review relationships between waiting
    /// concepts. Drafts, rejected work and anything published are left out, and nothing here changes the real graph.
    /// </summary>
    public async Task<GraphResponse> UnreviewedAsync(CancellationToken ct)
    {
        await unreviewed.EnsureEnabledAsync(ct);
        var waiting = unreviewed.WaitingIds();
        var edges = db.KnowledgeRelations.AsNoTracking().Where(e =>
            (e.Status == RelationStatus.Submitted || e.Status == RelationStatus.UnderReview)
            && waiting.Contains(e.SourceItemId) && waiting.Contains(e.TargetItemId));

        var total = await waiting.CountAsync(ct);
        var selected = await waiting
            .OrderByDescending(id => edges.Count(e => e.SourceItemId == id || e.TargetItemId == id))
            .ThenBy(id => id).Take(GraphQuery.MaxNodes).ToListAsync(ct);
        var (resultEdges, edgesCut) = await EdgesAmongAsync(edges, selected, ct);

        var info = await nodes.GetAsync(selected, ct);
        var list = selected.Where(info.ContainsKey).Select(id => info[id]).Select(n => new GraphNode(n.Id, n.Slug,
            n.Label, n.TypeCode, n.Summary,
            resultEdges.Count(e => e.SourceId == n.Id || e.TargetId == n.Id), n.SpecialtyIds, n.IsPublished)).ToList();
        return new GraphResponse(null, list, resultEdges, total > selected.Count || edgesCut, total);
    }

    // ----- helpers -----

    /// <summary>Drafts are shown only to authors who ask for them.</summary>
    private bool Preview(bool requested) => requested && user.IsAuthor();

    private IQueryable<KnowledgeRelation> Edges(bool preview, List<Guid>? typeIds)
    {
        var edges = db.KnowledgeRelations.AsNoTracking();
        edges = preview
            ? edges.Where(e => e.Status != RelationStatus.Rejected && e.Status != RelationStatus.Retired)
            : edges.Where(e => e.Status == RelationStatus.Published);
        return typeIds is null ? edges : edges.Where(e => typeIds.Contains(e.RelationTypeId));
    }

    /// <summary>Resolves codes to ids; null means no filter. Aliased codes resolve to their stored type.</summary>
    private async Task<List<Guid>?> TypeIdsAsync(string[]? codes, CancellationToken ct)
    {
        var wanted = codes?.Where(c => !string.IsNullOrWhiteSpace(c)).Select(c => c.ToUpperInvariant()).ToList();
        if (wanted is not { Count: > 0 }) return null;
        return await db.RelationTypes.Where(t => wanted.Contains(t.Code))
            .Select(t => t.CanonicalTypeId ?? t.Id).ToListAsync(ct);
    }

    /// <summary>Unseen matching neighbours of the frontier, those with the most links to it first.</summary>
    private static IQueryable<Guid> NeighborsOf(IQueryable<KnowledgeRelation> edges, List<Guid> frontier,
        List<Guid> seen, IQueryable<Guid> matching, GraphDirection direction)
    {
        var outgoing = edges.Where(e => frontier.Contains(e.SourceItemId)).Select(e => new { Id = e.TargetItemId });
        var incoming = edges.Where(e => frontier.Contains(e.TargetItemId)).Select(e => new { Id = e.SourceItemId });
        var all = direction switch
        {
            GraphDirection.Out => outgoing,
            GraphDirection.In => incoming,
            _ => outgoing.Concat(incoming),
        };
        return all.Where(x => !seen.Contains(x.Id) && matching.Contains(x.Id))
            .GroupBy(x => x.Id)
            .OrderByDescending(g => g.Count()).ThenBy(g => g.Key)
            .Select(g => g.Key);
    }

    private async Task<(List<GraphEdge> Edges, bool Truncated)> EdgesAmongAsync(IQueryable<KnowledgeRelation> edges,
        List<Guid> ids, CancellationToken ct)
    {
        var rows = await Project(edges.Where(e => ids.Contains(e.SourceItemId) && ids.Contains(e.TargetItemId)))
            .Take(MaxEdges + 1).ToListAsync(ct);
        return (rows.Take(MaxEdges).ToList(), rows.Count > MaxEdges);
    }

    private IQueryable<GraphEdge> Project(IQueryable<KnowledgeRelation> edges) =>
        from edge in edges
        join type in db.RelationTypes on edge.RelationTypeId equals type.Id
        orderby edge.Id
        select new GraphEdge(edge.Id, edge.SourceItemId, edge.TargetItemId, type.Code, type.Label, !type.IsSymmetric,
            edge.Certainty, edge.Context, edge.Status);

    private async Task<IReadOnlyList<GraphNode>> BuildNodesAsync(IReadOnlyList<Guid> ids, bool preview, CancellationToken ct)
    {
        var info = await nodes.GetAsync(ids.ToList(), ct);
        var visible = nodes.VisibleIds(preview);
        var edges = Edges(preview, null);
        var list = ids.ToList();

        // Degree counts every visible relationship, including those leading outside this response.
        var outgoing = await edges.Where(e => list.Contains(e.SourceItemId) && visible.Contains(e.TargetItemId))
            .GroupBy(e => e.SourceItemId).Select(g => new { g.Key, Count = g.Count() }).ToListAsync(ct);
        var incoming = await edges.Where(e => list.Contains(e.TargetItemId) && visible.Contains(e.SourceItemId))
            .GroupBy(e => e.TargetItemId).Select(g => new { g.Key, Count = g.Count() }).ToListAsync(ct);
        var degree = outgoing.Concat(incoming).GroupBy(x => x.Key).ToDictionary(g => g.Key, g => g.Sum(x => x.Count));

        return ids.Where(info.ContainsKey).Select(id => info[id]).Select(n => new GraphNode(n.Id, n.Slug, n.Label,
            n.TypeCode, n.Summary, degree.GetValueOrDefault(n.Id), n.SpecialtyIds, n.IsPublished)).ToList();
    }

    private async Task EnsureVisibleAsync(Guid id, bool preview, CancellationToken ct)
    {
        if (!await nodes.VisibleIds(preview).AnyAsync(v => v == id, ct)) throw AppException.NotFound("Concept");
    }
}
