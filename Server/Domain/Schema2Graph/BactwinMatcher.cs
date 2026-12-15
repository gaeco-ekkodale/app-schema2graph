// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

using System.Text.RegularExpressions;

namespace Gaeco.Schema2Graph.Domain.Schema2Graph;

/// <summary>A <c>mont:BACtwinDataPoint</c> of the plant's building (from the projection).</summary>
public sealed record BactwinCandidate(Guid NodeId, string? Bas, string? Name, string? Description);

/// <summary>A data point of the plant: its id and the property nodes that carry it.</summary>
public sealed record PlantDataPoint(string DataPointId, string ElementKey, string ElementName, IReadOnlyList<Guid> PropertyIds);

public sealed record BactwinMatch(string DataPointId, string ElementKey, string ElementName, IReadOnlyList<Guid> PropertyIds, BactwinCandidate DataPoint, bool Manual);

public sealed record BactwinUnmatched(string DataPointId, string ElementKey, string ElementName, IReadOnlyList<Guid> PropertyIds, IReadOnlyList<BactwinCandidate> Ambiguous);

public sealed record BactwinMatchResult(IReadOnlyList<BactwinMatch> Matched, IReadOnlyList<BactwinUnmatched> Unmatched, int CandidateCount);

/// <summary>
/// PBI 9910 match rule: a candidate matches a data point id when its description, name or BAS ends with the id
/// as its own token (<c>…_L11</c>, <c>L11 …</c>), or when the user paired them manually. Several candidates:
/// ambiguous, not matched.
/// </summary>
public static class BactwinMatcher
{
    public static bool Matches(string dataPointId, BactwinCandidate candidate)
    {
        bool EndsWithToken(string? value) =>
            value is not null && Regex.IsMatch(value.Trim(), $@"(^|[^A-Za-z0-9]){Regex.Escape(dataPointId)}$");
        bool StartsWithToken(string? value) =>
            value is not null && Regex.IsMatch(value.Trim(), $@"^{Regex.Escape(dataPointId)}($|[^A-Za-z0-9])");
        return EndsWithToken(candidate.Bas) || EndsWithToken(candidate.Name) || EndsWithToken(candidate.Description)
               || StartsWithToken(candidate.Description) || StartsWithToken(candidate.Name);
    }

    public static BactwinMatchResult Match(IEnumerable<PlantDataPoint> dataPoints, IReadOnlyList<BactwinCandidate> candidates,
        IReadOnlyDictionary<string, Guid>? manual = null)
    {
        var matched = new List<BactwinMatch>();
        var unmatched = new List<BactwinUnmatched>();
        var byId = candidates.ToDictionary(c => c.NodeId);
        foreach (var dp in dataPoints)
        {
            if (manual is not null && manual.TryGetValue(dp.DataPointId, out var chosen) && byId.TryGetValue(chosen, out var manualCandidate))
            {
                matched.Add(new BactwinMatch(dp.DataPointId, dp.ElementKey, dp.ElementName, dp.PropertyIds, manualCandidate, true));
                continue;
            }

            var hits = candidates.Where(c => Matches(dp.DataPointId, c)).ToList();
            if (hits.Count == 1)
                matched.Add(new BactwinMatch(dp.DataPointId, dp.ElementKey, dp.ElementName, dp.PropertyIds, hits[0], false));
            else
                unmatched.Add(new BactwinUnmatched(dp.DataPointId, dp.ElementKey, dp.ElementName, dp.PropertyIds, hits));
        }

        return new BactwinMatchResult(matched, unmatched, candidates.Count);
    }

    /// <summary>The data points of a plan: per data point id the property nodes whose external reference carries it.</summary>
    public static IReadOnlyList<PlantDataPoint> DataPoints(PlannedGraph plan)
    {
        var propertyOfExt = plan.Relations.Where(r => r.Predicate == S2g.HasExternalReference).ToLookup(r => r.Object, r => r.Subject);
        return [.. plan.Nodes.Where(n => n.Role == NodeRole.ExternalReference)
            .Select(n => (Id: n.Properties.GetValueOrDefault(S2g.DataPointId), Node: n))
            .Where(x => x.Id is not null)
            .GroupBy(x => x.Id!)
            .Select(g => new PlantDataPoint(g.Key, g.First().Node.ElementKey,
                plan.Nodes.FirstOrDefault(n => n.Role == NodeRole.Element && n.ElementKey == g.First().Node.ElementKey)?.Name ?? g.First().Node.ElementKey,
                [.. g.SelectMany(x => propertyOfExt[x.Node.Id]).Distinct()]))
            .OrderBy(d => d.DataPointId, StringComparer.Ordinal)];
    }
}
