// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

using VDS.RDF;
using VDS.RDF.Parsing;
using VDS.RDF.Shacl;
using VDS.RDF.Writing;

namespace Gaeco.Schema2Graph.Domain.Schema2Graph;

/// <summary>One SHACL result on a node of the plant.</summary>
public sealed record ShaclViolation(
    string? ElementKey,
    Guid? NodeId,
    string FocusNode,
    string? NodeName,
    string? Path,
    string Shape,
    string Constraint,
    string Severity,
    string Message);

/// <summary>Result of check 5: violations block writing, warnings and infos are shown.</summary>
public sealed record ShaclReport(bool Conforms, IReadOnlyList<ShaclViolation> Violations, IReadOnlyList<ShaclViolation> Warnings, int TripleCount);

/// <summary>
/// Validates the planned plant graph as RDF against the SHACL shapes of the pinned 223P (check 5). The data
/// graph is the plant plus the ontology (for <c>rdfs:subClassOf</c> and the punned enumerations); results are
/// reported for plant nodes only. Relations to nodes outside the plant (location, <c>mont:isAbout</c>) are not
/// part of the data graph: their ends are IFC/mont nodes the 223P shapes do not know.
/// </summary>
public sealed class ShaclValidator(S223Ontology ontology)
{
    private const string Sh = "http://www.w3.org/ns/shacl#";

    /// <summary>
    /// Messages of the SPARQL constraints left out because dotNetRDF 3.3 evaluates them wrongly: the documentation
    /// checks of the ontology itself and the "double-counting" warning throw ("BIND to a variable that has previously
    /// been declared" when $this is pre-bound in a UNION); the reference-location check reports every sensor
    /// although no <c>s223:hasReferenceLocation</c> exists (pyshacl: no result). None of them is about the G318 plant.
    /// </summary>
    public static readonly string[] DotNetRdfDefects = ["must have an rdfs:", "double-counting", "has a reference location, but its"];

    private static readonly string[] SkippedPredicates = [S2g.IsAbout, S2g.HasPhysicalLocation];

    /// <summary>The value-carrying node properties that are relations to IRIs in RDF.</summary>
    private static readonly string[] IriProperties = [S2g.HasMedium, S2g.HasQuantityKind, S2g.HasEnumerationKind, S2g.HasRole];

    private readonly Lazy<ShapesGraph> _shapes = new(() => new ShapesGraph(ShapesOf(ontology.Graph)));

    /// <summary>
    /// 223P declares its shapes as <c>s223:Class, sh:NodeShape</c> and relies on implicit class targets.
    /// dotNetRDF only treats a node shape as implicit class target when it is an <c>rdfs:Class</c> itself (it does
    /// not follow <c>s223:Class rdfs:subClassOf rdfs:Class</c>): every <c>s223:Class</c> is typed <c>rdfs:Class</c> here.
    /// </summary>
    public static IGraph ShapesOf(IGraph ontologyGraph)
    {
        var g = new VDS.RDF.Graph();
        g.Merge(ontologyGraph);
        var type = g.CreateUriNode(new Uri(RdfSpecsHelper.RdfType));
        var rdfsClass = g.CreateUriNode(new Uri(NamespaceMapper.RDFS + "Class"));
        var s223Class = g.CreateUriNode(new Uri(S2g.S223 + "Class"));
        foreach (var subject in g.GetTriplesWithPredicateObject(type, s223Class).Select(t => t.Subject).Where(n => !n.Equals(s223Class)).ToList())
            g.Assert(subject, type, rdfsClass);

        // SPARQL constraints dotNetRDF evaluates wrongly (docs/developer/01-architecture.md).
        var sparql = g.CreateUriNode(new Uri(Sh + "sparql"));
        var message = g.CreateUriNode(new Uri(Sh + "message"));
        foreach (var t in g.GetTriplesWithPredicate(sparql).ToList())
        {
            var text = g.GetTriplesWithSubjectPredicate(t.Object, message).Select(m => m.Object).OfType<ILiteralNode>().FirstOrDefault()?.Value ?? string.Empty;
            if (DotNetRdfDefects.Any(d => text.Contains(d, StringComparison.Ordinal)))
                g.Retract(t);
        }

        return g;
    }

    public static Uri NodeUri(Guid id) => new($"urn:uuid:{id}");

    /// <summary>The plant graph as RDF (without the ontology).</summary>
    public static IGraph ToRdf(PlannedGraph plan)
    {
        var g = new VDS.RDF.Graph();
        var type = g.CreateUriNode(new Uri(RdfSpecsHelper.RdfType));
        var label = g.CreateUriNode(new Uri(NamespaceMapper.RDFS + "label"));
        var subClassOf = g.CreateUriNode(new Uri(NamespaceMapper.RDFS + "subClassOf"));
        var ids = plan.Nodes.Select(n => n.Id).ToHashSet();

        foreach (var node in plan.Nodes)
        {
            var s = g.CreateUriNode(NodeUri(node.Id));
            g.Assert(s, type, g.CreateUriNode(new Uri(node.ClassIri)));
            g.Assert(s, label, g.CreateLiteralNode(node.Name));
            foreach (var p in IriProperties)
                if (node.Properties.TryGetValue(p, out var value))
                    g.Assert(s, g.CreateUriNode(new Uri(p)), g.CreateUriNode(new Uri(ValueIri(p, value))));
        }

        foreach (var r in plan.Relations.Where(r => !SkippedPredicates.Contains(r.Predicate) && ids.Contains(r.Subject) && ids.Contains(r.Object)))
            g.Assert(g.CreateUriNode(NodeUri(r.Subject)), g.CreateUriNode(new Uri(r.Predicate)), g.CreateUriNode(NodeUri(r.Object)));

        // mont extension: the timeseries reference is a 223P external reference (mont-schema2graph.ttl)
        g.Assert(g.CreateUriNode(new Uri(S2g.TimeseriesExternalReference)), subClassOf, g.CreateUriNode(new Uri(S2g.ExternalReference)));

        // QUDT quantity kinds are not part of 223p.ttl: type the ones used
        var quantityKind = g.CreateUriNode(new Uri(S2g.Qudt + "QuantityKind"));
        foreach (var qk in plan.Nodes.Select(n => n.Properties.GetValueOrDefault(S2g.HasQuantityKind)).OfType<string>().Distinct())
            g.Assert(g.CreateUriNode(new Uri(ValueIri(S2g.HasQuantityKind, qk))), type, quantityKind);
        return g;
    }

