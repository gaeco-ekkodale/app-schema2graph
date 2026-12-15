// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

// Generates from the pinned ASHRAE 223P ontology (ontology/vendor/223p.ttl) and the selection
// (ontology/s223-selection.json):
//   _docker/gaeco/mont-s223.guideline       classifications of the selected 223P classes (+ supertypes up to
//                                      s223:Concept, Parent tree), properties Name/plantKey/elementKey,
//                                      enum properties hasMedium/hasRole/qudt:hasQuantityKind, qudt:hasUnit
//   _docker/gaeco/s223-subset.ttl           the same classes (rdfs:subClassOf) and the selected relations with
//                                      rdfs:domain/rdfs:range derived from the SHACL shapes
//   _docker/gaeco/mont-schema2graph.guideline  classifications of ontology/mont-schema2graph.json
// 223p.ttl declares no rdfs:domain/rdfs:range: every restriction is a SHACL property shape. For a relation P
// the generator collects every NodeShape C with a property shape (sh:path P) and its target classes
// (sh:class, also inside sh:or / sh:xone / sh:and / sh:qualifiedValueShape / sh:node). Domain = selected
// classes that are C or below, range = selected classes that are a target or below; both listed
// explicitly (the InstanceService matches relations exactly and only widens along rdfs:subClassOf).
// Identifiers are UUIDv5 of names/IRIs: regenerating yields byte-identical files.
//
// Usage (from tools/S223Guideline):
//   dotnet run                 generate into ../../_docker/gaeco (the models of the package)
//   dotnet run -- --verify     generate into a temp folder, compare with ../../_docker/gaeco, read back
//   dotnet run -- --ontology <dir>   other input folder (default ../../ontology)
//   dotnet run -- --models <dir>     other output folder
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Guideline.Model.Enums;
using Guideline.Model.Model;
using GuidelineModelIO;
using VDS.RDF;
using VDS.RDF.Parsing;

const string S223 = "http://data.ashrae.org/standard223#";
const string SH = "http://www.w3.org/ns/shacl#";
const string RDFS = "http://www.w3.org/2000/01/rdf-schema#";
const string RDF = "http://www.w3.org/1999/02/22-rdf-syntax-ns#";
const string QUDT = "http://qudt.org/schema/qudt/";
const string GAECO_S223 = "https://gaeco.ekkodale.com/ontology/s223";

var verify = args.Contains("--verify");
var ontologyDir = args.SkipWhile(a => a != "--ontology").Skip(1).FirstOrDefault()
                  ?? Path.Combine("..", "..", "ontology");
var modelsDir = args.SkipWhile(a => a != "--models").Skip(1).FirstOrDefault()
                ?? Path.Combine("..", "..", "_docker", "gaeco");
var outDir = verify ? Directory.CreateTempSubdirectory("s223guideline").FullName : modelsDir;

var selection = JsonDocument.Parse(File.ReadAllText(Path.Combine(ontologyDir, "s223-selection.json"))).RootElement;
var ttlPath = Path.Combine(ontologyDir, selection.GetProperty("ontology").GetString()!);
var source = selection.GetProperty("source");
var pin = $"{source.GetProperty("repository").GetString()} {source.GetProperty("file").GetString()} @ " +
          $"{source.GetProperty("commit").GetString()} ({source.GetProperty("date").GetString()})";

var g = new Graph();
new TurtleParser().Load(g, ttlPath);
Console.WriteLine($"Read {ttlPath}: {g.Triples.Count} triples");

INode U(string iri) => g.CreateUriNode(new Uri(iri));
var rdfType = U(RDF + "type");
var subClassOf = U(RDFS + "subClassOf");
var label = U(RDFS + "label");
var comment = U(RDFS + "comment");
var shProperty = U(SH + "property");
var shPath = U(SH + "path");
var shClass = U(SH + "class");
var shNode = U(SH + "node");
var shQualified = U(SH + "qualifiedValueShape");
var shLists = new[] { U(SH + "or"), U(SH + "xone"), U(SH + "and") };
var s223Class = U(S223 + "Class");
var s223Abstract = U(S223 + "AbstractClass");

string? Iri(INode n) => n is IUriNode u ? u.Uri.AbsoluteUri : null;
string Local(string iri) => iri.Contains('#') ? iri[(iri.LastIndexOf('#') + 1)..] : iri[(iri.LastIndexOf('/') + 1)..];
IEnumerable<INode> Objects(INode s, INode p) => g.GetTriplesWithSubjectPredicate(s, p).Select(t => t.Object);

