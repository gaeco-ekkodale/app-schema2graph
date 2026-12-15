// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

using System.Security.Cryptography;
using System.Text.RegularExpressions;
using UglyToad.PdfPig;
using UglyToad.PdfPig.DocumentLayoutAnalysis.WordExtractor;

namespace Gaeco.Schema2Graph.Domain.Schema2Graph;

/// <summary>A token of the PDF that looks like a data point id, with its position (PDF points, origin top left).</summary>
public sealed record PdfToken(string Id, PdfBox Box);

/// <summary>A word of the PDF as printed (rotated text reads reversed), axis-aligned box (PDF points, origin top left).</summary>
public sealed record PdfWord(string Text, PdfBox Box)
{
    public double CenterX => Box.X + Box.W / 2;

    public double CenterY => Box.Y + Box.H / 2;
}

/// <summary>What the app knows about the uploaded PDF (stored with the import).</summary>
public sealed class PdfInfo
{
    public string Sha256 { get; set; } = string.Empty;

    public int PageCount { get; set; }

    public int LetterCount { get; set; }

    /// <summary>False for a scanned PDF (no vector text) - rejected.</summary>
    public bool HasVectorText { get; set; }

    public double PageWidth { get; set; }

    public double PageHeight { get; set; }

    /// <summary>Tokens of the form letters + digits (<c>L11</c>, <c>SV3</c>), rotated text already turned around.</summary>
    public List<PdfToken> Tokens { get; set; } = [];

    /// <summary>Every word of page 1 (locating the elements, docs/developer/01-architecture.md).</summary>
    public List<PdfWord> Words { get; set; } = [];

    public string? Title { get; set; }

    public string? PlanDate { get; set; }

    public string? Author { get; set; }

    /// <summary>Plant name from the title block (<c>RLT-Anlage G318</c> -> <c>G318</c>), the default plant key.</summary>
    public string? PlantName { get; set; }

    /// <summary>Plant designation of the title block (<c>RLT-Anlage G318</c>).</summary>
    public string? PlantTitle { get; set; }

    public string? Error { get; set; }
}

/// <summary>
/// Reads the schematic PDF with PdfPig: vector text, data point ids, title block (check 2 of
/// docs/developer/01-architecture.md).
/// </summary>
public static partial class PdfCheck
{
    /// <summary>Below this many letters a PDF counts as scanned.</summary>
    public const int MinLetters = 20;

    /// <summary>The largest PDF upload (G318: 0.5 MB).</summary>
    public const int MaxBytes = 32 * 1024 * 1024;

    /// <summary>The most pages of a schematic PDF.</summary>
    public const int MaxPages = 20;

    /// <summary>How long reading the pages of a PDF may take.</summary>
    public static readonly TimeSpan MaxReadTime = TimeSpan.FromSeconds(30);

    [GeneratedRegex("^[A-Z]{1,3}[0-9]{1,4}$")]
    private static partial Regex IdPattern();

    [GeneratedRegex("^[0-9]{1,4}[A-Z]{1,3}$")]
    private static partial Regex ReversedIdPattern();

    [GeneratedRegex(@"\b(\d{2}\.\d{2}\.\d{4})\b")]
    private static partial Regex DatePattern();

    [GeneratedRegex(@"(\S*Anlage)\s+([A-Z]{1,4}\d{1,5})\b")]
    private static partial Regex PlantPattern();

    [GeneratedRegex(@"Planname:\s*(.+?)(?:\s{2,}|$)")]
    private static partial Regex TitlePattern();

    /// <summary>True when the content starts with the PDF header <c>%PDF-</c>; nothing else is read or served as PDF.</summary>
    public static bool IsPdf(ReadOnlySpan<byte> content) => content.StartsWith("%PDF-"u8);

    /// <summary>
    /// Reads an uploaded PDF within the limits <see cref="MaxPages"/> and <paramref name="maxReadTime"/>
    /// (default <see cref="MaxReadTime"/>, checked after each page); a PDF beyond them gets <see cref="PdfInfo.Error"/>.
    /// </summary>
    public static PdfInfo Read(byte[] pdf, TimeSpan? maxReadTime = null)
    {
        var info = new PdfInfo { Sha256 = Convert.ToHexStringLower(SHA256.HashData(pdf)) };
        if (!IsPdf(pdf))
        {
            info.Error = "Die Datei ist kein PDF (der Kopf %PDF- fehlt).";
            return info;
        }

        try
        {
            using var document = PdfDocument.Open(pdf);
            info.PageCount = document.NumberOfPages;
            if (info.PageCount > MaxPages)
            {
                info.Error = $"Das PDF hat {info.PageCount} Seiten, ein Anlagenschema höchstens {MaxPages}.";
                return info;
            }

            var budget = maxReadTime ?? MaxReadTime;
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var lines = new List<string>();
            var placed = new List<(string Text, double X, double Top)>();
            foreach (var page in document.GetPages())
            {
                if (page.Number == 1)
                {
                    info.PageWidth = page.Width;
                    info.PageHeight = page.Height;
                }

                info.LetterCount += page.Letters.Count(l => !string.IsNullOrWhiteSpace(l.Value));
                foreach (var word in page.GetWords(NearestNeighbourWordExtractor.Instance))
                {
                    var text = word.Text.Trim();
                    if (text.Length == 0)
                        continue;
                    lines.Add(text);
                    var aligned = AxisAligned(word.BoundingBox, page.Number, page.Height);
                    if (page.Number == 1)
                    {
                        placed.Add((text, word.BoundingBox.Left, page.Height - word.BoundingBox.Top));
                        info.Words.Add(new PdfWord(text, aligned));
                    }
                    var id = IdPattern().IsMatch(text) ? text
                        : ReversedIdPattern().IsMatch(text) ? new string([.. text.Reverse()])
                        : null;
                    if (id is null)
                        continue;
                    info.Tokens.Add(new PdfToken(id, aligned));
                }

                if (clock.Elapsed > budget)
                {
                    info.Error = $"Das PDF ist zu aufwendig: das Lesen dauerte bis Seite {page.Number} länger als {budget.TotalSeconds:0} s.";
                    return info;
                }
            }

            info.HasVectorText = info.LetterCount >= MinLetters;
            var all = string.Join(' ', lines);
            info.PlanDate = DatePattern().Match(all) is { Success: true } d ? d.Groups[1].Value : null;
            if (PlantPattern().Match(all) is { Success: true } p)
            {
                info.PlantName = p.Groups[2].Value;
                info.PlantTitle = $"{p.Groups[1].Value} {p.Groups[2].Value}";
            }
            info.Title = FieldBelow(placed, "Planname:");
            info.Author = FieldBelow(placed, "Gezeichnet/geprüft:") ?? FieldBelow(placed, "Gezeichnet:");
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            info.Error = $"Die PDF-Datei konnte nicht gelesen werden: {ex.Message}";
        }

        return info;
    }

