// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

using System.Security.Claims;
using FastEndpoints;
using Gaeco.Schema2Graph.Api.Services;
using Gaeco.Schema2Graph.Domain.Schema2Graph;

namespace Gaeco.Schema2Graph.Api.Endpoints;

internal static class Http
{
    public static string? Actor(ClaimsPrincipal user) =>
        user.FindFirst("preferred_username")?.Value ?? user.FindFirst(ClaimTypes.NameIdentifier)?.Value ?? user.FindFirst("sub")?.Value;

    /// <summary>
    /// ProblemDetails-like body with <c>issues</c> and <c>violations</c> at the top level (a blocked write answers
    /// 422 <c>{issues, violations}</c>), serialized like every other response (camelCase, enums lower case).
    /// </summary>
    public static IResult Problem(PlantException ex) =>
        Results.Json(new
        {
            type = "https://tools.ietf.org/html/rfc9110",
            title = ex.StatusCode switch { 400 => "Bad Request", 404 => "Not Found", 409 => "Conflict", 413 => "Content Too Large", 422 => "Unprocessable Entity", _ => "Error" },
            status = ex.StatusCode,
            detail = ex.Message,
            issues = ex.Issues,
            violations = ex.Violations,
        }, PlantJson.Options, "application/problem+json", ex.StatusCode);

    public static async Task<UploadedFile?> ReadAsync(IFormFile? file, int maxBytes, CancellationToken ct)
    {
        if (file is null || file.Length == 0)
            return null;
        if (file.Length > maxBytes)
            throw new PlantException(413, $"Die Datei '{Path.GetFileName(file.FileName)}' ist größer als {maxBytes / (1024 * 1024)} MB.");
        using var stream = new MemoryStream();
        await file.CopyToAsync(stream, ct);
        return new UploadedFile(Path.GetFileName(file.FileName), stream.ToArray());
    }

    /// <summary>
    /// An uploaded file as download of its fixed type (<c>Content-Disposition: attachment</c>), sandboxed should a
    /// browser open it anyway: a drawio or PDF never runs as a page in the API's origin (<c>nosniff</c>: Program).
    /// </summary>
    public static IResult File(IEndpoint endpoint, byte[] content, string contentType, string fileName)
    {
        endpoint.HttpContext.Response.Headers.ContentSecurityPolicy = "default-src 'none'; sandbox";
        return Results.File(content, contentType, fileName);
    }

    /// <summary>False, answered with 409, when the use case is not assigned to the app.</summary>
    public static async Task<bool> AssignedAsync(IEndpoint endpoint, AssignedUseCases useCases, Guid useCaseId)
    {
        try
        {
            useCases.Require(useCaseId);
            return true;
        }
        catch (PlantException ex)
        {
            await Problem(ex).ExecuteAsync(endpoint.HttpContext);
            return false;
        }
    }

    /// <summary>Runs the call and maps a <see cref="PlantException"/> to ProblemDetails.</summary>
    public static async Task Run<TResult>(IEndpoint endpoint, Func<Task<TResult>> call, CancellationToken ct) where TResult : notnull
    {
        try
        {
            var result = await call();
            await endpoint.HttpContext.Response.WriteAsJsonAsync(result, PlantJson.Options, ct);
        }
        catch (PlantException ex)
        {
            await Problem(ex).ExecuteAsync(endpoint.HttpContext);
        }
    }
}

/// <summary>JSON for the responses written directly (enums as strings, camelCase).</summary>
internal static class PlantJson
{
    public static readonly System.Text.Json.JsonSerializerOptions Options = Create();

    private static System.Text.Json.JsonSerializerOptions Create()
    {
        var o = new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web);
        o.Converters.Add(new System.Text.Json.Serialization.JsonStringEnumConverter(System.Text.Json.JsonNamingPolicy.CamelCase));
        return o;
    }
}

public sealed class PlantIdRequest
{
    public Guid Id { get; set; }
}

public sealed class CreatePlantRequest
{
    public IFormFile? Pdf { get; set; }

