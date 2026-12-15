// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

using System.Security.Cryptography;
using System.Text;

namespace Gaeco.Schema2Graph.Domain.Schema2Graph;

/// <summary>
/// IRIs of the classes, relations and node properties the app writes (docs/developer/03-data-model.md,
/// "Node properties" and "Plant graph written by the app"). Node property identifiers follow the BACtwin
/// convention: <c>{namespace without #}/{Class}/Name</c> for the display name, <c>{namespace}{attribute}</c> for
/// attributes.
/// </summary>
public static class S2g
{
    public const string S223 = "http://data.ashrae.org/standard223#";
    public const string Mont = "https://gaeco.ekkodale.com/ontology/mont#";
    public const string Qudt = "http://qudt.org/schema/qudt/";
    public const string QuantityKind = "http://qudt.org/vocab/quantitykind/";
    public const string Ifc = "https://identifier.buildingsmart.org/uri/buildingsmart/ifc/4.3/class/";

    // relations (223P)
    public const string Contains = S223 + "contains";
    public const string HasMember = S223 + "hasMember";
    public const string Cnx = S223 + "cnx";
    public const string HasConnectionPoint = S223 + "hasConnectionPoint";
    public const string IsConnectionPointOf = S223 + "isConnectionPointOf";
    public const string ConnectsAt = S223 + "connectsAt";
    public const string ConnectsThrough = S223 + "connectsThrough";
    public const string MapsTo = S223 + "mapsTo";
    public const string Observes = S223 + "observes";
    public const string HasObservationLocation = S223 + "hasObservationLocation";
    public const string HasProperty = S223 + "hasProperty";
    public const string HasExternalReference = S223 + "hasExternalReference";
    public const string Actuates = S223 + "actuates";
    public const string ActuatedByProperty = S223 + "actuatedByProperty";
    public const string HasPhysicalLocation = S223 + "hasPhysicalLocation";

    // relations (mont)
    public const string IsAbout = Mont + "isAbout";

    // value-carrying properties written as node properties (223P relations to enumerations, qudt)
    public const string HasMedium = S223 + "hasMedium";
    public const string HasEnumerationKind = S223 + "hasEnumerationKind";
    public const string HasRole = S223 + "hasRole";
    public const string HasQuantityKind = Qudt + "hasQuantityKind";

    // classes
    public const string Sensor = S223 + "Sensor";
    public const string Actuator = S223 + "Actuator";
    public const string Equipment = S223 + "Equipment";
    public const string Junction = S223 + "Junction";
    public const string Coil = S223 + "Coil";
    public const string HeatingCoil = S223 + "HeatingCoil";
    public const string CoolingCoil = S223 + "CoolingCoil";
    public const string System = S223 + "System";
    public const string PhysicalSpace = S223 + "PhysicalSpace";
    public const string InletConnectionPoint = S223 + "InletConnectionPoint";
    public const string OutletConnectionPoint = S223 + "OutletConnectionPoint";
    public const string Duct = S223 + "Duct";
    public const string Pipe = S223 + "Pipe";
    public const string Conductor = S223 + "Conductor";
    public const string QuantifiableObservableProperty = S223 + "QuantifiableObservableProperty";
    public const string QuantifiableActuatableProperty = S223 + "QuantifiableActuatableProperty";
    public const string EnumeratedObservableProperty = S223 + "EnumeratedObservableProperty";
    public const string EnumeratedActuatableProperty = S223 + "EnumeratedActuatableProperty";
    public const string ExternalReference = S223 + "ExternalReference";

    public const string TimeseriesExternalReference = Mont + "TimeseriesExternalReference";
    public const string SchematicDocument = Mont + "SchematicDocument";
    public const string SchematicDiagram = Mont + "SchematicDiagram";
    public const string BactwinDataPoint = Mont + "BACtwinDataPoint";

    // node properties shared by every s223 class (ontology/README.md, mont-s223.guideline)
    public const string S223Name = "https://gaeco.ekkodale.com/ontology/s223/Name";
    public const string PlantKey = "https://gaeco.ekkodale.com/ontology/s223#plantKey";
    public const string ElementKey = "https://gaeco.ekkodale.com/ontology/s223#elementKey";

    // attributes of mont:TimeseriesExternalReference (ontology/mont-schema2graph.json)
    public const string Source = Mont + "tsSource";
    public const string Database = Mont + "tsDatabase";
    public const string Measurement = Mont + "tsMeasurement";
    public const string Field = Mont + "tsField";
    public const string Tags = Mont + "tsTags";
    public const string DataPointId = Mont + "dataPointId";
    public const string SignalType = Mont + "signalType";

