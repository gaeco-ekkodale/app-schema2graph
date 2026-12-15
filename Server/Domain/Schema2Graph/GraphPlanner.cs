// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

using System.Globalization;

namespace Gaeco.Schema2Graph.Domain.Schema2Graph;

/// <summary>What a planned node stands for.</summary>
public enum NodeRole
{
    /// <summary>An element of the drawio (plant, system, space, equipment, sensor, actuator, virtual property).</summary>
    Element,
    ConnectionPoint,
    Connection,
    Property,
    ExternalReference,
    Document,
}

/// <summary>A node the app writes. <paramref name="Path"/> is the UUIDv5 name below the plant key.</summary>
public sealed record PlannedNode(Guid Id, string Path, string ElementKey, string ClassIri, NodeRole Role, IReadOnlyDictionary<string, string> Properties)
{
    public string Name => Properties.GetValueOrDefault(S2g.NameProperty(ClassIri)) ?? Path;
}

public sealed record PlannedRelation(Guid Subject, string Predicate, Guid Object);

/// <summary>A node outside the plant the plan points at (the location).</summary>
public sealed record ExternalNode(Guid Id, string ClassIri);

/// <summary>Inputs of the planner besides the model.</summary>
public sealed class PlanContext
{
    public required string PlantKey { get; init; }

    public ExternalNode? Location { get; init; }

    public PdfInfo? Pdf { get; init; }

    public string? PdfFileName { get; init; }

    public string? DrawioFileName { get; init; }

    public string? DrawioSha256 { get; init; }

    /// <summary>URL of the original PDF (app API).</summary>
    public string? PdfUrl { get; init; }

    /// <summary>URL of the drawio (app API).</summary>
    public string? DrawioUrl { get; init; }
}

/// <summary>The desired node and relation set of one plant (docs/developer/03-data-model.md).</summary>
public sealed class PlannedGraph
{
    public required string PlantKey { get; init; }

    public List<PlannedNode> Nodes { get; } = [];

    public List<PlannedRelation> Relations { get; } = [];

    public ExternalNode? Location { get; init; }

    /// <summary>Findings of the planner (e.g. a cnx between two spaces).</summary>
    public List<Issue> Issues { get; } = [];

    public PlannedNode? Node(Guid id) => Nodes.FirstOrDefault(n => n.Id == id);

    /// <summary>Class of a node of the plan or of the external location.</summary>
    public string? ClassOf(Guid id) =>
        Nodes.FirstOrDefault(n => n.Id == id)?.ClassIri ?? (Location?.Id == id ? Location.ClassIri : null);
}

/// <summary>Builds the 223P plant graph from the reviewed model.</summary>
public sealed class GraphPlanner(S223Ontology ontology)
{
    private static readonly Dictionary<string, string> DefaultQuantity = new(StringComparer.Ordinal)
    {
        ["TemperatureSensor"] = "Temperature",
        ["HumiditySensor"] = "RelativeHumidity",
        ["PressureSensor"] = "Pressure",
        ["DifferentialSensor"] = "Pressure",
        ["ParticulateSensor"] = "MassConcentration",
        ["FlowSensor"] = "VolumeFlowRate",
        ["OccupantCounter"] = "Count",
    };

    public PlannedGraph Plan(PlantModel model, PlanContext context)
    {
        var builder = new Builder(ontology, model, context);
        return builder.Build();
    }

    private sealed class Builder(S223Ontology ontology, PlantModel model, PlanContext context)
    {
        private readonly PlannedGraph _graph = new() { PlantKey = context.PlantKey, Location = context.Location };
        private readonly Dictionary<string, PlannedNode> _byPath = new(StringComparer.Ordinal);
        private readonly HashSet<(Guid, string, Guid)> _relations = [];
        private readonly Dictionary<string, ElementKind> _kinds = new(StringComparer.Ordinal);
        private readonly Dictionary<string, List<PlannedNode>> _outCps = new(StringComparer.Ordinal);
        private readonly Dictionary<string, List<PlannedNode>> _inCps = new(StringComparer.Ordinal);
        private readonly Dictionary<string, PlannedNode> _spaceCp = new(StringComparer.Ordinal);
        private readonly List<PlannedNode> _elementNodes = [];
        private PlannedNode _plant = null!;

