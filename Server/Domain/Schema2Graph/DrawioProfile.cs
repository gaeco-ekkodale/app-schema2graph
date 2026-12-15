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
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

namespace Gaeco.Schema2Graph.Domain.Schema2Graph;

/// <summary>
/// Reads and writes the drawio profile <c>s2g/1</c> (docs/developer/01-architecture.md): semantic cells are wrapped in
/// <c>&lt;object s2g_…&gt;</c>; everything else is decoration. Compressed pages (deflate + base64) are read too.
/// </summary>
public static partial class DrawioProfile
{
    public const string ProfileName = "s2g/1";
    public const string PreferredPage = "223P";

    /// <summary>The largest drawio upload (G318: 46 KB).</summary>
    public const int MaxBytes = 16 * 1024 * 1024;

    /// <summary>The most characters of a drawio document, also of a compressed page once unpacked.</summary>
    public const int MaxCharacters = 32 * 1024 * 1024;

    [GeneratedRegex("^[A-Za-z0-9_-]+$")]
    private static partial Regex KeyPattern();

    internal sealed record Cell(string Id, XElement Wrapper, XElement MxCell, string? Parent);

    /// <summary>True when the drawio declares the profile s2g/1 (semantic attributes on every cell).</summary>
    public static bool IsProfile(byte[] drawio)
    {
        try
        {
            var root = ParseXml(drawio).Root;
            return root is not null && (string?)root.Attribute("s2g_profile") is not null;
        }
        catch (Exception ex) when (ex is System.Xml.XmlException or ArgumentException)
        {
            return false;
        }
    }

