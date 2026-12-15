# Glossary

| Term | Meaning |
| --- | --- |
| **ASHRAE 223P** | Semantic model for building services plants: equipment, connections, sensors, actuators, properties. Schema2Graph uses a fixed (pinned) version. |
| **223P class** | Type of an element, e.g. `Damper`, `Filter`, `HeatingCoil`, `CoolingCoil`, `Fan`, `Humidifier`, `Pump`, `VariableFrequencyDrive` (FU), `ElectricityBreaker` (repair switch), `TemperatureSensor`, `HumiditySensor`, `PressureSensor`, `ParticulateSensor`, `Actuator`, `Junction`, `PhysicalSpace` (air connection). |
| **ODA / SUP / ETA / EHA / IDA** | Air types according to EN 16798-3: outdoor air, supply air, extract air, exhaust air, indoor air. In the schematic marked by line colour and connection text. |
| **Air path** („Luftstrang“) | Solid line in flow direction; becomes connections (duct, connection points) in the graph. |
| **Functional line** („Wirklinie“) | Dashed line between sensor / actuator / FU and the device it belongs to. |
| **Data point / data point id** | Signal of the building automation, in the schematic as id on the terminal strip (e.g. `L11`, `SV15`). Taken over unchanged. |
| **Signal type** („Signalart“) | Kind of data point: `AI`/`AO` analogue input/output, `DI`/`DO` digital input/output, `400 VAC`/`230 VAC`/`24 VDC` power supply. |
| **Terminal strip** („Klemmleiste“) | Bottom strip of the schematic PDF with the data point ids and signal rows. |
| **Stencil / library symbol** | Drawn symbol of the library *gaeco RLT* in the drawio. |
| **Mapping** („Symbolzuordnung“) | Set of rules with which the app maps symbols, lines and labels to 223P. |
| **Intermediate model** („Zwischenmodell“) | What the app recognised in the schematic before it is written: elements, air paths, data points, open items. Checked in step 1. |
| **Rule** („Regel“) | The mapping entry that created an element (e.g. `damper`, `temp-humidity-sensor`). |
| **Assumption** („Annahme“) | Assignment without an unambiguous 223P equivalent, documented and allowed. |
| **Open item** („offener Punkt“) | Something that blocks writing: *Zu prüfen*, *Unklassifiziert*, data point only in the PDF. |
| **Check of the plant rules** („Prüfung der Anlagenregeln“) | Automatic check of the planned graph against the rules of 223P (technically a SHACL validation). |
| **Plant key** („Anlagenkennung“) | Short key of the plant (e.g. `G318`); determines the node ids in the graph. |
| **Location** („Ort“) | IFC building, storey or space the plant is attached to. |
| **BACtwin data point** | BACnet data point according to AMEV BACtwin in the gaeco graph (app BACtwin). |
| **Event Router** | Platform service that takes the plant from the app into the graph of the UseCase. Its plugin **Event Router** shows rejected batches and conflicts. |
| **Viewer** | View of an app that the PluginHost shows for the selected node in its viewer bar – here the schematic. |
