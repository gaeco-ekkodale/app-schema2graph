// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

using System.Text.Json;
using Gaeco.Schema2Graph.Domain.Graph;
using Gaeco.Schema2Graph.Domain.Models;
using Gaeco.Schema2Graph.Domain.Repositories;
using Gaeco.Graph.Contracts;
using Gaeco.Graph.Projection;
using Microsoft.EntityFrameworkCore;
using GraphNode = Gaeco.Graph.Projection.Entities.ProjectedNode;
using GraphRelation = Gaeco.Graph.Projection.Entities.ProjectedRelation;

namespace Gaeco.Schema2Graph.Infrastructure.Repositories;

/// <summary>
/// <see cref="IProjectionRepository"/> over the tables of Gaeco.Graph.Projection: the active nodes of
/// a use case and its visible relations. Nodes whose id is no GUID are left out: Schema2Graph links
/// only to GUID nodes. A use case the projection does not list (not assigned, or hidden: its rows stay
/// until it is deleted) has no nodes and relations.
/// </summary>
public sealed class ProjectionRepository(IGraphQueries graph, IGraphProjectionProgress progress, Schema2GraphDbContext db) : IProjectionRepository
{
    private bool Assigned(Guid useCaseId) => progress.Current.UseCases.Contains(useCaseId);

    private IQueryable<GraphNode> Nodes(Guid useCaseId)
    {
        var assigned = Assigned(useCaseId);
        return graph.Nodes.Where(n => assigned && n.UseCaseId == useCaseId && n.Status == NodeStatus.Active);
    }

    private IQueryable<GraphRelation> Relations(Guid useCaseId)
    {
        var assigned = Assigned(useCaseId);
        return graph.VisibleRelations.Where(r => assigned && r.UseCaseId == useCaseId);
    }

    public async Task<ProjectedNode?> GetNodeAsync(Guid useCaseId, Guid id, CancellationToken cancellationToken = default)
    {
        var key = Key(id);
        var node = await Nodes(useCaseId).FirstOrDefaultAsync(n => n.NodeId == key, cancellationToken);
        return node is null ? null : Map(node);
    }

    public async Task<IReadOnlyList<ProjectedNode>> GetNodesAsync(Guid useCaseId, IEnumerable<Guid> ids, CancellationToken cancellationToken = default)
    {
        var keys = ids.Distinct().Select(Key).ToList();
        return keys.Count == 0 ? [] : MapAll(await Nodes(useCaseId).Where(n => keys.Contains(n.NodeId)).ToListAsync(cancellationToken));
    }

    public async Task<IReadOnlyList<ProjectedNode>> GetNodesByClassificationAsync(Guid useCaseId, IEnumerable<string> classifications,
        CancellationToken cancellationToken = default)
    {
        var list = classifications.ToList();
        return MapAll(await Nodes(useCaseId).Where(n => list.Contains(n.Classification)).ToListAsync(cancellationToken));
    }

    public async Task<IReadOnlyList<ProjectedEdge>> GetEdgesAsync(Guid useCaseId, string? propertyUri, Guid? subjectId = null, Guid? objectId = null,
        string? subjectClassification = null, CancellationToken cancellationToken = default)
    {
        var query = Relations(useCaseId);
        var nodes = Nodes(useCaseId);
        if (subjectClassification is not null)
            query = query.Where(r => nodes.Any(n => n.NodeId == r.Subject && n.Classification == subjectClassification));
        if (propertyUri is not null)
            query = query.Where(r => r.Predicate == propertyUri);
        if (subjectId is { } subject)
        {
            var key = Key(subject);
            query = query.Where(r => r.Subject == key);
        }

        if (objectId is { } @object)
        {
            var key = Key(@object);
            query = query.Where(r => r.Object == key);
        }

        return MapAll(await query.ToListAsync(cancellationToken));
    }

    public async Task<GraphSnapshot> LoadSubgraphAsync(Guid useCaseId, Guid rootId, IReadOnlyCollection<string> downwardRelations,
        string incomingPropertyUri, int maxDepth, CancellationToken cancellationToken = default)
    {
        var relations = downwardRelations.ToList();
        var reached = new HashSet<string>(StringComparer.Ordinal) { Key(rootId) };
        var edges = new List<GraphRelation>();
        var frontier = new List<string> { Key(rootId) };

        for (var depth = 0; depth < maxDepth && frontier.Count > 0; depth++)
        {
            var current = frontier;
            var next = await Relations(useCaseId)
                .Where(r => current.Contains(r.Subject) && relations.Contains(r.Predicate))
                .ToListAsync(cancellationToken);
            edges.AddRange(next);
            frontier = [.. next.Select(r => r.Object).Where(reached.Add)];
        }

        var reachedList = reached.ToList();
        var incoming = await Relations(useCaseId)
            .Where(r => r.Predicate == incomingPropertyUri && reachedList.Contains(r.Object))
            .ToListAsync(cancellationToken);
        edges.AddRange(incoming);

        var nodeIds = reached.Concat(incoming.Select(r => r.Subject)).Distinct().ToList();
        var nodes = await Nodes(useCaseId).Where(n => nodeIds.Contains(n.NodeId)).ToListAsync(cancellationToken);
        return new GraphSnapshot(MapAll(nodes), MapAll(edges));
    }

