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
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace Gaeco.Schema2Graph.Domain.Schema2Graph;

/// <summary>
/// Maps a schematic drawio (symbols of the gaeco RLT library, like gaeco:DIAG-006) to the plant model with the
/// rules of <see cref="SchematicMapping"/> (docs/developer/06-mapping.md).
/// Element key = drawio cell id. Optional <c>s2g_*</c> attributes of a cell override the interpretation.
/// </summary>
public static partial class SchematicInterpreter
{
    public const string PlantKey = "plant";

    [GeneratedRegex(@"\s*[×x]\s*\d+\s*$")]
    private static partial Regex Multiplier();

    private sealed class Symbol
    {
        public required DrawioProfile.Cell Cell { get; init; }

        public required PlantElement Element { get; init; }

        public required string Kind { get; set; }

        public SymbolRule? Rule { get; init; }

        public required (double X, double Y) Center { get; init; }

        /// <summary>2 = named by its own label, 1 = named by the label of a partner, 0 = default name.</summary>
        public int NamePriority { get; set; }
    }

    private sealed record Line(string Id, string From, string To, string? Color);

    public static PlantModel Interpret(byte[] drawio, SchematicMapping mapping, string? plantName = null)
    {
        var model = new PlantModel { Profile = $"schema-mapping/{mapping.Version}" };
        XDocument doc;
        try
        {
            doc = DrawioProfile.ParseXml(drawio);
        }
        catch (Exception ex) when (ex is System.Xml.XmlException or ArgumentException)
        {
            model.ParseIssues.Add(new Issue("drawio-invalid", IssueSeverity.Error, null, $"Die drawio-Datei ist kein gültiges XML: {ex.Message}"));
            return model;
        }

        if (doc.Root is not { } root || root.Name.LocalName != "mxfile")
        {
            model.ParseIssues.Add(new Issue("drawio-invalid", IssueSeverity.Error, null, "Die Datei ist keine draw.io-Datei (<mxfile> fehlt)."));
            return model;
        }

        var (page, graphModel, error) = DrawioProfile.SelectPage(root);
        model.PageName = page;
        if (graphModel is null)
        {
            model.ParseIssues.Add(new Issue("drawio-invalid", IssueSeverity.Error, null, error ?? "Keine Seite mit mxGraphModel gefunden."));
            return model;
        }

        var cells = DrawioProfile.ReadCells(graphModel);
        var byId = cells.ToDictionary(c => c.Id, StringComparer.Ordinal);

        model.Elements.Add(new PlantElement
        {
            Key = PlantKey, CellId = string.Empty, Classes = [PlantModel.PlantClass], PlantClass = ModelChecks.DefaultPlantClass,
            Name = string.IsNullOrWhiteSpace(plantName) ? "Anlage" : plantName, Status = ElementStatus.Ok,
        });

        // ---- symbols and text cells
        var symbols = new Dictionary<string, Symbol>(StringComparer.Ordinal);
        var texts = new List<(DrawioProfile.Cell Cell, string Text, CellBounds Bounds, bool Rotated)>();
        foreach (var cell in cells.Where(c => (string?)c.MxCell.Attribute("vertex") == "1"))
        {
            var style = Style((string?)cell.MxCell.Attribute("style"));
            var bounds = DrawioProfile.Bounds(cell, byId);
            if (bounds is null)
                continue;
            var text = DrawioProfile.PlainLabel(cell) ?? string.Empty;
            if (IsText(style))
            {
                if (text.Length > 0)
                    texts.Add((cell, text, bounds, Rotation(style) is <= -45 and >= -135 or >= 45 and <= 135));
                continue;
            }

            if (bounds.W <= 0 && bounds.H <= 0)
                continue;
            var rule = mapping.Symbols.FirstOrDefault(r => Matches(r.Match, style, text, bounds, mapping));
            var element = new PlantElement
            {
                Key = cell.Id,
                CellId = cell.Id,
                Classes = rule is null ? [PlantModel.UnclassifiedClass] : [.. rule.Classes],
                Quantities = rule is null ? [] : [.. rule.Quantities],
                Status = rule is null ? ElementStatus.Unclassified
                    : string.Equals(rule.Status, "assumption", StringComparison.OrdinalIgnoreCase) ? ElementStatus.Assumption : ElementStatus.Ok,
                Label = text.Length == 0 ? null : text,
                Bounds = bounds,
                Note = rule is null ? "Symbol ist nicht in der Symbolbibliothek (E1)." : null,
                Rule = rule?.Id ?? "unclassified",
            };
            symbols[cell.Id] = new Symbol
            {
                Cell = cell, Element = element, Rule = rule, Kind = rule?.Kind ?? "unclassified",
                Center = (bounds.X + bounds.W / 2, bounds.Y + bounds.H / 2),
            };
        }

        // ---- terminals: their air type comes from the nearest text with a terminal code or name
        var usedTexts = new HashSet<string>(StringComparer.Ordinal);
        foreach (var s in symbols.Values.Where(s => s.Kind == "terminal"))
        {
            var best = texts
                .Select(t => (t, Code: TerminalCode(t.Text, mapping), D: Distance(s.Center, Center(t.Bounds))))
                .Where(x => x.Code is not null && x.D <= 60)
                .OrderBy(x => x.D).FirstOrDefault();
            if (best.Code is { } code)
            {
                s.Element.Name = $"{code} {mapping.Terminals.GetValueOrDefault(code, code)}";
                s.Element.Note = best.t.Text;
                s.NamePriority = 2;
                usedTexts.Add(best.t.Cell.Id);
            }
        }

        // ---- lines
        var flows = new List<Line>();
        var functional = new List<Line>();
        foreach (var cell in cells.Where(c => (string?)c.MxCell.Attribute("edge") == "1"))
        {
            if (string.Equals(DrawioProfile.Attr(cell.Wrapper, "s2g_rel"), "none", StringComparison.OrdinalIgnoreCase))
                continue;

            var source = (string?)cell.MxCell.Attribute("source");
            var target = (string?)cell.MxCell.Attribute("target");
            if (source is null || target is null || !symbols.ContainsKey(source) || !symbols.ContainsKey(target))
                continue;
            var style = Style((string?)cell.MxCell.Attribute("style"));
            var width = double.TryParse(style.GetValueOrDefault("strokeWidth"), NumberStyles.Float, CultureInfo.InvariantCulture, out var w) ? w : 1;
            var dashed = style.GetValueOrDefault("dashed") == "1";
            var line = new Line(cell.Id, source, target, style.GetValueOrDefault("strokeColor"));
            if (!dashed && width >= mapping.FlowLines.MinStrokeWidth)
                flows.Add(line);
            else
                functional.Add(line);
        }

        // ---- functional lines
        var partners = symbols.Keys.ToDictionary(k => k, _ => new List<string>(), StringComparer.Ordinal);
        foreach (var line in functional)
        {
            partners[line.From].Add(line.To);
            partners[line.To].Add(line.From);
            var from = symbols[line.From];
            var to = symbols[line.To];
            var rule = mapping.FunctionLines.Rules.FirstOrDefault(r => Is(from, r.From) && Is(to, r.To));
            switch (rule?.Rel)
            {
                case "observes":
                    model.Relations.Add(new PlantRelation { CellId = line.Id, Rel = "observes", From = line.From, To = line.To });
                    break;
                case "actuates":
                    model.Relations.Add(new PlantRelation { CellId = line.Id, Rel = "actuates", From = line.From, To = line.To });
                    break;
                case "electricity":
                    model.Relations.Add(new PlantRelation { CellId = line.Id, Rel = "cnx", Medium = "Electricity", From = line.From, To = line.To });
                    break;
                case "containedIn":
                    model.Relations.Add(new PlantRelation { CellId = line.Id, Rel = "contains", From = line.To, To = line.From });
                    break;
                default:
                    model.ParseIssues.Add(new Issue("line-unknown", IssueSeverity.Warning, line.From,
                        $"Wirklinie {line.Id} ({line.From} → {line.To}) passt zu keiner Regel des Mappings und wird ignoriert."));
                    break;
            }
        }

        // ---- labels
        foreach (var label in texts.Where(t => !usedTexts.Contains(t.Cell.Id)))
        {
            var m = mapping.LabelPattern.Match(label.Text);
            if (!m.Success)
                continue;
            var (best, score) = symbols.Values
                .Where(s => s.Kind != "terminal")
                .Select(s => (s, Score: LabelScore(label.Bounds, label.Rotated, s.Center)))
                .OrderBy(x => x.Score).FirstOrDefault();
            if (best is null || score > mapping.Labels.MaxDistance)
            {
                if (m.Groups["points"].Success)
                    model.ParseIssues.Add(new Issue("label-unassigned", IssueSeverity.Warning, null,
                        $"Beschriftung '{label.Text}' gehört zu keinem Symbol; ihre Datenpunkte sind nicht zugeordnet."));
                continue;
            }

            ApplyLabel(label.Text, label.Cell.Id, m, best, symbols, partners, mapping, model);
        }

        // ---- air paths: sensors drawn in a line are no flow elements
        static bool SensorLike(Symbol s) => s.Kind == "sensor" || s.Element.IsVirtualProperty;
        var outgoing = flows.GroupBy(f => f.From).ToDictionary(g => g.Key, g => g.ToList(), StringComparer.Ordinal);
        var incoming = flows.GroupBy(f => f.To).ToDictionary(g => g.Key, g => g.ToList(), StringComparer.Ordinal);
        var cnx = new HashSet<(string, string)>();
        foreach (var f in flows.Where(f => !SensorLike(symbols[f.From])))
        {
            var target = f.To;
            var guard = 0;
            while (SensorLike(symbols[target]) && outgoing.TryGetValue(target, out var next) && guard++ < 100)
                target = next[0].To;
            if (SensorLike(symbols[target]) || !cnx.Add((f.From, target)))
                continue;
            model.Relations.Add(new PlantRelation { CellId = f.Id, Rel = "cnx", Medium = "Air", From = f.From, To = target });
        }

        var observed = model.Relations.Where(r => r.Rel == "observes").Select(r => r.From).ToHashSet(StringComparer.Ordinal);
        foreach (var s in symbols.Values.Where(s => s.Kind == "sensor" && !s.Element.IsVirtualProperty && !observed.Contains(s.Element.Key)))
        {
            var current = s.Element.Key;
            var guard = 0;
            string? upstream = null;
            while (incoming.TryGetValue(current, out var into) && guard++ < 100)
            {
                current = into[0].From;
                if (!SensorLike(symbols[current]))
                {
                    upstream = current;
                    break;
                }
            }

            if (upstream is not null)
                model.Relations.Add(new PlantRelation { CellId = $"{s.Element.Key}~{upstream}", Rel = "observes", From = s.Element.Key, To = upstream });
        }

        // ---- defaults, overrides by cell attributes, model
        foreach (var s in symbols.Values)
        {
            var e = s.Element;
            if (string.IsNullOrWhiteSpace(e.Name))
                e.Name = s.Rule is null ? $"Unbekanntes Symbol {e.Key}" : $"{s.Rule.Name} {e.Key}";
            ApplyCellAttributes(s.Cell, e);
            model.Elements.Add(e);
        }

        return model;
    }