    /// <summary>Parses the drawio. Never throws for content problems: they become <see cref="PlantModel.ParseIssues"/>.</summary>
    public static PlantModel Parse(byte[] drawio, S223Ontology? ontology = null)
    {
        var model = new PlantModel();
        XDocument doc;
        try
        {
            doc = ParseXml(drawio);
        }
        catch (Exception ex) when (ex is System.Xml.XmlException or ArgumentException)
        {
            model.ParseIssues.Add(new Issue("drawio-invalid", IssueSeverity.Error, null, $"Die drawio-Datei ist kein gültiges XML: {ex.Message}"));
            return model;
        }

        var root = doc.Root;
        if (root is null || root.Name.LocalName != "mxfile")
        {
            model.ParseIssues.Add(new Issue("drawio-invalid", IssueSeverity.Error, null, "Die Datei ist keine draw.io-Datei (<mxfile> fehlt)."));
            return model;
        }

        model.Profile = (string?)root.Attribute("s2g_profile");
        model.Source = (string?)root.Attribute("s2g_source");
        if (model.Profile is not null && model.Profile != ProfileName)
            model.ParseIssues.Add(new Issue("profile-version", IssueSeverity.Warning, null, $"Profil '{model.Profile}' erwartet '{ProfileName}'."));

        var (page, graphModel, error) = SelectPage(root);
        model.PageName = page;
        if (graphModel is null)
        {
            model.ParseIssues.Add(new Issue("drawio-invalid", IssueSeverity.Error, null, error ?? "Keine Seite mit mxGraphModel gefunden."));
            return model;
        }

        var cells = ReadCells(graphModel);
        var byId = cells.ToDictionary(c => c.Id, StringComparer.Ordinal);
        var keyByCell = new Dictionary<string, string>(StringComparer.Ordinal);

        foreach (var cell in cells.Where(c => (string?)c.MxCell.Attribute("vertex") == "1"))
        {
            var classAttr = Attr(cell.Wrapper, "s2g_class");
            var keyAttr = Attr(cell.Wrapper, "s2g_key");
            if (classAttr is null && keyAttr is null)
                continue; // decoration

            var key = keyAttr ?? cell.Id;
            var element = new PlantElement
            {
                Key = key,
                CellId = cell.Id,
                Classes = Split(classAttr, ' '),
                Name = Attr(cell.Wrapper, "s2g_name") ?? string.Empty,
                DataPoints = Split(Attr(cell.Wrapper, "s2g_dataPoints"), ';'),
                Signals = Split(Attr(cell.Wrapper, "s2g_signals"), ';'),
                Note = Attr(cell.Wrapper, "s2g_note"),
                Pdf = PdfBox.TryParse(Attr(cell.Wrapper, "s2g_pdf")),
                Container = Attr(cell.Wrapper, "s2g_container"),
                Quantities = Split(Attr(cell.Wrapper, "s2g_quantity"), ';'),
                PlantClass = Attr(cell.Wrapper, "s2g_plantClass"),
                Label = PlainLabel(cell),
                Bounds = Bounds(cell, byId),
            };

            foreach (var part in Split(Attr(cell.Wrapper, "s2g_pdfDataPoints"), ';'))
            {
                var colon = part.IndexOf(':');
                if (colon > 0 && PdfBox.TryParse(part[(colon + 1)..]) is { } box)
                    element.PdfDataPoints[part[..colon]] = box;
            }

            var status = Attr(cell.Wrapper, "s2g_status");
            if (status is null)
                element.Status = ElementStatus.Ok;
            else if (Enum.TryParse<ElementStatus>(status, true, out var parsed) && !int.TryParse(status, out _))
                element.Status = parsed;
            else
                model.ParseIssues.Add(new Issue("status-unknown", IssueSeverity.Error, key, $"Unbekannter Status '{status}'."));

            if (keyAttr is null)
                model.ParseIssues.Add(new Issue("key-missing", IssueSeverity.Error, key, $"Zelle {cell.Id} hat kein s2g_key."));
            else if (!KeyPattern().IsMatch(keyAttr))
                model.ParseIssues.Add(new Issue("key-invalid", IssueSeverity.Error, key, $"Schlüssel '{keyAttr}' enthält unzulässige Zeichen."));
            if (classAttr is null)
                model.ParseIssues.Add(new Issue("class-missing", IssueSeverity.Error, key, $"Element '{key}' hat kein s2g_class."));
            if (string.IsNullOrWhiteSpace(element.Name))
            {
                model.ParseIssues.Add(new Issue("name-missing", IssueSeverity.Warning, key, $"Element '{key}' hat keinen s2g_name; die Beschriftung wird verwendet."));
                element.Name = element.Label ?? key;
            }

            if (model.Element(key) is not null)
                model.ParseIssues.Add(new Issue("key-duplicate", IssueSeverity.Error, key, $"Schlüssel '{key}' ist mehrfach vergeben."));
            else
                model.Elements.Add(element);
            keyByCell[cell.Id] = key;
        }

        foreach (var cell in cells.Where(c => (string?)c.MxCell.Attribute("edge") == "1"))
        {
            var rel = Attr(cell.Wrapper, "s2g_rel");
            if (rel is null)
                continue;
            var relation = new PlantRelation
            {
                CellId = cell.Id,
                Rel = rel,
                Medium = Attr(cell.Wrapper, "s2g_medium"),
            };
            var source = (string?)cell.MxCell.Attribute("source");
            var target = (string?)cell.MxCell.Attribute("target");
            relation.From = source is not null && keyByCell.TryGetValue(source, out var f) ? f : string.Empty;
            relation.To = target is not null && keyByCell.TryGetValue(target, out var t) ? t : string.Empty;

            if (!PlantModel.RelationKinds.Contains(rel))
                model.ParseIssues.Add(new Issue("relation-unknown", IssueSeverity.Error, relation.From, $"Kante {cell.Id}: unbekannte Relation '{rel}'."));
            if (relation.From.Length == 0 || relation.To.Length == 0)
                model.ParseIssues.Add(new Issue("relation-end", IssueSeverity.Error, null, $"Kante {cell.Id} ({rel}) verbindet keine zwei Elemente."));
            if (rel == "cnx")
            {
                relation.Medium ??= "Air";
                if (!PlantModel.Media.Contains(relation.Medium))
                    model.ParseIssues.Add(new Issue("medium-unknown", IssueSeverity.Error, relation.From, $"Kante {cell.Id}: unbekanntes Medium '{relation.Medium}'."));
            }

            model.Relations.Add(relation);
        }

        var plants = model.Elements.Count(e => e.IsPlant);
        if (plants != 1)
            model.ParseIssues.Add(new Issue("plant-count", IssueSeverity.Error, null, $"Das Diagramm muss genau ein Element mit s2g_class=\"Plant\" enthalten (gefunden: {plants})."));

        return model;
    }

