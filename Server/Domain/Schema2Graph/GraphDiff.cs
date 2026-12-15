// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

using Gaeco.Graph.Contracts;

namespace Gaeco.Schema2Graph.Domain.Schema2Graph;

/// <summary>A node as last written by the app.</summary>
public sealed class WrittenNode
{
    public string ClassIri { get; set; } = string.Empty;

    public string Path { get; set; } = string.Empty;

    public string ElementKey { get; set; } = string.Empty;

    public Dictionary<string, string> Properties { get; set; } = new(StringComparer.Ordinal);
}

public sealed record WrittenRelation(Guid Subject, string Predicate, Guid Object);

/// <summary>What the app sent for one plant (stored with the import): the base of the preview of the next write.</summary>
public sealed class WrittenState
{
    public Dictionary<Guid, WrittenNode> Nodes { get; set; } = [];

    public List<WrittenRelation> Relations { get; set; } = [];

    public static WrittenState From(PlannedGraph plan) => new()
    {
        Nodes = plan.Nodes.ToDictionary(n => n.Id, n => new WrittenNode
        {
            ClassIri = n.ClassIri, Path = n.Path, ElementKey = n.ElementKey,
            Properties = GraphDiff.Written(n.Properties),
        }),
        Relations = [.. GraphDiff.Written(plan.Relations).Select(r => new WrittenRelation(r.Subject, r.Predicate, r.Object))],
    };
}

/// <summary>One change a write makes against the previous write of the plant.</summary>
/// <param name="Type">One of <see cref="NodeUpserted"/>, <see cref="NodeWithdrawn"/>, <see cref="RelationUpserted"/>, <see cref="RelationWithdrawn"/>.</param>
/// <param name="Values">For a node: the values that change; null for a value the write no longer states.</param>
public sealed record GraphChange(
    string Type,
    Guid? NodeId = null,
    string? ClassIri = null,
    IReadOnlyDictionary<string, string?>? Values = null,
    Guid? Subject = null,
    string? Predicate = null,
    Guid? Object = null)
{
    public const string NodeUpserted = "node.upserted";
    public const string NodeWithdrawn = "node.deleted";
    public const string RelationUpserted = "relation.upserted";
    public const string RelationWithdrawn = "relation.deleted";
}

/// <summary>The changes of one write and their counts.</summary>
public sealed class WritePlan
{
    public List<GraphChange> Changes { get; } = [];

    public int NodesCreated { get; set; }

    public int NodesChanged { get; set; }

    public int NodesDeleted { get; set; }

    public int RelationsCreated { get; set; }

    public int RelationsDeleted { get; set; }

    public bool Unchanged => Changes.Count == 0;
}

/// <summary>
/// The graph statements of a plant (docs/developer/01-architecture.md, "Writing"). A write
/// sends the complete plant as one snapshot batch of its source: what it no longer contains, the event
/// router withdraws. <see cref="Plan"/> shows what that changes against the previous write.
/// </summary>
public static class GraphDiff
{
    /// <summary>The node properties that go into the graph (without the RDF-only ones).</summary>
    public static Dictionary<string, string> Written(IReadOnlyDictionary<string, string> properties) =>
        properties.Where(p => !S2g.RdfOnly.Contains(p.Key)).ToDictionary(p => p.Key, p => p.Value, StringComparer.Ordinal);

    /// <summary>The relations that go into the graph (without <c>s223:mapsTo</c>).</summary>
    public static IEnumerable<PlannedRelation> Written(IEnumerable<PlannedRelation> relations) =>
        relations.Where(r => !S2g.RdfOnly.Contains(r.Predicate));

