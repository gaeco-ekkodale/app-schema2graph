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
using Gaeco.Schema2Graph.Domain.Models;

namespace Gaeco.Schema2Graph.Domain.Graph;

/// <summary>An element of the tree; <paramref name="DataPointIds"/> are the BACtwin data points linked to it.</summary>
public sealed record TreeElement(
    Guid Id,
    string? Name,
    string ClassificationIdentifier,
    string Classification,
    string? IfcGlobalId,
    IReadOnlyList<Guid> DataPointIds);

public sealed record TreeSpace(Guid Id, string? Name, string? IfcGlobalId, IReadOnlyList<Guid> DataPointIds, IReadOnlyList<TreeElement> Elements);

public sealed record TreeStorey(
    Guid Id,
    string? Name,
    string? IfcGlobalId,
    IReadOnlyList<Guid> DataPointIds,
    IReadOnlyList<TreeSpace> Spaces,
    IReadOnlyList<TreeElement> Elements);

public sealed record TreeModel(Guid Id, string? Name, string? IfcGlobalId, IReadOnlyList<Guid> DataPointIds);

/// <summary>
/// A building with its storeys, spaces and elements. Data points can hang at every level
/// (mont:isAbout ranges over IfcBuilding, IfcBuildingStorey, IfcSpace and IfcElement).
/// </summary>
public sealed record BuildingTree(
    Guid Id,
    string? Name,
    string ClassificationIdentifier,
    IReadOnlyList<Guid> DataPointIds,
    IReadOnlyList<TreeModel> IfcBuildings,
    IReadOnlyList<TreeStorey> Storeys)
{
    /// <summary>Every element of the tree, with the storey and space it sits in.</summary>
    public IEnumerable<(TreeElement Element, TreeStorey Storey, TreeSpace? Space)> AllElements()
    {
        foreach (var storey in Storeys)
        {
            foreach (var element in storey.Elements)
                yield return (element, storey, null);
            foreach (var space in storey.Spaces)
            foreach (var element in space.Elements)
                yield return (element, storey, space);
        }
    }
}

/// <summary>
/// Derives building -> storey -> space -> element from the relations the importers write:
/// <code>
/// IBPDI Building -BuildingHasIfcBuilding-> IfcBuilding
/// IfcBuilding -aggregates-> IfcBuildingStorey -aggregates-> IfcSpace
/// IfcBuildingStorey (or IfcSpace) -containsElement-> IfcDoor, IfcWall, ...
/// </code>
/// </summary>
public static class BuildingTreeBuilder
{
    /// <summary>The relations to follow downwards when loading a building subgraph.</summary>
    public static IReadOnlyCollection<string> DownwardRelations(GraphVocabulary vocabulary) =>
        [.. vocabulary.BuildingToModelRelations, vocabulary.AggregatesRelation, vocabulary.ContainsElementRelation];

    /// <summary>
    /// The data points linked to a node of the tree. mont:isAbout is shared with the AAS links of
    /// AASX, so only edges whose subject is a BACtwin data point count.
    /// </summary>
    public static IReadOnlyList<Guid> DataPoints(GraphSnapshot graph, Guid id) =>
        [.. graph.Incoming(id, S2g.IsAbout)
            .Where(e => graph.Node(e.SubjectId)?.ClassificationIdentifier == S2g.BactwinDataPoint)
            .Select(e => e.SubjectId)
            .Distinct()];