    /// <summary>The drawio with the overrides written into the s2g attributes (download "corrected").</summary>
    public static byte[] ApplyOverrides(byte[] drawio, PlantModel corrected)
    {
        var doc = ParseXml(drawio);
        var root = doc.Root!;
        var (_, graphModel, _) = SelectPage(root);
        if (graphModel is null)
            return drawio;

        // A compressed page is written back uncompressed.
        if (graphModel.Parent is null && FindDiagram(root) is { } diagram)
        {
            diagram.RemoveNodes();
            diagram.Add(graphModel);
        }

        var profile = (string?)root.Attribute("s2g_profile") is not null;
        var cells = ReadCells(graphModel);
        var mapping = profile ? null : SchematicMapping.LoadEmbedded();
        var originalDrawnRelationIds = profile
            ? new HashSet<string>(StringComparer.Ordinal)
            : SchematicInterpreter.Interpret(drawio, mapping!).Relations
                .Where(r => !r.CellId.Contains('~', StringComparison.Ordinal) && !r.CellId.StartsWith("override-", StringComparison.Ordinal))
                .Select(r => r.CellId)
                .ToHashSet(StringComparer.Ordinal);
        foreach (var element in corrected.Elements.Where(e => e.Overridden))
        {
            var cell = cells.FirstOrDefault(c => c.Id == element.CellId);
            if (cell is null)
                continue;
            if (cell.Wrapper == cell.MxCell)
            {
                // a plain cell of a schematic: wrap it in <object> to carry the s2g attributes ("Edit Data")
                var mx = cell.MxCell;
                var wrapper = new XElement("object", new XAttribute("id", cell.Id), new XAttribute("label", (string?)mx.Attribute("value") ?? string.Empty));
                mx.ReplaceWith(wrapper);
                mx.SetAttributeValue("id", null);
                mx.SetAttributeValue("value", null);
                wrapper.Add(mx);
                cell = cell with { Wrapper = wrapper };
            }

            if (element.Pdf is { } pdf)
                Set(cell.Wrapper, "s2g_pdf", pdf.ToString());
            Set(cell.Wrapper, "s2g_class", string.Join(' ', element.Classes));
            Set(cell.Wrapper, "s2g_name", element.Name);
            Set(cell.Wrapper, "s2g_dataPoints", element.DataPoints.Count == 0 ? null : string.Join(';', element.DataPoints));
            Set(cell.Wrapper, "s2g_signals", element.Signals.Count == 0 ? null : string.Join(';', element.Signals));
            Set(cell.Wrapper, "s2g_status", element.Status == ElementStatus.Ok ? null : element.Status.ToString().ToLowerInvariant());
            Set(cell.Wrapper, "s2g_container", element.Container);
        }

        var cellOfKey = corrected.Elements.ToDictionary(e => e.Key, e => e.CellId, StringComparer.Ordinal);
        // Relations of schematics are interpreted from their lines, so retarget existing lines for both formats.
        foreach (var relation in corrected.Relations)
        {
            var cell = cells.FirstOrDefault(c => c.Id == relation.CellId);
            if (cell is not null)
            {
                // Schematic line endpoints already encode the direction of non-editable relations such as
                // containment and air flow. Only reviewed observes/actuates relations can be retargeted.
                if ((profile || relation.Rel is "observes" or "actuates")
                    && cellOfKey.TryGetValue(relation.To, out var target))
                    cell.MxCell.SetAttributeValue("target", target);
                continue;
            }
            if (!profile && !relation.CellId.StartsWith("override-", StringComparison.Ordinal))
                continue;

            // A relation added in the review: a plain dashed edge with the s2g attributes.
            if (!cellOfKey.TryGetValue(relation.From, out var src) || !cellOfKey.TryGetValue(relation.To, out var dst))
                continue;
            var mx = new XElement("mxCell",
                new XAttribute("style", "endArrow=open;html=1;dashed=1;strokeColor=#9673A6;"),
                new XAttribute("edge", "1"), new XAttribute("parent", "1"),
                new XAttribute("source", src), new XAttribute("target", dst),
                new XElement("mxGeometry", new XAttribute("relative", "1"), new XAttribute("as", "geometry")));
            graphModel.Element("root")!.Add(new XElement("object",
                new XAttribute("id", relation.CellId), new XAttribute("label", relation.Rel), new XAttribute("s2g_rel", relation.Rel), mx));
        }

        // Relations removed in the review lose their s2g_rel (the line stays as decoration).
        var kept = corrected.Relations.Select(r => r.CellId).ToHashSet(StringComparer.Ordinal);
        if (profile)
        {
            foreach (var cell in cells.Where(c => Attr(c.Wrapper, "s2g_rel") is not null && !kept.Contains(c.Id)))
                cell.Wrapper.SetAttributeValue("s2g_rel", null);
        }
        else
        {
            var currentCells = ReadCells(graphModel);
            foreach (var cell in currentCells.Where(c => (string?)c.MxCell.Attribute("edge") == "1"
                         && originalDrawnRelationIds.Contains(c.Id)
                         && !kept.Contains(c.Id)
                         && !string.Equals(Attr(c.Wrapper, "s2g_rel"), "none", StringComparison.OrdinalIgnoreCase)).ToList())
            {
                var style = SchematicInterpreter.Style((string?)cell.MxCell.Attribute("style"));
                var width = double.TryParse(style.GetValueOrDefault("strokeWidth"), NumberStyles.Float, CultureInfo.InvariantCulture, out var w) ? w : 1;
                if (style.GetValueOrDefault("dashed") != "1" && width >= mapping!.FlowLines.MinStrokeWidth)
                    continue;

                var wrapper = cell.Wrapper;
                if (wrapper == cell.MxCell)
                {
                    var mx = cell.MxCell;
                    wrapper = new XElement("object", new XAttribute("id", cell.Id), new XAttribute("label", (string?)mx.Attribute("value") ?? string.Empty));
                    mx.ReplaceWith(wrapper);
                    mx.SetAttributeValue("id", null);
                    mx.SetAttributeValue("value", null);
                    wrapper.Add(mx);
                }

                Set(wrapper, "s2g_rel", "none");
            }
        }

        using var stream = new MemoryStream();
        using (var writer = System.Xml.XmlWriter.Create(stream, new System.Xml.XmlWriterSettings { Indent = true, OmitXmlDeclaration = true, Encoding = new UTF8Encoding(false) }))
            doc.Save(writer);
        return stream.ToArray();
    }

