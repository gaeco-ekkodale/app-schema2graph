# Importing a plant

Open the menu **Schema2Graph**. The start page explains the app in one sentence and four steps, lists the plants
read in so far (**Eingelesene Anlagen**) and offers the upload (**Neue Anlage einlesen**; **Erste Anlage einlesen**
while the list is empty).

| No. | Element | Meaning |
| --- | --- | --- |
| (1) | **Symbolzuordnung** (symbol mapping) | Shows which schematic symbol becomes which element ([Symbol mapping](08-symbol-mapping.md)). |
| (2) | **Eingelesene Anlagen** (plants read in) | Name with plant key and PDF file, status (**Stand**), number of elements, open items (red if > 0), location (**Ort**) and last change; on narrow screens only name, status and open items. A click on a row opens the plant. |
| (3) | **Schema-PDF (Original)** | Choose the original PDF. |
| (4) | **Nachgezeichnetes Schema (drawio)** (redrawn schematic) | Choose the drawio file (`.drawio` or `.xml`). |
| (5) | **Anlagenkennung (optional)** (plant key) | Short, unique key of the plant, e.g. `G318`. Empty = read from the title block of the PDF. Allowed: letters, digits, `_`, `-`. |
| (6) | **Einlesen und prüfen** (read and check) | Starts the import. Enabled once PDF and drawio are chosen. |

## Step by step

1. Choose the PDF in (3) and the drawio in (4).
2. Optionally enter the plant key in (5).
3. Click **Einlesen und prüfen** (6).

**Important about the plant key:** the node ids in the graph are derived from plant key, element and 223P class.
Writing the same plant again with the same key changes the existing nodes – no duplicates are created. A different
key creates a second, independent plant in the graph. If you change the 223P class of an element, it becomes a new
node and the old one is removed from the graph.

## What is checked on import

- The drawio is read and interpreted through the mapping (symbols, lines, labels).
- The PDF must contain vector text. A scanned PDF is rejected
  („Die PDF enthält keinen Vektortext … – ein gescanntes Schema wird nicht unterstützt.“ – the PDF contains no
  vector text, a scanned schematic is not supported).
- Every data point id of the drawio is looked up in the PDF (including rotated text on the terminal strip).
- Every element is located in the PDF – this lets the viewer zoom to the element in the PDF.
- Symbols the mapping does not know are marked **Unklassifiziert** (unclassified) and have to be resolved in the
  review.

After the import the plant opens directly in **1 Modell prüfen**.
