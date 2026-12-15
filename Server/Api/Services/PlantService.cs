// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Gaeco.Schema2Graph.Api.Messaging;
using Gaeco.Schema2Graph.Domain.Graph;
using Gaeco.Schema2Graph.Domain.Models;
using Gaeco.Schema2Graph.Domain.Repositories;
using Gaeco.Schema2Graph.Domain.Schema2Graph;
using Gaeco.Graph.Contracts;
using Gaeco.Graph.Projection;
using Microsoft.EntityFrameworkCore;

namespace Gaeco.Schema2Graph.Api.Services;

/// <summary>A request the service refuses; <see cref="StatusCode"/> is the HTTP status.</summary>
public sealed class PlantException(int statusCode, string message, IReadOnlyList<Issue>? issues = null, IReadOnlyList<ViolationView>? violations = null)
    : Exception(message)
{
    public int StatusCode { get; } = statusCode;

    public IReadOnlyList<Issue> Issues { get; } = issues ?? [];

    public IReadOnlyList<ViolationView> Violations { get; } = violations ?? [];
}

public sealed record PlantSummary(
    Guid Id, string PlantKey, string Name, string Status, string PdfFileName, string DrawioFileName,
    int ElementCount, int DataPointCount, int OpenItemCount, int WarningCount,
    Guid? LocationNodeId, string? LocationName,
    DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt, DateTimeOffset? WrittenAt);

/// <summary>A data point id with its position in the PDF.</summary>
public sealed record DataPointBox(string Id, PdfBox Box);

/// <summary>
/// An element with the overrides applied (client type <c>PlantElement</c>). <c>Classification</c> is the class IRI of its
/// primary node (<c>NodeId</c>): the PluginHost picks the viewers of a selection by it.
/// </summary>
public sealed record ElementView(
    string Key, string CellId, string Kind, IReadOnlyList<string> Classes, string Name,
    IReadOnlyList<string> DataPoints, IReadOnlyList<string> Signals, string Status, string? Note,
    string? Container, IReadOnlyList<string> Quantity, PdfBox? Pdf, IReadOnlyList<DataPointBox> PdfDataPoints, CellBounds? Bounds,
    Guid? NodeId, IReadOnlyList<Guid> NodeIds, IReadOnlyList<string> Overridden, string? Observes, string? Actuates,
    IReadOnlyList<string> IssueCodes, string? LabelCellId, string? Rule, string? Classification);

public sealed record PdfCheckView(
    bool VectorText, int PageCount, IReadOnlyList<string> DataPointIdsInPdf, IReadOnlyList<string> MissingInPdf, IReadOnlyList<string> MissingInModel,
    double PageWidth, double PageHeight, string? Title, string? PlanDate, string? Author, string? PlantName);

public sealed record LocationView(Guid NodeId, string? Name, string? ClassificationIdentifier, string? Kind);

/// <summary>
/// State of the last write: <c>none</c>, <c>pending</c> (sent, its <c>BatchApplied</c> is not on the state
/// topic yet; a batch the event router rejects stays pending, its reasons are in the router UI),
/// <c>confirmed</c>, <c>failed</c> (not sent).
/// </summary>
/// <param name="Pending">Written nodes the use case does not show (yet).</param>
/// <param name="Conflicts">Open conflicts the applied batch created, resolved in the router UI.</param>
public sealed record WriteStateView(
    string Status, DateTimeOffset? SentAt, DateTimeOffset? ConfirmedAt, int Events, int Pending, int Conflicts,
    int NodeCount, int RelationCount, int ConfirmedNodes, bool PendingChanges, int BactwinLinks, string? LastError, string? BatchId);

/// <summary>GET /plants/{id}: the summary fields plus the model (client type <c>PlantModel</c>).</summary>
public sealed record PlantView(
    Guid Id, string PlantKey, string Name, string Status, string PdfFileName, string DrawioFileName,
    int ElementCount, int DataPointCount, int OpenItemCount, int WarningCount,
    Guid? LocationNodeId, string? LocationName, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt, DateTimeOffset? WrittenAt,
    string? Profile, string? PageName, IReadOnlyList<ElementView> Elements, IReadOnlyList<PlantRelation> Relations,
    IReadOnlyList<Issue> Issues, IReadOnlyDictionary<string, ElementOverride> Overrides,
    LocationView? Location, PdfCheckView PdfCheck, WriteStateView Write, Guid DocumentNodeId, Guid DiagramNodeId,
    IReadOnlyList<string> IgnoredDataPoints, string? IgnoredNote, Guid? UseCaseId);

/// <summary>A SHACL result for the client: severity error (violation, blocks), warning, info.</summary>
public sealed record ViolationView(string? ElementKey, Guid? NodeId, string FocusNode, string? NodeName, string Shape, string? Path, string Message, string Severity, string Constraint);

public sealed record ValidationView(bool Ok, IReadOnlyList<Issue> Issues, IReadOnlyList<ViolationView> Violations, bool ShaclRun, int TripleCount);

/// <summary>One change of the planned write (client type <c>PlannedEvent</c>).</summary>
public sealed record PlannedEventView(
    string Type, string? ElementKey, Guid? NodeId, string? ClassificationIdentifier, string? Name,
    Guid? Subject, string? PropertyUri, Guid? Object, object Payload);

/// <summary><c>Unchanged</c> = nodes of the plan that the write does not change.</summary>
public sealed record PlanView(
    IReadOnlyList<PlannedEventView> Events, int Unchanged, int NodeCount, int RelationCount, int NodesCreated, int NodesChanged,
    int NodesDeleted, int RelationsCreated, int RelationsDeleted);

/// <summary><c>Status</c>: <c>sent</c> or <c>unchanged</c> (blocked = HTTP 422). <c>Sent</c> = events of the snapshot batch.</summary>
public sealed record WriteResult(
    string Status, int Sent, int Unchanged, int NodesCreated, int NodesChanged, int NodesDeleted, int RelationsCreated,
    int RelationsDeleted, DateTimeOffset? WrittenAt);