    private static XElement? FindDiagram(XElement mxfile)
    {
        var diagrams = mxfile.Elements("diagram").ToList();
        return diagrams.FirstOrDefault(d => (string?)d.Attribute("name") == PreferredPage) ?? diagrams.FirstOrDefault();
    }

    internal static (string? Page, XElement? GraphModel, string? Error) SelectPage(XElement mxfile)
    {
        var diagrams = mxfile.Elements("diagram").ToList();
        if (diagrams.Count == 0)
        {
            // An uncompressed single page may also come without <diagram>.
            var direct = mxfile.Element("mxGraphModel");
            return (null, direct, direct is null ? "Die drawio-Datei enthält keine Seite." : null);
        }

        var diagram = diagrams.FirstOrDefault(d => (string?)d.Attribute("name") == PreferredPage) ?? diagrams[0];
        var name = (string?)diagram.Attribute("name");
        var graphModel = diagram.Element("mxGraphModel");
        if (graphModel is not null)
            return (name, graphModel, null);

        var text = diagram.Value.Trim();
        if (text.Length == 0)
            return (name, null, $"Seite '{name}' ist leer.");
        try
        {
            var xml = Decompress(text);
            var parsed = ParseXml(xml).Root!;
            return (name, parsed, null);
        }
        catch (Exception ex) when (ex is FormatException or InvalidDataException or System.Xml.XmlException)
        {
            return (name, null, $"Seite '{name}' ist komprimiert und konnte nicht gelesen werden: {ex.Message}");
        }
    }