        public PlannedGraph Build()
        {
            var elements = model.Elements.Where(e => e.Status != ElementStatus.Excluded).ToList();
            foreach (var e in elements)
                _kinds[e.Key] = ModelChecks.KindOf(e, ontology);

            var plantElement = elements.FirstOrDefault(e => e.IsPlant)
                ?? throw new InvalidOperationException("The model has no plant element.");
            _plant = AddNode(plantElement.Key, plantElement.Key, ModelChecks.PlantClassIri(plantElement), NodeRole.Element, plantElement.Name);
            _elementNodes.Add(_plant);

            // element nodes
            foreach (var e in elements.Where(e => !e.IsPlant))
            {
                switch (_kinds[e.Key])
                {
                    case ElementKind.System:
                    case ElementKind.Space:
                    case ElementKind.Equipment:
                    case ElementKind.Actuator:
                        _elementNodes.Add(AddNode(e.Key, e.Key, S2g.S223Class(e.Classes[0]), NodeRole.Element, e.Name));
                        break;
                    case ElementKind.Sensor:
                        foreach (var c in e.Classes)
                            _elementNodes.Add(AddNode($"{e.Key}/{c}", e.Key, S2g.S223Class(c), NodeRole.Element, SensorName(e, c)));
                        break;
                    case ElementKind.VirtualProperty:
                        var vp = AddNode(e.Key, e.Key, S2g.QuantifiableObservableProperty, NodeRole.Element, e.Name,
                            (S2g.HasQuantityKind, (e.Quantities.FirstOrDefault() ?? GuessQuantity(e.Name))));
                        _elementNodes.Add(vp);
                        Relate(_plant, S2g.HasProperty, vp);
                        AddExternalReferences(e, vp, e.Key);
                        break;
                    default:
                        // unclassified elements are never written (the checks block the write anyway)
                        break;
                }
            }

            Containment(elements);
            Connections();
            RequiredConnectionPoints();
            Coils();
            Sensors(elements);
            Actuators(elements);
            EquipmentDataPoints(elements);
            Documents();

            if (context.Location is { } location)
                _graph.Relations.Add(new PlannedRelation(_plant.Id, S2g.HasPhysicalLocation, location.Id));

            return _graph;
        }

        private PlannedNode Element(string key) => _byPath[key];

        private bool IsWritten(string key) => _kinds.TryGetValue(key, out var k) && k is not (ElementKind.Unclassified or ElementKind.Excluded);

        private void Containment(List<PlantElement> elements)
        {
            var containedBy = model.Relations.Where(r => r.Rel == "contains" && IsWritten(r.From) && IsWritten(r.To))
                .GroupBy(r => r.To).ToDictionary(g => g.Key, g => g.First().From, StringComparer.Ordinal);

            foreach (var e in elements.Where(e => !e.IsPlant && IsWritten(e.Key)))
            {
                var kind = _kinds[e.Key];
                if (kind is not (ElementKind.Equipment or ElementKind.Sensor or ElementKind.Actuator))
                    continue;

                var nodes = NodesOf(e).ToList();
                string? container = containedBy.GetValueOrDefault(e.Key);
                if (container is null && e.Container is { } c && _kinds.GetValueOrDefault(c) == ElementKind.Equipment)
                    container = c;
                var parent = container is null ? _plant : Element(container);
                foreach (var n in nodes)
                    Relate(parent, S2g.Contains, n);

                if (e.Container is { } system && _kinds.GetValueOrDefault(system) == ElementKind.System)
                    foreach (var n in nodes)
                        Relate(Element(system), S2g.HasMember, n);
            }
        }