    public IFormFile? Drawio { get; set; }

    public string? PlantKey { get; set; }
}

/// <summary>POST /api/plants (multipart pdf, drawio, plantKey?) - parse + PDF check, creates an import.</summary>
public sealed class CreatePlantEndpoint(PlantService service) : Endpoint<CreatePlantRequest>
{
    public override void Configure()
    {
        Post("plants");
        AllowFileUploads();
        Summary(s => s.Summary = "Upload the schematic PDF (original source) and the drawio (profile s2g/1): parse, PDF check, new import.");
    }

    public override async Task HandleAsync(CreatePlantRequest req, CancellationToken ct) =>
        await Http.Run(this, async () =>
        {
            var pdf = await Http.ReadAsync(req.Pdf, PdfCheck.MaxBytes, ct) ?? throw new PlantException(400, "Die PDF-Datei (Feld 'pdf') fehlt.");
            var drawio = await Http.ReadAsync(req.Drawio, DrawioProfile.MaxBytes, ct) ?? throw new PlantException(400, "Die drawio-Datei (Feld 'drawio') fehlt.");
            return await service.CreateAsync(pdf, drawio, req.PlantKey, Http.Actor(User), ct);
        }, ct);
}

/// <summary>GET /api/plants - imports with status.</summary>
public sealed class ListPlantsEndpoint(PlantService service) : EndpointWithoutRequest
{
    public override void Configure()
    {
        Get("plants");
        Summary(s => s.Summary = "Imports with status (draft, ready, written, failed).");
    }

    public override async Task HandleAsync(CancellationToken ct) => await Http.Run(this, () => service.ListAsync(ct), ct);
}

/// <summary>GET /api/plants/{id} - the model with issues, overrides, location and write state.</summary>
public sealed class GetPlantEndpoint(PlantService service) : Endpoint<PlantIdRequest>
{
    public override void Configure()
    {
        Get("plants/{id}");
        Summary(s => s.Summary = "PlantModel: elements, relations, issues, location, overrides, write state.");
    }

    public override async Task HandleAsync(PlantIdRequest req, CancellationToken ct) => await Http.Run(this, () => service.GetAsync(req.Id, ct), ct);
}

/// <summary>
/// PATCH /api/plants/{id}/elements/{key} - review override. Body: only the changed fields of
/// <c>{classes, name, dataPoints, signals, status, container, observes, actuates}</c>; <c>null</c> clears a field
/// (container/observes/actuates: back to the plant / relation removed; lists: empty); <c>{"reset": true}</c> drops the override.
/// The body is read raw because a bound DTO cannot tell "null" from "not sent".
/// </summary>
public sealed class PatchElementEndpoint(PlantService service) : EndpointWithoutRequest
{
    public override void Configure()
    {
        Patch("plants/{id}/elements/{key}");
        Summary(s => s.Summary = "Override classes, name, dataPoints, signals, status, container, observes, actuates, pdf {page,x,y,w,h} of an element (null clears); reset=true drops the override.");
    }

    public override async Task HandleAsync(CancellationToken ct) =>
        await Http.Run(this, async () =>
        {
            var id = Route<Guid>("id");
            var key = Route<string>("key") ?? string.Empty;
            System.Text.Json.JsonElement body;
            try
            {
                using var doc = await System.Text.Json.JsonDocument.ParseAsync(HttpContext.Request.Body, cancellationToken: ct);
                body = doc.RootElement.Clone();
            }
            catch (System.Text.Json.JsonException ex)
            {
                throw new PlantException(400, $"Ungültiges JSON: {ex.Message}");
            }

            if (body.ValueKind != System.Text.Json.JsonValueKind.Object)
                throw new PlantException(400, "Erwartet ein JSON-Objekt.");
            if (body.TryGetProperty("reset", out var reset) && reset.ValueKind == System.Text.Json.JsonValueKind.True)
                return await service.ResetElementAsync(id, key, ct);
            ElementOverride change;
            try
            {
                change = OverrideFrom(body);
            }
            catch (Exception ex) when (ex is InvalidOperationException or KeyNotFoundException or FormatException)
            {
                throw new PlantException(400, "Ein Feld hat den falschen Typ: Listen als Array von Texten, pdf als {page, x, y, w, h} mit Zahlen.");
            }

            return await service.PatchElementAsync(id, key, change, ct);
        }, ct);

