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
using Gaeco.Schema2Graph.Api.Services;

namespace Gaeco.Schema2Graph.Api.Tests.Unit;

/// <summary>The use cases of the app are the ones the graph projection reads; only they are offered and written.</summary>
public class AssignedUseCasesTests
{
    private static readonly Guid Building = Guid.Parse("413e3104-521f-4326-b138-398d2c77cb0c");
    private static readonly Guid Other = Guid.Parse("0f9c2f6e-6d2b-4c51-9a77-3c1d5b2e8a40");

    [Fact]
    public void The_only_assigned_use_case_is_taken_without_asking()
    {
        var useCases = new AssignedUseCases(Progress.Of(listed: true, Building));

        useCases.Single.ShouldBe(Building);
        Should.NotThrow(() => useCases.Require(Building));
    }

    [Fact]
    public void With_several_assigned_none_is_taken_without_asking()
    {
        var useCases = new AssignedUseCases(Progress.Of(listed: true, Building, Other));

        useCases.Single.ShouldBeNull();
        useCases.All.ShouldBe([Building, Other], ignoreOrder: true);
    }

    [Fact]
    public void A_use_case_not_assigned_is_refused()
    {
        var refused = Should.Throw<PlantException>(() => new AssignedUseCases(Progress.Of(listed: true, Building)).Require(Other));

        refused.StatusCode.ShouldBe(409);
        refused.Message.ShouldContain("nicht zugewiesen");
    }

    [Fact]
    public void Before_the_assignment_is_known_nothing_is_taken_and_a_write_is_asked_to_wait()
    {
        var useCases = new AssignedUseCases(Progress.Of(listed: false));

        useCases.Single.ShouldBeNull();
        Should.Throw<PlantException>(() => useCases.Require(Building)).Message.ShouldContain("noch gelesen");
    }

    /// <summary>A projection progress with caught-up topics of the given use cases.</summary>
    internal sealed class Progress(GraphProjectionProgress current) : IGraphProjectionProgress
    {
        public GraphProjectionProgress Current { get; } = current;

        public event EventHandler? Changed
        {
            add { }
            remove { }
        }

        public static Progress Of(bool listed, params Guid[] useCases) => new(new GraphProjectionProgress
        {
            Listed = listed,
            Topics = useCases.ToDictionary(GraphTopics.Current, _ => new GraphTopicProgress { CaughtUp = true }),
        });
    }
}
