// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

using System.Text.Json;
using Gaeco.Schema2Graph.Api.Messaging;
using Gaeco.Schema2Graph.Domain.Models;
using Gaeco.Schema2Graph.Domain.Repositories;
using Gaeco.Schema2Graph.Events.IfcFiles;

namespace Gaeco.Schema2Graph.Api.Services;

/// <summary>
/// Applies the IFC files (<see cref="IfcFileEvent.Topic"/>) to <c>ifc_file</c>: the models listed with their
/// building in the location picker of their use case. Upsert by key, delete by key on a tombstone.
/// </summary>
public class ProjectionService(
    IIfcFileRepository ifcFiles,
    ILogger<ProjectionService> logger)
{
    public async Task ApplyIfcFileAsync(ConsumedMessage message, CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(message.Key, out var id))
            return;

        if (message.Value is null)
        {
            await ifcFiles.DeleteAsync(id, cancellationToken);
            logger.LogInformation("IFC upload {File} removed.", id);
            return;
        }

        if (message.Headers.GetValueOrDefault(IfcFileEvent.TypeHeader) != IfcFileEvent.Upserted)
            return;

        IfcFileEvent? file;
        try
        {
            file = IfcFileEvent.Parse(message.Value);
        }
        catch (JsonException ex)
        {
            logger.LogError(ex, "IFC file at {Partition}@{Offset} skipped: unreadable body.", message.Partition, message.Offset);
            return;
        }

        if (file is null || !Guid.TryParse(file.BuildingNodeId, out var building))
            return;

        await ifcFiles.UpsertAsync(new IfcFile
        {
            Id = id,
            UseCaseId = file.UseCaseId,
            BuildingNodeId = building,
            Name = file.Name,
            Trade = file.Trade,
            Bucket = file.Bucket,
            ObjectKey = file.ObjectKey,
        }, cancellationToken);

        logger.LogInformation("IFC file {File} ({Name}) for building {Building}.", id, file.Name, building);
    }
}
