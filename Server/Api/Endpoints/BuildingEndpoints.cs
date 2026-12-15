// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

using Gaeco.Schema2Graph.Api.Services;
using Gaeco.Schema2Graph.Domain.Graph;
using FastEndpoints;

namespace Gaeco.Schema2Graph.Api.Endpoints;

/// <summary>The use case to read, one of those assigned to the app.</summary>
public class UseCaseRequest
{
    [QueryParam]
    public Guid UseCaseId { get; set; }
}

public sealed class BuildingRequest : UseCaseRequest
{
    public Guid BuildingId { get; set; }
}

/// <summary>GET /api/buildings?useCaseId= - buildings known from the graph of the use case.</summary>
public sealed class GetBuildingsEndpoint(BuildingReadService buildings, AssignedUseCases useCases) : Endpoint<UseCaseRequest, IReadOnlyList<BuildingSummary>>
{
    public override void Configure()
    {
        Get("buildings");
        Summary(s => s.Summary = "Buildings of the use case (IBPDI buildings, plus IFC buildings no IBPDI building points at). Buildings with an IFC model first.");
    }

    public override async Task HandleAsync(UseCaseRequest req, CancellationToken ct)
    {
        if (!await Http.AssignedAsync(this, useCases, req.UseCaseId))
            return;

        await Send.OkAsync(await buildings.GetBuildingsAsync(req.UseCaseId, ct), ct);
    }
}

/// <summary>GET /api/buildings/{buildingId}/tree?useCaseId= - storeys, spaces and elements.</summary>
public sealed class GetBuildingTreeEndpoint(BuildingReadService buildings, AssignedUseCases useCases) : Endpoint<BuildingRequest, BuildingTree>
{
    public override void Configure()
    {
        Get("buildings/{buildingId}/tree");
        Summary(s => s.Summary = "Storey -> space -> element tree derived from aggregates/containsElement. Elements contained directly in a storey are listed under storeys[].elements.");
    }

    public override async Task HandleAsync(BuildingRequest req, CancellationToken ct)
    {
        if (!await Http.AssignedAsync(this, useCases, req.UseCaseId))
            return;

        var tree = await buildings.GetTreeAsync(req.UseCaseId, req.BuildingId, ct);
        if (tree is null)
            await Send.NotFoundAsync(ct);
        else
            await Send.OkAsync(tree, ct);
    }
}

public sealed class SearchElementsRequest : UseCaseRequest
{
    [QueryParam]
    public Guid? BuildingId { get; set; }

    [QueryParam]
    public string? Q { get; set; }

    [QueryParam]
    public int? Limit { get; set; }
}

/// <summary>GET /api/elements/search?useCaseId=&amp;buildingId=&amp;q=&amp;limit=</summary>
public sealed class SearchElementsEndpoint(BuildingReadService buildings, AssignedUseCases useCases) : Endpoint<SearchElementsRequest, IReadOnlyList<ElementHit>>
{
    public override void Configure()
    {
        Get("elements/search");
        Summary(s => s.Summary = "Element search by name, class (e.g. IfcDoor) or GlobalId; within a building when buildingId is given.");
    }

    public override async Task HandleAsync(SearchElementsRequest req, CancellationToken ct)
    {
        if (!await Http.AssignedAsync(this, useCases, req.UseCaseId))
            return;

        var limit = Math.Clamp(req.Limit ?? 100, 1, 1000);
        var result = await buildings.SearchAsync(req.UseCaseId, req.BuildingId, req.Q, limit, ct);
        if (result is null)
            await Send.NotFoundAsync(ct);
        else
            await Send.OkAsync(result, ct);
    }
}