    /// <summary>
    /// draw.io compression: base64 of raw deflate of the URL-encoded XML. Inflating stops past
    /// <see cref="MaxCharacters"/> (<see cref="InvalidDataException"/>): a small page must not unpack into gigabytes.
    /// </summary>
    public static string Decompress(string text)
    {
        var bytes = Convert.FromBase64String(text);
        using var input = new MemoryStream(bytes);
        using var deflate = new DeflateStream(input, CompressionMode.Decompress);
        using var reader = new StreamReader(deflate, Encoding.UTF8);
        var raw = new StringBuilder();
        var chunk = new char[81920];
        int read;
        while ((read = reader.Read(chunk, 0, chunk.Length)) > 0)
        {
            if (raw.Length + read > MaxCharacters)
                throw new InvalidDataException($"Die Seite ist entpackt größer als {MaxCharacters / (1024 * 1024)} Mio. Zeichen.");
            raw.Append(chunk, 0, read);
        }

        return Uri.UnescapeDataString(raw.ToString());
    }

    /// <summary>
    /// Reads drawio XML of an upload: without DTD (draw.io never writes one; it would expand entities), without
    /// external resources and with at most <see cref="MaxCharacters"/> characters (<see cref="XmlException"/>).
    /// </summary>
    internal static XDocument ParseXml(byte[] drawio) => ParseXml(Encoding.UTF8.GetString(drawio).TrimStart('﻿'));

    private static XDocument ParseXml(string xml)
    {
        using var reader = XmlReader.Create(new StringReader(xml), new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit,
            XmlResolver = null,
            MaxCharactersInDocument = MaxCharacters,
            IgnoreWhitespace = true,
        });
        return XDocument.Load(reader);
    }

    internal static List<Cell> ReadCells(XElement graphModel)
    {
        var root = graphModel.Element("root");
        var result = new List<Cell>();
        if (root is null)
            return result;
        foreach (var child in root.Elements())
        {
            if (child.Name.LocalName is "object" or "UserObject")
            {
                var mx = child.Element("mxCell");
                var id = (string?)child.Attribute("id");
                if (mx is null || id is null)
                    continue;
                result.Add(new Cell(id, child, mx, (string?)mx.Attribute("parent")));
            }
            else if (child.Name.LocalName == "mxCell" && (string?)child.Attribute("id") is { } id)
            {
                result.Add(new Cell(id, child, child, (string?)child.Attribute("parent")));
            }
        }

        return result;
    }

    internal static string? Attr(XElement e, string name)
    {
        var value = (string?)e.Attribute(name);
        return string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    }

    private static void Set(XElement e, string name, string? value) =>
        e.SetAttributeValue(name, string.IsNullOrEmpty(value) ? null : value);

    internal static List<string> Split(string? value, char separator) =>
        value is null ? [] : [.. value.Split(separator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)];

    internal static string? PlainLabel(Cell cell)
    {
        var raw = (string?)cell.Wrapper.Attribute("label") ?? (string?)cell.MxCell.Attribute("value");
        if (string.IsNullOrWhiteSpace(raw))
            return null;
        var text = Regex.Replace(raw, "<br\\s*/?>", " ", RegexOptions.IgnoreCase);
        text = Regex.Replace(text, "<[^>]+>", string.Empty);
        text = System.Net.WebUtility.HtmlDecode(text);
        return Regex.Replace(text, "\\s+", " ").Trim();
    }

    internal static CellBounds? Bounds(Cell cell, IReadOnlyDictionary<string, Cell> byId)
    {
        var geometry = cell.MxCell.Element("mxGeometry");
        if (geometry is null)
            return null;
        double D(XElement g, string n) => double.TryParse((string?)g.Attribute(n), NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : 0;
        var x = D(geometry, "x");
        var y = D(geometry, "y");
        var parent = cell.Parent;
        var guard = 0;
        while (parent is not null && byId.TryGetValue(parent, out var p) && guard++ < 50)
        {
            var pg = p.MxCell.Element("mxGeometry");
            if (pg is null || (string?)p.MxCell.Attribute("vertex") != "1")
                break;
            x += D(pg, "x");
            y += D(pg, "y");
            parent = p.Parent;
        }

        return new CellBounds(x, y, D(geometry, "width"), D(geometry, "height"));
    }
}