    internal static ElementOverride OverrideFrom(System.Text.Json.JsonElement body)
    {
        bool Has(string name, out System.Text.Json.JsonElement value) => body.TryGetProperty(name, out value);
        static bool IsNull(System.Text.Json.JsonElement v) => v.ValueKind == System.Text.Json.JsonValueKind.Null;
        List<string>? List(string name) => !Has(name, out var v) ? null : IsNull(v) ? [] : [.. v.EnumerateArray().Select(x => x.GetString() ?? string.Empty)];
        string? Text(string name, string cleared) => !Has(name, out var v) ? null : IsNull(v) ? cleared : v.GetString();
        return new ElementOverride
        {
            Classes = List("classes"),
            Name = Text("name", string.Empty) is { Length: > 0 } n ? n : null,
            DataPoints = List("dataPoints"),
            Signals = List("signals"),
            Status = Text("status", "ok"),
            Container = Text("container", string.Empty),
            Observes = Text("observes", string.Empty),
            Actuates = Text("actuates", string.Empty),
            Pdf = Has("pdf", out var pdf) && pdf.ValueKind == System.Text.Json.JsonValueKind.Object
                ? new PdfBox(
                    pdf.TryGetProperty("page", out var pg) && pg.TryGetInt32(out var page) ? page : 1,
                    pdf.GetProperty("x").GetDouble(), pdf.GetProperty("y").GetDouble(), pdf.GetProperty("w").GetDouble(), pdf.GetProperty("h").GetDouble())
                : null,
            ClearPdf = Has("pdf", out var cleared) && IsNull(cleared),
        };
    }
}

public sealed class ReplaceDrawioRequest
{
    public Guid Id { get; set; }

    public IFormFile? Drawio { get; set; }
}

/// <summary>PUT /api/plants/{id}/drawio - replace the drawio, overrides kept by key.</summary>
public sealed class ReplaceDrawioEndpoint(PlantService service) : Endpoint<ReplaceDrawioRequest>
{
    public override void Configure()
    {
        Put("plants/{id}/drawio");
        AllowFileUploads();
        Summary(s => s.Summary = "Replace the drawio (re-parse; overrides are kept by element key).");
    }

    public override async Task HandleAsync(ReplaceDrawioRequest req, CancellationToken ct) =>
        await Http.Run(this, async () =>
        {
            var drawio = await Http.ReadAsync(req.Drawio, DrawioProfile.MaxBytes, ct) ?? throw new PlantException(400, "Die drawio-Datei (Feld 'drawio') fehlt.");
            return await service.ReplaceDrawioAsync(req.Id, drawio, ct);
        }, ct);
}

public sealed class SetLocationRequest
{
    public Guid Id { get; set; }

    /// <summary>IFC building, storey or space; null removes the location.</summary>
    public Guid? NodeId { get; set; }

    /// <summary>The use case the node is in and the plant is written to; empty: the plant's, else the only one assigned.</summary>
    public Guid? UseCaseId { get; set; }
}

/// <summary>PUT /api/plants/{id}/location - {nodeId, useCaseId}.</summary>
public sealed class SetLocationEndpoint(PlantService service) : Endpoint<SetLocationRequest>
{
    public override void Configure()
    {
        Put("plants/{id}/location");
        Summary(s => s.Summary = "Location of the plant: an IfcBuilding, IfcBuildingStorey or IfcSpace in the graph of an assigned use case, which becomes the plant's target.");
    }

    public override async Task HandleAsync(SetLocationRequest req, CancellationToken ct) =>
        await Http.Run(this, () => service.SetLocationAsync(req.Id, req.NodeId, req.UseCaseId, ct), ct);
}

