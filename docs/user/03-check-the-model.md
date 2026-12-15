# Step 1 – Check the model („Modell prüfen“)

## The screen

One sentence at the top says what the view is for: the **Zwischenmodell** (intermediate model) shows what the app
recognised in the schematic; open items are not written until they are settled.

| No. | Element | Meaning |
| --- | --- | --- |
| (1) | **← Alle Anlagen** | Back to the list. Next to it the plant name (plant key as tooltip) and status (here *In Prüfung*). |
| (2) | **Step bar** | 1 Modell prüfen · 2 Ort wählen · 3 Prüfen & Schreiben · 4 BACtwin verknüpfen. Red number at *Modell prüfen* = open items, red dot at *Ort wählen* = no location yet, ✓ at *Prüfen & Schreiben* = in the building graph. |
| (3) | **⋯** (Weitere Aktionen, further actions) | **Neue Fassung des Schemas einlesen…** ([New drawio](07-new-drawio-and-removing.md#uploading-a-new-drawio-neue-fassung-des-schemas-einlesen)), **Korrigiertes Schema herunterladen (drawio)**, **Original-PDF herunterladen**, **Anlage entfernen…** ([Corrected drawio, new drawio, removing a plant](07-new-drawio-and-removing.md)). |
| (4) | **Key figures** | Cards **Komponenten**, **Sensoren**, **Aktoren**, **Datenpunkte zugeordnet** (data points of the PDF at an element / data points of the plant), **offene Punkte** (open items, red while > 0) and **Annahmen** (assumptions). When nothing is open, **Weiter: Ort wählen →** (or **Weiter: Prüfen & Schreiben →**) leads on. |
| (5) | **Details zur PDF-Prüfung** (details of the PDF check) | Collapsed: vector PDF or scan, title block, number of data point ids in the PDF, ids **Nur im PDF** (only in the PDF) or **Nicht im PDF gefunden** (not found in the PDF), ids that do not belong to the plant, source files. |
| (6) | **Offen: … nur im PDF** (open: only in the PDF) | Ids that are on the terminal strip but at no element of the drawio – assign them or mark them as not belonging to the plant ([Open items](#open-items-data-points-only-in-the-pdf)). |
| (7) | **Search and filter** | Search by name, type, key, 223P class or data point; filter by kind (**Alle Arten**: Komponenten, Sensoren, Aktoren, Verzweigungen, Luftanschlüsse …) and by status (**Jeder Status**, **Offene Punkte**, …); on the right the number of elements shown. |
| (8) | **Element list** | One row per element: name with its type in German (223P class as tooltip), data points with signal type, status. *korrigiert* (corrected) = changed in the review, *nicht im PDF verortet* = no position found in the PDF. |
| (9) | **Original-PDF** | The viewer shows the original PDF. |
| (10) | **Schema** | The viewer shows the drawio – the "normal schematic", as drawn in draw.io. |
| (11) | **nur Ansicht** (view only) | The viewer changes nothing. Corrections only through the element card. |

**Colours in the viewer:** blue frame = selected element; orange frame = **Annahme** (assumption); red = error,
**Zu prüfen** (to be checked) or **Unklassifiziert** (unclassified); grey = **Ausgeschlossen** (excluded).

## Selecting an element – table and viewer are coupled

**Click a row in the list:** the viewer zooms to the element and frames it blue; the element card opens below. The
element's node also becomes the selection in gaeco, so the viewers in the PluginHost's viewer bar follow.

| No. | Element | Meaning |
| --- | --- | --- |
| (1) | Selected row | here *Außenluftklappe* (outside air damper). |
| (2) | **Element card** | Name, type (*Klappe*) and status; below it **Datenpunkte** with signal type, **Messort** (sensors: where they measure), **Stellt** (actuators, frequency converters: what they actuate), **Teil von** (part of another device, e.g. the washer pump in the air washer) and **Luftweg** (the elements before and after it along the air path). Each named element is a button that selects it and zooms the schematic to it. |
| (3) | **Geprüft – passt** (checked, fits) | Only for elements *Zu prüfen*: confirms the assignment and sets the status to *OK*. |
| (4) | **Element korrigieren** (correct the element) | Collapsed form: **Name**; **Anlagenklasse nach ASHRAE 223P** (several classes only for sensors, one sensor per class, e.g. `TemperatureSensor HumiditySensor` for a TF sensor); **Datenpunkte (mit ; getrennt)**, e.g. `L46; SV3`; **Signalart (mit ; getrennt)**, e.g. `DO; 400 VAC` or `DI+DO+AO`; **Status** ([Status of an element](#status-of-an-element)); **Stelle im PDF** (see the note below); **Teil von**; **Messort (wo misst der Sensor?)**; **Stellt**. **Übernehmen** saves, **Verwerfen** discards. The summary line names the fields corrected so far. |
| (5) | **Technische Details** | 223P class, key and cell in the drawio with the assigned label, rule of the symbol mapping (here `damper`), position in the PDF, node id(s) in the graph. |
| (6) | Viewer tabs | Switch between **Original-PDF** and **Schema** – the selection is kept. |
| (7) | **Zoom bar** | ＋ zoom in, － zoom out, ⤢ show all, ◎ back to the selection. The mouse wheel zooms, dragging pans. |

**Check in the PDF:** switch to **Original-PDF**. The viewer zooms to the same place in the original and frames
the element; the data points of the element are marked on the terminal strip.

This lets you check every assignment directly against the original: is it the right symbol? Is the functional
line really connected to this data point?

> The app computes the box in the PDF from the data points of the terminal strip, the labels and the position in
> the drawio. For devices without their own data point (dampers, coils, filters) it often lies on the label and is
> wide enough to include the symbol next to it – as here for the outside air damper. If a box does not fit,
> correct the field **Stelle im PDF** under **Element korrigieren**: `x; y; width; height` in PDF points (origin
> top left, A3 landscape = 1190 × 842), then **Übernehmen**. Keep the tab **Original-PDF** open – the viewer zooms
> to the new box at once. Clearing the field and applying = back to the computed box.

**The other way round – click in the schematic:** a click on a symbol in the viewer selects the element in the
list.

A click on an empty area clears the selection.

## Sensors: checking the measuring location

For sensors the element card additionally shows **Messort** (measuring location) – the element where the
measurement takes place. A sensor that sits in the duct measures behind the element before it (e.g. *TF n.
Kühler oben* behind the *Kühlregister Zuluft*).

| No. | Meaning |
| --- | --- |
| (1) | The assigned label (under **Technische Details**: `Beschriftung c17`) – name and data point `L11 · AI` come from it. |
| (2) | **Messort**: a click shows the measuring location in the schematic. If it is wrong, choose another element under **Element korrigieren** → **Messort (wo misst der Sensor?)**. |
| (3) | The selected sensor with its label in the schematic. |

For actuators and frequency converters the corresponding field is **Stellt** (actuates – which device is
actuated).

## Status of an element

| Status | Meaning | Written? | Blocks writing? |
| --- | --- | --- | --- |
| **OK** | The mapping fits. | yes | no |
| **Annahme** (assumption) | The 223P class is an assumption (e.g. smoke sensor → `ParticulateSensor`, repair switch → `ElectricityBreaker`, air connections → `PhysicalSpace`). Comes from the mapping. | yes | no |
| **Zu prüfen** (to be checked) | Unclear from a domain point of view, e.g. data point assignment derived from the line routing. Set this status yourself when you are unsure. | – | **yes** |
| **Unklassifiziert** (unclassified) | The symbol is not in the mapping. Enter a class or exclude the element. | – | **yes** |
| **Ausgeschlossen** (excluded) | Does not belong to the plant (legend, foreign device). | no | no |

**Example G318 – checking L26/L27.** The assignment of L26 (pressure switch exhaust
air filter) and L27 (pressure transmitter exhaust air fan) is only derived from the line routing. Until it is
clarified with the terminal plan, both are set to **Zu prüfen**:

1. Select the row *Druckwächter Abluftfilter*.
2. Open **Element korrigieren**, set **Status** to *Zu prüfen* (1), **Übernehmen**.
3. The row shows *Zu prüfen* and *korrigiert* (corrected) (2), the symbol is red in the schematic (3), the card
   **offene Punkte** rises (4). The element card shows the message „… ist als fachlich zu prüfen markiert.“ (… is
   marked to be checked) and the button **Geprüft – passt**.

Once the assignment is clarified, click **Geprüft – passt** (or swap the data points).

*korrigiert* at a row means: you corrected the element compared with the mapping. The line **Element korrigieren
(korrigiert: …)** names the changed fields.

## Filtering

| No. | Meaning |
| --- | --- |
| (1) | Free text search: name, type, key, 223P class or data point (e.g. `L4`, `Klappe` or `Damper`). |
| (2) | Filter by status – e.g. go through all **Annahmen** (G318: 10 elements). |
| (3) | Filter by kind (**Alle Arten**: Komponenten, Sensoren, Aktoren, Verzweigungen, Luftanschlüsse …). |
| (4) | Number of elements shown („… von …“ while a filter is set). |

Recommended order of the review: first *Unklassifiziert* and *Zu prüfen*, then *Annahme*, then all elements with
data points (search `L` or `SV`).

## Open items: data points only in the PDF

If the terminal strip of the PDF holds data point ids that are attached to no element in the drawio, the app shows
them at the top in the red box **Offen: … nur im PDF**. Each such id blocks writing until it is assigned
(**Zuordnen**) or marked as not belonging to the plant (**Gehört nicht zur Anlage**).

For G318 this concerns two ids:

- **SV3** – power supply of the washer pump (400 VAC) → assign to the *Wäscherpumpe*.
- **SV17** – lifting station in continuous operation (230 VAC), not part of the air handling unit →
  **Gehört nicht zur Anlage**.

| No. | Action |
| --- | --- |
| (1) | Choose the element the id belongs to (here *Wäscherpumpe (Pumpe)* for SV3). |
| (2) | **Zuordnen** (assign) – the id is added to the data points of the element; the box confirms „SV3 gehört jetzt zu „Wäscherpumpe““ and the pump is selected. |
| (3) | Enter a reason why the id does not belong to the plant (recommended). |
| (4) | **Gehört nicht zur Anlage** (does not belong to the plant) – the id is deliberately skipped; step 3 lists the hint „Datenpunkt SV17 steht im PDF und wird bewusst ignoriert.“ (data point SV17 is in the PDF and deliberately ignored). |

Afterwards the red box is gone and a green line says that all data points of the PDF are settled; the card
**offene Punkte** shows 0 (1), **Details zur PDF-Prüfung** lists SV17 under *Gehören nicht zur Anlage* (2); the
washer pump carries both data points `L46` and `SV3` and is marked *korrigiert* (3):

Add the **Signalart** of the additional id under **Element korrigieren** (e.g. `DO; 400 VAC`), then
**Übernehmen**. The reason for ignored ids appears in **Details zur PDF-Prüfung**.
