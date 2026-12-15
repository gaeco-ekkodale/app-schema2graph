// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

using Gaeco.Graph.Contracts;
using Gaeco.Graph.Projection;
using Gaeco.Graph.Projection.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Gaeco.Schema2Graph.Api.Tests.Unit;
using Gaeco.Schema2Graph.Infrastructure;
using Gaeco.Schema2Graph.Infrastructure.Repositories;
using Testcontainers.PostgreSql;

namespace Gaeco.Schema2Graph.Api.Tests.Integration;

/// <summary>The rows of a use case the projection no longer lists stay in the tables but are not read.</summary>
[Trait("Category", "Integration")]
public sealed class HiddenUseCaseTests : IAsyncLifetime
{
    private const string IfcBuilding = "https://identifier.buildingsmart.org/uri/buildingsmart/ifc/4.3/class/IfcBuilding";
    private const string IfcDoor = "https://identifier.buildingsmart.org/uri/buildingsmart/ifc/4.3/class/IfcDoor";
    private const string Contains = "https://gaeco.ekkodale.com/ontology/containsElement";

    private static readonly Guid Listed = Guid.Parse("0f9c2f6e-6d2b-4c51-9a77-3c1d5b2e8a40");
    private static readonly Guid Hidden = Guid.Parse("7b1e3c55-2f0a-4d8e-9c61-5a4f2b9d0e13");
    private static readonly Guid BuildingA = Guid.Parse("d86c3d71-77c9-497f-8e14-cc370f55e1c3");
    private static readonly Guid BuildingB = Guid.Parse("549cd11d-a866-47aa-953f-1849bcfb8eeb");
    private static readonly Guid DoorB = Guid.Parse("ebe00e6b-d5da-40df-8070-6931680c1a23");

    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder("postgres:18").Build();
    private ServiceProvider? _services;

    public async Task InitializeAsync()
    {
        await _postgres.StartAsync();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddDbContext<Schema2GraphDbContext>(o => o.UseNpgsql(_postgres.GetConnectionString()));
        services.AddGraphProjection<Schema2GraphDbContext>(o =>
        {
            o.ConsumerGroup = "app-schema2graph.graph";
            o.BootstrapServers = "localhost:9092";
        });
        services.AddGraphProjector<Schema2GraphDbContext>();
        _services = services.BuildServiceProvider();

        await using var scope = _services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<Schema2GraphDbContext>().Database.MigrateAsync();
        var projector = scope.ServiceProvider.GetRequiredService<IGraphProjector>();
        await projector.ApplyAsync(Listed, Node(BuildingA, IfcBuilding));
        await projector.ApplyAsync(Hidden, Node(BuildingB, IfcBuilding));
        await projector.ApplyAsync(Hidden, Node(DoorB, IfcDoor, "2O2Fr$t4X7Zf8NOew3FLOH"));
        await projector.ApplyAsync(Hidden, new RelationState
        {
            Subject = BuildingB.ToString(), Predicate = Contains, Object = DoorB.ToString(), Version = 1, CausedBy = "batch-1",
        });
    }

    public async Task DisposeAsync()
    {
        if (_services is not null)
            await _services.DisposeAsync();
        await _postgres.DisposeAsync();
    }

    [Fact]
    public async Task A_hidden_use_case_has_no_nodes_relations_or_search_hits()
    {
        await using var scope = _services!.CreateAsyncScope();
        var repository = new ProjectionRepository(scope.ServiceProvider.GetRequiredService<IGraphQueries>(),
            AssignedUseCasesTests.Progress.Of(listed: true, Listed), scope.ServiceProvider.GetRequiredService<Schema2GraphDbContext>());

        (await repository.GetNodeAsync(Listed, BuildingA)).ShouldNotBeNull();
        (await repository.GetNodeAsync(Hidden, BuildingB)).ShouldBeNull();
        (await repository.GetNodesByClassificationAsync(Hidden, [IfcBuilding])).ShouldBeEmpty();
        (await repository.GetEdgesAsync(Hidden, Contains)).ShouldBeEmpty();
        (await repository.LoadSubgraphAsync(Hidden, BuildingB, [Contains], Contains, 3)).Nodes.ShouldBeEmpty();
        (await repository.SearchElementsAsync(Hidden, "2O2Fr", [], 10)).ShouldBeEmpty();
        (await repository.CountAsync()).ShouldBe((1, 0));

        var stored = scope.ServiceProvider.GetRequiredService<IGraphQueries>();
        (await stored.Nodes.CountAsync(n => n.UseCaseId == Hidden)).ShouldBe(2);
    }

    private static NodeState Node(Guid id, string classification, string? globalId = null) => new()
    {
        NodeId = id.ToString(),
        Classification = classification,
        Version = 1,
        Status = NodeStatus.Active,
        Values = globalId is null ? [] : new Dictionary<string, string?> { ["https://identifier.buildingsmart.org/uri/buildingsmart/ifc/4.3/prop/GlobalId"] = globalId },
        CausedBy = "batch-1",
    };
}
