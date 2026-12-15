# Step 3 – Check and write („Prüfen & Schreiben“)

## Checks

When the step opens, all checks run: drawio, PDF check, open items, location and the **Prüfung der Anlagenregeln**
(check of the plant rules – technically a SHACL validation against the rules of 223P in the pinned version of the
standard). **Erneut prüfen** (check again) repeats them.

Example with open items:

| No. | Meaning |
| --- | --- |
| (1) | **Erneut prüfen** – after corrections in step 1 or 2. |
| (2) | Result: red „Noch nicht bereit: … Punkte verhindern das Schreiben“ (not ready yet) or green „Prüfung der Anlagenregeln bestanden“ (check of the plant rules passed). |
| (3) | **… Hinweise – blockieren das Schreiben nicht** (hints – do not block, collapsed): warnings and notes of the checks and the recommendations of the 223P rules („Hinweis aus den Anlagenregeln“). |
| (4) | **Im Schema zeigen** (show in the schematic) jumps back to *Modell prüfen* and zooms to the element concerned. |
| (5) | Error at an element, here the status *Zu prüfen* of the pressure switch – **Im Schema zeigen** goes to the element. |
| (6) | Error without element, here the missing location – **Ort wählen** opens step 2 (**Zum Modell** opens step 1 for data points only in the PDF). |
| (7) | **In den Gebäudegraph schreiben** (write into the building graph): one sentence with the planned changes compared with the last write – how many nodes are created, changed or removed, how many connections are set and where the plant is located. |
| (8) | **Technische Details: geplante Änderungen** (technical details: planned changes) expands the list of all planned changes. |
| (9) | **Anlage in den Gebäudegraph schreiben** (write the plant into the building graph) – only enabled when nothing blocks. |

Kinds of findings:

| Kind | Effect |
| --- | --- |
| Red line (error) | Blocks writing. Fix it in step 1 (correct an element, open items) or step 2 (location). |
| Yellow line under the hints (warning) | Does not block, but should be looked at (e.g. a label without symbol). |
| Grey line under the hints (note) | For information only (e.g. ignored data points). |
| Red line „…: Messort fehlt oder ist nicht eindeutig“, „…: Anlagenregel nicht erfüllt“ … (violation of a 223P rule) | Breaks a mandatory rule of 223P – blocks writing. Jump to the element with **Im Schema zeigen** and correct class, measuring location or relation. The original message of the rule, shape, path and node are under **Technische Details** of the line. |
| „…: Hinweis aus den Anlagenregeln“ (hint of the 223P rules) | Recommendation of the standard, does not block. For G318 four times; the original text "An `ObservableProperty` is usually referred to by a `Sensor` …" is under **Technische Details**: data points without sensor (air washer, repair switches, mean value) – intended from a domain point of view. |

## Writing

Once all errors are fixed, the message is green and the button is enabled:

In the figure: green message (1), only hints (2), the ignored data point as a note (3).

1. Check that the planned changes are plausible (for G318: 256 nodes, 647 connections).
2. Click **Anlage in den Gebäudegraph schreiben** (4).
3. The app sends the whole plant to gaeco in one go. A snackbar shows the sending and the reading of the graph; the
   page says „Wird in den Gebäudegraph übernommen…“ (being taken over) until the graph has taken over the plant –
   usually a matter of seconds.
4. Afterwards a green box says „RLT-Anlage G318 steht im Gebäudegraph“ (… is in the building graph) with the
   location and the number of nodes visible; plant status **Im Gebäudegraph**. **Im Gebäudegraph zeigen** (show in
   the building graph) selects the element chosen in step 1 – or the plant – in gaeco and opens the viewer bar with
   the [viewer „Schema“](09-viewer.md); **Weiter: BACtwin verknüpfen** opens
   step 4.

If the confirmation does not come, the Event Router has rejected the plant. **Technische Details zum Schreiben**
show the batch id; the reasons are in the plugin **Event Router**.

## Writing again

Writing again is possible at any time – e.g. after a correction in the review. The app always sends the whole
plant; the graph takes over what changed and removes what the plant no longer contains. The planned changes show
the difference to the last write. If nothing changed, the plant is sent again unchanged:

| No. | Meaning |
| --- | --- |
| (1) | Plant status **Im Gebäudegraph**. |
| (2) | „Keine Änderungen seit dem letzten Schreiben …“ (no changes since the last write). |
| (3) | After **Erneut schreiben** (write again): „Keine Änderung – die Anlage war schon aktuell.“ (no change – the plant was up to date). |
| (4) | **Technische Details zum Schreiben**: **Status** (*wartet auf Bestätigung*, *bestätigt* or *fehlgeschlagen*), **Gesendet** / **Bestätigt** (sent / confirmed), **Ereignisse** (events), **Im Graph sichtbar** (nodes visible in the graph, „… von … Knoten“), **Offene Konflikte** (open conflicts), **Batch**. |
| (5) | While the write waits for confirmation, the details name the batch: if the confirmation does not come, the Event Router has rejected it and its plugin **Event Router** shows the reasons. Open conflicts with other sources are also resolved in the plugin **Event Router**. |

If elements are removed in a new drawio ([New drawio](07-new-drawio-and-removing.md#uploading-a-new-drawio-neue-fassung-des-schemas-einlesen)), the next write
removes the corresponding nodes. The app writes only nodes of this plant – buildings, spaces and BACtwin data points
are never changed, only linked.