public sealed record BactwinCandidateView(Guid NodeId, string? Name, string? Bas, string? Description);

public sealed record BactwinMatchedView(
    string DataPointId, string ElementKey, Guid PropertyNodeId, Guid BactwinNodeId, string? BactwinName, bool Manual, bool Linked);

public sealed record BactwinUnmatchedView(string DataPointId, string ElementKey, Guid? PropertyNodeId);

public sealed record BactwinAmbiguousView(string DataPointId, string ElementKey, Guid? PropertyNodeId, IReadOnlyList<BactwinCandidateView> Candidates);

public sealed record BactwinView(
    IReadOnlyList<BactwinMatchedView> Matched, IReadOnlyList<BactwinUnmatchedView> Unmatched, IReadOnlyList<BactwinAmbiguousView> Ambiguous,
    IReadOnlyList<BactwinCandidateView> Candidates);

/// <summary>Manual pair of the client: data point id -> BACtwin data point node.</summary>
public sealed record BactwinPair(string DataPointId, Guid BactwinNodeId);

public sealed record BactwinLinkResult(int Linked, int Unchanged, int Events);

public sealed record ViewerElement(
    string Key, string CellId, Guid? NodeId, IReadOnlyList<Guid> NodeIds, string Name, IReadOnlyList<string> Classes, string Status,
    string Kind, PdfBox? Pdf, IReadOnlyList<DataPointBox> PdfDataPoints, CellBounds? Bounds, IReadOnlyList<string> DataPoints,
    string? Classification);

public sealed record ViewerNodeView(
    Guid NodeId, Guid PlantId, string PlantKey, string PlantName, string? ElementKey, string? CellId, PdfBox? Pdf,
    IReadOnlyList<DataPointBox> PdfDataPoints, CellBounds? Bounds, Guid DocumentNodeId, Guid DiagramNodeId, IReadOnlyList<string> Neighbours,
    string ClassIri, string Role, string? Name, string? Kind, string PdfUrl, string DiagramUrl);

/// <summary>Uploaded file content.</summary>
public sealed record UploadedFile(string FileName, byte[] Content);

