// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace Gaeco.Schema2Graph.Domain.Schema2Graph;

/// <summary>Match condition of a symbol of the mapping (<c>symbols[].match</c>).</summary>
public sealed class SymbolMatch
{
    /// <summary>Cell id of the symbol in the library whose <c>shape=stencil(…)</c> payload the cell must carry.</summary>
    public string? Stencil { get; set; }

    /// <summary><c>ellipse</c> or <c>rect</c>.</summary>
    public string? Shape { get; set; }

    /// <summary>Exact text of the cell (<c>TF</c>, <c>FU</c>).</summary>
    public string? Text { get; set; }

    /// <summary>Fill colour (<c>#000000</c>).</summary>
    public string? Fill { get; set; }

    public double? MaxSize { get; set; }

    public double? MinSize { get; set; }
}

/// <summary>One symbol of the mapping: drawing → kind and 223P class(es).</summary>
public sealed class SymbolRule
{
    public string Id { get; set; } = string.Empty;

    public SymbolMatch Match { get; set; } = new();

    /// <summary><c>equipment</c>, <c>sensor</c>, <c>actuator</c>, <c>junction</c>, <c>terminal</c>.</summary>
    public string Kind { get; set; } = "equipment";

    public List<string> Classes { get; set; } = [];

    public List<string> Quantities { get; set; } = [];

    public string Name { get; set; } = string.Empty;

    /// <summary><c>assumption</c> when the class is an assumption (E4).</summary>
    public string? Status { get; set; }
}

public sealed class FlowLineRules
{
    public double MinStrokeWidth { get; set; } = 2;

    public string Medium { get; set; } = "Fluid-Air";

    /// <summary>Line colour → air type (EN 16798-3).</summary>
    public Dictionary<string, string> Colors { get; set; } = [];
}

public sealed class FunctionLineRule
{
    /// <summary>Kind (<c>sensor</c>, <c>actuator</c>, <c>equipment</c>, …), 223P class local name or <c>*</c>.</summary>
    public string From { get; set; } = "*";

    public string To { get; set; } = "*";

    /// <summary><c>observes</c>, <c>actuates</c>, <c>electricity</c>, <c>containedIn</c>.</summary>
    public string Rel { get; set; } = string.Empty;
}

public sealed class FunctionLineRules
{
    public List<FunctionLineRule> Rules { get; set; } = [];
}

public sealed class LabelRules
{
    public double MaxDistance { get; set; } = 80;

    public string Pattern { get; set; } = string.Empty;

    public string Point { get; set; } = string.Empty;

    /// <summary>Role word → kind or 223P class of the device the data point belongs to.</summary>
    public Dictionary<string, string> Roles { get; set; } = [];

    /// <summary>Words that make a label a computed value (virtual property, BR-05).</summary>
    public List<string> Virtual { get; set; } = [];

    public bool SensorNamePrefix { get; set; } = true;
}

/// <summary>
/// The mapping schematic → 223P (<c>ontology/schema-mapping.json</c>, embedded) together with the stencils of the
/// symbol library (<c>ontology/symbols/gaeco-rlt.drawio</c>, embedded). docs/developer/06-mapping.md.
/// </summary>
public sealed class SchematicMapping
{
    public const string ResourceName = "Gaeco.Schema2Graph.Domain.schema-mapping.json";
    public const string LibraryResourceName = "Gaeco.Schema2Graph.Domain.gaeco-rlt.drawio";

    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        ReadCommentHandling = JsonCommentHandling.Skip,
        NumberHandling = JsonNumberHandling.AllowReadingFromString,
    };

    private Regex? _labelPattern;
    private Regex? _pointPattern;

    public string Version { get; set; } = string.Empty;

    public string? Ontology { get; set; }

    public string? Library { get; set; }

    public List<SymbolRule> Symbols { get; set; } = [];

    /// <summary>Air type code → name (<c>ODA</c> → <c>Außenluft</c>).</summary>
    public Dictionary<string, string> Terminals { get; set; } = [];

    public FlowLineRules FlowLines { get; set; } = new();

    public FunctionLineRules FunctionLines { get; set; } = new();

    public LabelRules Labels { get; set; } = new();

    public string DataPointIds { get; set; } = "^(?:L|SV)\\d+$";

    public List<string> Signals { get; set; } = [];

    /// <summary>Library cell id → stencil payload (the part inside <c>shape=stencil(…)</c>).</summary>
    [JsonIgnore]
    public Dictionary<string, string> Stencils { get; private set; } = new(StringComparer.Ordinal);

    /// <summary>Library cell id → full style of the library cell (the client renders the symbols with it).</summary>
    [JsonIgnore]
    public Dictionary<string, string> LibraryStyles { get; private set; } = new(StringComparer.Ordinal);

    /// <summary>The raw JSON (served on <c>GET /api/mapping</c>).</summary>
    [JsonIgnore]
    public string Json { get; private set; } = "{}";

    [JsonIgnore]
    public Regex LabelPattern => _labelPattern ??= new Regex(Labels.Pattern, RegexOptions.CultureInvariant);

    [JsonIgnore]
    public Regex PointPattern => _pointPattern ??= new Regex(Labels.Point, RegexOptions.CultureInvariant);

    /// <summary>The embedded mapping and symbol library.</summary>
    public static SchematicMapping LoadEmbedded()
    {
        var assembly = typeof(SchematicMapping).Assembly;
        using var json = assembly.GetManifestResourceStream(ResourceName)
                         ?? throw new InvalidOperationException("Embedded schema-mapping.json missing.");
        using var library = assembly.GetManifestResourceStream(LibraryResourceName)
                            ?? throw new InvalidOperationException("Embedded gaeco-rlt.drawio missing.");
        return Load(json, library);
    }

    public static SchematicMapping Load(Stream json, Stream library)
    {
        using var reader = new StreamReader(json, Encoding.UTF8);
        var text = reader.ReadToEnd();
        var mapping = JsonSerializer.Deserialize<SchematicMapping>(text, Options)
                      ?? throw new InvalidOperationException("schema-mapping.json is empty.");
        mapping.Json = text;
        var libraryDoc = XDocument.Load(library);
        mapping.Stencils = ReadStencils(libraryDoc);
        foreach (var cell in libraryDoc.Descendants("mxCell"))
            if ((string?)cell.Attribute("id") is { } id && id.StartsWith("lib_", StringComparison.Ordinal) && (string?)cell.Attribute("style") is { } style)
                mapping.LibraryStyles[id] = style;
        foreach (var s in mapping.Symbols.Where(s => s.Match.Stencil is not null && !mapping.Stencils.ContainsKey(s.Match.Stencil)))
            throw new InvalidOperationException($"Symbol '{s.Id}': stencil '{s.Match.Stencil}' is not in the symbol library.");
        return mapping;
    }

    /// <summary>The payload of <c>shape=stencil(…)</c> in a style, or null.</summary>
    public static string? StencilOf(string? style)
    {
        if (style is null)
            return null;
        var start = style.IndexOf("shape=stencil(", StringComparison.Ordinal);
        if (start < 0)
            return null;
        start += "shape=stencil(".Length;
        var end = style.IndexOf(')', start);
        return end < 0 ? null : style[start..end];
    }

    private static Dictionary<string, string> ReadStencils(XDocument library)
    {
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var cell in library.Descendants("mxCell"))
        {
            var id = (string?)cell.Attribute("id") ?? (string?)cell.Parent?.Attribute("id");
            if (id is not null && StencilOf((string?)cell.Attribute("style")) is { } payload)
                result[id] = payload;
        }

        return result;
    }
}