    public async Task<(int Nodes, int Edges)> CountAsync(CancellationToken cancellationToken = default)
    {
        var listed = progress.Current.UseCases.ToList();
        return (await graph.Nodes.CountAsync(n => listed.Contains(n.UseCaseId) && n.Status == NodeStatus.Active, cancellationToken),
            await graph.VisibleRelations.CountAsync(r => listed.Contains(r.UseCaseId), cancellationToken));
    }

    public async Task<IReadOnlyList<ProjectedEdge>> GetIncomingEdgesAsync(Guid useCaseId, IEnumerable<Guid> objectIds, IReadOnlyCollection<string> propertyUris,
        string? subjectClassification = null, CancellationToken cancellationToken = default)
    {
        var keys = objectIds.Distinct().Select(Key).ToList();
        if (keys.Count == 0)
            return [];
        var uris = propertyUris.ToList();
        var query = Relations(useCaseId).Where(r => keys.Contains(r.Object) && uris.Contains(r.Predicate));
        var nodes = Nodes(useCaseId);
        if (subjectClassification is not null)
            query = query.Where(r => nodes.Any(n => n.NodeId == r.Subject && n.Classification == subjectClassification));
        return MapAll(await query.ToListAsync(cancellationToken));
    }

    /// <summary>
    /// Nodes with a value under a property identifier ending in <c>/GlobalId</c> (as
    /// <see cref="NodeValues.IfcGlobalId"/> reads it), outside the excluded classifications, whose name,
    /// classification or GlobalId contains the query (case-insensitive).
    /// </summary>
    public async Task<IReadOnlyList<ProjectedNode>> SearchElementsAsync(Guid useCaseId, string? query, IReadOnlyCollection<string> excludedClassifications,
        int limit, CancellationToken cancellationToken = default)
    {
        if (!Assigned(useCaseId))
            return [];
        var excluded = excludedClassifications.ToArray();
        var pattern = string.IsNullOrWhiteSpace(query)
            ? "%"
            : "%" + query.Trim().Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_") + "%";
        var candidates = await db.Set<GraphNode>()
            .FromSqlInterpolated($"""
                SELECT n.* FROM graph_node n
                WHERE n.use_case_id = {useCaseId} AND n.status = {NodeStatus.Active}
                  AND NOT (n.classification = ANY ({excluded}))
                  AND EXISTS (SELECT 1 FROM jsonb_each_text(n.property_values) v WHERE v.key LIKE '%/GlobalId' AND v.value IS NOT NULL)
                  AND (n.classification ILIKE {pattern}
                       OR EXISTS (SELECT 1 FROM jsonb_each_text(n.property_values) v
                                  WHERE (v.key LIKE '%/Name' OR v.key LIKE '%/GlobalId') AND v.value ILIKE {pattern}))
                ORDER BY (SELECT v.value FROM jsonb_each_text(n.property_values) v WHERE v.key LIKE '%/Name' LIMIT 1) NULLS LAST
                LIMIT {limit}
                """)
            .AsNoTracking()
            .ToListAsync(cancellationToken);
        return MapAll(candidates);
    }

    private static string Key(Guid id) => id.ToString("D");

    private static List<ProjectedNode> MapAll(IEnumerable<GraphNode> nodes) =>
        [.. nodes.Select(Map).OfType<ProjectedNode>()];

    private static List<ProjectedEdge> MapAll(IEnumerable<GraphRelation> relations) =>
        [.. relations
            .Where(r => Guid.TryParse(r.Subject, out _) && Guid.TryParse(r.Object, out _))
            .Select(r => new ProjectedEdge { SubjectId = Guid.Parse(r.Subject), PropertyUri = r.Predicate, ObjectId = Guid.Parse(r.Object) })];

    private static ProjectedNode? Map(GraphNode node)
    {
        if (!Guid.TryParse(node.NodeId, out var id))
            return null;

        var values = JsonSerializer.Deserialize<Dictionary<string, string?>>(node.Values) ?? [];
        var properties = values.Where(v => v.Value is not null).ToDictionary(v => v.Key, v => v.Value!, StringComparer.Ordinal);
        return new ProjectedNode
        {
            Id = id,
            ClassificationIdentifier = node.Classification,
            Properties = properties,
            Name = NodeValues.Name(properties),
            IfcGlobalId = NodeValues.IfcGlobalId(properties),
        };
    }
}