// ---- class hierarchy ----------------------------------------------------------------------------
var parents = new Dictionary<string, List<string>>();
foreach (var t in g.GetTriplesWithPredicate(subClassOf))
    if (Iri(t.Subject) is { } c && Iri(t.Object) is { } p)
        (parents.TryGetValue(c, out var l) ? l : parents[c] = []).Add(p);

HashSet<string> Ancestors(string c)
{
    var seen = new HashSet<string>();
    var queue = new Queue<string>([c]);
    while (queue.Count > 0)
        foreach (var p in parents.GetValueOrDefault(queue.Dequeue()) ?? [])
            if (seen.Add(p)) queue.Enqueue(p);
    return seen;
}
bool IsA(string c, string target) => c == target || Ancestors(c).Contains(target);
bool IsS223Class(string iri) =>
    iri.StartsWith(S223) && (g.ContainsTriple(new Triple(U(iri), rdfType, s223Class)) ||
                             g.ContainsTriple(new Triple(U(iri), rdfType, s223Abstract)));

var concrete = selection.GetProperty("classes").EnumerateArray().Select(e => S223 + e.GetString()).ToList();
foreach (var c in concrete)
    if (!IsS223Class(c)) throw new Exception($"{c} is not a class of the pinned 223P");
var concept = S223 + "Concept";
var selected = new SortedSet<string>(StringComparer.Ordinal);
foreach (var c in concrete)
{
    selected.Add(c);
    foreach (var a in Ancestors(c))
        if (a.StartsWith(S223) && IsS223Class(a) && IsA(a, concept)) selected.Add(a);
}

// ---- SHACL: property shapes per relation ---------------------------------------------------------
HashSet<string> Targets(INode shape, int depth = 0)
{
    var result = new HashSet<string>();
    if (depth > 6) return result;
    foreach (var c in Objects(shape, shClass)) if (Iri(c) is { } i) result.Add(i);
    foreach (var list in shLists)
        foreach (var head in Objects(shape, list))
            foreach (var item in g.GetListItems(head))
                result.UnionWith(Targets(item, depth + 1));
    foreach (var q in Objects(shape, shQualified)) result.UnionWith(Targets(q, depth + 1));
    foreach (var n in Objects(shape, shNode)) if (n is IBlankNode) result.UnionWith(Targets(n, depth + 1));
    return result;
}

// relation -> list of (declaring class, targets)
var shapes = new Dictionary<string, List<(string Owner, HashSet<string> Targets)>>();
foreach (var t in g.GetTriplesWithPredicate(shProperty))
{
    if (Iri(t.Subject) is not { } owner) continue;
    foreach (var path in Objects(t.Object, shPath))
        if (Iri(path) is { } p)
            (shapes.TryGetValue(p, out var l) ? l : shapes[p] = []).Add((owner, Targets(t.Object)));
}
bool Declares(string cls, string relation) =>
    shapes.TryGetValue(relation, out var l) && l.Any(s => IsA(cls, s.Owner));

var relations = new List<(string Iri, string Label, string Comment, List<string> Domain, List<string> Range)>();
foreach (var r in selection.GetProperty("relations").EnumerateArray().Select(e => S223 + e.GetString()))
{
    if (!shapes.TryGetValue(r, out var declared)) throw new Exception($"no SHACL property shape with sh:path {r}");
    var domain = new SortedSet<string>(StringComparer.Ordinal);
    var range = new SortedSet<string>(StringComparer.Ordinal);
    foreach (var (owner, targets) in declared)
    {
        var d = selected.Where(c => IsA(c, owner)).ToList();
        if (d.Count == 0) continue;
        var rr = selected.Where(c => targets.Any(t => IsA(c, t))).ToList();
        // A target outside the selection (e.g. s223:ExternalReference, an AbstractClass) stays as it is.
        if (rr.Count == 0) rr = targets.Where(t => t.StartsWith(S223)).ToList();
        if (rr.Count == 0) continue;
        domain.UnionWith(d);
        range.UnionWith(rr);
    }
    if (domain.Count == 0 || range.Count == 0) throw new Exception($"{r}: no domain/range among the selected classes");
    relations.Add((r, Text(r, label) ?? Local(r), FirstSentence(Text(r, comment)), [.. domain], [.. range]));
}