    // attributes of mont:SchematicDocument
    public const string FileName = Mont + "schematicFileName";
    public const string Sha256 = Mont + "schematicSha256";
    public const string PageCount = Mont + "schematicPageCount";
    public const string Title = Mont + "schematicTitle";
    public const string PlanDate = Mont + "schematicPlanDate";
    public const string Author = Mont + "schematicAuthor";
    public const string ContentUrl = Mont + "schematicContentUrl";

    // attributes of mont:SchematicDiagram
    public const string DiagramFileName = Mont + "diagramFileName";
    public const string DiagramSha256 = Mont + "diagramSha256";
    public const string Profile = Mont + "diagramProfile";
    public const string DiagramContentUrl = Mont + "diagramContentUrl";

    /// <summary>
    /// Written only into the RDF validated with SHACL, never as graph event: <c>s223:mapsTo</c> (boundary connection
    /// points of the plant) and <c>s223:hasEnumerationKind</c> are not part of the gaeco guideline.
    /// </summary>
    public static readonly IReadOnlySet<string> RdfOnly = new HashSet<string>(StringComparer.Ordinal) { S223 + "mapsTo", S223 + "hasEnumerationKind" };

    // BACtwin data point values used for the match (mont-bactwin.ttl)
    public const string BactwinBas = Mont + "bactwinBas";
    public const string BactwinDescription = Mont + "bactwinDescription";
    public const string BactwinName = "https://gaeco.ekkodale.com/ontology/mont/BACtwinDataPoint/Name";

    // medium enumerations (223P enumeration kinds are punned: the class IRI is the value). Node property values
    // are the local names (guideline enum keys, e.g. "Fluid-Air"); the RDF for SHACL uses the IRIs.
    public const string MediumAir = S223 + "Fluid-Air";
    public const string MediumWater = S223 + "Fluid-Water";
    public const string MediumElectricity = S223 + "Electricity-AC";
    public const string BinaryOnOff = S223 + "Binary-OnOff";

    /// <summary>
    /// The display name property: one shared <c>https://gaeco.ekkodale.com/ontology/s223/Name</c> for every s223
    /// class, <c>…/mont/{Class}/Name</c> for the mont classes.
    /// </summary>
    public static string NameProperty(string classIri)
    {
        if (classIri.StartsWith(S223, StringComparison.Ordinal))
            return S223Name;
        var hash = classIri.LastIndexOf('#');
        return hash < 0 ? classIri.TrimEnd('/') + "/Name" : $"{classIri[..hash]}/{classIri[(hash + 1)..]}/Name";
    }

    public static string S223Class(string localName) => S223 + localName;

    public static string LocalName(string iri)
    {
        var cut = iri.LastIndexOfAny(['#', '/']);
        return cut < 0 ? iri : iri[(cut + 1)..];
    }

    /// <summary>Namespace of the UUIDv5 node ids (docs/developer/03-data-model.md).</summary>
    public static readonly Guid NodeIdNamespace = Guid.Parse("5d0e1c3a-9b7f-5e2d-8c4a-1f6b3e9d7a20");

    /// <summary>
    /// Node id of <c>{plantKey}/{path}|{classIri}</c>. The class is part of the id because the graph never
    /// reclassifies a node: an element whose class changes in the review becomes a new node, the old one is
    /// withdrawn with the next write.
    /// </summary>
    public static Guid NodeId(string plantKey, string path, string classIri) => Uuid.V5(NodeIdNamespace, $"{plantKey}/{path}|{classIri}");

    /// <summary>Node id of the schematic PDF of a plant.</summary>
    public static Guid DocumentId(string plantKey) => NodeId(plantKey, "pdf", SchematicDocument);

    /// <summary>Node id of the drawio diagram of a plant.</summary>
    public static Guid DiagramId(string plantKey) => NodeId(plantKey, "drawio", SchematicDiagram);
}

public static class Uuid
{
    public static Guid V5(Guid @namespace, string name)
    {
        ArgumentNullException.ThrowIfNull(name);

        var namespaceBytes = @namespace.ToByteArray(bigEndian: true);
        var nameBytes = Encoding.UTF8.GetBytes(name);
        var input = new byte[namespaceBytes.Length + nameBytes.Length];
        namespaceBytes.CopyTo(input, 0);
        nameBytes.CopyTo(input, namespaceBytes.Length);

        var hash = SHA1.HashData(input);
        var bytes = hash[..16];
        bytes[6] = (byte)((bytes[6] & 0x0F) | 0x50); // version 5
        bytes[8] = (byte)((bytes[8] & 0x3F) | 0x80); // RFC variant
        return new Guid(bytes, bigEndian: true);
    }
}
