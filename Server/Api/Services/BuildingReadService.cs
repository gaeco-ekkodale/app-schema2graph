// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

using Gaeco.Schema2Graph.Domain.Schema2Graph;
using Gaeco.Schema2Graph.Domain.Graph;
using Gaeco.Schema2Graph.Domain.Models;
using Gaeco.Schema2Graph.Domain.Repositories;

namespace Gaeco.Schema2Graph.Api.Services;

public sealed record BuildingModelRef(Guid Id, string? Name, string? IfcGlobalId);

public sealed record IfcFileRef(Guid Id, string? Name, string? Trade);

public sealed record BuildingSummary(
    Guid Id,
    string? Name,
    string? BuildingCode,
    string ClassificationIdentifier,
    string Classification,
    bool HasModel,
    IReadOnlyList<BuildingModelRef> IfcBuildings,
    IReadOnlyList<IfcFileRef> IfcFiles);

public sealed record ElementHit(
    Guid Id,
    string? Name,
    string ClassificationIdentifier,
    string Classification,
    string? IfcGlobalId,
    int DataPointCount,
    Guid? StoreyId,
    string? StoreyName,
    Guid? SpaceId,
    string? SpaceName);

/// <summary>The buildings, their structure and elements in the graph of one use case.</summary>
public class BuildingReadService(IProjectionRepository projection, IIfcFileRepository ifcFiles, GraphVocabulary vocabulary)
{
    private const int MaxDepth = 8;

    public async Task<IReadOnlyList<BuildingSummary>> GetBuildingsAsync(Guid useCaseId, CancellationToken cancellationToken)
    {
        var buildings = await projection.GetNodesByClassificationAsync(useCaseId, vocabulary.BuildingClasses, cancellationToken);
        var structure = await projection.GetNodesByClassificationAsync(useCaseId,
            [vocabulary.IfcProjectClass, vocabulary.IfcSiteClass, vocabulary.IfcBuildingClass], cancellationToken);

        var edges = new List<ProjectedEdge>();
        foreach (var relation in vocabulary.BuildingToModelRelations)
            edges.AddRange(await projection.GetEdgesAsync(useCaseId, relation, cancellationToken: cancellationToken));
        var structureIds = structure.Select(n => n.Id).ToHashSet();
        edges.AddRange((await projection.GetEdgesAsync(useCaseId, vocabulary.AggregatesRelation, cancellationToken: cancellationToken))
            .Where(e => structureIds.Contains(e.SubjectId)));

        var graph = new GraphSnapshot(buildings.Concat(structure), edges);
        var files = (await ifcFiles.GetAllAsync(cancellationToken))
            .Where(f => Guid.TryParse(f.UseCaseId, out var fileUseCase) && fileUseCase == useCaseId)
            .ToLookup(f => f.BuildingNodeId);

        var result = new List<BuildingSummary>();
        var covered = new HashSet<Guid>();

        foreach (var building in buildings)
        {
            var models = BuildingTreeBuilder.FindIfcBuildings(graph, building, vocabulary);
            covered.UnionWith(models.Select(m => m.Id));
            result.Add(Summary(building, models, files[building.Id]));
        }

        // IFC buildings no portfolio building points at (yet): listed on their own.
        foreach (var ifcBuilding in structure.Where(n => n.ClassificationIdentifier == vocabulary.IfcBuildingClass && !covered.Contains(n.Id)))
            result.Add(Summary(ifcBuilding, [ifcBuilding], []));

        return [.. result
            .OrderByDescending(b => b.HasModel)
            .ThenBy(b => b.Name, NaturalComparer.Instance)];
    }

    private BuildingSummary Summary(ProjectedNode node, IReadOnlyList<ProjectedNode> models, IEnumerable<IfcFile> files) =>
        new(node.Id, node.Name ?? models.FirstOrDefault()?.Name, node.Properties.GetValueOrDefault(vocabulary.BuildingCodeProperty),
            node.ClassificationIdentifier, NodeValues.LocalName(node.ClassificationIdentifier), models.Count > 0,
            [.. models.Select(m => new BuildingModelRef(m.Id, m.Name, m.IfcGlobalId))],
            [.. files.Select(f => new IfcFileRef(f.Id, f.Name, f.Trade))]);

    public async Task<BuildingTree?> GetTreeAsync(Guid useCaseId, Guid buildingId, CancellationToken cancellationToken)
    {
        var graph = await projection.LoadSubgraphAsync(useCaseId, buildingId, BuildingTreeBuilder.DownwardRelations(vocabulary),
            S2g.IsAbout, MaxDepth, cancellationToken);
        return BuildingTreeBuilder.Build(graph, buildingId, vocabulary);
    }