string? Text(string iri, INode predicate) =>
    Objects(U(iri), predicate).OfType<ILiteralNode>().Select(l => l.Value).OrderBy(v => v, StringComparer.Ordinal).FirstOrDefault();
static string FirstSentence(string? text)
{
    if (string.IsNullOrWhiteSpace(text)) return "";
    var flat = string.Join(' ', text.Split((char[])['\r', '\n'], StringSplitOptions.RemoveEmptyEntries)).Trim();
    var end = flat.IndexOf(". ", StringComparison.Ordinal);
    return end > 0 ? flat[..(end + 1)] : flat;
}

// ---- enumerations --------------------------------------------------------------------------------
List<(string Key, string Label)> EnumValues(string kind) =>
    parents.Keys.Where(c => c.StartsWith(S223) && c != kind && IsA(c, kind))
        .OrderBy(c => c, StringComparer.Ordinal)
        .Select(c => (Local(c), $"{Local(c)} - {Text(c, label) ?? Local(c)}"))
        .ToList();

var enumRelations = selection.GetProperty("enumRelations").EnumerateArray().Select(e => S223 + e.GetString()).ToList();
var enumKinds = new Dictionary<string, string>();
foreach (var r in enumRelations)
{
    // The value list is the most general target: the one the others are below of, else the one most
    // property shapes name (hasMedium -> Substance-Medium, hasRole -> EnumerationKind-Role).
    var kinds = shapes[r].SelectMany(s => s.Targets).ToList();
    enumKinds[r] = kinds.Distinct()
        .OrderByDescending(k => kinds.Distinct().Count(o => IsA(o, k)))
        .ThenByDescending(k => kinds.Count(o => o == k))
        .ThenBy(k => k, StringComparer.Ordinal)
        .First();
}
var quantityKinds = new SortedSet<string>(StringComparer.Ordinal);
foreach (var e in selection.GetProperty("quantityKinds").EnumerateArray()) quantityKinds.Add(e.GetString()!);
foreach (var t in g.Triples)
    if (Iri(t.Object) is { } o && o.StartsWith("http://qudt.org/vocab/quantitykind/")) quantityKinds.Add(Local(o));

// ---- s223-subset.ttl -------------------------------------------------------------------------------
string Q(string iri) => iri.StartsWith(S223) ? "s223:" + Local(iri) : $"<{iri}>";
static string Esc(string s) => s.Replace("\\", "\\\\").Replace("\"", "\\\"");
var ttl = new StringBuilder();
ttl.Append($$"""
@prefix rdfs: <http://www.w3.org/2000/01/rdf-schema#> .
@prefix owl:  <http://www.w3.org/2002/07/owl#> .
@prefix dcterms: <http://purl.org/dc/terms/> .
@prefix s223: <http://data.ashrae.org/standard223#> .

# GENERATED by tools/S223Guideline - do not edit by hand.
# Subset of ASHRAE 223P for gaeco: the classes Schema2Graph writes (+ supertypes up to s223:Concept)
# and the relations between them. 223p.ttl has no rdfs:domain/rdfs:range; domain and range are derived
# from the SHACL property shapes (sh:path + sh:class, also in sh:or/sh:xone/sh:qualifiedValueShape) and
# listed explicitly. The InstanceService pairs every domain with every range of a property in one file,
# so a few pairs are wider than the shapes (e.g. s223:contains PhysicalSpace -> Equipment); the app
# validates the plant graph against the full SHACL shapes before writing.
# Source: {{pin}}

<https://gaeco.ekkodale.com/ontology/s223-subset>
    a owl:Ontology ;
    rdfs:label "ASHRAE 223P subset (Schema2Graph)" ;
    dcterms:source <https://github.com/open223/open223.info/blob/{{source.GetProperty("commit").GetString()}}/223p.ttl> ;
    dcterms:publisher "ekkodale GmbH" .

### Classes

""");
foreach (var c in selected)
{
    var sup = (parents.GetValueOrDefault(c) ?? []).Where(selected.Contains).OrderBy(p => p, StringComparer.Ordinal).ToList();
    ttl.Append($"{Q(c)} a rdfs:Class, owl:Class ;\n");
    if (sup.Count > 0) ttl.Append($"    rdfs:subClassOf {string.Join(", ", sup.Select(Q))} ;\n");
    ttl.Append($"    rdfs:label \"{Esc(Text(c, label) ?? Local(c))}\" ;\n");
    ttl.Append($"    rdfs:comment \"{Esc(FirstSentence(Text(c, comment)))}\" .\n\n");
}
ttl.Append("### Relations (object properties between nodes)\n\n");
foreach (var r in relations)
{
    ttl.Append($"{Q(r.Iri)} a owl:ObjectProperty ;\n");
    ttl.Append($"    rdfs:label \"{Esc(r.Label)}\" ;\n");
    ttl.Append($"    rdfs:comment \"{Esc(r.Comment)}\" ;\n");
    ttl.Append($"    rdfs:domain\n        {string.Join(",\n        ", r.Domain.Select(Q))} ;\n");
    ttl.Append($"    rdfs:range\n        {string.Join(",\n        ", r.Range.Select(Q))} .\n\n");
}
ttl.Append("# Not declared as relations (target is an enumeration value, stored as enum property in\n# mont-s223.guideline): " +
           string.Join(", ", enumRelations.Select(Q)) + ".\n");