    // ---------------------------------------------------------------- labels

    private static void ApplyLabel(string text, string labelCellId, Match m, Symbol x, Dictionary<string, Symbol> symbols,
        Dictionary<string, List<string>> partners, SchematicMapping mapping, PlantModel model)
    {
        var name = m.Groups["name"].Value.Trim();
        var role = m.Groups["role"].Success ? m.Groups["role"].Value.Trim() : null;
        var points = new List<(string Id, string Signal)>();
        if (m.Groups["points"].Success)
        {
            foreach (var part in m.Groups["points"].Value.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                var p = mapping.PointPattern.Match(part);
                if (p.Success)
                    points.Add((p.Groups["id"].Value, Multiplier().Replace(p.Groups["signal"].Value, string.Empty).Trim()));
                else
                    model.ParseIssues.Add(new Issue("label-point", IssueSeverity.Warning, x.Element.Key, $"Datenpunkt '{part}' in '{text}' ist nicht lesbar."));
            }
        }

        if (mapping.Labels.Virtual.Any(v => text.Contains(v, StringComparison.OrdinalIgnoreCase)))
        {
            x.Element.Classes = [PlantModel.VirtualPropertyClass];
            x.Kind = "virtual";
        }

        Symbol owner = x;
        if (role is not null)
        {
            var target = mapping.Labels.Roles.FirstOrDefault(r => role.Contains(r.Key, StringComparison.OrdinalIgnoreCase)).Value;
            var candidates = new[] { x }.Concat(partners[x.Element.Key].Select(k => symbols[k])).ToList();
            var device = target is null ? null : candidates.FirstOrDefault(c => Is(c, target));
            if (device is null)
            {
                model.ParseIssues.Add(new Issue("label-role", IssueSeverity.Warning, x.Element.Key,
                    $"Beschriftung '{text}': kein verbundenes Gerät der Rolle '{role}'; Datenpunkte bleiben bei '{x.Element.Key}'."));
                SetName(x, name, 2);
            }
            else if (device == x)
            {
                SetName(x, $"{role} {name}", 2);
                var equipment = partners[x.Element.Key].Select(k => symbols[k]).FirstOrDefault(p => p.Kind is "equipment" or "junction");
                if (equipment is not null)
                    SetName(equipment, name, 1);
            }
            else
            {
                SetName(x, name, 2);
                SetName(device, $"{role} {name}", 1);
                owner = device;
            }
        }
        else
        {
            var prefix = mapping.Labels.SensorNamePrefix && x.Kind == "sensor" && x.Element.Label is { Length: > 0 } t ? t + " " : string.Empty;
            SetName(x, prefix + name, 2);
        }

        // the label sits at its symbol; the device that gets the data point shows the same label
        x.Element.LabelCellId ??= labelCellId;
        if (owner != x)
            owner.Element.LabelCellId ??= labelCellId;
        foreach (var (id, signal) in points)
        {
            if (owner.Element.DataPoints.Contains(id))
                continue;
            owner.Element.DataPoints.Add(id);
            owner.Element.Signals.Add(signal);
        }
    }

