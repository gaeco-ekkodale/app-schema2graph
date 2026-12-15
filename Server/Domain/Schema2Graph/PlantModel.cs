// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

using System.Globalization;

namespace Gaeco.Schema2Graph.Domain.Schema2Graph;

/// <summary>Review status of an element (drawio <c>s2g_status</c>).</summary>
public enum ElementStatus
{
    /// <summary>Default.</summary>
    Ok,

    /// <summary>223P class chosen as assumption (E4) - written.</summary>
    Assumption,

    /// <summary>To be checked by an expert (E2) - blocks writing.</summary>
    Check,

    /// <summary>No class (E1) - blocks writing.</summary>
    Unclassified,

    /// <summary>Documented in the model, not part of the plant: never written, never blocks.</summary>
    Excluded,
}

public enum IssueSeverity
{
    /// <summary>Blocks writing.</summary>
    Error,
    Warning,
    Info,
}

/// <summary>A finding of a check. <paramref name="ElementKey"/> is the element key when the finding is about one element.</summary>
public sealed record Issue(string Code, IssueSeverity Severity, string? ElementKey, string Message);

/// <summary>Source position in the PDF: page (1-based), x/y/w/h in PDF points, origin top left.</summary>
public sealed record PdfBox(int Page, double X, double Y, double W, double H)
{
    public static PdfBox? TryParse(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return null;
        var parts = value.Split(',', StringSplitOptions.TrimEntries);
        if (parts.Length != 5
            || !int.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out var page)
            || !double.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var x)
            || !double.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out var y)
            || !double.TryParse(parts[3], NumberStyles.Float, CultureInfo.InvariantCulture, out var w)
            || !double.TryParse(parts[4], NumberStyles.Float, CultureInfo.InvariantCulture, out var h))
            return null;
        return new PdfBox(page, x, y, w, h);
    }

    public override string ToString() =>
        string.Create(CultureInfo.InvariantCulture, $"{Page},{X:0.#},{Y:0.#},{W:0.#},{H:0.#}");
}

/// <summary>Bounds of a drawio cell in diagram coordinates (absolute, parents resolved).</summary>
public sealed record CellBounds(double X, double Y, double W, double H);

/// <summary>A semantic vertex of the drawio (profile s2g/1).</summary>
public sealed class PlantElement
{
    public string Key { get; set; } = string.Empty;

    public string CellId { get; set; } = string.Empty;

    /// <summary>223P class local names, or <c>Plant</c>, <c>VirtualProperty</c>, <c>Unclassified</c>.</summary>
    public List<string> Classes { get; set; } = [];

    public string Name { get; set; } = string.Empty;

    public List<string> DataPoints { get; set; } = [];

    public List<string> Signals { get; set; } = [];

    public ElementStatus Status { get; set; }

    public string? Note { get; set; }

    public PdfBox? Pdf { get; set; }

    /// <summary>Position of each data point id in the PDF (<c>s2g_pdfDataPoints</c>, optional).</summary>
    public Dictionary<string, PdfBox> PdfDataPoints { get; set; } = new(StringComparer.Ordinal);

    /// <summary>Key of the containing system or plant; null = the plant.</summary>
    public string? Container { get; set; }

    /// <summary>QUDT quantity kind local names per sensor class (<c>s2g_quantity</c>).</summary>
    public List<string> Quantities { get; set; } = [];

    public string? PlantClass { get; set; }

    public string? Label { get; set; }

    /// <summary>Cell id of the label text cell assigned to the element (schematic input), null if none.</summary>
    public string? LabelCellId { get; set; }

    /// <summary>Id of the mapping symbol rule that produced the element; <c>override</c> for s2g_* attributes, <c>unclassified</c>.</summary>
    public string? Rule { get; set; }

    public CellBounds? Bounds { get; set; }

    /// <summary>True when the element was changed in the review.</summary>
    public bool Overridden { get; set; }

    public bool IsPlant => Classes.Count == 1 && Classes[0] == PlantModel.PlantClass;

    public bool IsVirtualProperty => Classes.Count == 1 && Classes[0] == PlantModel.VirtualPropertyClass;

    public bool IsUnclassified => Classes.Count == 0 || Classes.Contains(PlantModel.UnclassifiedClass);

    public PlantElement Clone() => new()
    {
        Key = Key, CellId = CellId, Classes = [.. Classes], Name = Name, DataPoints = [.. DataPoints], Signals = [.. Signals],
        Status = Status, Note = Note, Pdf = Pdf, PdfDataPoints = new(PdfDataPoints, StringComparer.Ordinal), Container = Container,
        Quantities = [.. Quantities], PlantClass = PlantClass, Label = Label, Bounds = Bounds, Overridden = Overridden,
        LabelCellId = LabelCellId, Rule = Rule,
    };

    /// <summary>The signal type of the i-th data point: aligned list, or the single entry for every data point.</summary>
    public string? SignalOf(int index) =>
        Signals.Count == DataPoints.Count ? Signals[index] : Signals.Count == 1 ? Signals[0] : null;
}

/// <summary>A semantic edge of the drawio.</summary>
public sealed class PlantRelation
{
    public string CellId { get; set; } = string.Empty;

    /// <summary><c>cnx</c>, <c>observes</c>, <c>actuates</c>, <c>contains</c>, <c>computedFrom</c>.</summary>
    public string Rel { get; set; } = string.Empty;

    /// <summary><c>Air</c>, <c>Water</c>, <c>Electricity</c> for cnx.</summary>
    public string? Medium { get; set; }

    public string From { get; set; } = string.Empty;