var subsetPath = Path.Combine(outDir, "s223-subset.ttl");
File.WriteAllText(subsetPath, ttl.ToString().Replace("\r\n", "\n"), new UTF8Encoding(false));
// The result must parse.
new TurtleParser().Load(new Graph(), subsetPath);

// ---- mont-s223.guideline ---------------------------------------------------------------------------
var guideline = new Guideline.Model.Model.Guideline
{
    SchemaVersion = Guideline.Model.Model.Guideline.CurrentSchemaVersion,
    Identifier = Uuid5("guideline|mont-s223"),
    ID = Uuid5("guideline-id|mont-s223"),
    Name = "mont - ASHRAE 223P (Schema2Graph)",
    Description = $"ASHRAE 223P classes written by the Schema2Graph app (plant topology from HVAC schematics, UC-9). Source: {pin}.",
    Version = "1.0",
};
guideline.ComplexData.Identifier = Uuid5("complexdata|mont-s223");
guideline.ComplexData.ID = Uuid5("complexdata-id|mont-s223");
guideline.Domain.Identifier = Uuid5("domain|mont-s223");
guideline.Domain.ID = guideline.Domain.Identifier;
guideline.Domain.Name = "ASHRAE 223P";
guideline.Domain.Version = "1.0";
var set223 = new PropertySet { Identifier = Uuid5("propertyset|223P"), ID = Uuid5("propertyset|223P"), Name = "223P" };
guideline.Domain.PropertySets.Add(set223);

var props = new Dictionary<string, Property>();
Property Simple(string iri, string name, string description, StorageType type = StorageType.String)
{
    var p = new PropertySimple { StorageType = type, Identifier = iri, ID = iri, Code = name, Name = name, Description = description, Definition = description };
    props[iri] = p;
    guideline.Domain.Properties.Add(p);
    return p;
}
Property Enum(string iri, string name, string description, IEnumerable<(string Key, string Label)> values)
{
    var p = new PropertyEnum { StorageType = StorageType.String, Identifier = iri, ID = iri, Code = name, Name = name, Description = description, Definition = description };
    var item = new PropertyEnumItem { ID = Uuid5($"enum|{iri}"), Name = name };
    foreach (var (k, v) in values) item.Values[k] = v;
    p.Enums.Add(item);
    props[iri] = p;
    guideline.Domain.Properties.Add(p);
    return p;
}

var nameProp = Simple($"{GAECO_S223}/Name", "Name", "Display name of the node (InstanceNaming: identifier ends with /Name).");
var plantKeyProp = Simple($"{GAECO_S223}#plantKey", "plantKey", "Schema2Graph: key of the plant (e.g. G318); node id = UUIDv5(plantKey/elementKey).");
var elementKeyProp = Simple($"{GAECO_S223}#elementKey", "elementKey", "Schema2Graph: key of the element in the drawio (s2g_key, with suffix for derived nodes, e.g. TF11/TemperatureSensor).");
var mediumProp = Enum(S223 + "hasMedium", "hasMedium", "Medium of a connection point, connection or junction (s223:Substance-Medium value, key = local name, e.g. Fluid-Air).", EnumValues(enumKinds[S223 + "hasMedium"]));
var roleProp = Enum(S223 + "hasRole", "hasRole", "Role (s223:EnumerationKind-Role value, key = local name, e.g. Role-Supply).", EnumValues(enumKinds[S223 + "hasRole"]));
var qkProp = Enum(QUDT + "hasQuantityKind", "hasQuantityKind", "QUDT quantity kind of the property (key = local name of http://qudt.org/vocab/quantitykind/).", quantityKinds.Select(k => (k, k)));
var unitProp = Simple(QUDT + "hasUnit", "hasUnit", "QUDT unit (local name of http://qudt.org/vocab/unit/, e.g. DEG_C, PERCENT_RH, PA).");

