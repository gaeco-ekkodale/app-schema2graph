# Mapping

How the mapping file is built, how typical changes are made, how a change is tested and who maintains it.

The mapping translates a schematic drawio (symbols of the library "gaeco RLT") into 223P elements and relations. It is
**one file** that applies to every plant:

| File | Content | Maintained by |
| ---- | ------- | ------------- |
| [`ontology/schema-mapping.json`](../../ontology/schema-mapping.json) | rules: symbol → 223P class, line colour → air type, functional lines, labels, data point pattern | modeller (domain) + developer (review, release) |
| [`ontology/symbols/gaeco-rlt.drawio`](../../ontology/symbols/gaeco-rlt.drawio) | symbol library gaeco RLT (stencils) | modeller |

The server embeds both files at build time (`Server/Domain/Domain.csproj`, `EmbeddedResource`)
and serves them on `GET /api/mapping` (plus `libraryStyles`). The app shows them under **Mapping** (read only).
How the interpreter applies it: [architecture](01-architecture.md#interpreter); drawing requirements:
[schematic requirements](../user/12-schematics.md).

> **Important:** a mapping change takes effect only with a new server image (release). Plants already written do not
> change by themselves – reading the drawio again (plant page → "⋯" → "Neue Fassung des Schemas einlesen…") applies the new mapping; review
> corrections stay.

## Structure of `schema-mapping.json`

```jsonc
{
  "version": "1.0",                         // raise on every change of meaning
  "ontology": "open223 223p.ttl b4c8e937",  // pinned 223P version, classes must exist there
  "library": "symbols/gaeco-rlt.drawio",
  "symbols": [ … ],                         // which drawing is which element
  "terminals": { … },                       // air path ends
  "flowLines": { … },                       // air paths
  "functionLines": { … },                   // functional lines
  "labels": { … },                          // labels
  "dataPointIds": "^(?:L|SV)\\d+$",          // data point ids
  "signals": ["AI", "AO", "DI", "DO", "24 VDC", "24 VAC", "230 VAC", "400 VAC"]
}
```

### `symbols`

Each rule recognises one kind of cell. **The first matching rule wins** (text is compared exactly; size rules for
circles stand at the end).

| Field | Meaning |
| ----- | ------- |
| `id` | stable rule id, shown in the app as "rule" of the element (e.g. `damper`). Never rename, only add. |
| `match.stencil` | cell id of a symbol in `gaeco-rlt.drawio` (e.g. `lib_Klappe`). A cell matches when its `shape=stencil(…)` content is **byte-equal** to that of the library cell. |
| `match.shape` + `match.text` | shape (`ellipse`, `rect`) and exact text of the cell (e.g. circle with `TF`). |
| `match.fill`, `minSize`, `maxSize` | fill colour and size range in px (black dot 4–10 = junction, ≤ 3 = air path end). |
| `kind` | `equipment`, `sensor`, `actuator`, `junction`, `terminal` – drives the air path and functional line rules. |
| `classes` | 223P classes (local names). Several classes on a sensor = one sensor per class (223P: a sensor observes one property). |
| `quantities` | QUDT quantity kinds per sensor class (same order as `classes`), e.g. `Temperature`, `RelativeHumidity`. |
| `name` | fallback name when no label is assigned. |
| `status` | `assumption` when the class is a domain assumption (written, marked in the review). |

Current rules (version 1.0):

| id | match | kind | classes | status |
| -- | ----- | ---- | ------- | ------ |
| `heating-coil` | stencil `lib_Erhitzer` | equipment | HeatingCoil | |
| `cooling-coil` | stencil `lib_Kuehler` | equipment | CoolingCoil | |
| `filter` | stencil `lib_Filter` | equipment | Filter | |
| `damper` | stencil `lib_Klappe` | equipment | Damper | |
| `fan` | stencil `lib_Ventilator` | equipment | Fan | |
| `air-washer` | stencil `lib_Luftwaescher` | equipment | Humidifier | |
| `steam-humidifier` | stencil `lib_Dampfbefeuchter` | equipment | Humidifier | |
| `pump` | stencil `lib_Pumpe` | equipment | Pump | |
| `repair-switch` | stencil `lib_RepSchalter` | equipment | ElectricityBreaker | assumption |
| `vfd` | rect `FU` | equipment | VariableFrequencyDrive | |
| `temp-humidity-sensor` | ellipse `TF` | sensor | TemperatureSensor, HumiditySensor (Temperature, RelativeHumidity) | |
| `temp-sensor` | ellipse `T` | sensor | TemperatureSensor | |
| `pressure-sensor` | ellipse `P` | sensor | PressureSensor | |
| `smoke-sensor` | ellipse `R` | sensor | ParticulateSensor (Dimensionless) | assumption |
| `dew-point-mirror` | ellipse `TPS` | sensor | TemperatureSensor | assumption |
| `actuator` | ellipse `M` | actuator | Actuator | |
| `junction` | ellipse, fill `#000000`, 4–10 px | junction | Junction | |
| `terminal` | ellipse ≤ 3 px | terminal | PhysicalSpace | assumption |

### `terminals`

Text at the air path end → name of the air type. Key = code in the drawio (`ODA`, `SUP`, `ETA`, `EHA`, `IDA`, `RCA`,
`MIA`), value = display name; a text that contains a display name ("→ Fortluft (nicht dargestellt)") matches as well.
Result: `s223:PhysicalSpace` "ODA Außenluft".

### `flowLines`

| Field | Meaning |
| ----- | ------- |
| `minStrokeWidth` | lines from this width on are air paths (solid); thinner = functional lines. Currently 2. |
| `medium` | 223P medium of the air paths (`Fluid-Air`). |
| `colors` | stroke colour → air type: `#F39C4A` IDA, `#22B14C` ODA, `#1F6FD0` SUP, `#D4B000` ETA, `#B85450` EHA. Documentation/display only; the topology follows the connections. |

Sensors in an air path chain are taken out (A → TF → B becomes A → B) and observe the nearest element upstream.

### `functionLines.rules`

List of `{ "from", "to", "rel" }`; `from`/`to` = `kind`, 223P class (local name) or `*`. The first matching rule wins.

| `rel` | Result in the graph |
| ----- | ------------------- |
| `observes` | observation location of the sensor = target (outlet connection point) |
| `actuates` | `s223:actuates` actuator → equipment |
| `electricity` | electrical connection (`s223:Conductor`, `Electricity-AC`), e.g. VFD → fan |
| `containedIn` | target `s223:contains` source (pump in the air washer) |

Current rules: sensor → * `observes`; actuator → equipment `actuates`; VariableFrequencyDrive → Fan `electricity`;
ElectricityBreaker → * `electricity`; Pump → Humidifier `containedIn`; equipment → equipment `containedIn`.

### `labels`

| Field | Meaning |
| ----- | ------- |
| `maxDistance` | highest score up to which a label is assigned to a symbol (currently 80). Score = 3 × distance across the text axis + distance along the axis beyond the text ends. |
| `pattern` | regex for `name[ – role] [points]`, groups `name`, `role`, `points`. |
| `point` | regex for one data point `id · signal`, groups `id`, `signal`. |
| `roles` | role word → `kind` or class of the partner that gets the id: `Stellmotor` → actuator, `Drucküberwachung`/`Druckwächter`/`Druckgeber` → PressureSensor, `Pumpe` → Pump. |
| `virtual` | words marking a computed value ("Mittelwert", "berechnet") → virtual property. |
| `sensorNamePrefix` | sensors get their abbreviation in front of the name ("TF Sim. Eingang"). |

### `dataPointIds`, `signals`

Regex of the data point ids (used for the drawio **and** the PDF check) and known signal types.

## Typical changes

### New equipment symbol (e.g. heat recovery)

1. **Draw the symbol in the library** `ontology/symbols/gaeco-rlt.drawio` as a stencil cell with a speaking cell id
   (`lib_WRG`), next to it a text with name and 223P class, and have it reviewed.
2. **Keep the copies in sync**: the library copies in `testdata/<plant>/diagrams/` and `Client/public/mock/` (test data, internal only).
3. **Check the 223P class**: does it exist in `ontology/vendor/223p.ttl` (`s223:Class`)? Is it in
   `ontology/s223-selection.json`? If not: add it there, regenerate the models in `_docker/gaeco/` and grant the rights
   ([development](05-development.md#models-and-generators)).
4. **Add the rule** to `symbols`:
   ```json
   { "id": "heat-recovery", "match": { "stencil": "lib_WRG" }, "kind": "equipment",
     "classes": ["AirHeatExchanger"], "name": "WRG" }
   ```
5. Raise `version` (e.g. `1.1`).
6. **Test** (below), PR, release.
7. **AI process**: prompt and library ([schematic requirements](../user/12-schematics.md)) apply automatically as long as the library is
   used.

### New abbreviation for a sensor/actuator (e.g. `CO2`)

```json
{ "id": "co2-sensor", "match": { "shape": "ellipse", "text": "CO2" }, "kind": "sensor",
  "classes": ["ConcentrationSensor"], "quantities": ["Concentration"], "name": "CO2" }
```

The abbreviation must equal the text in the drawio exactly. Locating in the PDF works best if the PDF prints the same
abbreviation.

### New air type / colour

Add the code to `terminals` (`"RCA": "Umluft"`), add the colour to `flowLines.colors`. Also add the colour to the
legend of the library and to the prompt ([schematic requirements](../user/12-schematics.md#prompt-template)).

### New role in labels

Extend `labels.roles`, e.g. `"Frostschutzthermostat": "TemperatureSensor"`. Then in
"Vorerhitzer – Frostschutzthermostat [L21 · DI]" the temperature sensor connected by a functional line gets L21.

### Functional line rule

Put a new rule **before** more general rules (first match wins), e.g. actuator of a valve:
`{ "from": "actuator", "to": "Valve", "rel": "actuates" }`.

### Confirm the class of an assumption

Remove `"status": "assumption"` from the rule once the expert review confirms the class.

## Testing a mapping change

| Step | Command / place | Expectation |
| ---- | --------------- | ----------- |
| JSON valid | `python -c "import json;json.load(open('ontology/schema-mapping.json',encoding='utf-8'))"` | no error |
| unit tests | `dotnet test Gaeco.Schema2Graph.sln` | all green; G318 unchanged (55 elements) |
| vocabulary | test `ShaclAndOntologyTests` | every class/relation written exists in the published TTL files |
| new rule covered | own small drawio in `testdata/` + test in `Server/Api.Tests/Unit/DrawioAndPdfTests.cs` | element with expected class and `rule` |
| snapshot | `SCHEMA2GRAPH_SNAPSHOT=1 python -I tools/e2e_local.py` (fresh upload) → `testdata/<plant>/model.snapshot.json`, copy to `Client/public/mock/`; copy the mapping to `Client/public/mock/schema-mapping.json` | mock shows the new mapping |
| visual check | app → **Mapping** | symbol drawn, class correct |

If the expected interpretation of G318 changes on purpose, do **not** edit `testdata/<plant>/expected.json` by hand;
change its source (`tools/TestData/make_expected.py` and the reviewed topology) and regenerate it.

## Maintenance rules

1. **One source per content**: symbols in the library, rules in `schema-mapping.json`. Copies are not edited
   separately.
2. **Rule ids are stable** – elements carry the id; renaming loses traceability.
3. **Only classes of the pinned 223P version**, and only those published in `s223-selection.json` (and thus in gaeco).
4. **Every change with a test** (at least G318 stays green).
5. **Raise the version** and give the reason in the pull request.
6. After the release: read affected plants again ("Neue Fassung des Schemas einlesen…"), check, write – the plan shows what changes.

## Troubleshooting

| Symptom in the app | Cause | Remedy |
| ------------------ | ----- | ------ |
| element "unclassified", rule `unclassified` | symbol not in the library or stencil changed (e.g. edited in draw.io) | replace the symbol in the drawio by the original from the library or add a rule |
| data point at the wrong element | label too far away / closer to another symbol; role missing in `roles` | move the label to the symbol in the drawio; add the role; correct in the review |
| sensor observes the wrong equipment | sensor not in the air path chain and without functional line | draw a functional line or change "Messort" under "Element korrigieren" in the review |
| air path interrupted | line not attached to both symbols or `strokeWidth < 2` | attach the line in the drawio or make it thicker |
| id "only in PDF" | id missing in the drawio | add it to the drawio or assign/ignore it in the review |
| id "only in drawio" | typo or id not printed as text in the PDF | check the spelling; check the `dataPointIds` pattern |
