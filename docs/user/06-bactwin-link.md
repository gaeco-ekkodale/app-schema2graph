# Step 4 – BACtwin link

Available only after writing and with a location; before, the step says **Erst schreiben, dann verknüpfen** (write
first, then link) with a button to step 3. The app searches the building of the location for BACtwin data points
that match the data point ids of the schematic (the id is a separate part of description, name or BAS, e.g.
`…_L11`).

| No. | Area | Meaning |
| --- | --- | --- |
| (1) | **Eindeutig gefunden** (found uniquely) | Unique matches: data point, element (name), BACtwin data point, state *noch nicht verknüpft* (not linked yet) or *verknüpft* (linked). A TF sensor appears twice (temperature and humidity). |
| (2) | **n Datenpunkte verknüpfen** (link n data points) | Writes the open matches and the manual pairs to the graph; afterwards „… mit BACtwin verknüpft“. |
| (3) | **Mehrere Kandidaten** (several candidates) | Several BACtwin data points match – choose the right one. |
| (4) | **Ohne Treffer** (no match) | No match found. |
| (5) | **– von Hand zuordnen –** (assign by hand) | Choose a BACtwin data point of the building manually; then **… verknüpfen**. |

The link changes nothing on the BACtwin data point; it only creates the relation *BACtwin data point "is about"
property of the plant*. Existing links are kept as long as their data point is still in the plant; a link whose
data point no longer matches is removed with the next **Verknüpfen**.
