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
using Gaeco.UseCase.Projection;
using Microsoft.EntityFrameworkCore;
using Gaeco.Schema2Graph.Api.Services;

namespace Gaeco.Schema2Graph.Api.Endpoints;

public sealed record UseCaseView(Guid Id, string Name);

/// <param name="Listed">False while the projection does not know yet which use cases are assigned.</param>
public sealed record AssignedUseCasesView(bool Listed, IReadOnlyList<UseCaseView> UseCases);

/// <summary>GET /api/use-cases - the use cases assigned to the app, with their names.</summary>
public sealed class GetUseCasesEndpoint(AssignedUseCases assigned, IUseCaseQueries useCases) : EndpointWithoutRequest<AssignedUseCasesView>
{
    public override void Configure()
    {
        Get("use-cases");
        Summary(s => s.Summary = "The use cases assigned to Schema2Graph in PlatformConfig: the app reads their graphs and writes plants into them.");
    }

    public override async Task HandleAsync(CancellationToken ct)
    {
        var listed = assigned.Listed;
        var ids = assigned.All.ToList();
        var names = await useCases.UseCases.Where(u => ids.Contains(u.UseCaseId)).ToDictionaryAsync(u => u.UseCaseId, u => u.Name, ct);
        var views = ids.Select(id => new UseCaseView(id, names.TryGetValue(id, out var name) && !string.IsNullOrWhiteSpace(name) ? name : id.ToString()))
            .OrderBy(u => u.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
        await Send.OkAsync(new AssignedUseCasesView(listed, views), ct);
    }
}