    /// <summary>Axis-aligned box of a (possibly rotated) PdfPig rectangle, origin top left.</summary>
    private static PdfBox AxisAligned(UglyToad.PdfPig.Core.PdfRectangle r, int page, double pageHeight)
    {
        var xs = new[] { r.TopLeft.X, r.TopRight.X, r.BottomLeft.X, r.BottomRight.X };
        var ys = new[] { r.TopLeft.Y, r.TopRight.Y, r.BottomLeft.Y, r.BottomRight.Y };
        var (x0, x1, y0, y1) = (xs.Min(), xs.Max(), ys.Min(), ys.Max());
        return new PdfBox(page, x0, pageHeight - y1, x1 - x0, y1 - y0);
    }

    /// <summary>
    /// A field of the title block: the words right of and up to 25 pt below its label (e.g. "Planname:" ->
    /// "Datenpunkte Lüftung"), top to bottom, left to right.
    /// </summary>
    private static string? FieldBelow(List<(string Text, double X, double Top)> words, string label)
    {
        var at = words.FindIndex(w => w.Text.Equals(label, StringComparison.OrdinalIgnoreCase));
        if (at < 0)
            return null;
        var (_, x, top) = words[at];
        var value = words.Where(w => w.X >= x - 1 && w.Top > top + 1 && w.Top <= top + 25 && !w.Text.EndsWith(':'))
            .OrderBy(w => Math.Round(w.Top)).ThenBy(w => w.X).Select(w => w.Text);
        var joined = string.Join(' ', value).Trim();
        return joined.Length == 0 ? null : joined;
    }

    /// <summary>
    /// Check 2: vector text present; every data point id of the model occurs in the PDF; ids of the PDF with the
    /// prefixes the model uses but without element are open items.
    /// </summary>
    public static IEnumerable<Issue> Check(PdfInfo pdf, PlantModel model, IReadOnlyCollection<string>? ignored = null)
    {
        if (pdf.Error is not null)
        {
            yield return new Issue("pdf-invalid", IssueSeverity.Error, null, pdf.Error);
            yield break;
        }

        if (!pdf.HasVectorText)
        {
            yield return new Issue("pdf-scanned", IssueSeverity.Error, null,
                $"Die PDF enthält keinen Vektortext ({pdf.LetterCount} Zeichen) - ein gescanntes Schema wird nicht unterstützt.");
            yield break;
        }

        var inPdf = pdf.Tokens.Select(t => t.Id).ToHashSet(StringComparer.Ordinal);
        foreach (var element in model.Elements)
        foreach (var dp in element.DataPoints.Where(dp => !inPdf.Contains(dp)))
            yield return new Issue("datapoint-not-in-pdf", IssueSeverity.Error, element.Key, $"Datenpunkt {dp} von '{element.Name}' kommt im PDF nicht vor.");

        var prefixes = model.DataPointIds.Select(Prefix).Where(p => p.Length > 0).ToHashSet(StringComparer.Ordinal);
        var inModel = model.DataPointIds.ToHashSet(StringComparer.Ordinal);
        foreach (var id in inPdf.Where(id => prefixes.Contains(Prefix(id)) && !inModel.Contains(id)).Order(StringComparer.Ordinal))
        {
            if (ignored?.Contains(id) == true)
                yield return new Issue("ignored-datapoint", IssueSeverity.Info, null, $"Datenpunkt {id} steht im PDF und wird bewusst ignoriert.");
            else
                yield return new Issue("open-datapoint", IssueSeverity.Error, null,
                    $"Datenpunkt {id} steht im PDF, ist aber keinem Element zugeordnet: einem Element zuordnen oder ignorieren.");
        }
    }

    /// <summary>The data point ids of the PDF that have one of the prefixes the model uses (<c>L</c>, <c>SV</c>).</summary>
    public static IReadOnlyList<string> DataPointIds(PdfInfo pdf, PlantModel model)
    {
        var prefixes = model.DataPointIds.Select(Prefix).Where(p => p.Length > 0).ToHashSet(StringComparer.Ordinal);
        return [.. pdf.Tokens.Select(t => t.Id).Where(id => prefixes.Contains(Prefix(id))).Distinct().Order(StringComparer.Ordinal)];
    }

    private static string Prefix(string id) => new([.. id.TakeWhile(char.IsLetter)]);
}