    /// <summary>Node property values are guideline enum keys (local names); RDF needs the IRIs.</summary>
    public static string ValueIri(string property, string value) =>
        value.Contains("://", StringComparison.Ordinal) ? value
        : property == S2g.HasQuantityKind ? S2g.QuantityKind + value
        : S2g.S223 + value;

    public static string ToTurtle(PlannedGraph plan)
    {
        var g = ToRdf(plan);
        g.NamespaceMap.AddNamespace("s223", new Uri(S2g.S223));
        g.NamespaceMap.AddNamespace("mont", new Uri(S2g.Mont));
        g.NamespaceMap.AddNamespace("qudt", new Uri(S2g.Qudt));
        g.NamespaceMap.AddNamespace("qk", new Uri(S2g.QuantityKind));
        return VDS.RDF.Writing.StringWriter.Write(g, new CompressingTurtleWriter());
    }

    public ShaclReport Validate(PlannedGraph plan)
    {
        var plant = ToRdf(plan);
        var data = new VDS.RDF.Graph();
        data.Merge(Support(plant));
        data.Merge(plant);

        var report = _shapes.Value.Validate(data);
        var byUri = plan.Nodes.ToDictionary(n => NodeUri(n.Id).AbsoluteUri, StringComparer.Ordinal);
        var violations = new List<ShaclViolation>();
        var warnings = new List<ShaclViolation>();
        foreach (var result in report.Results)
        {
            var focus = Iri(result.FocusNode) ?? result.FocusNode?.ToString() ?? string.Empty;
            if (!byUri.TryGetValue(focus, out var node))
                continue; // a result on the ontology itself
            var severity = Iri(result.Severity) is { } sev ? S2g.LocalName(sev) : "Violation";
            var item = new ShaclViolation(
                node.ElementKey, node.Id, focus, node.Name,
                result.ResultPath?.ToString(),
                Iri(result.SourceShape) ?? result.SourceShape?.ToString() ?? string.Empty,
                Iri(result.SourceConstraintComponent) is { } cc ? S2g.LocalName(cc) : result.SourceConstraintComponent?.ToString() ?? string.Empty,
                severity,
                result.Message?.Value ?? string.Empty);
            (severity == "Violation" ? violations : warnings).Add(item);
        }

        return new ShaclReport(violations.Count == 0, violations, warnings, plant.Triples.Count);
    }

    /// <summary>
    /// The part of the ontology the shapes need on the data side: the class hierarchy (sh:class and the SPARQL
    /// constraints use rdfs:subClassOf*) and every triple about the enumeration values the plant uses (types,
    /// composition of the media). Validating against the whole ontology as data takes minutes, this takes seconds.
    /// </summary>
    private IGraph Support(IGraph plant)
    {
        var g = new VDS.RDF.Graph();
        var source = ontology.Graph;
        var subClassOf = source.CreateUriNode(new Uri(NamespaceMapper.RDFS + "subClassOf"));
        g.Assert(source.GetTriplesWithPredicate(subClassOf));

        // seeds: the classes and enumeration values used, their superclasses, and the predicates used
        // (the closed-world constraints look up "?p a s223:Relation" and "?class sh:property/sh:path ?p")
        var plantNodes = plant.Triples.Select(t => t.Subject).ToHashSet();
        var iris = plant.Triples.Select(t => t.Object).Where(o => o.NodeType == NodeType.Uri && !plantNodes.Contains(o))
            .Concat(plant.Triples.Select(t => t.Predicate))
            .Select(n => ((IUriNode)n).Uri.AbsoluteUri)
            .ToHashSet(StringComparer.Ordinal);
        foreach (var iri in iris.ToList())
            iris.UnionWith(ontology.SuperClasses(iri));
        var todo = new Stack<INode>(iris
            .Where(i => i.StartsWith(S2g.S223, StringComparison.Ordinal) || i.StartsWith(S2g.Qudt, StringComparison.Ordinal))
            .Select(i => (INode)source.CreateUriNode(new Uri(i))));
        var seen = new HashSet<INode>();
        while (todo.Count > 0)
        {
            var node = todo.Pop();
            if (!seen.Add(node))
                continue;
            foreach (var t in source.GetTriplesWithSubject(node))
            {
                g.Assert(t);
                if (t.Object.NodeType == NodeType.Blank || (t.Object.NodeType == NodeType.Uri && t.Predicate.ToString().StartsWith(S2g.S223, StringComparison.Ordinal)))
                    todo.Push(t.Object);
            }
        }

        return g;
    }

    /// <summary>The IRI of a node, null for blank nodes and literals (dotNetRDF wraps result nodes).</summary>
    private static string? Iri(INode? node) =>
        node is { NodeType: NodeType.Uri } ? ((IUriNode)node).Uri.AbsoluteUri : null;
}