    private static void SetName(Symbol s, string name, int priority)
    {
        if (priority < s.NamePriority || string.IsNullOrWhiteSpace(name))
            return;
        s.Element.Name = name;
        s.NamePriority = priority;
    }

    /// <summary>3 × distance across the label axis + distance along the axis beyond the label's ends.</summary>
    private static double LabelScore(CellBounds label, bool rotated, (double X, double Y) p)
    {
        var cx = label.X + label.W / 2;
        var cy = label.Y + label.H / 2;
        double across, along;
        if (rotated)
        {
            across = Math.Abs(p.X - cx);
            along = Math.Max(0, Math.Max(cy - label.W / 2 - p.Y, p.Y - (cy + label.W / 2)));
        }
        else
        {
            across = Math.Abs(p.Y - cy);
            along = Math.Max(0, Math.Max(label.X - p.X, p.X - (label.X + label.W)));
        }

        return 3 * across + along;
    }

    // ---------------------------------------------------------------- matching

    private static bool Matches(SymbolMatch match, Dictionary<string, string> style, string text, CellBounds bounds, SchematicMapping mapping)
    {
        var stencil = style.GetValueOrDefault("shape") is { } shape && shape.StartsWith("stencil(", StringComparison.Ordinal) && shape.EndsWith(')')
            ? shape["stencil(".Length..^1] : null;
        if (match.Stencil is not null)
            return stencil is not null && mapping.Stencils.TryGetValue(match.Stencil, out var payload) && payload == stencil;
        if (stencil is not null)
            return false;

        var isEllipse = style.ContainsKey("ellipse") || style.GetValueOrDefault("shape") == "ellipse";
        if (match.Shape == "ellipse" && !isEllipse)
            return false;
        if (match.Shape == "rect" && (isEllipse || style.ContainsKey("shape")))
            return false;
        if (match.Text is not null && !string.Equals(match.Text, text, StringComparison.Ordinal))
            return false;
        if (match.Text is null && text.Length > 0 && match.Shape == "ellipse" && match.Fill is null && match.MaxSize is null)
            return false;
        if (match.Fill is not null && !string.Equals(style.GetValueOrDefault("fillColor"), match.Fill, StringComparison.OrdinalIgnoreCase))
            return false;
        var size = Math.Max(bounds.W, bounds.H);
        if (match.MaxSize is { } max && size > max)
            return false;
        if (match.MinSize is { } min && size < min)
            return false;
        return true;
    }

