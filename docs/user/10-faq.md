# Frequently asked questions and messages

## Questions

**I made a correction – is it already in the graph?**
No. Corrections are stored in the app. Only *Anlage in den Gebäudegraph schreiben* / *Erneut schreiben* (step 3)
transfers them.

**Can I import the same plant twice?**
Yes, with a different plant key – writing then creates a second plant in the graph. To update an existing plant,
use *Neue Fassung des Schemas einlesen* instead. A second import with the key of a plant that has already been written is rejected
on write.

**Why is an air connection (ODA, SUP …) an "Annahme"?**
223P has no "outside air space" of its own; the app models air connections as `PhysicalSpace`. This is a documented
assumption and does not block.

**The viewer zooms to the label instead of the symbol in the PDF.**
The box in the PDF is computed; for devices without data point it often lies on the label next to the symbol. The
assignment is still correct as long as list and drawio are right. Correct the box in the field **Stelle im PDF**
under **Element korrigieren**, or report larger deviations (with plant and element).

**A TF sensor has two classes – are two nodes created?**
Yes. In 223P a sensor observes exactly one quantity. A TF becomes one temperature and one humidity sensor, each
with its own property and the same data point.

## Messages

| Message | Cause | Remedy |
| --- | --- | --- |
| „Die PDF-Datei (Feld 'pdf') fehlt.“ / „Die drawio-Datei (Feld 'drawio') fehlt.“ (the PDF / drawio file is missing) | A file was not chosen. | Choose both files. |
| „Die drawio-Datei kann nicht gelesen werden.“ / „… ist kein gültiges XML“ / „Die Datei ist keine draw.io-Datei (`<mxfile>` fehlt).“ (cannot be read / not valid XML / not a draw.io file) | Wrong or damaged file. | Open it in draw.io and save it again as `.drawio`. |
| „Die PDF enthält keinen Vektortext … – ein gescanntes Schema wird nicht unterstützt.“ (no vector text, scans not supported) | Scanned PDF. | Ask the planner for a vector PDF. |
| „Datenpunkt X von '…' kommt im PDF nicht vor.“ (data point X does not occur in the PDF) | Typo in the drawio or a different PDF. | Correct the data point in the editor or use the right PDF. |
| „Datenpunkt X steht im PDF, ist aber keinem Element zugeordnet …“ (in the PDF but at no element) | Id only in the PDF. | Assign or ignore it ([Open items](03-check-the-model.md#open-items-data-points-only-in-the-pdf)). |
| „'…' ist nicht klassifiziert.“ / note „Symbol ist nicht in der Symbolbibliothek.“ (not classified / symbol not in the library) | Unknown symbol. | Enter a 223P class under **Element korrigieren** or set *Ausgeschlossen*; report the symbol to the administration. |
| „'…' ist als fachlich zu prüfen markiert.“ (marked to be checked) | Status *Zu prüfen*. | Clarify, then **Geprüft – passt**. |
| „Klasse '…' von '…' gibt es in 223P nicht.“ (class does not exist in 223P) | Typo in the class. | Take the class name from the mapping view (mind upper/lower case). |
| „Nur Sensoren dürfen mehrere Klassen tragen …“ (only sensors may carry several classes) | Several classes at a device. | Enter one class. |
| „Sensor '…' braucht genau eine observes-Kante zum Messort …“ (sensor needs exactly one measuring location) | Measuring location missing or duplicated. | Set **Messort** under **Element korrigieren**. |
| „Aktor '…' stellt kein Element (actuates fehlt).“ (actuator actuates nothing – warning) | Actuator without functional line. | Set **Stellt**. |
| „Beschriftung '…' gehört zu keinem Symbol …“ (label belongs to no symbol – warning) | Label too far from the symbol. | Enter the data points in the editor; in the drawio move the label closer to the symbol. |
| „Beschriftung '…': kein verbundenes Gerät der Rolle '…' …“ (no connected device of that role – warning) | Role (e.g. Stellmotor) named, but no functional line to the attached part. | Enter the data point at the right element in the editor. |
| „Wirklinie … passt zu keiner Regel des Mappings und wird ignoriert.“ (functional line matches no rule – warning) | Unusual dashed line. | Set the relation in the editor if needed. |
| „Datenpunkt X ist mehreren Elementen zugeordnet: …“ (data point at several elements – warning) | Duplicate assignment. | Remove it at one element. |
| „Die Anlage ist noch nicht verortet …“ (plant not located yet) | No location. | Step 2. |
| „Der Use Case … ist Schema2Graph nicht zugewiesen …“ (use case not assigned to the app) | The administration withdrew the UseCase of the plant, or none is assigned. | Step 2: choose an assigned UseCase (not possible once written); otherwise ask the administration to assign it in PlatformConfig. |
| „Schema2Graph ist noch kein Use Case zugewiesen …“ (no use case assigned) | The app has no UseCase yet. | Ask the administration to assign one in PlatformConfig; it shows up within about 30 seconds. |
| „Ohne Verortung gibt es keine BACtwin-Kandidaten …“ (no BACtwin candidates without location) | BACtwin opened before the location. | Step 2. |
| „Die Anlage ist noch nicht geschrieben.“ (plant not written yet) | BACtwin link before writing. | Step 3. |
| „Die Anlage kann noch nicht geschrieben werden: Prüfungen nicht bestanden.“ (cannot be written: checks failed) | Errors open. | Work through the findings in step 3. |
| The page keeps saying „Wird in den Gebäudegraph übernommen…“ (write status *wartet auf Bestätigung*, waiting for confirmation) | The Event Router rejected the plant. | Look up the reasons for the batch id (**Technische Details zum Schreiben**) in the plugin **Event Router**; otherwise inform administration / development with plant and batch id. |
| „… Konflikte mit Daten aus anderen Quellen …“ (open conflicts > 0) | The plant conflicts with data of other sources. | Resolve the conflicts in the plugin **Event Router**. |
| „Der Dienst Schema2Graph ist nicht erreichbar …“ (the service cannot be reached) | No connection to the app's service (network, service stopped). | Check the connection and the service; the browser's message is under **Technische Details**. |
| „Der Dienst Schema2Graph hat einen Fehler gemeldet …“ (the service reported an error) | Internal error of the service (HTTP 5xx). | Try again; otherwise inform development with the text under **Technische Details**. |
| „Die Anmeldung ist abgelaufen …“ / „Dafür fehlt die Berechtigung …“ (session expired / no permission) | HTTP 401 / 403. | Reload the page; for missing rights ask the administration ([setup](13-setup.md#rights)). |
