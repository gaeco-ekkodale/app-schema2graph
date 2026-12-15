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

namespace Gaeco.Schema2Graph.Domain.Schema2Graph;

/// <summary>A connection point a class requires by its SHACL shapes (<c>sh:qualifiedMinCount</c> on <c>s223:hasConnectionPoint</c>).</summary>
/// <param name="ConnectionPointClass">Inlet/OutletConnectionPoint IRI.</param>
/// <param name="MediumClass">The required medium class, null when the shape names none.</param>
/// <param name="IsViolation">False when the shape only warns.</param>
public sealed record RequiredConnectionPoint(string ConnectionPointClass, string? MediumClass, bool IsViolation);

/// <summary>
/// The pinned ASHRAE 223P ontology (<c>ontology/vendor/223p.ttl</c>, embedded): class names for the profile
/// check, the subclass hierarchy, the connection points each class requires, and the graph used as SHACL shapes.
/// Loaded once per process.
/// </summary>
public sealed class S223Ontology
{
    private static readonly Lazy<S223Ontology> Shared = new(() => Load());

    private readonly Dictionary<string, HashSet<string>> _superClasses = new(StringComparer.Ordinal);
    private readonly Dictionary<string, IReadOnlyList<RequiredConnectionPoint>> _required = new(StringComparer.Ordinal);

    public static S223Ontology Instance => Shared.Value;

    public IGraph Graph { get; }

    /// <summary>Every <c>s223:Class</c>, as full IRI.</summary>
    public IReadOnlySet<string> Classes { get; }

    private S223Ontology(IGraph graph)
    {
        Graph = graph;
        var rdfType = graph.CreateUriNode(new Uri(RdfSpecsHelper.RdfType));
        var s223Class = graph.CreateUriNode(new Uri(S2g.S223 + "Class"));
        Classes = graph.GetTriplesWithPredicateObject(rdfType, s223Class)
            .Select(t => t.Subject).OfType<IUriNode>().Select(n => n.Uri.AbsoluteUri).ToHashSet(StringComparer.Ordinal);

        var subClassOf = graph.CreateUriNode(new Uri(NamespaceMapper.RDFS + "subClassOf"));
        var direct = graph.GetTriplesWithPredicate(subClassOf)
            .Where(t => t.Subject is IUriNode && t.Object is IUriNode)
            .GroupBy(t => ((IUriNode)t.Subject).Uri.AbsoluteUri)
            .ToDictionary(g => g.Key, g => g.Select(t => ((IUriNode)t.Object).Uri.AbsoluteUri).ToList(), StringComparer.Ordinal);
        foreach (var cls in direct.Keys)
        {
            var all = new HashSet<string>(StringComparer.Ordinal);
            var todo = new Stack<string>(direct[cls]);
            while (todo.Count > 0)
            {
                var c = todo.Pop();
                if (!all.Add(c))
                    continue;
                foreach (var p in direct.GetValueOrDefault(c) ?? [])
                    todo.Push(p);
            }

            _superClasses[cls] = all;
        }
    }

    public static S223Ontology Load(Stream? ttl = null)
    {
        ttl ??= typeof(S223Ontology).Assembly.GetManifestResourceStream("Gaeco.Schema2Graph.Domain.223p.ttl")
                ?? throw new InvalidOperationException("Embedded 223p.ttl missing.");
        var graph = new VDS.RDF.Graph();
        using (var reader = new StreamReader(ttl))
            new TurtleParser().Load(graph, reader);
        return new S223Ontology(graph);
    }

    public bool IsClass(string iri) => Classes.Contains(iri);

    /// <summary>True when <paramref name="iri"/> is <paramref name="ancestor"/> or one of its subclasses.</summary>
    public bool IsA(string iri, string ancestor) =>
        iri == ancestor || (_superClasses.TryGetValue(iri, out var all) && all.Contains(ancestor));

    public IEnumerable<string> SuperClasses(string iri) => _superClasses.GetValueOrDefault(iri) ?? [];

    /// <summary>The connection points the class (and its superclasses) require.</summary>
    public IReadOnlyList<RequiredConnectionPoint> RequiredConnectionPoints(string classIri)
    {
        lock (_required)
        {
            if (_required.TryGetValue(classIri, out var cached))
                return cached;
        }

        const string sh = "http://www.w3.org/ns/shacl#";
        INode U(string iri) => Graph.CreateUriNode(new Uri(iri));
        var property = U(sh + "property");
        var path = U(sh + "path");
        var qualifiedMin = U(sh + "qualifiedMinCount");
        var qualifiedShape = U(sh + "qualifiedValueShape");
        var shClass = U(sh + "class");
        var shNode = U(sh + "node");
        var severity = U(sh + "severity");
        var hasCp = U(S2g.HasConnectionPoint);
        var hasMedium = U(S2g.HasMedium);

        var result = new List<RequiredConnectionPoint>();
        foreach (var cls in SuperClasses(classIri).Prepend(classIri))
        {
            foreach (var ps in Graph.GetTriplesWithSubjectPredicate(U(cls), property).Select(t => t.Object))
            {
                if (!Graph.GetTriplesWithSubjectPredicate(ps, path).Any(t => t.Object.Equals(hasCp))
                    || !Graph.GetTriplesWithSubjectPredicate(ps, qualifiedMin).Any())
                    continue;
                var shape = Graph.GetTriplesWithSubjectPredicate(ps, qualifiedShape).Select(t => t.Object).FirstOrDefault();
                if (shape is null)
                    continue;
                var cpClass = Graph.GetTriplesWithSubjectPredicate(shape, shClass).Select(t => t.Object).OfType<IUriNode>().FirstOrDefault();
                if (cpClass is null)
                    continue;
                string? medium = null;
                foreach (var node in Graph.GetTriplesWithSubjectPredicate(shape, shNode).Select(t => t.Object))
                foreach (var mp in Graph.GetTriplesWithSubjectPredicate(node, property).Select(t => t.Object))
                {
                    if (Graph.GetTriplesWithSubjectPredicate(mp, path).Any(t => t.Object.Equals(hasMedium)))
                        medium ??= Graph.GetTriplesWithSubjectPredicate(mp, shClass).Select(t => t.Object).OfType<IUriNode>().FirstOrDefault()?.Uri.AbsoluteUri;
                }

                var isViolation = !Graph.GetTriplesWithSubjectPredicate(ps, severity)
                    .Any(t => t.Object is IUriNode u && (u.Uri.AbsoluteUri == sh + "Warning" || u.Uri.AbsoluteUri == sh + "Info"));
                result.Add(new RequiredConnectionPoint(cpClass.Uri.AbsoluteUri, medium, isViolation));
            }
        }

        lock (_required)
            _required[classIri] = result;
        return result;
    }

    /// <summary>The medium value (an enumeration IRI) that satisfies a required medium class.</summary>
    public string MediumFor(string? mediumClass)
    {
        if (mediumClass is null)
            return S2g.MediumAir;
        foreach (var candidate in new[] { S2g.MediumAir, S2g.MediumWater, S2g.MediumElectricity })
            if (IsA(candidate, mediumClass))
                return candidate;
        return mediumClass;
    }
}