    /// <summary>A kind (<c>sensor</c>, <c>actuator</c>, <c>equipment</c>, <c>junction</c>, <c>terminal</c>), a 223P class local name or <c>*</c>.</summary>
    private static bool Is(Symbol s, string token) =>
        token == "*" || string.Equals(s.Kind, token, StringComparison.OrdinalIgnoreCase) || s.Element.Classes.Contains(token, StringComparer.Ordinal);

    private static string? TerminalCode(string text, SchematicMapping mapping)
    {
        var words = Regex.Split(text, @"[^\p{L}\p{N}]+").Where(w => w.Length > 0).ToList();
        foreach (var (code, _) in mapping.Terminals)
            if (words.Contains(code, StringComparer.Ordinal))
                return code;
        foreach (var (code, name) in mapping.Terminals)
            if (words.Contains(name, StringComparer.OrdinalIgnoreCase))
                return code;
        return null;
    }

    private static void ApplyCellAttributes(DrawioProfile.Cell cell, PlantElement e)
    {
        var w = cell.Wrapper;
        if (w.Attributes().Any(a => a.Name.LocalName.StartsWith("s2g_", StringComparison.Ordinal)))
            e.Rule = "override";
        if (DrawioProfile.Attr(w, "s2g_class") is { } classes)
            e.Classes = DrawioProfile.Split(classes, ' ');
        if (DrawioProfile.Attr(w, "s2g_name") is { } name)
            e.Name = name;
        if (DrawioProfile.Attr(w, "s2g_dataPoints") is { } dps)
            e.DataPoints = DrawioProfile.Split(dps, ';');
        if (DrawioProfile.Attr(w, "s2g_signals") is { } signals)
            e.Signals = DrawioProfile.Split(signals, ';');
        if (DrawioProfile.Attr(w, "s2g_status") is { } status && Enum.TryParse<ElementStatus>(status, true, out var parsed))
            e.Status = parsed;
        if (DrawioProfile.Attr(w, "s2g_container") is { } container)
            e.Container = container;
        if (PdfBox.TryParse(DrawioProfile.Attr(w, "s2g_pdf")) is { } box)
            e.Pdf = box;
        if (DrawioProfile.Attr(w, "s2g_quantity") is { } quantity)
            e.Quantities = DrawioProfile.Split(quantity, ';');
    }

