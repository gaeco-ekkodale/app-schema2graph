// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

namespace Gaeco.Schema2Graph.Domain.Schema2Graph;

public enum ElementKind
{
    Plant,
    System,
    Space,
    Sensor,
    Actuator,

    /// <summary>Equipment and junctions (connectables).</summary>
    Equipment,
    VirtualProperty,
    Unclassified,
    Excluded,
}

/// <summary>
/// Kind of an element and the checks of the profile and the review (checks 1 and 3 of
/// docs/developer/01-architecture.md).
/// </summary>
public static class ModelChecks
{
    public const string DefaultPlantClass = "AirHandlingUnit";

    public static ElementKind KindOf(PlantElement e, S223Ontology ontology)
    {
        if (e.Status == ElementStatus.Excluded)
            return ElementKind.Excluded;
        if (e.IsPlant)
            return ElementKind.Plant;
        if (e.IsVirtualProperty)
            return ElementKind.VirtualProperty;
        if (e.IsUnclassified || e.Classes.Any(c => !ontology.IsClass(S2g.S223Class(c))))
            return ElementKind.Unclassified;
        var first = S2g.S223Class(e.Classes[0]);
        if (ontology.IsA(first, S2g.Sensor))
            return ElementKind.Sensor;
        if (ontology.IsA(first, S2g.Actuator))
            return ElementKind.Actuator;
        if (ontology.IsA(first, S2g.System))
            return ElementKind.System;
        if (ontology.IsA(first, S2g.PhysicalSpace))
            return ElementKind.Space;
        return ElementKind.Equipment;
    }

    /// <summary>The 223P class IRI of the plant.</summary>
    public static string PlantClassIri(PlantElement plant) => S2g.S223Class(plant.PlantClass ?? DefaultPlantClass);

    /// <summary>All findings on the model (without PDF and location): parse issues plus profile and review checks.</summary>
    public static List<Issue> Check(PlantModel model, S223Ontology ontology)
    {
        var issues = new List<Issue>(model.ParseIssues);
        var keys = model.Elements.ToDictionary(e => e.Key, StringComparer.Ordinal);

        foreach (var e in model.Elements)
        {
            if (e.Status == ElementStatus.Excluded)
                continue;

            if (e.IsPlant)
            {
                if (!ontology.IsClass(PlantClassIri(e)))
                    issues.Add(new Issue("class-unknown", IssueSeverity.Error, e.Key, $"Anlagenklasse '{e.PlantClass}' gibt es in 223P nicht."));
                continue;
            }

            if (e.IsVirtualProperty)
            {
                if (e.DataPoints.Count == 0)
                    issues.Add(new Issue("virtual-without-datapoint", IssueSeverity.Warning, e.Key, $"Virtueller Datenpunkt '{e.Name}' ohne Datenpunkt-ID."));
                continue;
            }

            foreach (var c in e.Classes.Where(c => c != PlantModel.UnclassifiedClass && !ontology.IsClass(S2g.S223Class(c))))
                issues.Add(new Issue("class-unknown", IssueSeverity.Error, e.Key, $"Klasse '{c}' von '{e.Name}' gibt es in 223P ({S2g.S223}) nicht."));

            if (e.IsUnclassified || e.Status == ElementStatus.Unclassified)
                issues.Add(new Issue("unclassified", IssueSeverity.Error, e.Key, $"'{e.Name}' ist nicht klassifiziert (E1)."));
            if (e.Status == ElementStatus.Check)
                issues.Add(new Issue("to-check", IssueSeverity.Error, e.Key, $"'{e.Name}' ist als fachlich zu prüfen markiert (E2){(e.Note is null ? "" : ": " + e.Note)}."));

            var kind = KindOf(e, ontology);
            if (e.Classes.Count > 1 && kind != ElementKind.Sensor)
                issues.Add(new Issue("multiple-classes", IssueSeverity.Error, e.Key, $"Nur Sensoren dürfen mehrere Klassen tragen ('{e.Name}': {string.Join(", ", e.Classes)})."));
            if (kind == ElementKind.Sensor && e.Classes.Any(c => !ontology.IsA(S2g.S223Class(c), S2g.Sensor)))
                issues.Add(new Issue("multiple-classes", IssueSeverity.Error, e.Key, $"Alle Klassen von '{e.Name}' müssen Sensoren sein."));

            if (kind is not (ElementKind.Space or ElementKind.System) && e.Pdf is null)
                issues.Add(new Issue("pdf-position-missing", IssueSeverity.Warning, e.Key, $"'{e.Name}' hat keine Quellposition im PDF (s2g_pdf)."));

            if (e.Container is { } container
                && (!keys.TryGetValue(container, out var c2) || KindOf(c2, ontology) is not (ElementKind.Plant or ElementKind.System or ElementKind.Equipment)))
                issues.Add(new Issue("container-unknown", IssueSeverity.Error, e.Key, $"Container '{container}' von '{e.Name}' ist keine Anlage, kein System und kein Gerät."));

            if (kind == ElementKind.Sensor)
            {
                var observed = model.Relations.Where(r => r.Rel == "observes" && r.From == e.Key).ToList();
                if (observed.Count != 1)
                    issues.Add(new Issue("sensor-location", IssueSeverity.Error, e.Key,
                        $"Sensor '{e.Name}' braucht genau eine observes-Kante zum Messort (gefunden: {observed.Count})."));
            }

            if (kind == ElementKind.Actuator && !model.Relations.Any(r => r.Rel == "actuates" && r.From == e.Key))
                issues.Add(new Issue("actuator-target", IssueSeverity.Warning, e.Key, $"Aktor '{e.Name}' stellt kein Element (actuates fehlt)."));
        }

        foreach (var r in model.Relations)
        {
            if (!keys.TryGetValue(r.From, out var from) || !keys.TryGetValue(r.To, out var to))
            {
                if (r.From.Length > 0 && r.To.Length > 0)
                    issues.Add(new Issue("relation-end", IssueSeverity.Error, r.From, $"{r.Rel}: Element '{(keys.ContainsKey(r.From) ? r.To : r.From)}' gibt es nicht."));
                continue;
            }

            if (from.Status == ElementStatus.Excluded || to.Status == ElementStatus.Excluded)
                issues.Add(new Issue("relation-excluded", IssueSeverity.Error, r.From, $"{r.Rel} {r.From} → {r.To} verbindet ein ausgeschlossenes Element."));
        }

        var duplicates = model.Elements.Where(e => e.Status != ElementStatus.Excluded)
            .SelectMany(e => e.DataPoints.Select(dp => (dp, e.Key))).GroupBy(x => x.dp).Where(g => g.Count() > 1);
        foreach (var d in duplicates)
            issues.Add(new Issue("datapoint-duplicate", IssueSeverity.Warning, d.First().Key, $"Datenpunkt {d.Key} ist mehreren Elementen zugeordnet: {string.Join(", ", d.Select(x => x.Key))}."));

        return issues;
    }
}