        private IEnumerable<PlannedNode> NodesOf(PlantElement e) =>
            _kinds[e.Key] == ElementKind.Sensor ? e.Classes.Select(c => Element($"{e.Key}/{c}")) : [Element(e.Key)];

        private void Connections()
        {
            var outCount = new Dictionary<string, int>(StringComparer.Ordinal);
            var inCount = new Dictionary<string, int>(StringComparer.Ordinal);
            var cnxCount = new Dictionary<string, int>(StringComparer.Ordinal);
            // "actuates" from a piece of equipment that is no actuator (a VFD driving a fan): 223P has no such
            // relation (closed-world shape) - it is the electrical supply of the driven equipment.
            var derived = model.Relations
                .Where(r => r.Rel == "actuates" && IsWritten(r.From) && IsWritten(r.To)
                            && _kinds[r.From] == ElementKind.Equipment && _kinds[r.To] == ElementKind.Equipment)
                .Select(r => new PlantRelation { CellId = r.CellId, Rel = "cnx", Medium = "Electricity", From = r.From, To = r.To });
            foreach (var r in model.Relations.Where(r => r.Rel == "cnx").Concat(derived.ToList()))
            {
                if (!IsWritten(r.From) || !IsWritten(r.To))
                    continue;
                var medium = MediumIri(r.Medium);
                var fromSpace = _kinds[r.From] == ElementKind.Space;
                var toSpace = _kinds[r.To] == ElementKind.Space;
                if (fromSpace && toSpace)
                {
                    _graph.Issues.Add(new Issue("cnx-spaces", IssueSeverity.Error, r.From, $"cnx {r.From} → {r.To} verbindet zwei Räume."));
                    continue;
                }

                if (_kinds[r.From] is ElementKind.Sensor or ElementKind.System or ElementKind.VirtualProperty
                    || _kinds[r.To] is ElementKind.Sensor or ElementKind.System or ElementKind.VirtualProperty)
                {
                    _graph.Issues.Add(new Issue("cnx-end", IssueSeverity.Error, r.From, $"cnx {r.From} → {r.To}: nur Geräte, Knoten und Räume können verbunden werden."));
                    continue;
                }

                PlannedNode? outCp = null, inCp = null;
                if (!fromSpace)
                {
                    var n = outCount[r.From] = outCount.GetValueOrDefault(r.From) + 1;
                    outCp = ConnectionPoint(Element(r.From), r.From, $"{r.From}/out/{n}", S2g.OutletConnectionPoint, medium, $"Auslass {n}");
                    _outCps.GetOrAdd(r.From).Add(outCp);
                }

                if (!toSpace)
                {
                    var n = inCount[r.To] = inCount.GetValueOrDefault(r.To) + 1;
                    inCp = ConnectionPoint(Element(r.To), r.To, $"{r.To}/in/{n}", S2g.InletConnectionPoint, medium, $"Einlass {n}");
                    _inCps.GetOrAdd(r.To).Add(inCp);
                }

                if (outCp is not null && inCp is not null)
                {
                    var connClass = r.Medium switch { "Water" => S2g.Pipe, "Electricity" => S2g.Conductor, _ => S2g.Duct };
                    var pair = $"{r.From}/cnx/{r.To}";
                    var k = cnxCount[pair] = cnxCount.GetValueOrDefault(pair) + 1;
                    var path = k == 1 ? pair : $"{pair}/{k}";
                    var conn = AddNode(path, r.From, connClass, NodeRole.Connection,
                        $"{Element(r.From).Name} → {Element(r.To).Name}", (S2g.HasMedium, S2g.LocalName(medium)));
                    Relate(outCp, S2g.Cnx, conn);
                    Relate(conn, S2g.Cnx, inCp);
                    Relate(conn, S2g.ConnectsAt, outCp);
                    Relate(conn, S2g.ConnectsAt, inCp);
                    Relate(outCp, S2g.ConnectsThrough, conn);
                    Relate(inCp, S2g.ConnectsThrough, conn);
                }
                else if (inCp is not null)
                {
                    // from a space into the plant: boundary inlet of the plant
                    var boundary = ConnectionPoint(_plant, _plant.ElementKey, $"{_plant.ElementKey}/in/{r.From}", S2g.InletConnectionPoint, medium,
                        $"Einlass {model.Element(r.From)?.Name ?? r.From}");
                    Relate(inCp, S2g.MapsTo, boundary);
                    _spaceCp.TryAdd(r.From, inCp);
                    _inCps.GetOrAdd(_plant.ElementKey).Add(boundary);
                }
                else if (outCp is not null)
                {
                    var boundary = ConnectionPoint(_plant, _plant.ElementKey, $"{_plant.ElementKey}/out/{r.To}", S2g.OutletConnectionPoint, medium,
                        $"Auslass {model.Element(r.To)?.Name ?? r.To}");
                    Relate(outCp, S2g.MapsTo, boundary);
                    _spaceCp.TryAdd(r.To, outCp);
                    _outCps.GetOrAdd(_plant.ElementKey).Add(boundary);
                }

                // a junction carries its medium itself
                foreach (var key in new[] { r.From, r.To })
                {
                    var node = _byPath.GetValueOrDefault(key);
                    if (node is not null && node.ClassIri == S2g.Junction && !node.Properties.ContainsKey(S2g.HasMedium))
                        Replace(node, node with { Properties = With(node.Properties, (S2g.HasMedium, S2g.LocalName(medium))) });
                }
            }
        }

