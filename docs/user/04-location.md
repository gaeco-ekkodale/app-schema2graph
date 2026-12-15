# Step 2 – Location („Ort wählen“)

The plant must be attached to an **IFC building, storey or IFC space** (in the graph as `hasPhysicalLocation`).
Without a location it cannot be written.

1. If several UseCases are assigned to the app, first choose the **Use Case** at the top right into which the plant
   is written; with only one it is taken without asking. Once the plant is written, its UseCase stays fixed.
   Then choose the **building** (1). The list is grouped into *Mit IFC-Modell* (with IFC model) and
   *Ohne IFC-Modell* (without); only buildings with an IFC model can be used.
2. The tree shows the IFC buildings (2, 3), the storeys and – after expanding with ▸ – the spaces (4).
3. Click the entry where the plant is located: e.g. the building or the plant room. The choice is saved at once.

A green box (1) says where the plant stands, e.g. „RLT-Anlage G318 steht in: Raum U.01 Technikzentrale“; class
(IfcBuilding, IfcBuildingStorey, IfcSpace), node id and relation (`s223:hasPhysicalLocation`) are under
**Technische Details**. **Weiter: Prüfen & Schreiben →** leads on. If there are no open items left, the plant status
changes to **Bereit zum Schreiben** (ready to write). You can change the location at any time (**Anderen Ort
wählen**) – the next write adjusts the link.
