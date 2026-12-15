# Symbol mapping („Symbolzuordnung“)

**Symbolzuordnung** at the top right shows how the app reads a schematic; **← Alle Anlagen** or the button again
leads back. The view is read only; the mapping is maintained by the administration or development
([mapping](../developer/06-mapping.md)). If a symbol is missing or an assignment is wrong
from a domain point of view, please report it there. Version and file of the mapping are under
**Technische Details**.

| No. | Area | Content |
| --- | --- | --- |
| (1) | **Symbole** (symbols) | Every library symbol or abbreviation with its name (**Bezeichnung**) and rule, kind (equipment, sensor, actuator, junction, air connection), what it becomes (**Wird zu**: German name, 223P class below) with quantity and the note *Annahme*. |
| (2) | **Luftwege (Linienfarbe → Luftart)** (air paths: line colour → air type) | Line colour → air type (IDA, ODA, SUP, ETA, EHA); sensors in a line measure at the element before them. |
| (3) | **Wirklinien** (functional lines) | What a dashed line means depending on its start and end (sensor → measuring location, actuator → device, FU → fan, pump → air washer …). |
| (4) | **Beschriftungen** (labels) | Structure „Name – Rolle [ID · Signal]“ and which role words mean which attached part (Stellmotor, Drucküberwachung, Druckwächter, Druckgeber, Pumpe); „Mittelwert“ (mean value) = computed value without sensor. |