    /// <summary>What writing <paramref name="desired"/> changes against <paramref name="previous"/>.</summary>
    public static WritePlan Plan(PlannedGraph desired, WrittenState? previous)
    {
        previous ??= new WrittenState();
        var result = new WritePlan();

        foreach (var node in desired.Nodes)
        {
            var values = Written(node.Properties);
            if (!previous.Nodes.TryGetValue(node.Id, out var before))
            {
                result.Changes.Add(new GraphChange(GraphChange.NodeUpserted, node.Id, node.ClassIri,
                    values.ToDictionary(p => p.Key, p => (string?)p.Value, StringComparer.Ordinal)));
                result.NodesCreated++;
                continue;
            }

            var changes = new Dictionary<string, string?>(StringComparer.Ordinal);
            foreach (var (k, v) in values)
                if (!before.Properties.TryGetValue(k, out var old) || old != v)
                    changes[k] = v;
            foreach (var k in before.Properties.Keys.Where(k => !values.ContainsKey(k)))
                changes[k] = null;
            if (changes.Count > 0)
            {
                result.Changes.Add(new GraphChange(GraphChange.NodeUpserted, node.Id, node.ClassIri, changes));
                result.NodesChanged++;
            }
        }

        var existing = previous.Relations.Select(r => (r.Subject, r.Predicate, r.Object)).ToHashSet();
        var desiredRelations = Written(desired.Relations).Select(r => (r.Subject, r.Predicate, r.Object)).ToHashSet();
        foreach (var (s, p, o) in desiredRelations.Where(r => !existing.Contains(r)))
        {
            result.Changes.Add(new GraphChange(GraphChange.RelationUpserted, Subject: s, Predicate: p, Object: o));
            result.RelationsCreated++;
        }

        foreach (var (s, p, o) in existing.Where(r => !desiredRelations.Contains(r)))
        {
            result.Changes.Add(new GraphChange(GraphChange.RelationWithdrawn, Subject: s, Predicate: p, Object: o));
            result.RelationsDeleted++;
        }

        var desiredIds = desired.Nodes.Select(n => n.Id).ToHashSet();
        foreach (var (id, node) in previous.Nodes.Where(n => !desiredIds.Contains(n.Key)))
        {
            result.Changes.Add(new GraphChange(GraphChange.NodeWithdrawn, id, node.ClassIri));
            result.NodesDeleted++;
        }

        return result;
    }

    /// <summary>
    /// The complete plant as the events of one snapshot batch, nodes before the relations that use them,
    /// without the closing <see cref="BatchCompleted"/>.
    /// </summary>
    public static IEnumerable<InboxEvent> Snapshot(PlannedGraph desired, Guid useCaseId, string source, string batchId, string? actor)
    {
        foreach (var node in desired.Nodes)
            yield return new NodeUpserted
            {
                UseCaseId = useCaseId, Source = source, BatchId = batchId, Actor = actor,
                NodeId = Key(node.Id),
                Classification = node.ClassIri,
                Values = Written(node.Properties).ToDictionary(p => p.Key, p => (string?)p.Value, StringComparer.Ordinal),
            };

        foreach (var relation in Written(desired.Relations).DistinctBy(r => (r.Subject, r.Predicate, r.Object)))
            yield return Relation(relation.Subject, relation.Predicate, relation.Object, useCaseId, source, batchId, actor);
    }

    /// <summary>The relations as the events of one snapshot batch, e.g. the BACtwin links of a plant.</summary>
    public static IEnumerable<InboxEvent> Snapshot(IEnumerable<WrittenRelation> relations, Guid useCaseId, string source, string batchId, string? actor) =>
        relations.Distinct().Select(r => Relation(r.Subject, r.Predicate, r.Object, useCaseId, source, batchId, actor));

    /// <summary>A node id as the graph names it: a GUID, lower case with hyphens.</summary>
    public static string Key(Guid id) => id.ToString("D");

    private static RelationUpserted Relation(Guid subject, string predicate, Guid @object, Guid useCaseId, string source, string batchId, string? actor) =>
        new()
        {
            UseCaseId = useCaseId, Source = source, BatchId = batchId, Actor = actor,
            Subject = Key(subject), Predicate = predicate, Object = Key(@object),
        };
}
