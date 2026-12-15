// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

using Gaeco.Schema2Graph.Api.Hubs;
using Gaeco.Schema2Graph.Api.Messaging;
using Gaeco.Graph.Projection;

namespace Gaeco.Schema2Graph.Api.Services;

/// <summary>The progress of the graph Schema2Graph reads and of the plants it sends.</summary>
public sealed class ConsumptionProgress(IGraphProjectionProgress graph, InboxProducer inbox)
{
    /// <summary>Raised after a stream changed, on the thread that changed it: a handler returns at once and does not throw.</summary>
    public event EventHandler? Changed
    {
        add
        {
            graph.Changed += value;
            inbox.Changed += value;
        }
        remove
        {
            graph.Changed -= value;
            inbox.Changed -= value;
        }
    }

    /// <summary>The current state of each stream.</summary>
    public IReadOnlyList<ConsumptionProgressDto> Snapshot()
    {
        var reading = graph.Current;
        var sending = inbox.Status;
        return
        [
            new("graph", reading.Pending, reading.Topics.Values.Sum(t => t.Position), null, Retrying: false, Rereading: reading.Rebuilding),
            new("plants", sending.Pending, sending.Sent, sending.Source, sending.Retrying),
        ];
    }
}
