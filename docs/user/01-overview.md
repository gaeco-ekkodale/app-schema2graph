# Overview

**What the app does.** Many ventilation, heating and cooling plants in existing buildings exist only as a
schematic PDF with a data point plan. Schema2Graph turns it into a **plant graph according to ASHRAE 223P** in the
gaeco graph: components (dampers, filters, coils, fans …), air paths in flow direction, sensors, actuators and the
data point ids of the schematic (L1, L11, SV15 …). The plant is attached to a building, storey or space and can
be linked to BACtwin data points.

**What goes in – two files per plant:**

| File | Role |
| --- | --- |
| **Schematic PDF** | The original source, e.g. `ventilation-schematic.pdf`. Stored unchanged, compared with the drawio and shown in the viewer. Must be a vector PDF (no scan). |
| **Schematic as drawio** | The same schematic, redrawn true to the original with the symbols of the library *gaeco RLT* – the way you want to see it in gaeco. It is produced from the PDF by a **separate AI process** (or drawn by hand). The app does not generate a diagram, it only reads it. Requirements: [schematic requirements](12-schematics.md#the-drawio). |

**What comes out:**

- Nodes in the gaeco graph for every element of the schematic (223P classes), air paths, measuring locations,
  actuation relations.
- An external reference per data point with the data point id and the signal type.
- The link *plant → location* (building / storey / space).
- PDF and drawio as documents in the graph, linked to every element – so gaeco shows the schematic for every
  element ([viewer „Schema“](09-viewer.md)).

The app maps the symbols to 223P classes itself (through the *mapping*, see
[Symbol mapping](08-symbol-mapping.md)). What it recognised is the **Zwischenmodell** (intermediate
model): elements, air paths, data points and open items. Your task is to **check and correct** it from a domain
point of view. The screens name the elements in German (*Klappe*, *Erhitzer*, *Temperatur- und Feuchtesensor* …);
the 223P class is shown as tooltip and under **Technische Details**.

## Prerequisites

- Access to gaeco and the menu entry **Schema2Graph**; the administration has assigned the app at least one use
  case, e.g. *Demo* (Platform Config).
- Write rights on the 223P classes in the use case (set up by the administration, see
  [setup](13-setup.md#rights)).
- The building that houses the plant is in the graph **with an IFC model** (location = IFC building, storey or
  space).
- A **vector PDF** of the schematic (text selectable). Scanned plans are rejected.
- The **drawio** of the schematic with the symbols of the library gaeco RLT. The most important rules in short
  (details in [schematic requirements](12-schematics.md)):
  - Equipment as library symbols, sensors as circles with an abbreviation (`TF`, `T`, `P`, `R`, `TPS`), actuators
    as circle `M`, frequency converters as box `FU`, junctions as small black dots, air connections as small dots
    with the text `ODA`, `SUP`, `ETA`, `EHA`, `IDA`.
  - Air paths as solid, coloured lines in flow direction; functional lines dashed.
  - One label per symbol: `Name [ID · signal]`, for a device with an attached part
    `Device name – role [ID · signal]`, e.g. `Außenluftklappe – Stellmotor [L49 · AO]`.
- Optional: BACtwin data points of the building, if data points are to be linked.

## The flow at a glance

```text
 Plant list ──► Einlesen (PDF + drawio)
                      │
                      ▼
      ┌──────────── 1 Modell prüfen ────────────┐   check elements, correct them, resolve open items
      │  2 Ort wählen                            │   choose building / storey / space
      │  3 Prüfen & Schreiben                    │   all checks green → write to the building graph
      │  4 BACtwin verknüpfen                    │   link data points with BACtwin (optional)
      └──────────────────────────────────────────┘
```

| Step | Goal | Done when … |
| --- | --- | --- |
| Einlesen (read in) | Read PDF and drawio | the plant is in the list and opens |
| 1 Modell prüfen (check the model) | Confirm what the app recognised | the card **offene Punkte** (open items) shows 0 |
| 2 Ort wählen (choose the location) | Locate the plant | plant status **Bereit zum Schreiben** (ready to write) |
| 3 Prüfen & Schreiben (check and write) | Write the plant into the building graph | status **Im Gebäudegraph** (in the building graph), green box „… steht im Gebäudegraph“ |
| 4 BACtwin verknüpfen (link BACtwin) | Link data points with the building automation | the wanted data points „verknüpft“ (linked) |

You can switch between the steps at any time with the bar at the top. Status of a plant: **In Prüfung** (in
review: open items or no location) → **Bereit zum Schreiben** (ready to write) → **Im Gebäudegraph** (written), or
**Fehler** (error). Once a step is done, its view offers the next one as main action, e.g. **Weiter: Ort wählen →**.