    public string To { get; set; } = string.Empty;
}

/// <summary>The intermediate model of one plant: the parsed drawio, with or without the review overrides.</summary>
public sealed class PlantModel
{
    public const string PlantClass = "Plant";
    public const string VirtualPropertyClass = "VirtualProperty";
    public const string UnclassifiedClass = "Unclassified";

    public static readonly string[] RelationKinds = ["cnx", "observes", "actuates", "contains", "computedFrom"];
    public static readonly string[] Media = ["Air", "Water", "Electricity"];

    public string? Profile { get; set; }

    public string? Source { get; set; }

    public string? PageName { get; set; }

    public List<PlantElement> Elements { get; set; } = [];

    public List<PlantRelation> Relations { get; set; } = [];

    /// <summary>Findings of the parser (profile level).</summary>
    public List<Issue> ParseIssues { get; set; } = [];

    public PlantElement? Element(string key) => Elements.FirstOrDefault(e => e.Key == key);

    public PlantElement? Plant => Elements.FirstOrDefault(e => e.IsPlant);

    /// <summary>Every data point id of the model, excluded elements included.</summary>
    public IEnumerable<string> DataPointIds => Elements.SelectMany(e => e.DataPoints).Distinct(StringComparer.Ordinal);

    /// <summary>A copy with the overrides applied (by key; unknown keys are ignored).</summary>
    public PlantModel WithOverrides(IReadOnlyDictionary<string, ElementOverride>? overrides)
    {
        var copy = new PlantModel
        {
            Profile = Profile, Source = Source, PageName = PageName,
            Elements = [.. Elements.Select(e => e.Clone())],
            Relations = [.. Relations.Select(r => new PlantRelation { CellId = r.CellId, Rel = r.Rel, Medium = r.Medium, From = r.From, To = r.To })],
            ParseIssues = [.. ParseIssues],
        };
        if (overrides is null)
            return copy;

        foreach (var (key, o) in overrides)
        {
            var e = copy.Element(key);
            if (e is null)
                continue;
            e.Overridden = true;
            if (o.Classes is { } classes)
                e.Classes = [.. classes.Where(c => !string.IsNullOrWhiteSpace(c)).Select(c => c.Trim())];
            if (o.Name is { } name)
                e.Name = name;
            if (o.DataPoints is { } dps)
                e.DataPoints = [.. dps.Where(d => !string.IsNullOrWhiteSpace(d)).Select(d => d.Trim())];
            if (o.Signals is { } signals)
                e.Signals = [.. signals.Select(s => s.Trim())];
            if (o.Status is { } status && Enum.TryParse<ElementStatus>(status, true, out var parsed))
                e.Status = parsed;
            if (o.Container is { } container)
                e.Container = container.Length == 0 ? null : container;
            if (o.Pdf is { } pdf)
                e.Pdf = pdf;
            if (o.Observes is { } observes)
                Retarget(copy, key, "observes", observes);
            if (o.Actuates is { } actuates)
                Retarget(copy, key, "actuates", actuates);
        }

        return copy;
    }

    private static void Retarget(PlantModel model, string key, string rel, string target)
    {
        var existing = model.Relations.Where(r => r.From == key && r.Rel == rel).ToList();
        foreach (var r in existing.Skip(1))
            model.Relations.Remove(r);
        if (target.Length == 0)
        {
            existing.ForEach(r => model.Relations.Remove(r));
            return;
        }

        if (existing.Count > 0)
        {
            existing[0].To = target;
            // a relation interpreted from a sensor drawn in an air path has no line of its own: it is a new line now
            if (existing[0].CellId.Contains('~', StringComparison.Ordinal))
                existing[0].CellId = $"override-{key}-{rel}";
        }
        else
            model.Relations.Add(new PlantRelation { CellId = $"override-{key}-{rel}", Rel = rel, From = key, To = target });
    }
}

/// <summary>A correction of one element made in the review (PATCH /plants/{id}/elements/{key}). Null = unchanged.</summary>
public sealed class ElementOverride
{
    public List<string>? Classes { get; set; }

    public string? Name { get; set; }

    public List<string>? DataPoints { get; set; }

    public List<string>? Signals { get; set; }

    /// <summary><c>ok</c>, <c>assumption</c>, <c>check</c>, <c>unclassified</c>, <c>excluded</c>.</summary>
    public string? Status { get; set; }

    /// <summary>Container key; empty string = the plant.</summary>
    public string? Container { get; set; }

    /// <summary>Key of the observed element (sensors); empty string removes the relation.</summary>
    public string? Observes { get; set; }

    /// <summary>Key of the actuated element (actuators); empty string removes the relation.</summary>
    public string? Actuates { get; set; }

    /// <summary>Source box in the PDF corrected in the review.</summary>
    public PdfBox? Pdf { get; set; }

    /// <summary>Request only (PATCH <c>"pdf": null</c>): drop a corrected box, back to the located one. Not stored.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public bool ClearPdf { get; set; }

    /// <summary>Merges <paramref name="other"/> into this override (set fields win).</summary>
    public ElementOverride Merge(ElementOverride other) => new()
    {
        Classes = other.Classes ?? Classes,
        Name = other.Name ?? Name,
        DataPoints = other.DataPoints ?? DataPoints,
        Signals = other.Signals ?? Signals,
        Status = other.Status ?? Status,
        Container = other.Container ?? Container,
        Observes = other.Observes ?? Observes,
        Actuates = other.Actuates ?? Actuates,
        Pdf = other.ClearPdf ? null : other.Pdf ?? Pdf,
    };
}