    public async Task<IReadOnlyList<ElementHit>?> SearchAsync(Guid useCaseId, Guid? buildingId, string? query, int limit, CancellationToken cancellationToken)
    {
        if (buildingId is { } id)
        {
            var tree = await GetTreeAsync(useCaseId, id, cancellationToken);
            if (tree is null)
                return null;

            return [.. tree.AllElements()
                .Where(x => Matches(x.Element, query))
                .Take(limit)
                .Select(x => new ElementHit(x.Element.Id, x.Element.Name, x.Element.ClassificationIdentifier,
                    x.Element.Classification, x.Element.IfcGlobalId, x.Element.DataPointIds.Count,
                    x.Storey.Id, x.Storey.Name, x.Space?.Id, x.Space?.Name))];
        }

        var excluded = vocabulary.SpatialClasses.Concat(vocabulary.NonElementClasses).Append(S2g.BactwinDataPoint).ToList();
        var nodes = await projection.SearchElementsAsync(useCaseId, query, excluded, limit, cancellationToken);
        var links = (await projection.GetIncomingEdgesAsync(useCaseId, nodes.Select(n => n.Id), [S2g.IsAbout], S2g.BactwinDataPoint, cancellationToken))
            .GroupBy(e => e.ObjectId).ToDictionary(g => g.Key, g => g.Count());

        return [.. nodes.Select(n => new ElementHit(n.Id, n.Name, n.ClassificationIdentifier,
            NodeValues.LocalName(n.ClassificationIdentifier), n.IfcGlobalId, links.GetValueOrDefault(n.Id), null, null, null, null))];
    }

    private static bool Matches(TreeElement element, string? query)
    {
        if (string.IsNullOrWhiteSpace(query))
            return true;
        var q = query.Trim();
        return (element.Name?.Contains(q, StringComparison.OrdinalIgnoreCase) ?? false)
               || element.Classification.Contains(q, StringComparison.OrdinalIgnoreCase)
               || (element.IfcGlobalId?.Contains(q, StringComparison.Ordinal) ?? false);
    }

    /// <summary>
    /// The building (portfolio or IFC building) a location belongs to: walks up aggregates / containsElement
    /// and the model relations from the location to the topmost node.
    /// </summary>
    public async Task<Guid> FindBuildingRootAsync(Guid useCaseId, Guid locationId, CancellationToken cancellationToken)
    {
        var upward = BuildingTreeBuilder.DownwardRelations(vocabulary).ToList();
        var current = locationId;
        var seen = new HashSet<Guid> { current };
        for (var i = 0; i < MaxDepth + 2; i++)
        {
            var parents = await projection.GetIncomingEdgesAsync(useCaseId, [current], upward, cancellationToken: cancellationToken);
            var parent = parents.Select(e => e.SubjectId).FirstOrDefault(id => !seen.Contains(id));
            if (parent == Guid.Empty)
                break;
            seen.Add(parent);
            current = parent;
        }

        return current;
    }

    /// <summary>The BACtwin data points linked to the building of the location or anything below it (PBI 9910).</summary>
    public async Task<IReadOnlyList<BactwinCandidate>> GetBactwinCandidatesAsync(Guid useCaseId, Guid locationId, CancellationToken cancellationToken)
    {
        var root = await FindBuildingRootAsync(useCaseId, locationId, cancellationToken);
        var tree = await GetTreeAsync(useCaseId, root, cancellationToken);
        var ids = new HashSet<Guid>();
        if (tree is not null)
        {
            ids.UnionWith(tree.DataPointIds);
            ids.UnionWith(tree.IfcBuildings.SelectMany(b => b.DataPointIds));
            foreach (var storey in tree.Storeys)
            {
                ids.UnionWith(storey.DataPointIds);
                ids.UnionWith(storey.Spaces.SelectMany(sp => sp.DataPointIds));
            }

            ids.UnionWith(tree.AllElements().SelectMany(x => x.Element.DataPointIds));
        }

        var nodes = await projection.GetNodesAsync(useCaseId, ids, cancellationToken);
        return [.. nodes.Where(n => n.ClassificationIdentifier == S2g.BactwinDataPoint)
            .Select(n => new BactwinCandidate(n.Id,
                n.Properties.GetValueOrDefault(S2g.BactwinBas),
                n.Properties.GetValueOrDefault(S2g.BactwinName) ?? n.Name,
                n.Properties.GetValueOrDefault(S2g.BactwinDescription)))
            .OrderBy(c => c.Bas, StringComparer.Ordinal)];
    }

    /// <summary>A node of the location picker with its classification, or null when unknown.</summary>
    public Task<ProjectedNode?> GetNodeAsync(Guid useCaseId, Guid id, CancellationToken cancellationToken) => projection.GetNodeAsync(useCaseId, id, cancellationToken);
}
