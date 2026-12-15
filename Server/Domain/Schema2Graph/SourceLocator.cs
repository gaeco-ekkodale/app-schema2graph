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

/// <summary>Linear map drawio → PDF per axis (<c>pdf = A·drawio + B</c>).</summary>
public sealed record AxisMap(double Ax, double Bx, double Ay, double By, int Anchors)
{
    public (double X, double Y) Apply(double x, double y) => (Ax * x + Bx, Ay * y + By);
}

/// <summary>
/// Locates every element of the schematic drawio in the PDF (source box for the viewer),
/// docs/developer/01-architecture.md "Locating elements in the PDF": anchors over the data point column, a
/// linear map drawio → PDF, snapping to the symbol text or the label words of the PDF. A box given by
/// <c>s2g_pdf</c> is kept.
/// </summary>
public static partial class SourceLocator
{
    private const double AnchorColumnTolerance = 12;
    private const double SnapRadius = 40;
    private const double LabelRadius = 150;
    private const double ClusterRadius = 45;
    private const int GenericTokenCount = 4;

    [GeneratedRegex("[^a-z0-9]")]
    private static partial Regex NonAlphanumeric();

    public static AxisMap? Locate(PlantModel model, PdfInfo pdf, SchematicMapping mapping)
    {
        var words = pdf.Words.Where(w => w.Box.Page == 1).ToList();
        if (words.Count == 0)
            return null;

        var tokens = pdf.Tokens.GroupBy(t => t.Id).ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);
        foreach (var e in model.Elements)
            foreach (var dp in e.DataPoints)
                if (tokens.TryGetValue(dp, out var token) && !e.PdfDataPoints.ContainsKey(dp))
                    e.PdfDataPoints[dp] = token.Box;

        var symbolTexts = mapping.Symbols.Where(s => s.Match.Text is not null).Select(s => s.Match.Text!).ToHashSet(StringComparer.Ordinal);
        var located = model.Elements.Where(e => e.Bounds is not null && !e.IsPlant).ToList();
        string? SymbolText(PlantElement e) => e.Label is { } l && symbolTexts.Contains(l) ? l : null;

        // 1. anchors: the symbol text of an element with a data point stands in the column of its id
        var anchors = new List<((double X, double Y) Drawio, (double X, double Y) Pdf)>();
        foreach (var e in located)
        {
            if (SymbolText(e) is not { } text)
                continue;
            var token = e.DataPoints.Select(d => tokens.GetValueOrDefault(d)).FirstOrDefault(t => t is not null);
            if (token is null)
                continue;
            var column = token.Box.X + token.Box.W / 2;
            var word = words.Where(w => w.Text == text && w.CenterY < token.Box.Y)
                .OrderBy(w => Math.Abs(w.CenterX - column)).FirstOrDefault();
            if (word is not null && Math.Abs(word.CenterX - column) <= AnchorColumnTolerance)
                anchors.Add((Center(e.Bounds!), (word.CenterX, word.CenterY)));
        }

        // 2. linear map, outliers dropped; re-anchor every symbol-text element at the nearest equal word
        var map = Fit(anchors);
        for (var round = 0; round < 2 && map is not null; round++)
        {
            var again = new List<((double X, double Y) Drawio, (double X, double Y) Pdf)>();
            foreach (var e in located)
            {
                if (SymbolText(e) is not { } text)
                    continue;
                var p = map.Apply(Center(e.Bounds!).X, Center(e.Bounds!).Y);
                var word = Nearest(words.Where(w => w.Text == text), p);
                if (word is not null && Distance(p, (word.CenterX, word.CenterY)) <= SnapRadius)
                    again.Add((Center(e.Bounds!), (word.CenterX, word.CenterY)));
            }

            map = Fit(again) ?? map;
        }

        if (map is null)
            return null;

