// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

using Gaeco.Schema2Graph.Domain.Graph;
using Gaeco.Schema2Graph.Domain.Models;

namespace Gaeco.Schema2Graph.Domain.Repositories;

public interface ICheckpointRepository
{
    Task<IReadOnlyDictionary<(string Topic, int Partition), long>> LoadAsync(
        string consumerGroup, CancellationToken cancellationToken = default);

    Task SaveAsync(string consumerGroup, string topic, int partition, long nextOffset,
        CancellationToken cancellationToken = default);
}

/// <summary>Read access to the graphs of the use cases (Gaeco.Graph.Projection): active nodes and visible relations of one use case.</summary>
public interface IProjectionRepository
{
    Task<ProjectedNode?> GetNodeAsync(Guid useCaseId, Guid id, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ProjectedNode>> GetNodesAsync(Guid useCaseId, IEnumerable<Guid> ids, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ProjectedNode>> GetNodesByClassificationAsync(Guid useCaseId, IEnumerable<string> classifications,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Edges with the given property, filtered by subject and/or object when given, and by the
    /// classification of the subject node: <c>mont:isAbout</c> is shared by BACtwin data points, AASX shells
    /// and the schematic documents of this app, so every query of it names the subject class.
    /// </summary>
    Task<IReadOnlyList<ProjectedEdge>> GetEdgesAsync(Guid useCaseId, string? propertyUri, Guid? subjectId = null, Guid? objectId = null,
        string? subjectClassification = null, CancellationToken cancellationToken = default);

    /// <summary>
    /// Loads the part of the graph reachable from <paramref name="rootId"/> along the given relations
    /// (subject to object), plus the edges with <paramref name="incomingPropertyUri"/> pointing at any
    /// reached node and the nodes at their subject end.
    /// </summary>
    Task<GraphSnapshot> LoadSubgraphAsync(Guid useCaseId, Guid rootId, IReadOnlyCollection<string> downwardRelations,
        string incomingPropertyUri, int maxDepth, CancellationToken cancellationToken = default);

    /// <summary>Edges with the given property that point at the given objects.</summary>
    Task<IReadOnlyList<ProjectedEdge>> GetIncomingEdgesAsync(Guid useCaseId, IEnumerable<Guid> objectIds, IReadOnlyCollection<string> propertyUris,
        string? subjectClassification = null, CancellationToken cancellationToken = default);

    /// <summary>Case-insensitive search over name, classification and GlobalId of nodes that have a GlobalId.</summary>
    Task<IReadOnlyList<ProjectedNode>> SearchElementsAsync(Guid useCaseId, string? query, IReadOnlyCollection<string> excludedClassifications,
        int limit, CancellationToken cancellationToken = default);

    /// <summary>Active nodes and visible relations over the use cases the projection lists.</summary>
    Task<(int Nodes, int Edges)> CountAsync(CancellationToken cancellationToken = default);
}

public interface IIfcFileRepository
{
    Task UpsertAsync(IfcFile file, CancellationToken cancellationToken = default);

    Task DeleteAsync(Guid id, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<IfcFile>> GetAllAsync(CancellationToken cancellationToken = default);
}

public interface IPlantRepository
{
    Task AddAsync(PlantImport plant, CancellationToken cancellationToken = default);

    /// <summary>Tracked: change it and call <see cref="SaveAsync"/>.</summary>
    Task<PlantImport?> GetAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>All imports, newest first (untracked).</summary>
    Task<IReadOnlyList<PlantImport>> GetAllAsync(CancellationToken cancellationToken = default);

    /// <summary>The number of imports, without reading their files.</summary>
    Task<int> CountAsync(CancellationToken cancellationToken = default);

    /// <summary>True when another written import uses the plant key.</summary>
    Task<bool> KeyInUseAsync(string plantKey, Guid exceptId, CancellationToken cancellationToken = default);

    /// <summary>Sets <see cref="PlantImport.WrittenAt"/> and saves; false (and WrittenAt reset) when another
    /// written import holds the plant key.</summary>
    Task<bool> ClaimKeyAsync(PlantImport plant, DateTimeOffset now, CancellationToken cancellationToken = default);

    /// <summary>
    /// Takes the write lock of a plant key, or returns null while another request holds it. A PostgreSQL advisory
    /// lock, so it holds across instances too; disposing releases it.
    /// </summary>
    Task<IAsyncDisposable?> TryLockKeyAsync(string plantKey, CancellationToken cancellationToken = default);

    /// <summary>Reads a tracked import again from the database; false when it was removed meanwhile.</summary>
    Task<bool> ReloadAsync(PlantImport plant, CancellationToken cancellationToken = default);

    Task SaveAsync(CancellationToken cancellationToken = default);

    Task DeleteAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>Replaces the written nodes of a plant (node viewer lookup).</summary>
    Task ReplaceNodesAsync(Guid plantId, IReadOnlyList<PlantNode> nodes, CancellationToken cancellationToken = default);

    Task<PlantNode?> GetNodeAsync(Guid nodeId, CancellationToken cancellationToken = default);
}