var classifications = new Dictionary<string, Classification>();
foreach (var c in selected)
{
    var cls = new Classification
    {
        Identifier = c, ID = c, Code = Local(c), Name = Text(c, label) ?? Local(c),
        Definition = FirstSentence(Text(c, comment)),
        Description = concrete.Contains(c) ? "Written by Schema2Graph." : "Supertype (223P class tree).",
        Version = "1.0",
    };
    var list = new List<Property> { nameProp, plantKeyProp, elementKeyProp };
    if (Declares(c, S223 + "hasMedium")) list.Add(mediumProp);
    if (Declares(c, S223 + "hasRole")) list.Add(roleProp);
    if (IsA(c, S223 + "Property")) { list.Add(qkProp); list.Add(unitProp); }
    var sort = 0;
    foreach (var p in list)
    {
        var assignmentId = Uuid5($"assignment|{c}|{p.Identifier}");
        IPropertyAssignment assignment = p is PropertyEnum pe
            ? new PropertyEnumAssignment { Property = pe, FreeTextEnabled = false, ID = assignmentId }
            : new PropertySimpleAssignment { Property = (PropertySimple)p, ID = assignmentId };
        cls.ClassificationProperties.Add(new ClassificationProperty
        {
            Identifier = p.Identifier, ID = p.Identifier, Name = p.Name,
            IsRequired = p == nameProp, PropertyAssignment = assignment, PropertySet = set223, SortNumber = sort++,
        });
    }
    classifications[c] = cls;
    guideline.Domain.Classifications.Add(cls);
}
// Parent tree inside this guideline (a parent can only be referenced within the same file). 223P has
// multiple inheritance (e.g. QuantifiableObservableProperty); the first selected parent by IRI is used,
// the full tree is in s223-subset.ttl.
foreach (var c in selected)
{
    var parent = (parents.GetValueOrDefault(c) ?? []).Where(selected.Contains).OrderBy(p => p, StringComparer.Ordinal).FirstOrDefault();
    if (parent is null) continue;
    classifications[c].Parent = new ClassificationRelation { Item = classifications[parent] };
    classifications[parent].Children.Add(new ClassificationRelation { Item = classifications[c] });
}

var rw = new GuidelineReaderWriter();
var s223GuidelinePath = Path.Combine(outDir, "mont-s223.guideline");
rw.GuidelineWrite(guideline, s223GuidelinePath);