        /// <summary>Connection points the SHACL shapes require (sh:qualifiedMinCount, violation) and the drawio does not give.</summary>
        private void RequiredConnectionPoints()
        {
            foreach (var node in _elementNodes.ToList())
            {
                if (!ontology.IsA(node.ClassIri, S2g.Equipment) && node.ClassIri != S2g.Junction)
                    continue;
                var key = node.ElementKey;
                foreach (var req in ontology.RequiredConnectionPoints(node.ClassIri).Where(r => r.IsViolation))
                {
                    var outlet = req.ConnectionPointClass == S2g.OutletConnectionPoint;
                    var have = (outlet ? _outCps : _inCps).GetValueOrDefault(node.Path == key ? key : node.Path) ?? [];
                    if (have.Any(cp => req.MediumClass is null || ontology.IsA(S2g.S223 + cp.Properties[S2g.HasMedium], req.MediumClass)))
                        continue;
                    var medium = ontology.MediumFor(req.MediumClass);
                    var dir = outlet ? "out" : "in";
                    var cp = ConnectionPoint(node, key, $"{node.Path}/req/{dir}/{S2g.LocalName(medium)}", req.ConnectionPointClass, medium,
                        $"{(outlet ? "Auslass" : "Einlass")} {S2g.LocalName(medium)} (nicht im Schema)");
                    (outlet ? _outCps : _inCps).GetOrAdd(node.Path == key ? key : node.Path).Add(cp);
                }
            }
        }

        /// <summary>
        /// Coils: the role the shapes require (Role-Heating / Role-Cooling) and the water side (pattern 1 of the
        /// Coil shape: two inlets and two outlets) - the schematic shows the air side only. Pumps: water inlet and
        /// outlet (the washer pump circulates water; the shape warns without them).
        /// </summary>
        private void Coils()
        {
            foreach (var node in _elementNodes.ToList().Where(n => ontology.IsA(n.ClassIri, S2g.Coil) || n.ClassIri == S2g.S223 + "Pump"))
            {
                var role = node.ClassIri == S2g.HeatingCoil ? "Role-Heating" : node.ClassIri == S2g.CoolingCoil ? "Role-Cooling" : null;
                var current = _byPath[node.Path];
                if (role is not null && !current.Properties.ContainsKey(S2g.HasRole))
                    Replace(current, current with { Properties = With(current.Properties, (S2g.HasRole, role)) });
                var water = S2g.LocalName(S2g.MediumWater);
                if (!(_inCps.GetValueOrDefault(node.Path) ?? []).Any(cp => cp.Properties[S2g.HasMedium] == water))
                    _inCps.GetOrAdd(node.Path).Add(ConnectionPoint(current, node.ElementKey, $"{node.Path}/water/in", S2g.InletConnectionPoint, S2g.MediumWater, "Wasser Vorlauf (nicht im Schema)"));
                if (!(_outCps.GetValueOrDefault(node.Path) ?? []).Any(cp => cp.Properties[S2g.HasMedium] == water))
                    _outCps.GetOrAdd(node.Path).Add(ConnectionPoint(current, node.ElementKey, $"{node.Path}/water/out", S2g.OutletConnectionPoint, S2g.MediumWater, "Wasser Rücklauf (nicht im Schema)"));
            }
        }

