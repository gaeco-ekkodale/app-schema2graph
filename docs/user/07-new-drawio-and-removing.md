# Corrected drawio, new drawio, removing a plant

## Downloading the corrected drawio

**⋯ → Korrigiertes Schema herunterladen (drawio)** in the header downloads the drawio with all corrections of the
review (classes, names, data points, status as cell attributes). Useful to bring corrections back to the source or
to improve the AI process. **⋯ → Original-PDF herunterladen** downloads the original.

## Uploading a new drawio („Neue Fassung des Schemas einlesen“)

If the schematic was redrawn or improved by the AI process, **⋯ → Neue Fassung des Schemas einlesen…** (header,
(3) in the [overview](03-check-the-model.md#the-screen)) loads the new version into the same plant:

- The new drawio is interpreted as on import and checked against the PDF.
- Your corrections from the review are kept **per element** (the element is recognised by its cell id).
  Corrections of elements that no longer exist are dropped.
- Then go through step 1 again and write again in step 3 – the planned changes show what changes in the graph.

The same applies after a **change of the mapping** by the administration: open the plant, upload the same drawio
again with *Neue Fassung des Schemas einlesen* – it is interpreted with the new mapping –, check the result, write
again.

## Removing a plant

**⋯ → Anlage entfernen…** (remove plant) in the header opens a red confirmation box below the header:

1. „Anlage G318 aus Schema2Graph entfernen? …“ – **Entfernen** (remove) deletes the import (PDF, drawio,
   corrections) from the app; **Abbrechen** (cancel) or Escape keeps it.
2. If the plant has been written, the box offers **Auch aus dem Gebäudegraph entfernen** (also remove from the
   building graph): ticked, all nodes and relations of the plant and its BACtwin links are removed from the graph
   as well; unticked (the default), the graph stays unchanged.

Without removing it from the graph, the plant stays in the graph but can no longer be maintained through the app.
