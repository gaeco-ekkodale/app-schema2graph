// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

using Gaeco.Graph.Projection;

namespace Gaeco.Schema2Graph.Api.Services;

/// <summary>
/// The use cases the admin assigned to the app in PlatformConfig: the graph projection reads exactly their
/// state topics, and the event router accepts batches only for them.
/// </summary>
public sealed class AssignedUseCases(IGraphProjectionProgress progress)
{
    /// <summary>True once the projection knows which use cases are assigned.</summary>
    public bool Listed => progress.Current.Listed;

    public IReadOnlyCollection<Guid> All => progress.Current.UseCases;

    /// <summary>The use case to take without asking: the only one assigned.</summary>
    public Guid? Single => Listed && All.Count == 1 ? All.First() : null;

    public bool Contains(Guid useCaseId) => All.Contains(useCaseId);

    /// <summary>Refuses a use case the app may not read or write (yet).</summary>
    public void Require(Guid useCaseId)
    {
        if (Contains(useCaseId))
            return;
        if (!Listed)
            throw new PlantException(409, "Die zugewiesenen Use Cases werden noch gelesen; bitte gleich noch einmal versuchen.");
        throw new PlantException(409, $"Der Use Case {useCaseId} ist Schema2Graph nicht zugewiesen. Die Zuordnung legt die Administration in PlatformConfig fest.");
    }
}
