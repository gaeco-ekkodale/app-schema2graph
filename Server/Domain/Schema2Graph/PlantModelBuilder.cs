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

/// <summary>
/// The plant model of an upload: the schematic drawio interpreted with the mapping (or, for a drawio in the
/// semantic profile s2g/1, parsed as such) and every element located in the PDF.
/// </summary>
public static class PlantModelBuilder
{
    public static PlantModel Build(byte[] drawio, PdfInfo pdf, SchematicMapping mapping, S223Ontology ontology, string? plantName)
    {
        var model = DrawioProfile.IsProfile(drawio)
            ? DrawioProfile.Parse(drawio, ontology)
            : SchematicInterpreter.Interpret(drawio, mapping, plantName);
        if (!model.ParseIssues.Any(i => i.Code == "drawio-invalid"))
            SourceLocator.Locate(model, pdf, mapping);
        return model;
    }

    /// <summary>Name of the plant from the title block of the PDF (<c>RLT-Anlage G318</c>), else the plant key.</summary>
    public static string PlantName(PdfInfo pdf, string plantKey) => pdf.PlantTitle ?? plantKey;
}