// ---- mont-schema2graph.guideline ---------------------------------------------------------------------
var ext = JsonDocument.Parse(File.ReadAllText(Path.Combine(ontologyDir, "mont-schema2graph.json"))).RootElement;
var extGuideline = new Guideline.Model.Model.Guideline
{
    SchemaVersion = Guideline.Model.Model.Guideline.CurrentSchemaVersion,
    Identifier = Uuid5("guideline|mont-schema2graph"),
    ID = Uuid5("guideline-id|mont-schema2graph"),
    Name = "mont - Schema2Graph extension",
    Description = "Schema2Graph: schematic PDF and drawio as mont:DigitalResource, time series references of s223 properties (UC-9).",
    Version = "1.0",
};
extGuideline.ComplexData.Identifier = Uuid5("complexdata|mont-schema2graph");
extGuideline.ComplexData.ID = Uuid5("complexdata-id|mont-schema2graph");
extGuideline.Domain.Identifier = Uuid5("domain|mont-schema2graph");
extGuideline.Domain.ID = extGuideline.Domain.Identifier;
extGuideline.Domain.Name = "mont Schema2Graph";
extGuideline.Domain.Version = "1.0";
var setExt = new PropertySet { Identifier = Uuid5("propertyset|Schema2Graph"), ID = Uuid5("propertyset|Schema2Graph"), Name = "Schema2Graph" };
extGuideline.Domain.PropertySets.Add(setExt);
foreach (var ce in ext.GetProperty("classes").EnumerateArray())
{
    var iri = ce.GetProperty("iri").GetString()!;
    var cls = new Classification
    {
        Identifier = iri, ID = iri, Code = ce.GetProperty("code").GetString()!, Name = ce.GetProperty("name").GetString()!,
        Definition = ce.GetProperty("definition").GetString()!, Description = ce.GetProperty("definition").GetString()!, Version = "1.0",
    };
    // Parent stays empty: the superclass lives in another guideline (mont.guideline / mont-s223.guideline);
    // the subclass edge is in mont-schema2graph.ttl.
    var sort = 0;
    foreach (var pe in ce.GetProperty("properties").EnumerateArray())
    {
        var pid = pe.GetProperty("iri").GetString()!;
        var name = pe.GetProperty("name").GetString()!;
        var description = pe.GetProperty("description").GetString()!;
        var isInt = pe.TryGetProperty("type", out var ty) && ty.GetString() == "integer";
        var p = new PropertySimple
        {
            StorageType = isInt ? StorageType.Integer : StorageType.String,
            Identifier = pid, ID = pid, Code = name, Name = name, Description = description, Definition = description,
        };
        extGuideline.Domain.Properties.Add(p);
        cls.ClassificationProperties.Add(new ClassificationProperty
        {
            Identifier = pid, ID = pid, Name = name,
            IsRequired = pe.TryGetProperty("required", out var req) && req.GetBoolean(),
            PropertyAssignment = new PropertySimpleAssignment { Property = p, ID = Uuid5($"assignment|{iri}|{pid}") },
            PropertySet = setExt, SortNumber = sort++,
        });
    }
    extGuideline.Domain.Classifications.Add(cls);
}
var extPath = Path.Combine(outDir, "mont-schema2graph.guideline");
rw.GuidelineWrite(extGuideline, extPath);

// ---- report / verify --------------------------------------------------------------------------------
foreach (var path in new[] { s223GuidelinePath, extPath })
{
    var back = rw.GuidelineRead(path);
    Console.WriteLine($"Wrote {Path.GetFileName(path)}: SchemaVersion {back.SchemaVersion}, Identifier {back.Identifier}, " +
                      $"{back.Domain.Classifications.Count} classifications, {back.Domain.Properties.Count} properties (round trip ok)");
}
Console.WriteLine($"Wrote s223-subset.ttl: {selected.Count} classes ({concrete.Count} written by the app), {relations.Count} relations");
foreach (var r in relations)
    Console.WriteLine($"  {Local(r.Iri),-24} domain {r.Domain.Count,3}  range {r.Range.Count,3}  ({string.Join(",", r.Range.Select(Local).Take(6))}{(r.Range.Count > 6 ? ",…" : "")})");
Console.WriteLine($"  enum hasMedium {EnumValues(enumKinds[S223 + "hasMedium"]).Count} values ({Local(enumKinds[S223 + "hasMedium"])}), " +
                  $"hasRole {EnumValues(enumKinds[S223 + "hasRole"]).Count} ({Local(enumKinds[S223 + "hasRole"])}), quantity kinds {quantityKinds.Count}");

if (verify)
{
    var differ = new List<string>();
    foreach (var f in new[] { "s223-subset.ttl", "mont-s223.guideline", "mont-schema2graph.guideline" })
    {
        var committed = Path.Combine(modelsDir, f);
        if (!File.Exists(committed) || !File.ReadAllBytes(committed).SequenceEqual(File.ReadAllBytes(Path.Combine(outDir, f))))
            differ.Add(f);
    }
    Directory.Delete(outDir, true);
    if (differ.Count > 0)
    {
        Console.Error.WriteLine($"VERIFY FAILED: regenerated files differ from {modelsDir}: {string.Join(", ", differ)}");
        return 1;
    }
    Console.WriteLine($"VERIFY OK: regenerated files are identical to {Path.GetFullPath(modelsDir)}");
}
return 0;

// UUIDv5 (RFC 4122, SHA-1, URL namespace) of a name: stable identifiers across runs.
static string Uuid5(string name)
{
    var ns = new Guid("6ba7b811-9dad-11d1-80b4-00c04fd430c8").ToByteArray(true);
    var hash = SHA1.HashData([.. ns, .. Encoding.UTF8.GetBytes("schema2graph|" + name)]);
    var bytes = hash[..16];
    bytes[6] = (byte)((bytes[6] & 0x0F) | 0x50);
    bytes[8] = (byte)((bytes[8] & 0x3F) | 0x80);
    return new Guid(bytes, true).ToString();
}