    // ---------------------------------------------------------------- helpers

    private static bool IsText(Dictionary<string, string> style) => style.ContainsKey("text") || style.GetValueOrDefault("shape") == "text";

    private static double Rotation(Dictionary<string, string> style) =>
        double.TryParse(style.GetValueOrDefault("rotation"), NumberStyles.Float, CultureInfo.InvariantCulture, out var r) ? r : 0;

    /// <summary>A drawio style as key/value pairs; a bare token (<c>ellipse</c>, <c>text</c>) maps to an empty value.</summary>
    internal static Dictionary<string, string> Style(string? style)
    {
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        if (string.IsNullOrEmpty(style))
            return result;
        var i = 0;
        while (i < style.Length)
        {
            // stencil(...) payloads contain no ';' but may contain '=' - read up to the next ';' outside parentheses
            var depth = 0;
            var start = i;
            while (i < style.Length && (style[i] != ';' || depth > 0))
            {
                if (style[i] == '(') depth++;
                else if (style[i] == ')') depth--;
                i++;
            }

            var part = style[start..i];
            i++;
            if (part.Length == 0)
                continue;
            var eq = part.IndexOf('=');
            if (eq < 0)
                result[part] = string.Empty;
            else
                result[part[..eq]] = part[(eq + 1)..];
        }

        return result;
    }

    private static (double X, double Y) Center(CellBounds b) => (b.X + b.W / 2, b.Y + b.H / 2);

    private static double Distance((double X, double Y) a, (double X, double Y) b) => Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));
}