        private void Sensors(List<PlantElement> elements)
        {
            foreach (var e in elements.Where(e => _kinds[e.Key] == ElementKind.Sensor))
            {
                var observed = model.Relations.FirstOrDefault(r => r.Rel == "observes" && r.From == e.Key && IsWritten(r.To));
                PlannedNode? location = null;
                PlannedNode? owner = null;
                if (observed is not null)
                {
                    owner = _kinds[observed.To] is ElementKind.Sensor or ElementKind.VirtualProperty ? null : Element(observed.To);
                    location = _kinds[observed.To] switch
                    {
                        ElementKind.Space => _spaceCp.GetValueOrDefault(observed.To) ?? Element(observed.To),
                        ElementKind.Sensor or ElementKind.VirtualProperty => null,
                        _ => _outCps.GetValueOrDefault(observed.To)?.FirstOrDefault() ?? Element(observed.To),
                    };
                    if (_kinds[observed.To] == ElementKind.Space && !_spaceCp.ContainsKey(observed.To))
                        _graph.Issues.Add(new Issue("sensor-space", IssueSeverity.Warning, e.Key,
                            $"Sensor '{e.Name}' misst im Raum '{observed.To}', der mit keinem Gerät verbunden ist."));
                }

                for (var i = 0; i < e.Classes.Count; i++)
                {
                    var c = e.Classes[i];
                    var sensor = Element($"{e.Key}/{c}");
                    var quantity = e.Quantities.ElementAtOrDefault(i) ?? DefaultQuantity.GetValueOrDefault(c) ?? "Dimensionless";
                    var prop = AddNode($"{e.Key}/{c}/prop", e.Key, S2g.QuantifiableObservableProperty, NodeRole.Property,
                        $"{SensorName(e, c)} Messwert", (S2g.HasQuantityKind, quantity));
                    Relate(sensor, S2g.Observes, prop);
                    if (location is not null)
                        Relate(sensor, S2g.HasObservationLocation, location);
                    Relate(owner ?? sensor, S2g.HasProperty, prop);
                    AddExternalReferences(e, prop, $"{e.Key}/{c}");
                }
            }
        }

        private void Actuators(List<PlantElement> elements)
        {
            foreach (var e in elements.Where(e => IsWritten(e.Key)))
            {
                var targets = model.Relations
                    .Where(r => r.Rel == "actuates" && r.From == e.Key && IsWritten(r.To) && _kinds[r.To] is ElementKind.Equipment or ElementKind.Plant)
                    .Select(r => r.To).ToList();
                var kind = _kinds[e.Key];
                if (kind != ElementKind.Actuator)
                    continue; // equipment -> equipment: written as electrical cnx (Connections)

                var actuator = Element(e.Key);
                var signal = e.SignalOf(0) ?? "AO";
                var enumerated = signal.Contains("DO", StringComparison.OrdinalIgnoreCase) && !signal.Contains("AO", StringComparison.OrdinalIgnoreCase);
                var cmd = enumerated
                    ? AddNode($"{e.Key}/cmd", e.Key, S2g.EnumeratedActuatableProperty, NodeRole.Property, $"{e.Name} Stellbefehl", (S2g.HasEnumerationKind, S2g.LocalName(S2g.BinaryOnOff)))
                    : AddNode($"{e.Key}/cmd", e.Key, S2g.QuantifiableActuatableProperty, NodeRole.Property, $"{e.Name} Stellsignal", (S2g.HasQuantityKind, "Dimensionless"));
                Relate(actuator, S2g.ActuatedByProperty, cmd);
                foreach (var t in targets)
                {
                    Relate(actuator, S2g.Actuates, Element(t));
                    Relate(Element(t), S2g.HasProperty, cmd);
                }

                if (targets.Count == 0)
                    Relate(actuator, S2g.HasProperty, cmd);
                AddExternalReferences(e, cmd, $"{e.Key}/cmd");
            }
        }