        // 3. boxes
        var normalized = words.Select(w => (Word: w, Forward: Normalize(w.Text), Backward: Normalize(new string([.. w.Text.Reverse()])))).ToList();
        foreach (var e in located.Where(e => e.Pdf is null))
        {
            var b = e.Bounds!;
            var p = map.Apply(b.X + b.W / 2, b.Y + b.H / 2);
            if (SymbolText(e) is { } text && Nearest(words.Where(w => w.Text == text), p) is { } word
                && Distance(p, (word.CenterX, word.CenterY)) <= SnapRadius)
            {
                e.Pdf = Pad(word.Box, 3);
                continue;
            }

            // Elements without data point whose predicted symbol lies next to the label get the union of
            // symbol and label. A prediction further away is less precise than the label words, and elements
            // with data points are already placed by their label, so for them the label box is widened by
            // SymbolMargin on every side to bring the symbol next to it into the zoom.
            var symbol = Predicted(b, p, map);
            e.Pdf = LabelBox(e.Name, p, normalized) is { } label
                ? (e.DataPoints.Count == 0 && Gap(label, symbol) <= SymbolGap ? Union(label, symbol) : Pad(label, SymbolMargin))
                : symbol;
        }

        return map;
    }

    /// <summary>The words of the element name near the predicted position: the cluster with most distinct name words.</summary>
    private static PdfBox? LabelBox(string name, (double X, double Y) p, List<(PdfWord Word, string Forward, string Backward)> words)
    {
        var tokens = Regex.Split(name, @"[\s\-–/().,:]+").Select(Normalize).Where(t => t.Length >= 3).Distinct().ToList();
        if (tokens.Count == 0)
            return null;

        // a word matches a name token exactly or as part of a compound word covering at least half of it
        // ("Außenluft" in "Außenluftfilter"), not as a short fragment ("Feuchte" in "Dampfbefeuchter")
        string? Hit(string w)
        {
            if (w.Length < 3)
                return null;
            return tokens.FirstOrDefault(t => t == w
                || (Math.Min(t.Length, w.Length) >= 4 && 2 * Math.Min(t.Length, w.Length) >= Math.Max(t.Length, w.Length)
                    && (t.Contains(w, StringComparison.Ordinal) || w.Contains(t, StringComparison.Ordinal))));
        }

        var matches = words.Select(x => (x.Word, Token: Hit(x.Forward) ?? Hit(x.Backward), Exact: tokens.Contains(x.Forward) || tokens.Contains(x.Backward)))
            .Where(x => x.Token is not null).ToList();
        // a part of a compound word counts as 1.5 times as far away as an exact word
        double Reach((PdfWord Word, string? Token, bool Exact) m) => Distance(p, (m.Word.CenterX, m.Word.CenterY)) * (m.Exact ? 1 : 1.5);
        // generic = a token the PDF prints as its own word several times ("Zuluft", "Simulation")
        var frequency = tokens.ToDictionary(t => t, t => words.Count(x => x.Forward == t || x.Backward == t), StringComparer.Ordinal);
        bool Specific(string token) => frequency[token] < GenericTokenCount;
        var specific = matches.Where(m => Specific(m.Token!)).ToList();
        if (specific.Count == 0)
            return null; // only generic words ("Zuluft", "Simulation") - the predicted box is better

        var best = specific
            .Where(m => Reach(m) <= LabelRadius)
            .Select(m =>
            {
                var cluster = matches.Where(o => Distance((m.Word.CenterX, m.Word.CenterY), (o.Word.CenterX, o.Word.CenterY)) <= ClusterRadius).ToList();
                return (Cluster: cluster, Distinct: cluster.Select(c => c.Token).Distinct().Count(), D: Reach(m));
            })
            .OrderByDescending(x => x.Distinct).ThenBy(x => x.D).FirstOrDefault();
        if (best.Cluster is null)
            return null;

        // one word per specific name token, the one nearest to the prediction (generic words only score the cluster)
        var chosen = best.Cluster.Where(c => Specific(c.Token!)).GroupBy(c => c.Token)
            .Select(g => g.OrderBy(c => Distance((c.Word.CenterX, c.Word.CenterY), p)).First().Word).ToList();
        var x0 = chosen.Min(w => w.Box.X);
        var y0 = chosen.Min(w => w.Box.Y);
        var x1 = chosen.Max(w => w.Box.X + w.Box.W);
        var y1 = chosen.Max(w => w.Box.Y + w.Box.H);
        return Pad(new PdfBox(1, x0, y0, x1 - x0, y1 - y0), 3);
    }

    private const double SymbolGap = 25;
    private const double SymbolMargin = 12;

    /// <summary>Distance between two boxes (0 when they overlap).</summary>
    private static double Gap(PdfBox a, PdfBox b)
    {
        var dx = Math.Max(0, Math.Max(a.X - (b.X + b.W), b.X - (a.X + a.W)));
        var dy = Math.Max(0, Math.Max(a.Y - (b.Y + b.H), b.Y - (a.Y + a.H)));
        return Math.Sqrt(dx * dx + dy * dy);
    }

    private static PdfBox Union(PdfBox a, PdfBox b)
    {
        var x0 = Math.Min(a.X, b.X);
        var y0 = Math.Min(a.Y, b.Y);
        var x1 = Math.Max(a.X + a.W, b.X + b.W);
        var y1 = Math.Max(a.Y + a.H, b.Y + b.H);
        return new PdfBox(a.Page, x0, y0, x1 - x0, y1 - y0);
    }

    private static PdfBox Predicted(CellBounds b, (double X, double Y) p, AxisMap map)
    {
        var w = Math.Max(16, Math.Abs(b.W * map.Ax));
        var h = Math.Max(16, Math.Abs(b.H * map.Ay));
        return new PdfBox(1, p.X - w / 2, p.Y - h / 2, w, h);
    }

    /// <summary>Least squares per axis; anchors further off than 3 × the median residual (at least 15 pt) are dropped once.</summary>
    internal static AxisMap? Fit(List<((double X, double Y) Drawio, (double X, double Y) Pdf)> anchors)
    {
        if (anchors.Count < 3)
            return null;
        var map = Solve(anchors);
        if (map is null)
            return null;
        var residuals = anchors.Select(a => Distance(map.Apply(a.Drawio.X, a.Drawio.Y), a.Pdf)).ToList();
        var median = residuals.Order().ElementAt(residuals.Count / 2);
        var limit = Math.Max(15, 3 * median);
        var kept = anchors.Where((_, i) => residuals[i] <= limit).ToList();
        return kept.Count >= 3 && kept.Count < anchors.Count ? Solve(kept) ?? map : map;
    }

    private static AxisMap? Solve(List<((double X, double Y) Drawio, (double X, double Y) Pdf)> anchors)
    {
        static (double A, double B)? Line(IReadOnlyList<double> x, IReadOnlyList<double> y)
        {
            var mx = x.Average();
            var my = y.Average();
            var sxx = x.Sum(v => (v - mx) * (v - mx));
            if (sxx < 1e-6)
                return null;
            var a = x.Zip(y).Sum(v => (v.First - mx) * (v.Second - my)) / sxx;
            return (a, my - a * mx);
        }

        var lx = Line([.. anchors.Select(a => a.Drawio.X)], [.. anchors.Select(a => a.Pdf.X)]);
        var ly = Line([.. anchors.Select(a => a.Drawio.Y)], [.. anchors.Select(a => a.Pdf.Y)]);
        return lx is null || ly is null ? null : new AxisMap(lx.Value.A, lx.Value.B, ly.Value.A, ly.Value.B, anchors.Count);
    }

    /// <summary>Lower case letters and digits only (umlauts and unreadable characters dropped on both sides).</summary>
    internal static string Normalize(string text)
    {
        // umlauts are dropped, not folded: the PDF often carries them as unreadable glyphs
        return NonAlphanumeric().Replace(text.ToLowerInvariant(), string.Empty);
    }

    private static PdfWord? Nearest(IEnumerable<PdfWord> words, (double X, double Y) p) =>
        words.OrderBy(w => Distance(p, (w.CenterX, w.CenterY))).FirstOrDefault();

    private static PdfBox Pad(PdfBox b, double pad) => new(b.Page, b.X - pad, b.Y - pad, b.W + 2 * pad, b.H + 2 * pad);

    private static (double X, double Y) Center(CellBounds b) => (b.X + b.W / 2, b.Y + b.H / 2);

    private static double Distance((double X, double Y) a, (double X, double Y) b) => Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));
}