    /// <summary>Builds the tree, or null when the root is not in the snapshot.</summary>
    public static BuildingTree? Build(GraphSnapshot graph, Guid rootId, GraphVocabulary vocabulary)
    {
        var root = graph.Node(rootId);
        if (root is null)
            return null;

        var ifcBuildings = FindIfcBuildings(graph, root, vocabulary)
            .OrderBy(n => n.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();

        var storeys = new List<TreeStorey>();
        var seenStoreys = new HashSet<Guid>();

        foreach (var ifcBuilding in ifcBuildings)
        {
            foreach (var storey in Children(graph, ifcBuilding.Id, vocabulary.AggregatesRelation, vocabulary.StoreyClass))
            {
                if (!seenStoreys.Add(storey.Id))
                    continue;

                var spaces = Children(graph, storey.Id, vocabulary.AggregatesRelation, vocabulary.SpaceClass)
                    .Select(space => new TreeSpace(space.Id, space.Name, space.IfcGlobalId, DataPoints(graph, space.Id),
                        Elements(graph, space.Id, vocabulary)))
                    .OrderBy(s => s.Name, NaturalComparer.Instance)
                    .ToList();

                storeys.Add(new TreeStorey(storey.Id, storey.Name, storey.IfcGlobalId, DataPoints(graph, storey.Id), spaces,
                    Elements(graph, storey.Id, vocabulary)));
            }
        }

        return new BuildingTree(
            root.Id,
            root.Name ?? ifcBuildings.FirstOrDefault()?.Name,
            root.ClassificationIdentifier,
            DataPoints(graph, root.Id),
            [.. ifcBuildings.Select(b => new TreeModel(b.Id, b.Name, b.IfcGlobalId, DataPoints(graph, b.Id)))],
            [.. storeys.OrderBy(s => s.Name, NaturalComparer.Instance)]);
    }

    /// <summary>
    /// The IfcBuilding nodes below the root: the root itself if it is one, otherwise everything of
    /// that class reachable through the model relations and aggregates (project -> site -> building).
    /// </summary>
    public static IReadOnlyList<ProjectedNode> FindIfcBuildings(GraphSnapshot graph, ProjectedNode root, GraphVocabulary vocabulary)
    {
        if (root.ClassificationIdentifier == vocabulary.IfcBuildingClass)
            return [root];

        var found = new List<ProjectedNode>();
        var visited = new HashSet<Guid> { root.Id };
        var frontier = new Queue<Guid>();

        foreach (var relation in vocabulary.BuildingToModelRelations)
        foreach (var edge in graph.Outgoing(root.Id, relation))
            if (visited.Add(edge.ObjectId))
                frontier.Enqueue(edge.ObjectId);

        while (frontier.Count > 0)
        {
            var node = graph.Node(frontier.Dequeue());
            if (node is null)
                continue;

            if (node.ClassificationIdentifier == vocabulary.IfcBuildingClass)
            {
                found.Add(node);
                continue;
            }

            // Only walk through the levels above the building, never into storeys or elements.
            if (node.ClassificationIdentifier != vocabulary.IfcProjectClass
                && node.ClassificationIdentifier != vocabulary.IfcSiteClass)
                continue;

            foreach (var edge in graph.Outgoing(node.Id, vocabulary.AggregatesRelation))
                if (visited.Add(edge.ObjectId))
                    frontier.Enqueue(edge.ObjectId);
        }

        return found;
    }

    private static IEnumerable<ProjectedNode> Children(GraphSnapshot graph, Guid parent, string relation, string classification) =>
        graph.Outgoing(parent, relation)
            .Select(e => graph.Node(e.ObjectId))
            .Where(n => n is not null && n.ClassificationIdentifier == classification)
            .Select(n => n!);

    private static List<TreeElement> Elements(GraphSnapshot graph, Guid container, GraphVocabulary vocabulary) =>
        [.. graph.Outgoing(container, vocabulary.ContainsElementRelation)
            .Select(e => graph.Node(e.ObjectId))
            .Where(n => n is not null
                        && !vocabulary.NonElementClasses.Contains(n.ClassificationIdentifier)
                        && !vocabulary.SpatialClasses.Contains(n.ClassificationIdentifier))
            .Select(n => ToElement(graph, n!))
            .OrderBy(e => e.Classification, StringComparer.Ordinal)
            .ThenBy(e => e.Name, NaturalComparer.Instance)];

    public static TreeElement ToElement(GraphSnapshot graph, ProjectedNode node) =>
        new(node.Id, node.Name, node.ClassificationIdentifier, NodeValues.LocalName(node.ClassificationIdentifier),
            node.IfcGlobalId, DataPoints(graph, node.Id));
}

/// <summary>Orders "Raum 2" before "Raum 10"; nulls last.</summary>
public sealed class NaturalComparer : IComparer<string?>
{
    public static readonly NaturalComparer Instance = new();

    public int Compare(string? x, string? y)
    {
        if (x is null) return y is null ? 0 : 1;
        if (y is null) return -1;

        int i = 0, j = 0;
        while (i < x.Length && j < y.Length)
        {
            if (char.IsDigit(x[i]) && char.IsDigit(y[j]))
            {
                int si = i, sj = j;
                while (i < x.Length && char.IsDigit(x[i])) i++;
                while (j < y.Length && char.IsDigit(y[j])) j++;
                var a = x[si..i].TrimStart('0');
                var b = y[sj..j].TrimStart('0');
                var c = a.Length != b.Length ? a.Length.CompareTo(b.Length) : string.CompareOrdinal(a, b);
                if (c != 0) return c;
            }
            else
            {
                var c = char.ToUpperInvariant(x[i]).CompareTo(char.ToUpperInvariant(y[j]));
                if (c != 0) return c;
                i++;
                j++;
            }
        }

        return (x.Length - i).CompareTo(y.Length - j);
    }
}
