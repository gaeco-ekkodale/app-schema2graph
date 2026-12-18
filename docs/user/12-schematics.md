# Schematic requirements

What the two input files of a plant must look like so that Schema2Graph can read them, and what the separate AI
process that draws the drawio from the PDF has to deliver. The layers and how the app uses them:
[architecture](../developer/01-architecture.md#three-layers).

- The **PDF** is the original source. The app recognises nothing in the PDF image; it uses the PDF to compare data
  point ids and vector text and to locate every element for the viewer.
- The **drawio** is the normal schematic, redrawn true to the PDF with the symbols of the library *gaeco RLT*
  (`ontology/symbols/gaeco-rlt.drawio`). It carries no 223P semantics; the app maps it to 223P with its
  [mapping](../developer/06-mapping.md).

## The PDF

| No. | Requirement | Check in the app |
| --- | --- | --- |
| P1 | **Vector PDF** with embedded text (no scan). | No text → import rejected ("scanned PDF"). |
| P2 | Data point ids as text, pattern `L<n>` or `SV<n>`. Rotated text is allowed (read backwards it is recognised: `11L` = `L11`). | Ids are counted and compared with the drawio. |
| P3 | Terminal strip at the bottom with the ids; functional lines run vertically from the symbol to the id. | Basis for locating the elements in the PDF. |
| P4 | Abbreviations of sensors / actuators as text in the PDF (TF, T, P, M, R, TPS, FU). | Anchors for locating the elements. |
| P5 | Title block with plant name (e.g. "RLT-Anlage G318"), plan name, date, author. | Proposal for plant key and name; metadata of the document. |
| P6 | One plant per PDF, first page. | Multi-page PDFs: page 1 is used. |

## The drawio

The drawio is an ordinary draw.io file. The app requires **no** additional attributes, but a disciplined way of
drawing.

### Elements

| No. | Element | How it must be drawn | Result (standard mapping) |
| --- | --- | --- | --- |
| D1 | Device (filter, coil, damper, fan, humidifier, pump, repair switch) | **Copy the symbol of the library gaeco RLT unchanged.** Size, rotation and mirroring may change; the drawing of the symbol itself must not be edited. | 223P class of the library entry, e.g. `HeatingCoil` |
| D2 | Frequency converter | Rectangle with the text `FU` | `VariableFrequencyDrive` |
| D3 | Sensor | Circle with an abbreviation: `TF`, `T`, `P`, `R`, `TPS` | `TF` = temperature **and** humidity sensor (two sensors); `T` temperature; `P` pressure; `R` smoke (assumption); `TPS` dew point mirror (assumption) |
| D4 | Actuator | Circle with `M` | `Actuator` |
| D5 | Junction / mixing point | Small black-filled dot (4–10 px) | `Junction` |
| D6 | End of an air path | Tiny circle (≤ 3 px) plus text next to it: `ODA`, `SUP`, `ETA`, `EHA`, `IDA` (or "Fortluft") | `PhysicalSpace` of the air type |
| D7 | Unknown symbol | Anything else that is not text | Element "unclassified", blocks writing |

### Lines

| No. | Line | How it must be drawn | Meaning |
| --- | --- | --- | --- |
| L1 | Air path | Solid, line width ≥ 2, **in flow direction** (source → target), connected to the symbols; colour per air type: IDA `#F39C4A`, ODA `#22B14C`, SUP `#1F6FD0`, ETA `#D4B000` | Flow connection; order = flow direction |
| L2 | Sensor in the air path | The sensor circle lies **in** the chain of the air path (A → TF → B) | The sensor is not a flow element: air path A → B; TF measures at the nearest device upstream (A) |
| L3 | Functional line | Thin / dashed from the part to what it belongs to: sensor → measured device, actuator → damper, FU → fan, repair switch → FU, pump → air washer | Measures at / actuates / electrical connection / contains |

### Labels

| No. | Requirement |
| --- | --- |
| B1 | One **text cell** per symbol, directly at the symbol: vertical (rotated −90°) above or below the symbol, or horizontal to the right of it. |
| B2 | Format: `Name [ID · signal]`; with an attached device: `Device name – role [ID · signal]`, e.g. `Außenluftklappe – Stellmotor [L49 · AO]`. The role (Stellmotor, Drucküberwachung, Druckwächter, Druckgeber, Pumpe) says which part connected by a functional line gets the id; the name names the main device. |
| B3 | Several data points separated by `;`; signal types as on the terminal strip (`AI`, `AO`, `DI`, `DO`, `DI+DO+AO`, `400 VAC` …). |
| B4 | Computed values: "Mittelwert" (mean value) or "berechnet" (computed) in the name → value without sensor. |
| B5 | **Never invent ids.** Every id exactly once. Leave out ids that belong to no element – the app shows them as open items. |
| B6 | Title, legend and notes as free text cells far away from the symbols (they are ignored). |

### Optional: overriding single cells

With "Edit Data" in draw.io single cells can be overridden: `s2g_class` (223P classes, separated by spaces),
`s2g_name`, `s2g_dataPoints`, `s2g_signals`, `s2g_status` (`ok`, `assumption`, `check`, `unclassified`,
`excluded`), `s2g_pdf` (`page,x,y,w,h` in PDF points). Only for special cases; the normal case is the mapping.

## Requirements for the AI process (PDF → drawio)

| No. | Requirement | Reason |
| --- | --- | --- |
| K1 | Use only symbols of the library gaeco RLT; unknown symbols as a simple box with the PDF text. | Only library symbols are recognised (D1); unknown things should become visibly "unclassified" instead of wrong. |
| K2 | True to position: same relative layout as in the PDF (one row per air path, order left → right as in the plan). | The user recognises the schematic; locating in the PDF relies on it. |
| K3 | Air path lines in flow direction, coloured per air type, sensors in the line. | L1 / L2 |
| K4 | A functional line for every device that belongs to another. | Without a functional line no "measures at" / "actuates" relation (L3). |
| K5 | Labels according to B1–B5, ids and signals exactly as on the terminal strip. | Data point assignment |
| K6 | Mark ambiguous things (unclear line routing, e.g. G318 L26/L27) in the name or with `s2g_status="check"`. | Domain check in the review |
| K7 | Inputs: PDF, text context of the PDF (`tools/pdf_context.py`: words with positions, ids, coloured segments), symbol library. | Reproducibility |
| K8 | Benchmark: for G318 the app must produce the same interpretation from the result as from the reference drawio. | Quality measure of the AI process |

### Prompt template

```text
You get a building services schematic (HVAC plant) as PDF and its text context (context.json).
Redraw it as draw.io file (mxfile, one page), true to the PDF, so that a person recognises the original:

- Equipment: copy the symbol cell of the gaeco RLT library unchanged (style shape=stencil(…)), same size,
  same position relative to the others as in the PDF. Unknown symbols: draw a plain box with the PDF text.
- Sensors and actuators: circles (ellipse) with the abbreviation of the PDF (TF, T, P, R, TPS, M); a frequency
  converter as small box with text FU. Junctions: small black dots. Air path ends: tiny dot plus text ODA, SUP,
  ETA, EHA, IDA …
- Air paths: solid lines, strokeWidth 3, in flow direction from symbol to symbol, colour per air type
  (IDA #F39C4A, ODA #22B14C, SUP #1F6FD0, ETA #D4B000). Sensors in the duct sit in the line.
- Functional links: dashed thin lines #555555 from sensor/actuator/FU/repair switch to the element it belongs to,
  from a pump to the washer it belongs to.
- Labels: one text cell per symbol, placed at the symbol (vertical text rotated -90 above it, or horizontal text
  right of it): "<name> [<id> · <signal>]", with a device: "<equipment name> – <device> [<id> · <signal>]"
  (e.g. "Außenluftklappe – Stellmotor [L49 · AO]"). Ids and signals exactly as on the terminal strip; never
  invent an id; an id that belongs to no element of the plant is left out (the app lists it as open item).
- Title block and legend as plain text.
```

## Text context of the PDF: `tools/pdf_context.py`

```bash
pip install pdfplumber
python -I tools/pdf_context.py <schematic.pdf> [out.json]     # without out.json: prints to stdout
```

Exits with "no vector text" when no page has text. Output:

```jsonc
{
  "file": "ventilation-schematic.pdf",
  "pages": [{
    "page": 1, "width": 1190.52, "height": 841.92,
    "words": [ { "text": "Simulation",            // read forwards (rotated words are reversed)
                 "raw": "noitalumiS",             // as pdfplumber returns it
                 "upright": false,
                 "box": [x, y, w, h] } ],         // PDF points, origin top left
    "signalRows": [ … ],                          // words DI, DO, AI, AO, VDC, VAC (row labels at the left edge)
    "dataPoints": [ { "id": "L11", "box": [x, y, w, h] } ],   // ids matching (L|SV)\d+
    "colouredSegments": [ { "colour": "#F59D56", "box": [x, y, w, h] } ]  // lines/curves not black/white (air paths)
  }]
}
```

## Benchmark

The drawio of the reference plant is the reference result; `testdata/<plant>/expected.json` holds the expected interpretation
(55 elements, 223P classes, data points, topology, flow orders, source boxes), generated from independent sources by
`tools/TestData/make_expected.py` (test data and tool are internal only). An AI result is acceptable when the app produces the same interpretation
from it: replace the reference drawio in `testdata/<plant>/` locally by the AI result and run the server tests, or upload it in the
app and compare the review table. Element keys (cell ids) may differ; classes, data points, relations and flow
orders must not. Ids the drawio leaves out appear as open items.