        private void EquipmentDataPoints(List<PlantElement> elements)
        {
            foreach (var e in elements.Where(e => _kinds[e.Key] == ElementKind.Equipment))
            {
                var equipment = Element(e.Key);
                for (var i = 0; i < e.DataPoints.Count; i++)
                {
                    var dp = e.DataPoints[i];
                    var signal = e.SignalOf(i) ?? string.Empty;
                    bool Has(string s) => signal.Contains(s, StringComparison.OrdinalIgnoreCase);
                    var (cls, value) = Has("AO") ? (S2g.QuantifiableActuatableProperty, (S2g.HasQuantityKind, "Dimensionless"))
                        : Has("AI") ? (S2g.QuantifiableObservableProperty, (S2g.HasQuantityKind, "Dimensionless"))
                        : Has("DO") ? (S2g.EnumeratedActuatableProperty, (S2g.HasEnumerationKind, S2g.LocalName(S2g.BinaryOnOff)))
                        : (S2g.EnumeratedObservableProperty, (S2g.HasEnumerationKind, S2g.LocalName(S2g.BinaryOnOff)));
                    var prop = AddNode($"{e.Key}/dp/{dp}", e.Key, cls, NodeRole.Property, $"{e.Name} {dp}", value);
                    Relate(equipment, S2g.HasProperty, prop);
                    if (cls is S2g.QuantifiableActuatableProperty or S2g.EnumeratedActuatableProperty)
                        Relate(equipment, S2g.ActuatedByProperty, prop);
                    AddExternalReference(prop, $"{e.Key}/dp/{dp}/ext", e.Key, dp, signal);
                }
            }
        }

        private void AddExternalReferences(PlantElement e, PlannedNode property, string basePath)
        {
            for (var i = 0; i < e.DataPoints.Count; i++)
            {
                var path = e.DataPoints.Count == 1 ? $"{basePath}/ext" : $"{basePath}/ext/{e.DataPoints[i]}";
                AddExternalReference(property, path, e.Key, e.DataPoints[i], e.SignalOf(i));
            }
        }

        private void AddExternalReference(PlannedNode property, string path, string elementKey, string dataPointId, string? signal)
        {
            var ext = AddNode(path, elementKey, S2g.TimeseriesExternalReference, NodeRole.ExternalReference, dataPointId,
                (S2g.DataPointId, dataPointId), (S2g.SignalType, signal), (S2g.Source, "schema2graph"),
                (S2g.Measurement, context.PlantKey), (S2g.Field, dataPointId));
            Relate(property, S2g.HasExternalReference, ext);
        }

        private void Documents()
        {
            var pdf = context.Pdf;
            var title = pdf?.Title ?? context.PdfFileName ?? "Anlagenschema";
            var document = AddNode("pdf", _plant.ElementKey, S2g.SchematicDocument, NodeRole.Document, $"Schema {context.PlantKey}: {title}",
                (S2g.FileName, context.PdfFileName), (S2g.Sha256, pdf?.Sha256),
                (S2g.PageCount, pdf?.PageCount.ToString(CultureInfo.InvariantCulture)), (S2g.Title, pdf?.Title),
                (S2g.PlanDate, pdf?.PlanDate), (S2g.Author, pdf?.Author), (S2g.ContentUrl, context.PdfUrl));
            var diagram = AddNode("drawio", _plant.ElementKey, S2g.SchematicDiagram, NodeRole.Document, $"Diagramm {context.PlantKey} (drawio)",
                (S2g.DiagramFileName, context.DrawioFileName), (S2g.DiagramSha256, context.DrawioSha256), (S2g.Profile, model.Profile ?? DrawioProfile.ProfileName),
                (S2g.DiagramContentUrl, context.DrawioUrl));

            foreach (var doc in new[] { document, diagram })
            {
                foreach (var n in _elementNodes)
                    Relate(doc, S2g.IsAbout, n);
                if (context.Location is { } location)
                    _graph.Relations.Add(new PlannedRelation(doc.Id, S2g.IsAbout, location.Id));
            }
        }