/// <summary>
/// The import of one plant: upload, review overrides, location, checks (incl. SHACL), dry run, write as a
/// snapshot batch into the inbox, BACtwin link, removal (docs/developer/01-architecture.md).
/// </summary>
/// <remarks>
/// Each plant is one source of the app, <c>plant-{plantKey}</c>, and its BACtwin links another,
/// <c>plant-{plantKey}-bactwin</c>. A write states the complete source; what it leaves out the event
/// router withdraws, and an empty batch removes the source from the use case.
/// </remarks>
public class PlantService(
    IPlantRepository plants,
    IProjectionRepository projection,
    IGraphQueries graph,
    BuildingReadService buildings,
    IInboxWriter inbox,
    ShaclCache shacl,
    S223Ontology ontology,
    SchematicMapping mapping,
    GraphVocabulary vocabulary,
    AssignedUseCases useCases,
    TimeProvider clock,
    ILogger<PlantService> logger)
{
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private static readonly Regex PlantKeyPattern = new("^[A-Za-z0-9_.-]{1,64}$", RegexOptions.Compiled);

    private readonly GraphPlanner _planner = new(ontology);

    // ---------- create / read ----------

    public async Task<PlantSummary> CreateAsync(UploadedFile pdf, UploadedFile drawio, string? plantKey, string? actor, CancellationToken ct)
    {
        var info = PdfCheck.Read(pdf.Content);
        if (info.Error is not null)
            throw new PlantException(400, info.Error);
        var key = string.IsNullOrWhiteSpace(plantKey) ? info.PlantName ?? Path.GetFileNameWithoutExtension(pdf.FileName) : plantKey.Trim();
        key = Regex.Replace(key, "[^A-Za-z0-9_.-]", "_");
        if (!PlantKeyPattern.IsMatch(key))
            throw new PlantException(400, $"Ungültiger Anlagenschlüssel '{key}'.");

        var model = PlantModelBuilder.Build(drawio.Content, info, mapping, ontology, PlantModelBuilder.PlantName(info, key));
        if (model.ParseIssues.Any(i => i.Code == "drawio-invalid"))
            throw new PlantException(400, "Die drawio-Datei kann nicht gelesen werden.", model.ParseIssues);
        if (!info.HasVectorText)
            throw new PlantException(422, $"Gescanntes PDF ohne Vektortext ({info.LetterCount} Zeichen) wird nicht unterstützt.",
                [.. PdfCheck.Check(info, model)]);

        var now = clock.GetUtcNow();
        var plant = new PlantImport
        {
            Id = Guid.NewGuid(),
            PlantKey = key,
            Name = model.Plant?.Name ?? key,
            PdfFileName = pdf.FileName,
            Pdf = pdf.Content,
            PdfInfoJson = JsonSerializer.Serialize(info, Json),
            DrawioFileName = drawio.FileName,
            Drawio = drawio.Content,
            DrawioSha256 = Sha256(drawio.Content),
            Actor = actor,
            CreatedAt = now,
            UpdatedAt = now,
        };
        await plants.AddAsync(plant, ct);
        logger.LogInformation("Import {Id} of plant {Key} created by {Actor}: {Elements} elements.", plant.Id, key, actor, model.Elements.Count);
        return (await LoadAsync(plant, ct)).Summary();
    }

    public async Task<IReadOnlyList<PlantSummary>> ListAsync(CancellationToken ct)
    {
        var result = new List<PlantSummary>();
        foreach (var plant in await plants.GetAllAsync(ct))
            result.Add((await LoadAsync(plant, ct)).Summary());
        return result;
    }

    public async Task<PlantView> GetAsync(Guid id, CancellationToken ct) => await ViewAsync(await RequireAsync(id, ct), ct);

    public async Task<(string FileName, byte[] Content)> GetPdfAsync(Guid id, CancellationToken ct)
    {
        var plant = await RequireAsync(id, ct);
        if (!PdfCheck.IsPdf(plant.Pdf))
            throw new PlantException(422, "Die gespeicherte Datei ist kein PDF.");
        return (plant.PdfFileName, plant.Pdf);
    }

    public async Task<(string FileName, byte[] Content)> GetDiagramAsync(Guid id, bool corrected, CancellationToken ct)
    {
        var plant = await RequireAsync(id, ct);
        if (!corrected)
            return (plant.DrawioFileName, plant.Drawio);
        var ctx = await LoadAsync(plant, ct);
        var name = Path.GetFileNameWithoutExtension(plant.DrawioFileName) + ".corrected.drawio";
        return (name, DrawioProfile.ApplyOverrides(plant.Drawio, ctx.Model));
    }

    // ---------- review ----------

    public async Task<PlantView> PatchElementAsync(Guid id, string key, ElementOverride change, CancellationToken ct)
    {
        var plant = await RequireAsync(id, ct);
        var parsed = Interpret(plant, plant.Drawio);
        if (parsed.Element(key) is null)
            throw new PlantException(404, $"Element '{key}' gibt es im Diagramm nicht.");
        if (change.Status is { } status && !Enum.TryParse<ElementStatus>(status, true, out _))
            throw new PlantException(400, $"Unbekannter Status '{status}'.");
        foreach (var target in new[] { change.Observes, change.Actuates, change.Container })
            if (!string.IsNullOrEmpty(target) && parsed.Element(target) is null)
                throw new PlantException(400, $"Element '{target}' gibt es im Diagramm nicht.");

        var overrides = Overrides(plant);
        overrides[key] = overrides.TryGetValue(key, out var existing) ? existing.Merge(change) : change;
        plant.OverridesJson = JsonSerializer.Serialize(overrides, Json);
        Touch(plant);
        await plants.SaveAsync(ct);
        return await ViewAsync(plant, ct);
    }

    /// <summary>Drops the override of an element (back to the drawio).</summary>
    public async Task<PlantView> ResetElementAsync(Guid id, string key, CancellationToken ct)
    {
        var plant = await RequireAsync(id, ct);
        var overrides = Overrides(plant);
        if (overrides.Remove(key))
        {
            plant.OverridesJson = JsonSerializer.Serialize(overrides, Json);
            Touch(plant);
            await plants.SaveAsync(ct);
        }

        return await ViewAsync(plant, ct);
    }

    public async Task<PlantView> ReplaceDrawioAsync(Guid id, UploadedFile drawio, CancellationToken ct)
    {
        var plant = await RequireAsync(id, ct);
        var model = Interpret(plant, drawio.Content);
        if (model.ParseIssues.Any(i => i.Code == "drawio-invalid"))
            throw new PlantException(400, "Die drawio-Datei kann nicht gelesen werden.", model.ParseIssues);
        plant.Drawio = drawio.Content;
        plant.DrawioFileName = drawio.FileName;
        plant.DrawioSha256 = Sha256(drawio.Content);
        plant.Name = model.Plant?.Name ?? plant.Name;
        Touch(plant);
        await plants.SaveAsync(ct);
        return await ViewAsync(plant, ct);
    }

    /// <summary>Data point ids of the PDF that belong to no element of the plant (open items the user ignores).</summary>
    public async Task<PlantView> SetIgnoredDataPointsAsync(Guid id, IReadOnlyCollection<string>? ids, string? note, CancellationToken ct)
    {
        var plant = await RequireAsync(id, ct);
        var pdf = PdfInfoOf(plant);
        var inPdf = pdf.Tokens.Select(t => t.Id).ToHashSet(StringComparer.Ordinal);
        var list = (ids ?? []).Where(i => !string.IsNullOrWhiteSpace(i)).Select(i => i.Trim()).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList();
        foreach (var unknown in list.Where(i => !inPdf.Contains(i)))
            throw new PlantException(400, $"Datenpunkt {unknown} steht nicht im PDF.");
        plant.IgnoredDataPointsJson = JsonSerializer.Serialize(list, Json);
        plant.IgnoredNote = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
        Touch(plant);
        await plants.SaveAsync(ct);
        return await ViewAsync(plant, ct);
    }

    /// <summary>
    /// The location and with it the use case the plant is written to: the one given, else the plant's, else the only
    /// one assigned. A written plant keeps its use case.
    /// </summary>
    public async Task<PlantView> SetLocationAsync(Guid id, Guid? nodeId, Guid? useCaseId, CancellationToken ct)
    {
        var plant = await RequireAsync(id, ct);
        if (nodeId is null)
        {
            plant.LocationNodeId = null;
            plant.LocationClass = null;
            plant.LocationName = null;
        }
        else
        {
            var target = useCaseId ?? plant.UseCaseId ?? useCases.Single
                         ?? throw new PlantException(422, "Erst den Use Case wählen, in den die Anlage geschrieben wird.");
            if (plant.WrittenAt is not null && plant.UseCaseId is { } written && written != target)
                throw new PlantException(409, "Die Anlage ist schon in einen anderen Use Case geschrieben und bleibt dort. Für einen anderen Use Case den Import samt Graph entfernen und neu anlegen.");
            useCases.Require(target);
            var node = await projection.GetNodeAsync(target, nodeId.Value, ct)
                       ?? throw new PlantException(422, $"Knoten {nodeId} ist im Graphen des Use Case nicht bekannt.");
            if (!vocabulary.LocationClasses.Contains(node.ClassificationIdentifier))
                throw new PlantException(422, $"Eine Anlage kann nur an einem IFC-Gebäude, -Geschoss oder -Raum verortet werden, nicht an {NodeValues.LocalName(node.ClassificationIdentifier)}.");
            plant.UseCaseId = target;
            plant.LocationNodeId = node.Id;
            plant.LocationClass = node.ClassificationIdentifier;
            plant.LocationName = node.Name;
        }

        Touch(plant);
        await plants.SaveAsync(ct);
        return await ViewAsync(plant, ct);
    }

    // ---------- checks, plan, write ----------

    public async Task<ValidationView> ValidateAsync(Guid id, CancellationToken ct) =>
        Validate(await LoadAsync(await RequireAsync(id, ct), ct));

    private ValidationView Validate(PlantContext ctx)
    {
        var issues = ctx.Issues.ToList();
        if (ctx.Plan is null)
            return new ValidationView(false, issues, [], false, 0);
        issues.AddRange(ctx.Plan.Issues);
        var report = shacl.Validate(ctx.Plan);
        var ok = issues.All(i => i.Severity != IssueSeverity.Error) && report.Conforms;
        return new ValidationView(ok, issues, [.. report.Violations.Concat(report.Warnings).Select(ToView)], true, report.TripleCount);
    }

    public static ViolationView ToView(ShaclViolation v) => new(v.ElementKey, v.NodeId, v.FocusNode, v.NodeName, v.Shape, v.Path, v.Message,
        v.Severity switch { "Violation" => "error", "Warning" => "warning", _ => "info" }, v.Constraint);

    public async Task<PlanView> PlanAsync(Guid id, CancellationToken ct)
    {
        var plant = await RequireAsync(id, ct);
        var ctx = await LoadAsync(plant, ct);
        if (ctx.Plan is null)
            throw new PlantException(422, "Ohne Anlagen-Element (s2g_class=\"Plant\") gibt es keinen Anlagengraph.", ctx.Issues);
        var diff = GraphDiff.Plan(ctx.Plan, ctx.Written);
        var byId = ctx.Plan.Nodes.ToDictionary(n => n.Id);
        var events = diff.Changes.Select(e => ToView(e, byId, ctx.Written)).ToList();
        var touched = events.Where(e => e.Type.StartsWith("node.", StringComparison.Ordinal)).Select(e => e.NodeId).ToHashSet();
        return new PlanView(events, ctx.Plan.Nodes.Count(n => !touched.Contains(n.Id)), ctx.Plan.Nodes.Count, ctx.Plan.Relations.Count,
            diff.NodesCreated, diff.NodesChanged, diff.NodesDeleted, diff.RelationsCreated, diff.RelationsDeleted);
    }

    private static PlannedEventView ToView(GraphChange change, IReadOnlyDictionary<Guid, PlannedNode> plan, WrittenState? written)
    {
        string? KeyOf(Guid id) => plan.TryGetValue(id, out var n) ? n.ElementKey : written?.Nodes.GetValueOrDefault(id)?.ElementKey;
        if (change.NodeId is { } id)
            return new PlannedEventView(change.Type, KeyOf(id), id, change.ClassIri, plan.GetValueOrDefault(id)?.Name, null, null, null, change);
        var subject = change.Subject!.Value;
        return new PlannedEventView(change.Type, KeyOf(subject), null, null, null, subject, change.Predicate, change.Object, change);
    }

    public async Task<WriteResult> WriteAsync(Guid id, string? actor, CancellationToken ct)
    {
        var plant = await RequireAsync(id, ct);
        await using var writing = await LockKeyAsync(plant, ct);
        var ctx = await LoadAsync(plant, ct);
        var validation = Validate(ctx);
        if (!validation.Ok)
            throw new PlantException(422, "Die Anlage kann noch nicht geschrieben werden: Prüfungen nicht bestanden.",
                [.. validation.Issues.Where(i => i.Severity == IssueSeverity.Error)], [.. validation.Violations.Where(v => v.Severity == "error")]);
        var target = TargetOf(plant);
        var keyInUse = $"Die Anlage '{plant.PlantKey}' wurde schon aus einem anderen Import geschrieben; diesen Import aktualisieren (neues drawio) statt eines zweiten.";
        if (await plants.KeyInUseAsync(plant.PlantKey, plant.Id, ct))
            throw new PlantException(409, keyInUse);
        // The first write claims the key before sending (unique index), so two imports of one key cannot both send.
        var firstWrite = plant.WrittenAt is null;
        if (firstWrite && !await plants.ClaimKeyAsync(plant, clock.GetUtcNow(), ct))
            throw new PlantException(409, keyInUse);

        var diff = GraphDiff.Plan(ctx.Plan!, ctx.Written);
        var batchId = Guid.NewGuid().ToString();
        var events = GraphDiff.Snapshot(ctx.Plan!, target, PlantSource(plant.PlantKey), batchId, actor).ToList();
        try
        {
            await SendSnapshotAsync(target, events, PlantSource(plant.PlantKey), batchId, actor, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            plant.LastError = $"Senden fehlgeschlagen: {ex.Message}";
            if (firstWrite)
                plant.WrittenAt = null;
            Touch(plant);
            await plants.SaveAsync(ct);
            throw new PlantException(502, plant.LastError);
        }

        var now = clock.GetUtcNow();
        plant.WrittenJson = JsonSerializer.Serialize(WrittenState.From(ctx.Plan!), Json);
        plant.WrittenAt = now;
        plant.UpdatedAt = now;
        plant.LastEventCount = events.Count;
        plant.LastBatchId = batchId;
        plant.LastError = null;
        plant.Actor = actor ?? plant.Actor;
        await plants.SaveAsync(ct);
        await plants.ReplaceNodesAsync(plant.Id, [.. ctx.Plan!.Nodes.Select(n => new PlantNode
        {
            NodeId = n.Id, PlantId = plant.Id, ElementKey = n.ElementKey, Path = n.Path, ClassIri = n.ClassIri, Role = n.Role.ToString(),
        })], ct);

        logger.LogInformation("Plant {Key} written by {Actor} as batch {BatchId}: {Events} events ({Created} new, {Changed} changed, {Deleted} withdrawn nodes).",
            plant.PlantKey, actor, batchId, events.Count, diff.NodesCreated, diff.NodesChanged, diff.NodesDeleted);
        var touched = diff.Changes.Where(c => c.NodeId is not null).Select(c => c.NodeId!.Value).ToHashSet();
        return new WriteResult(diff.Unchanged ? "unchanged" : "sent", events.Count, ctx.Plan!.Nodes.Count(n => !touched.Contains(n.Id)),
            diff.NodesCreated, diff.NodesChanged, diff.NodesDeleted, diff.RelationsCreated, diff.RelationsDeleted, now);
    }

    public async Task<int> DeleteAsync(Guid id, bool fromGraph, string? actor, CancellationToken ct)
    {
        var plant = await RequireAsync(id, ct);
        await using var removing = await LockKeyAsync(plant, ct);
        var sent = 0;
        if (fromGraph && plant.WrittenAt is not null)
        {
            // An empty snapshot batch removes the source from the use case: the links, then the plant.
            if (plant.UseCaseId is { } written && useCases.Listed && !useCases.Contains(written))
                throw new PlantException(409, $"Die Anlage steht im Use Case {written}, der Schema2Graph nicht mehr zugewiesen ist. Aus dem Gebäudegraph lässt sie sich nur entfernen, solange er zugewiesen ist; ohne den Haken bei „Auch aus dem Gebäudegraph entfernen“ wird nur der Import entfernt.");
            var target = TargetOf(plant);
            await SendSnapshotAsync(target, [], BactwinSource(plant.PlantKey), Guid.NewGuid().ToString(), actor, ct);
            await SendSnapshotAsync(target, [], PlantSource(plant.PlantKey), Guid.NewGuid().ToString(), actor, ct);
            sent = 2;
        }

        await plants.DeleteAsync(id, ct);
        logger.LogInformation("Import {Id} ({Key}) removed by {Actor}; {Batches} empty batches sent.", id, plant.PlantKey, actor, sent);
        return sent;
    }

    // ---------- BACtwin (PBI 9910) ----------

    public async Task<BactwinView> GetBactwinAsync(Guid id, IReadOnlyCollection<BactwinPair>? pairs, CancellationToken ct)
    {
        var plant = await RequireAsync(id, ct);
        var (result, candidates) = await MatchAsync(plant, pairs, ct);
        var links = BactwinLinks(plant).ToHashSet();
        static BactwinCandidateView C(BactwinCandidate c) => new(c.NodeId, c.Name, c.Bas, c.Description);
        return new BactwinView(
            [.. result.Matched.SelectMany(m => m.PropertyIds.Select(p => new BactwinMatchedView(m.DataPointId, m.ElementKey, p, m.DataPoint.NodeId,
                m.DataPoint.Name ?? m.DataPoint.Bas, m.Manual, links.Contains(new WrittenRelation(m.DataPoint.NodeId, S2g.IsAbout, p)))))],
            [.. result.Unmatched.Where(u => u.Ambiguous.Count == 0).Select(u => new BactwinUnmatchedView(u.DataPointId, u.ElementKey, PropertyOf(result, u)))],
            [.. result.Unmatched.Where(u => u.Ambiguous.Count > 0).Select(u => new BactwinAmbiguousView(u.DataPointId, u.ElementKey, PropertyOf(result, u), [.. u.Ambiguous.Select(C)]))],
            [.. candidates.Select(C)]);
    }

    private static Guid? PropertyOf(BactwinMatchResult result, BactwinUnmatched u) => u.PropertyIds.FirstOrDefault() is { } p && p != Guid.Empty ? p : null;

    private async Task<(BactwinMatchResult Result, IReadOnlyList<BactwinCandidate> Candidates)> MatchAsync(PlantImport plant, IReadOnlyCollection<BactwinPair>? pairs, CancellationToken ct)
    {
        var ctx = await LoadAsync(plant, ct);
        if (plant.LocationNodeId is null)
            throw new PlantException(409, "Ohne Verortung gibt es keine BACtwin-Kandidaten: erst Gebäude/Geschoss/Raum wählen.");
        if (ctx.Plan is null)
            throw new PlantException(422, "Ohne Anlagen-Element gibt es keine Datenpunkte.", ctx.Issues);
        var useCaseId = plant.UseCaseId ?? throw new PlantException(409, "Ohne Use Case gibt es keine BACtwin-Kandidaten: den Ort neu wählen.");
        useCases.Require(useCaseId);
        var candidates = await buildings.GetBactwinCandidatesAsync(useCaseId, plant.LocationNodeId.Value, ct);
        var dataPoints = BactwinMatcher.DataPoints(ctx.Plan);
        // Links written before (manual pairs included) stay matched; pairs of this request win.
        var byProperty = dataPoints.SelectMany(d => d.PropertyIds.Select(p => (p, d.DataPointId))).GroupBy(x => x.p)
            .ToDictionary(g => g.Key, g => g.First().DataPointId);
        var manual = BactwinLinks(plant).Where(l => byProperty.ContainsKey(l.Object))
            .Select(l => new BactwinPair(byProperty[l.Object], l.Subject))
            .Concat(pairs ?? [])
            .GroupBy(p => p.DataPointId).ToDictionary(g => g.Key, g => g.Last().BactwinNodeId);
        return (BactwinMatcher.Match(dataPoints, candidates, manual), candidates);
    }

    /// <summary>
    /// Links every matched (and manually paired) data point; links no longer matched are left out of the
    /// snapshot batch and so withdrawn. Nothing of the BACtwin node is changed.
    /// </summary>
    public async Task<BactwinLinkResult> WriteBactwinAsync(Guid id, IReadOnlyCollection<BactwinPair>? pairs, string? actor, CancellationToken ct)
    {
        var plant = await RequireAsync(id, ct);
        await using var linking = await LockKeyAsync(plant, ct);
        var written = Written(plant) ?? throw new PlantException(409, "Die Anlage ist noch nicht geschrieben.");
        var target = TargetOf(plant);
        var (result, _) = await MatchAsync(plant, pairs, ct);

        var previous = BactwinLinks(plant);
        var desired = result.Matched
            .SelectMany(m => m.PropertyIds.Where(written.Nodes.ContainsKey).Select(p => new WrittenRelation(m.DataPoint.NodeId, S2g.IsAbout, p)))
            .Distinct().ToList();
        var added = desired.Except(previous).ToList();
        var batchId = Guid.NewGuid().ToString();
        var events = GraphDiff.Snapshot(desired, target, BactwinSource(plant.PlantKey), batchId, actor).ToList();

        await SendSnapshotAsync(target, events, BactwinSource(plant.PlantKey), batchId, actor, ct);
        plant.BactwinLinksJson = JsonSerializer.Serialize(desired, Json);
        plant.BactwinBatchId = batchId;
        plant.UpdatedAt = clock.GetUtcNow();
        await plants.SaveAsync(ct);
        return new BactwinLinkResult(added.Count, desired.Count - added.Count, events.Count);
    }

    // ---------- node viewer ----------

    public async Task<IReadOnlyList<ViewerElement>> GetViewerPlantAsync(Guid id, CancellationToken ct)
    {
        var plant = await RequireAsync(id, ct);
        var ctx = await LoadAsync(plant, ct);
        var nodesByKey = ctx.Plan?.Nodes.Where(n => n.Role == NodeRole.Element).ToLookup(n => n.ElementKey)
                         ?? Enumerable.Empty<PlannedNode>().ToLookup(n => n.ElementKey);
        return [.. ctx.Model.Elements.Select(e => new ViewerElement(e.Key, e.CellId, nodesByKey[e.Key].FirstOrDefault()?.Id,
            [.. nodesByKey[e.Key].Select(n => n.Id)], e.Name, e.Classes, e.Status.ToString().ToLowerInvariant(),
            ModelChecks.KindOf(e, ontology).ToString(), e.Pdf, Boxes(e), e.Bounds, e.DataPoints, nodesByKey[e.Key].FirstOrDefault()?.ClassIri))];
    }

    public async Task<ViewerNodeView> GetViewerNodeAsync(Guid nodeId, CancellationToken ct)
    {
        var node = await plants.GetNodeAsync(nodeId, ct) ?? throw new PlantException(404, $"Knoten {nodeId} gehört zu keiner Anlage von Schema2Graph.");
        var plant = await RequireAsync(node.PlantId, ct);
        var ctx = await LoadAsync(plant, ct);
        var isDocument = node.Role == nameof(NodeRole.Document);
        var element = isDocument ? null : ctx.Model.Element(node.ElementKey);
        var neighbours = element is null ? [] : ctx.Model.Relations
            .Where(r => r.From == element.Key || r.To == element.Key)
            .Select(r => r.From == element.Key ? r.To : r.From).Distinct().ToList();
        var name = ctx.Plan?.Node(nodeId)?.Name ?? element?.Name;
        return new ViewerNodeView(nodeId, plant.Id, plant.PlantKey, plant.Name, element?.Key, element?.CellId, element?.Pdf,
            element is null ? [] : Boxes(element), element?.Bounds, S2g.DocumentId(plant.PlantKey), S2g.DiagramId(plant.PlantKey), neighbours,
            node.ClassIri, node.Role, name, element is null ? null : ModelChecks.KindOf(element, ontology).ToString(), PdfUrl(plant.Id), DiagramUrl(plant.Id));
    }

    private static List<DataPointBox> Boxes(PlantElement e) => [.. e.PdfDataPoints.Select(p => new DataPointBox(p.Key, p.Value))];

    // ---------- internals ----------

    private sealed class PlantContext
    {
        public required PlantImport Plant { get; init; }

        public required PlantModel Model { get; init; }

        public required PdfInfo Pdf { get; init; }

        public required Dictionary<string, ElementOverride> Overrides { get; init; }

        public required List<Issue> Issues { get; init; }

        public PlannedGraph? Plan { get; init; }

        public WrittenState? Written { get; init; }

        public bool Pending { get; set; }

        /// <summary>Blocking findings except those of the location and its use case (a step of its own).</summary>
        public int OpenItems => Issues.Count(i => i.Severity == IssueSeverity.Error && i.Code is not ("location-missing" or "usecase-missing" or "usecase-not-assigned"));

        public string Status { get; set; } = "draft";

        public PlantSummary Summary() => new(
            Plant.Id, Plant.PlantKey, Plant.Name, Status, Plant.PdfFileName, Plant.DrawioFileName,
            Model.Elements.Count, Model.DataPointIds.Count(),
            OpenItems, Issues.Count(i => i.Severity == IssueSeverity.Error && i.Code != "location-missing" ? false : i.Severity == IssueSeverity.Warning),
            Plant.LocationNodeId, Plant.LocationName, Plant.CreatedAt, Plant.UpdatedAt, Plant.WrittenAt);
    }

    private async Task<PlantContext> LoadAsync(PlantImport plant, CancellationToken ct)
    {
        var pdf = PdfInfoOf(plant);
        var parsed = PlantModelBuilder.Build(plant.Drawio, pdf, mapping, ontology, PlantModelBuilder.PlantName(pdf, plant.PlantKey));
        var overrides = Overrides(plant);
        var model = parsed.WithOverrides(overrides);
        var issues = ModelChecks.Check(model, ontology);
        issues.AddRange(PdfCheck.Check(pdf, model, Ignored(plant)));
        if (plant.LocationNodeId is null)
            issues.Add(new Issue("location-missing", IssueSeverity.Error, null, "Die Anlage ist noch nicht verortet (Gebäude, Geschoss oder Raum wählen)."));
        else if (plant.UseCaseId is null)
            issues.Add(new Issue("usecase-missing", IssueSeverity.Error, null, "Für die Anlage ist kein Use Case gewählt: den Ort neu wählen."));
        else if (useCases.Listed && !useCases.Contains(plant.UseCaseId.Value))
            issues.Add(new Issue("usecase-not-assigned", IssueSeverity.Error, null,
                "Der Use Case der Anlage ist Schema2Graph nicht zugewiesen; die Zuordnung legt die Administration in PlatformConfig fest."));

        PlannedGraph? plan = null;
        if (model.Plant is not null && !model.ParseIssues.Any(i => i.Code is "drawio-invalid" or "plant-count"))
        {
            plan = _planner.Plan(model, new PlanContext
            {
                PlantKey = plant.PlantKey,
                Location = plant.LocationNodeId is { } loc ? new ExternalNode(loc, plant.LocationClass ?? vocabulary.IfcBuildingClass) : null,
                Pdf = pdf,
                PdfFileName = plant.PdfFileName,
                DrawioFileName = plant.DrawioFileName,
                DrawioSha256 = plant.DrawioSha256,
                PdfUrl = PdfUrl(plant.Id),
                DrawioUrl = DiagramUrl(plant.Id),
            });
        }

        var written = Written(plant);
        var ctx = new PlantContext { Plant = plant, Model = model, Pdf = pdf, Overrides = overrides, Issues = issues, Plan = plan, Written = written };
        ctx.Pending = plan is not null && !GraphDiff.Plan(plan, written).Unchanged;
        ctx.Status = plant.LastError is not null ? "failed"
            : written is not null && !ctx.Pending ? "written"
            : issues.Any(i => i.Severity == IssueSeverity.Error) || plan is null ? "draft"
            : "ready";
        await Task.CompletedTask;
        return ctx;
    }

    private async Task<PlantView> ViewAsync(PlantImport plant, CancellationToken ct)
    {
        var ctx = await LoadAsync(plant, ct);
        var nodesByKey = ctx.Plan?.Nodes.Where(n => n.Role == NodeRole.Element).ToLookup(n => n.ElementKey)
                         ?? Enumerable.Empty<PlannedNode>().ToLookup(n => n.ElementKey);
        var issuesByKey = ctx.Issues.Where(i => i.ElementKey is not null).ToLookup(i => i.ElementKey!);

        var elements = ctx.Model.Elements.Select(e => new ElementView(
            e.Key, e.CellId, ModelChecks.KindOf(e, ontology).ToString(), e.Classes, e.Name, e.DataPoints, e.Signals,
            e.Status.ToString().ToLowerInvariant(), e.Note, e.Container, e.Quantities, e.Pdf, Boxes(e), e.Bounds,
            nodesByKey[e.Key].FirstOrDefault()?.Id, [.. nodesByKey[e.Key].Select(n => n.Id)],
            OverriddenFields(ctx.Overrides.GetValueOrDefault(e.Key)),
            ctx.Model.Relations.FirstOrDefault(r => r.Rel == "observes" && r.From == e.Key)?.To,
            ctx.Model.Relations.FirstOrDefault(r => r.Rel == "actuates" && r.From == e.Key)?.To,
            [.. issuesByKey[e.Key].Select(i => i.Code).Distinct()], e.LabelCellId, e.Rule, nodesByKey[e.Key].FirstOrDefault()?.ClassIri)).ToList();

        var confirmed = 0;
        var useCaseId = plant.UseCaseId;
        if (ctx.Written is not null && useCaseId is { } readFrom)
            confirmed = (await projection.GetNodesAsync(readFrom, ctx.Written.Nodes.Keys, ct)).Count;
        var applied = plant.LastBatchId is { } lastBatch && useCaseId is { } listed && useCases.Contains(listed)
            ? await graph.Batches.FirstOrDefaultAsync(b => b.UseCaseId == useCaseId && b.BatchId == lastBatch, ct)
            : null;

        var summary = ctx.Summary();
        var kind = plant.LocationClass is null ? null : NodeValues.LocalName(plant.LocationClass);
        LocationView? location = plant.LocationNodeId is { } locId ? new LocationView(locId, plant.LocationName, plant.LocationClass, kind) : null;
        var inPdf = PdfCheck.DataPointIds(ctx.Pdf, ctx.Model);
        var inPdfSet = inPdf.ToHashSet(StringComparer.Ordinal);
        var inModel = ctx.Model.DataPointIds.ToHashSet(StringComparer.Ordinal);
        var pdf = new PdfCheckView(ctx.Pdf.HasVectorText, ctx.Pdf.PageCount, inPdf,
            [.. inModel.Where(d => !inPdfSet.Contains(d)).Order(StringComparer.Ordinal)], [.. inPdf.Where(d => !inModel.Contains(d))],
            ctx.Pdf.PageWidth, ctx.Pdf.PageHeight, ctx.Pdf.Title, ctx.Pdf.PlanDate, ctx.Pdf.Author, ctx.Pdf.PlantName);

        var nodeCount = ctx.Written?.Nodes.Count ?? 0;
        var writeStatus = plant.LastError is not null ? "failed"
            : ctx.Written is null ? "none"
            : applied is not null ? "confirmed" : "pending";
        var write = new WriteStateView(writeStatus, plant.WrittenAt, applied?.UpdatedAt, plant.LastEventCount,
            Math.Max(0, nodeCount - confirmed), applied?.Conflicts ?? 0, nodeCount, ctx.Written?.Relations.Count ?? 0, confirmed, ctx.Pending,
            BactwinLinks(plant).Count, plant.LastError, plant.LastBatchId);

        return new PlantView(summary.Id, summary.PlantKey, summary.Name, summary.Status, summary.PdfFileName, summary.DrawioFileName,
            summary.ElementCount, summary.DataPointCount, summary.OpenItemCount, summary.WarningCount, summary.LocationNodeId, summary.LocationName,
            summary.CreatedAt, summary.UpdatedAt, summary.WrittenAt,
            ctx.Model.Profile, ctx.Model.PageName, elements, ctx.Model.Relations, ctx.Issues, ctx.Overrides,
            location, pdf, write, S2g.DocumentId(plant.PlantKey), S2g.DiagramId(plant.PlantKey),
            Ignored(plant), plant.IgnoredNote, plant.UseCaseId);
    }

    private static List<string> OverriddenFields(ElementOverride? o)
    {
        if (o is null)
            return [];
        var fields = new List<string>();
        if (o.Classes is not null) fields.Add("classes");
        if (o.Name is not null) fields.Add("name");
        if (o.DataPoints is not null) fields.Add("dataPoints");
        if (o.Signals is not null) fields.Add("signals");
        if (o.Status is not null) fields.Add("status");
        if (o.Container is not null) fields.Add("container");
        if (o.Observes is not null) fields.Add("observes");
        if (o.Actuates is not null) fields.Add("actuates");
        if (o.Pdf is not null) fields.Add("pdf");
        return fields;
    }

    /// <summary>The source of a plant's nodes and relations.</summary>
    public static string PlantSource(string plantKey) => $"plant-{plantKey}";

    /// <summary>The source of a plant's BACtwin links.</summary>
    public static string BactwinSource(string plantKey) => $"plant-{plantKey}-bactwin";

    /// <summary>The use case a write of the plant goes to; refused when the app may not write to it.</summary>
    private Guid TargetOf(PlantImport plant)
    {
        var target = plant.UseCaseId ?? throw new PlantException(422, "Für die Anlage ist kein Use Case gewählt: den Ort neu wählen.");
        useCases.Require(target);
        return target;
    }

    private Task SendSnapshotAsync(Guid useCaseId, IReadOnlyList<InboxEvent> events, string source, string batchId, string? actor, CancellationToken ct) =>
        inbox.SendAsync(events, new BatchCompleted
        {
            UseCaseId = useCaseId, Source = source, BatchId = batchId, Actor = actor, Mode = BatchMode.Snapshot,
        }, ct);

    private async Task<PlantImport> RequireAsync(Guid id, CancellationToken ct) =>
        await plants.GetAsync(id, ct) ?? throw new PlantException(404, $"Import {id} gibt es nicht.");

    /// <summary>
    /// The write lock of the plant key: one write, removal or BACtwin link of a plant at a time, across its imports
    /// (the key names the plant's sources in the graph) and across instances. The import is read again under the
    /// lock, so what another request wrote meanwhile counts (a second import of a written key gets its 409).
    /// </summary>
    private async Task<IAsyncDisposable> LockKeyAsync(PlantImport plant, CancellationToken ct)
    {
        var held = await plants.TryLockKeyAsync(plant.PlantKey, ct)
                   ?? throw new PlantException(409, $"Die Anlage '{plant.PlantKey}' wird gerade geschrieben oder entfernt; bitte gleich noch einmal versuchen.");
        if (await plants.ReloadAsync(plant, ct))
            return held;
        await held.DisposeAsync();
        throw new PlantException(404, $"Import {plant.Id} gibt es nicht.");
    }

    private PlantModel Interpret(PlantImport plant, byte[] drawio)
    {
        var pdf = PdfInfoOf(plant);
        return PlantModelBuilder.Build(drawio, pdf, mapping, ontology, PlantModelBuilder.PlantName(pdf, plant.PlantKey));
    }

    private static PdfInfo PdfInfoOf(PlantImport plant) => JsonSerializer.Deserialize<PdfInfo>(plant.PdfInfoJson, Json) ?? new PdfInfo();

    private static List<string> Ignored(PlantImport plant) =>
        JsonSerializer.Deserialize<List<string>>(plant.IgnoredDataPointsJson, Json) ?? [];

    private static Dictionary<string, ElementOverride> Overrides(PlantImport plant) =>
        JsonSerializer.Deserialize<Dictionary<string, ElementOverride>>(plant.OverridesJson, Json) ?? new Dictionary<string, ElementOverride>();

    private static WrittenState? Written(PlantImport plant) =>
        plant.WrittenJson is null ? null : JsonSerializer.Deserialize<WrittenState>(plant.WrittenJson, Json);

    private static List<WrittenRelation> BactwinLinks(PlantImport plant) =>
        JsonSerializer.Deserialize<List<WrittenRelation>>(plant.BactwinLinksJson, Json) ?? [];

    private void Touch(PlantImport plant)
    {
        plant.UpdatedAt = clock.GetUtcNow();
        plant.LastError = null;
    }

    public static string PdfUrl(Guid id) => $"/api/plants/{id}/pdf";

    public static string DiagramUrl(Guid id) => $"/api/plants/{id}/diagram";

    private static string Sha256(byte[] content) => Convert.ToHexStringLower(SHA256.HashData(content));
}

/// <summary>
/// SHACL validation takes seconds: the result is kept per plant graph (hash of its RDF), so "validate" followed by
/// "write" validates once.
/// </summary>
public sealed class ShaclCache(S223Ontology ontology)
{
    private const int Capacity = 32;
    private readonly ShaclValidator _validator = new(ontology);
    private readonly ConcurrentDictionary<string, (ShaclReport Report, DateTimeOffset At)> _cache = new();

    public ShaclReport Validate(PlannedGraph plan)
    {
        var key = Fingerprint(plan);
        if (_cache.TryGetValue(key, out var hit))
            return hit.Report;
        var report = _validator.Validate(plan);
        if (_cache.Count >= Capacity)
            foreach (var old in _cache.OrderBy(e => e.Value.At).Take(_cache.Count - Capacity + 1).ToList())
                _cache.TryRemove(old.Key, out _);
        _cache[key] = (report, DateTimeOffset.UtcNow);
        return report;
    }

    /// <summary>Order-independent hash of what the validation sees (classes, IRI values, relations).</summary>
    public static string Fingerprint(PlannedGraph plan)
    {
        var lines = plan.Nodes.Select(n => $"{n.Id} {n.ClassIri} {string.Join(',', n.Properties.Where(p => !p.Key.EndsWith("/Name", StringComparison.Ordinal)).OrderBy(p => p.Key, StringComparer.Ordinal).Select(p => p.Key + "=" + p.Value))}")
            .Concat(plan.Relations.Select(r => $"{r.Subject} {r.Predicate} {r.Object}"))
            .Order(StringComparer.Ordinal);
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join('\n', lines))));
    }
}
