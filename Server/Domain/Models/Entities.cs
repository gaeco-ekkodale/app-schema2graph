// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

namespace Gaeco.Schema2Graph.Domain.Models;

/// <summary>A relation of the use case graph: subject -propertyUri-> object.</summary>
public class ProjectedEdge
{
    public Guid SubjectId { get; set; }

    public string PropertyUri { get; set; } = string.Empty;

    public Guid ObjectId { get; set; }
}

/// <summary>The next offset to read per consumer group, topic and partition (auto-commit is off).</summary>
public class ConsumerCheckpoint
{
    public required string ConsumerGroup { get; init; }

    public required string Topic { get; init; }

    public int Partition { get; init; }

    /// <summary>One past the last handled message.</summary>
    public long NextOffset { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }
}

/// <summary>The file of an IFC upload on <c>ekkodale.gaeco.app-ifc-importer.public.files</c>.</summary>
public class IfcFile
{
    /// <summary>The import source id of the IFC importer (message key).</summary>
    public Guid Id { get; set; }

    public string UseCaseId { get; set; } = string.Empty;

    /// <summary>The IBPDI building node the model belongs to.</summary>
    public Guid BuildingNodeId { get; set; }

    public string? Name { get; set; }

    public string? Trade { get; set; }

    public string? Bucket { get; set; }

    public string? ObjectKey { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }
}

/// <summary>
/// One plant import: the uploaded PDF and drawio, the review overrides, the location and what was written
/// (docs/developer/01-architecture.md). JSON columns hold domain objects (<c>Domain.Schema2Graph</c>).
/// </summary>
public class PlantImport
{
    public Guid Id { get; set; }

    /// <summary>Key of the plant in the node ids (UUIDv5 names), e.g. <c>G318</c>. Fixed once written.</summary>
    public string PlantKey { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    public string PdfFileName { get; set; } = string.Empty;

    public byte[] Pdf { get; set; } = [];

    /// <summary><c>PdfInfo</c> as JSON.</summary>
    public string PdfInfoJson { get; set; } = "{}";

    public string DrawioFileName { get; set; } = string.Empty;

    public byte[] Drawio { get; set; } = [];

    public string DrawioSha256 { get; set; } = string.Empty;

    /// <summary>Review overrides by element key (<c>Dictionary of ElementOverride</c>) as JSON.</summary>
    public string OverridesJson { get; set; } = "{}";

    /// <summary>Data point ids of the PDF the user ignores (not part of the plant), <c>List of string</c> as JSON.</summary>
    public string IgnoredDataPointsJson { get; set; } = "[]";

    /// <summary>Why the ids are ignored.</summary>
    public string? IgnoredNote { get; set; }

    /// <summary>The use case the plant is written to, chosen with the location; fixed once written.</summary>
    public Guid? UseCaseId { get; set; }

    public Guid? LocationNodeId { get; set; }

    public string? LocationClass { get; set; }

    public string? LocationName { get; set; }

    /// <summary><c>WrittenState</c> as JSON; null before the first write.</summary>
    public string? WrittenJson { get; set; }

    /// <summary>The <c>mont:isAbout</c> links BACtwin data point -> property (<c>List of WrittenRelation</c>) as JSON.</summary>
    public string BactwinLinksJson { get; set; } = "[]";

    public string? Actor { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }

    public DateTimeOffset? WrittenAt { get; set; }

    /// <summary>The snapshot batch of the last write; confirmed once its <c>BatchApplied</c> is on the state topic.</summary>
    public string? LastBatchId { get; set; }

    /// <summary>The snapshot batch of the last BACtwin link write.</summary>
    public string? BactwinBatchId { get; set; }

    public int LastEventCount { get; set; }

    public string? LastError { get; set; }
}

/// <summary>A node written for a plant: node id -> plant and element (node viewer).</summary>
public class PlantNode
{
    public Guid NodeId { get; set; }

    public Guid PlantId { get; set; }

    public string ElementKey { get; set; } = string.Empty;

    public string Path { get; set; } = string.Empty;

    public string ClassIri { get; set; } = string.Empty;

    public string Role { get; set; } = string.Empty;
}
