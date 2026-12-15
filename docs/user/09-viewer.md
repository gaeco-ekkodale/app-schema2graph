# The schematic in the viewer bar (viewer „Schema“)

After writing, the PluginHost's viewer bar offers the viewer **Schema** when a node of the plant is selected in
gaeco (e.g. in the instance table). It shows the schematic of the plant – zoomed directly to the element.

| No. | Meaning |
| --- | --- |
| (1) | The selected node (here *Außenluftklappe*, class *Damper*). The viewer is offered at equipment, sensors, actuators, air connections and the schematic documents of the plant. |
| (2) | Viewer header: element, type in German (223P class as tooltip), plant, status, **Datenpunkte** and **Verbunden mit** (connected with – neighbours in the graph, e.g. actuator, air connection ODA, outside air filter). |
| (3) | Tabs **Original-PDF** / **Schema**, as in the app. |
| (4) | The element, framed blue. |
| (5) | Another element in the schematic, e.g. the actuator. |

The viewer is **read only**. A click on another element in the schematic selects its node in gaeco and switches
the viewer to that element (header with name, type and data points). Without a selection the viewer asks for a
node; for a node from outside Schema2Graph it says that the node belongs to no plant of Schema2Graph.

In the PDF tab the symbol and the data point on the terminal strip are marked (here `M` and `L49`).