public sealed class IgnoredDataPointsRequest
{
    public Guid Id { get; set; }

    /// <summary>Data point ids of the PDF that belong to no element of the plant.</summary>
    public List<string>? Ids { get; set; }

    public string? Note { get; set; }
}

/// <summary>PUT /api/plants/{id}/ignored-data-points - {ids, note}.</summary>
public sealed class IgnoredDataPointsEndpoint(PlantService service) : Endpoint<IgnoredDataPointsRequest>
{
    public override void Configure()
    {
        Put("plants/{id}/ignored-data-points");
        Summary(s => s.Summary = "Data point ids of the PDF that are not part of the plant (resolves their open items); replaces the list.");
    }

    public override async Task HandleAsync(IgnoredDataPointsRequest req, CancellationToken ct) =>
        await Http.Run(this, () => service.SetIgnoredDataPointsAsync(req.Id, req.Ids, req.Note, ct), ct);
}

/// <summary>GET /api/mapping - the mapping schematic → 223P (ontology/schema-mapping.json).</summary>
public sealed class GetMappingEndpoint(SchematicMapping mapping) : EndpointWithoutRequest
{
    public override void Configure()
    {
        Get("mapping");
        Summary(s => s.Summary = "The mapping schematic → 223P the service interprets the drawio with (ontology/schema-mapping.json) plus libraryStyles: library cell id → style of the symbol.");
    }

    public override async Task HandleAsync(CancellationToken ct)
    {
        var json = System.Text.Json.Nodes.JsonNode.Parse(mapping.Json, documentOptions: new System.Text.Json.JsonDocumentOptions { CommentHandling = System.Text.Json.JsonCommentHandling.Skip })!.AsObject();
        var styles = new System.Text.Json.Nodes.JsonObject();
        foreach (var (id, style) in mapping.LibraryStyles)
            styles[id] = style;
        json["libraryStyles"] = styles;
        HttpContext.Response.ContentType = "application/json; charset=utf-8";
        await HttpContext.Response.WriteAsync(json.ToJsonString(), ct);
    }
}

/// <summary>GET /api/plants/{id}/pdf - the original PDF.</summary>
public sealed class GetPdfEndpoint(PlantService service) : Endpoint<PlantIdRequest>
{
    public override void Configure()
    {
        Get("plants/{id}/pdf");
        Summary(s => s.Summary = "The original schematic PDF.");
    }

    public override async Task HandleAsync(PlantIdRequest req, CancellationToken ct)
    {
        try
        {
            var (name, content) = await service.GetPdfAsync(req.Id, ct);
            await Send.ResultAsync(Http.File(this, content, "application/pdf", name));
        }
        catch (PlantException ex)
        {
            await Send.ResultAsync(Http.Problem(ex));
        }
    }
}

public sealed class GetDiagramRequest
{
    public Guid Id { get; set; }

    [QueryParam]
    public bool? Corrected { get; set; }
}

/// <summary>GET /api/plants/{id}/diagram?corrected= - the drawio as uploaded or with the overrides applied.</summary>
public sealed class GetDiagramEndpoint(PlantService service) : Endpoint<GetDiagramRequest>
{
    public override void Configure()
    {
        Get("plants/{id}/diagram");
        Summary(s => s.Summary = "The drawio as uploaded, or with the review overrides written into the s2g attributes (corrected=true).");
    }

    public override async Task HandleAsync(GetDiagramRequest req, CancellationToken ct)
    {
        try
        {
            var (name, content) = await service.GetDiagramAsync(req.Id, req.Corrected ?? false, ct);
            await Send.ResultAsync(Http.File(this, content, "application/vnd.jgraph.mxfile", name));
        }
        catch (PlantException ex)
        {
            await Send.ResultAsync(Http.Problem(ex));
        }
    }
}