        private PlannedNode ConnectionPoint(PlannedNode owner, string elementKey, string path, string cpClass, string medium, string label)
        {
            if (_byPath.TryGetValue(path, out var existing))
                return existing;
            var cp = AddNode(path, elementKey, cpClass, NodeRole.ConnectionPoint, $"{owner.Name} {label}", (S2g.HasMedium, S2g.LocalName(medium)));
            Relate(owner, S2g.HasConnectionPoint, cp);
            Relate(cp, S2g.IsConnectionPointOf, owner);
            return cp;
        }

        private PlannedNode AddNode(string path, string elementKey, string classIri, NodeRole role, string name, params (string Key, string? Value)[] values)
        {
            var properties = new Dictionary<string, string>(StringComparer.Ordinal) { [S2g.NameProperty(classIri)] = name };
            if (classIri.StartsWith(S2g.S223, StringComparison.Ordinal))
            {
                properties[S2g.PlantKey] = context.PlantKey;
                properties[S2g.ElementKey] = path;
            }
            foreach (var (k, v) in values)
                if (!string.IsNullOrEmpty(v))
                    properties[k] = v;
            var node = new PlannedNode(S2g.NodeId(context.PlantKey, path, classIri), path, elementKey, classIri, role, properties);
            _byPath[path] = node;
            _graph.Nodes.Add(node);
            return node;
        }

        private void Replace(PlannedNode old, PlannedNode replacement)
        {
            _byPath[old.Path] = replacement;
            _graph.Nodes[_graph.Nodes.IndexOf(old)] = replacement;
            var i = _elementNodes.IndexOf(old);
            if (i >= 0)
                _elementNodes[i] = replacement;
        }

        private static Dictionary<string, string> With(IReadOnlyDictionary<string, string> source, (string Key, string Value) add) =>
            new(source, StringComparer.Ordinal) { [add.Key] = add.Value };

        private void Relate(PlannedNode subject, string predicate, PlannedNode @object)
        {
            if (_relations.Add((subject.Id, predicate, @object.Id)))
                _graph.Relations.Add(new PlannedRelation(subject.Id, predicate, @object.Id));
        }

        private static string MediumIri(string? medium) => medium switch
        {
            "Water" => S2g.MediumWater,
            "Electricity" => S2g.MediumElectricity,
            _ => S2g.MediumAir,
        };

        private static string SensorName(PlantElement e, string cls) =>
            e.Classes.Count == 1 ? e.Name : $"{e.Name} ({cls.Replace("Sensor", string.Empty, StringComparison.Ordinal)})";

        private static string GuessQuantity(string name) =>
            name.Contains("Temp", StringComparison.OrdinalIgnoreCase) ? "Temperature"
            : name.Contains("Feuchte", StringComparison.OrdinalIgnoreCase) || name.Contains("Humid", StringComparison.OrdinalIgnoreCase) ? "RelativeHumidity"
            : name.Contains("Druck", StringComparison.OrdinalIgnoreCase) ? "Pressure"
            : "Dimensionless";
    }
}

internal static class DictionaryExtensions
{
    public static List<T> GetOrAdd<T>(this Dictionary<string, List<T>> d, string key)
    {
        if (!d.TryGetValue(key, out var list))
            d[key] = list = [];
        return list;
    }
}
