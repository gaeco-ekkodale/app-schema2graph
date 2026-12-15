// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

using FastEndpoints;
using Gaeco.Graph.Projection;
using Gaeco.Schema2Graph.Api.Messaging;
using Gaeco.Schema2Graph.Api.Services;
using Gaeco.Schema2Graph.Domain.Repositories;
using Gaeco.Schema2Graph.Domain.Schema2Graph;

namespace Gaeco.Schema2Graph.Api.Endpoints;

public sealed class ViewerNodeRequest
{
    public Guid NodeId { get; set; }
}

/// <summary>GET /api/viewer/nodes/{nodeId} - node viewer context of a written node.</summary>
public sealed class GetViewerNodeEndpoint(PlantService service) : Endpoint<ViewerNodeRequest>
{
    public override void Configure()
    {
        Get("viewer/nodes/{nodeId}");
        Summary(s => s.Summary = "Node viewer: plant, element key, drawio cell, PDF box, document/diagram node ids and neighbouring keys of a node written by Schema2Graph.");
    }

    public override async Task HandleAsync(ViewerNodeRequest req, CancellationToken ct) =>
        await Http.Run(this, () => service.GetViewerNodeAsync(req.NodeId, ct), ct);
}

/// <summary>GET /api/viewer/plants/{id}/elements - all elements with node ids, cells and PDF boxes (zoom sync).</summary>
public sealed class GetViewerPlantEndpoint(PlantService service) : Endpoint<PlantIdRequest>
{
    public override void Configure()
    {
        Get("viewer/plants/{id}/elements");
        Summary(s => s.Summary = "Every element of the plant with node id(s), drawio cell, cell bounds and PDF box, for the read-only viewer.");
    }

    public override async Task HandleAsync(PlantIdRequest req, CancellationToken ct) =>
        await Http.Run(this, () => service.GetViewerPlantAsync(req.Id, ct), ct);
}

public sealed record StatusView(int Nodes, int Edges, int Plants, string Ontology, int OntologyClasses, bool GraphCaughtUp, long GraphPending,
    string? GraphError, IReadOnlyDictionary<string, string> Partitions, IReadOnlyCollection<Guid> UseCases);

/// <summary>
/// GET /api/status - graph size and reading state, imports and the positions of the IFC file reader. Signed in like
/// every endpoint (as in BACtwin): the reading error is internal; liveness is <c>/health</c>.
/// </summary>
public sealed class GetStatusEndpoint(IProjectionRepository projection, IGraphProjectionProgress graph, IPlantRepository plants, S223Ontology ontology,
    IEnumerable<IHostedService> hosted)
    : EndpointWithoutRequest<StatusView>
{
    public override void Configure()
    {
        Get("status");
        Summary(s => s.Summary = "Graph size and reading state over the assigned use cases, number of imports, pinned 223P and the partition positions of the IFC file reader (replaying/live).");
    }

    public override async Task HandleAsync(CancellationToken ct)
    {
        var (nodes, edges) = await projection.CountAsync(ct);
        var count = await plants.CountAsync(ct);
        var consumer = hosted.OfType<KafkaConsumerBase>().FirstOrDefault();
        var reading = graph.Current;
        await Send.OkAsync(new StatusView(nodes, edges, count, "open223 223p.ttl b4c8e937 (2026-10-16)", ontology.Classes.Count,
            reading.CaughtUp, reading.Pending, reading.LastError, consumer?.Status ?? new Dictionary<string, string>(), reading.UseCases), ct);
    }
}