/// <summary>POST /api/plants/{id}/validate - all checks incl. SHACL.</summary>
public sealed class ValidatePlantEndpoint(PlantService service) : Endpoint<PlantIdRequest>
{
    public override void Configure()
    {
        Post("plants/{id}/validate");
        Summary(s => s.Summary = "Profile, PDF, review and location checks plus SHACL validation of the plant graph against the pinned 223P.");
    }

    public override async Task HandleAsync(PlantIdRequest req, CancellationToken ct) => await Http.Run(this, () => service.ValidateAsync(req.Id, ct), ct);
}

/// <summary>GET /api/plants/{id}/plan - planned changes (dry run).</summary>
public sealed class PlanPlantEndpoint(PlantService service) : Endpoint<PlantIdRequest>
{
    public override void Configure()
    {
        Get("plants/{id}/plan");
        Summary(s => s.Summary = "What a write would change now, against the last write of the plant.");
    }

    public override async Task HandleAsync(PlantIdRequest req, CancellationToken ct) => await Http.Run(this, () => service.PlanAsync(req.Id, ct), ct);
}

/// <summary>POST /api/plants/{id}/write - checks + send; 422 with issues if blocked.</summary>
public sealed class WritePlantEndpoint(PlantService service) : Endpoint<PlantIdRequest>
{
    public override void Configure()
    {
        Post("plants/{id}/write");
        Summary(s => s.Summary = "Run every check and send the plant as one snapshot batch into the inbox ekkodale.gaeco.graph.inbox.app-schema2graph; 422 with issues/violations when blocked.");
    }

    public override async Task HandleAsync(PlantIdRequest req, CancellationToken ct) =>
        await Http.Run(this, () => service.WriteAsync(req.Id, Http.Actor(User), ct), ct);
}

public sealed class DeletePlantRequest
{
    public Guid Id { get; set; }

    [QueryParam]
    public bool? Graph { get; set; }
}

/// <summary>DELETE /api/plants/{id}?graph=true - remove the import (and the written plant).</summary>
public sealed class DeletePlantEndpoint(PlantService service) : Endpoint<DeletePlantRequest>
{
    public override void Configure()
    {
        Delete("plants/{id}");
        Summary(s => s.Summary = "Remove the import; graph=true also withdraws the written plant and its BACtwin links (empty snapshot batches of both sources).");
    }

    public override async Task HandleAsync(DeletePlantRequest req, CancellationToken ct) =>
        await Http.Run(this, async () => new { removed = true, events = await service.DeleteAsync(req.Id, req.Graph ?? false, Http.Actor(User), ct) }, ct);
}

public sealed class BactwinRequest
{
    public Guid Id { get; set; }

    /// <summary>Manual pairs (client <c>{pairs: [{dataPointId, bactwinNodeId}]}</c>); every other match is linked as well.</summary>
    public List<BactwinPair>? Pairs { get; set; }
}

/// <summary>GET /api/plants/{id}/bactwin - match of the data points to the BACtwin data points of the building.</summary>
public sealed class GetBactwinEndpoint(PlantService service) : Endpoint<PlantIdRequest>
{
    public override void Configure()
    {
        Get("plants/{id}/bactwin");
        Summary(s => s.Summary = "BACtwin data points of the location's building matched to the data point ids of the plant: matched / unmatched.");
    }

    public override async Task HandleAsync(PlantIdRequest req, CancellationToken ct) =>
        await Http.Run(this, () => service.GetBactwinAsync(req.Id, null, ct), ct);
}

/// <summary>POST /api/plants/{id}/bactwin - write mont:isAbout BACtwin data point -> property.</summary>
public sealed class WriteBactwinEndpoint(PlantService service) : Endpoint<BactwinRequest>
{
    public override void Configure()
    {
        Post("plants/{id}/bactwin");
        Summary(s => s.Summary = "Write mont:isAbout from each matched BACtwin data point to the property (plus manual pairs); links no longer matched are withdrawn.");
    }

    public override async Task HandleAsync(BactwinRequest req, CancellationToken ct) =>
        await Http.Run(this, () => service.WriteBactwinAsync(req.Id, req.Pairs, Http.Actor(User), ct), ct);
}
