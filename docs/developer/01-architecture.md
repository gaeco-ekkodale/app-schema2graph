# Architecture

## Three layers

```
 ┌──────────────────────┐     ┌──────────────────────────┐     ┌──────────────────────────────┐
 │ 1 Original           │     │ 2 Schematic drawio       │     │ 3 223P plant graph in gaeco  │
 │ schematic PDF        │ ──► │ (gaeco RLT symbols,      │ ──► │ equipment, air paths,        │
 │ (vector, data point  │ AI  │ labels, coloured air     │ app │ sensors, actuators,          │
 │ plan, terminal strip)│     │ paths, functional lines) │     │ data point references        │
 └──────────────────────┘     └──────────────────────────┘     └──────────────────────────────┘
        source, kept               working basis, what               result, queryable
        unchanged                  the user sees
```

| Layer | Produced by | Purpose |
| ----- | ----------- | ------- |
| 1 PDF | the planner | source of truth; data point ids are checked against it; source position of every element |
| 2 drawio | a separate AI process or by hand ([schematic requirements](../user/12-schematics.md)), with the library `ontology/symbols/gaeco-rlt.drawio` | readable schematic in gaeco; machine-readable because only library symbols, defined lines and structured labels are used |
| 3 graph | this app, through the mapping file `ontology/schema-mapping.json` ([mapping](06-mapping.md)) | queries, links to the building and to BACtwin data points |

The app recognises nothing in the PDF image: symbols and lines are read only from the drawio. The PDF is used to
check data point ids and vector text and to locate the elements. Every interpretation goes through a review by a
person; open items block writing.

## Parts

```
              ┌──────────────────── Schema2Graph app ────────────────────┐
 PluginHost   │ app    ./Schema2GraphApp     ──REST────►  Server         │──► inbox …graph.inbox.app-schema2graph
 (menu,       │ viewer ./Schema2GraphViewer  ◄─SignalR──  (.NET 10)      │      └─► Event Router ─► graph of the use case
 viewer bar)  │                              EF Core ─► PostgreSQL       │◄── …graph.public.<useCaseId>.current (assigned)
              └──────────────────────────────────────────────────────────┘◄── …ifc-importer.public.files, use cases
```

| Container | What |
| --------- | ---- |
| `schema2graph-server` | .NET 10, FastEndpoints, EF Core (PostgreSQL), Confluent.Kafka, `Gaeco.Graph.Contracts`, `Gaeco.Graph.Projection`, `Gaeco.UseCase.Projection`, SignalR, dotNetRDF (SHACL), PdfPig |
| `schema2graph-client` | The app (module `Schema2GraphApp`, menu entry "Schema2Graph"): React, Vite, Module Federation, pdf.js, own SVG renderer for drawio |
| `schema2graph-viewer` | The viewer "Schema" (module `Schema2GraphViewer`), same image |
| `schema2graph-postgres` | PostgreSQL 18 |

The server image is built from the repository root: it embeds `ontology/vendor/223p.ttl`,
`ontology/schema-mapping.json` and `ontology/symbols/gaeco-rlt.drawio` (`EmbeddedResource` in
`Server/Domain/Domain.csproj`), so a mapping change needs a new server image.

### Server projects

| Project | Content |
| ------- | ------- |
| `Domain` | `Schema2Graph/`: `SchematicInterpreter` + `SchematicMapping` (drawio + mapping → model), `SourceLocator` (PDF boxes), `PdfCheck` (vector text, ids incl. rotated text, title block), `PlantModelBuilder`, `PlantModel` (elements, relations, overrides), `ModelChecks`, `GraphPlanner` (223P nodes and relations), `GraphDiff` (snapshot of a plant, plan against the last write), `ShaclValidator`, `S223Ontology`, `BactwinMatcher`, `Vocabulary`, `DrawioProfile` (only for drawio files with `s2g_profile`). `Graph/`: buildings, storeys, spaces from the projection |
| `Events` | The IFC file event of `ekkodale.gaeco.app-ifc-importer.public.files` |
| `Infrastructure` | `Schema2GraphDbContext` with the graph and use case projections, repositories, migrations (applied at start) |
| `Api` | Endpoints, `PlantService` (the whole flow), `AssignedUseCases`, `InboxProducer`, `IfcFileConsumer`, progress hub |
| `Api.Tests` | xUnit on the reference plant G318 and the models in `_docker/gaeco/` |

### Client

| Path | Content |
| ---- | ------- |
| `src/Schema2GraphApp.tsx` | Plant list, plant page with the steps 1 Modell prüfen, 2 Ort wählen, 3 Prüfen & Schreiben, 4 BACtwin verknüpfen |
| `src/Schema2GraphViewer.tsx` | Viewer "Schema" |
| `src/components/` | Plant list, review, element card, location, write, BACtwin and mapping views |
| `src/viewer/` | `SchematicViewer` with the tabs Original-PDF / Schema, `DrawioView`, `PdfView`, `PanZoomStage` |
| `src/drawio/` | Read-only drawio parser and renderer: plain and compressed pages, stencils, rotation, edges |
| `src/pdf/` | pdf.js worker setup (same-origin blob URL, so it works inside the PluginHost), PDF boxes |
| `src/api/`, `src/types/` | Calls and the API contract with the server; `src/mocks/` the mock API |
| `src/features/` | Progress snackbar on `/hubs/progress` |
| `src/shared/` | Plugin shell (auth), plugin props, buttons and colours of the host (`--app-color-*`), German labels |

The UI is German. It names elements by their German type; 223P classes, keys, node ids and rule texts are under
**Technische Details**.

## Use cases and rights

The server is the Keycloak client `app-schema2graph` (labels `app.client`, `app.client.kafka`,
`app.client.inbox`). Kafka login: SASL/OAUTHBEARER with the scope `kafka`. A REST token must name
`app-schema2graph` in `aud` and carry its client role `user` (the role `admin` includes it); the PluginHost
exchanges the plugin's token for it.

The app works in the use cases assigned to it in Platform Config: the graph projection reads exactly their state
topics, and the event router accepts its batches only for them. Each plant has one target use case
(`plant_import.use_case_id`), chosen with its location; with one assigned use case it is taken without asking. It is
fixed once the plant is written. Every read and write names the use case and is refused (409) for one that is not
assigned. A use case no longer assigned is hidden; its rows stay until it is deleted.

## Data flow

```
GET /use-cases           the assigned use cases with their names
POST /plants (PDF, drawio)
  └─ PdfCheck.Read                               vector text? words, ids (also rotated), title block
  └─ PlantModelBuilder
       ├─ SchematicInterpreter.Interpret         cells → elements/relations (rules of schema-mapping.json)
       └─ SourceLocator.Locate                   elements → PDF boxes
  └─ store (plant_import: files, model, overrides)
GET /plants/{id}         model + overrides + ModelChecks (issues, open items)
PATCH …/elements/{key}   override per element
PUT …/location           location node and target use case
POST …/validate          ModelChecks + GraphPlanner + ShaclValidator (cached per graph fingerprint)
GET …/plan               GraphDiff.Plan: changes against the last write (dry run)
POST …/write             checks; GraphDiff.Snapshot → one snapshot batch (source plant-{plantKey}) → inbox
POST …/bactwin           snapshot batch of all links (source plant-{plantKey}-bactwin)
Kafka ….current          Gaeco.Graph.Projection → graph_*; BatchApplied of the batch → write confirmed
Kafka use cases          Gaeco.UseCase.Projection → usecase_* (names for the use case picker)
Kafka ifc-importer files IfcFileConsumer → ifc_file (buildings with an IFC model for the location picker)
```

Topics, the inbox and the progress hub: [Interfaces](02-interfaces.md).

## Checks before writing

All block writing:

1. Interpretation: element keys unique, 223P classes known in the pinned 223P, edge ends known; unknown symbols are
   `unclassified`.
2. PDF: vector text present (else the import is rejected); every data point id of the drawio occurs in the PDF text
   (rotated text is read both ways, `11L` = `L11`); ids only in the PDF are open items until assigned or ignored.
3. Review: no element `unclassified` or `check`, no open item.
4. Location selected.
5. SHACL: the planned plant graph as RDF validated against the shapes of `223p.ttl`; every violation with element
   key, focus node, shape and message. Warnings do not block.

## Interpreter

`SchematicInterpreter` has no plant-specific knowledge; all rules come from the mapping file and the stencils of the
library ([mapping](06-mapping.md)).

- **Symbols**, first matching rule wins: stencil payload byte-equal to the library cell (an edited shape is not
  recognised: better `unclassified` than wrong); ellipse or rect with exact text (`TF`, `T`, `P`, `R`, `TPS`, `M`,
  `FU`); black ellipse 4–10 px = junction; ellipse ≤ 3 px = air path end; any other non-text cell = `unclassified`.
  Every element carries the id of the rule that produced it.
- **Air path ends**: the nearest text with a code or name of `terminals` names the `PhysicalSpace` ("ODA Außenluft").
- **Air paths**: solid lines from `minStrokeWidth`, direction source → target. Sensors drawn in a line are taken out
  (A → TF → B becomes A → B) and observe the nearest upstream element that is not a sensor; an explicit functional
  line wins.
- **Functional lines**: first rule of `functionLines` (sensor → `observes`, actuator → `actuates`, VFD → fan and
  breaker → * electrical, pump → humidifier `contains`).
- **Labels**: assigned to the symbol with the lowest score `3 × distance across the label axis + distance along the
  axis beyond the label ends`, up to `maxDistance`. Text `name – role [id · signal]`: with a role the data point
  goes to the partner of that role; "Mittelwert" → virtual property.
- **Implicit plant**: element `plant`, class `AirHandlingUnit`, name from the PDF title block, else the plant key.
- Optional cell attributes (`s2g_class`, `s2g_name`, `s2g_dataPoints`, `s2g_signals`, `s2g_status`, `s2g_pdf`)
  override the interpretation per cell. A drawio with `s2g_profile` on `<mxfile>` is read by `DrawioProfile`.

## Locating elements in the PDF

`SourceLocator` gives every element a box in the PDF, so the viewer can zoom to it:

1. **Anchors**: every data point id stands on the terminal strip at the bottom; in the same column the PDF prints
   the symbol text of the element (`TF`, `P`, `M`, `FU` …) → exact box.
2. **Fit**: a linear map drawio → PDF per axis (least squares, outliers dropped, two re-anchoring rounds).
3. **Other elements**: the words of their label near the predicted position (rotated text and umlauts normalised;
   PdfPig reads rotated words forwards, pdfplumber backwards). Without a data point: label ∪ predicted symbol when
   the gap is ≤ 25 pt, otherwise the label box widened by 12 pt.
4. `s2g_pdf` on a cell wins; the user can correct a box in the review.

## Overrides

Review corrections are stored per element as `ElementOverride` (JSON column `overrides`), keyed by the drawio
**cell id**. draw.io keeps cell ids when a file is edited, so overrides survive `PUT …/drawio` with a new version.
The corrected drawio (`GET …/diagram?corrected=true`) carries them as `s2g_*` attributes.

## Writing

- Node id = **UUIDv5**(namespace `5d0e1c3a-9b7f-5e2d-8c4a-1f6b3e9d7a20`, `"{plantKey}/{path}|{classIri}"`). Writing
  the same plant again gives the same ids, so no duplicates. The class is part of the id because the graph never
  reclassifies a node: an element with a new class becomes a new node, the old one is withdrawn.
- A write sends the **complete plant** as one snapshot batch of the source `plant-{plantKey}`: every node, then every
  relation, then `BatchCompleted`, in one Kafka transaction with CloudEvents headers. What the snapshot leaves out,
  the event router withdraws.
- Only nodes of this plant are in the batch; the location and BACtwin nodes are only relation ends.
- BACtwin links are a second source, `plant-{plantKey}-bactwin`. `DELETE …?graph=true` sends empty snapshots for
  both sources, which removes the plant from the graph.
- A write is confirmed once its `BatchApplied` is on the state topic (`plant_import.last_batch_id`).
- Some triples the SHACL shapes need are not gaeco relations and go only into the RDF used for validation, never into
  events: `s223:mapsTo` (boundary connection points of the plant), `s223:hasEnumerationKind`.
- Connection points the shapes require but the drawio does not show are added and named "… (nicht im Schema)" (water
  inlets and outlets of coils and pumps, power inlets). A VFD → fan `actuates` is written as an electrical connection,
  because 223P forbids `actuates` on equipment.

## SHACL validation

`ShaclValidator` validates the planned plant graph against `223p.ttl` with dotNetRDF:

- Every `s223:Class` is additionally typed `rdfs:Class`; dotNetRDF applies implicit class targets only to
  `rdfs:Class` shapes.
- Data = the plant RDF plus the needed part of the ontology (class hierarchy, shapes of the used classes,
  enumeration values); QUDT quantity kinds and units are typed in the validated graph (QUDT is not vendored).
- Left out because dotNetRDF evaluates them wrongly (`ShaclValidator.DotNetRdfDefects`): the ontology's own
  documentation checks, the "double-counting" warning and the reference-location check for sensors.
- Results are cached per plant graph fingerprint, so validate + write validates once.
- No RDFS inference over the domain lists of the gaeco TTL files: they mean "one of", not "all of".

`tools/validate_shacl.py` cross-checks a plant with pyshacl ([development](05-development.md#tests)).

## Plugins and selection

One Module Federation remote (`assets/remoteEntry.js`, served `no-cache` by nginx) exposes both modules:

The labels of both containers are listed under [Configuration](04-configuration.md#labels).

The PluginHost passes `selection` (`{nodeId, classification?, useCaseId?}`) and `select`:

- The **viewer** loads `GET /api/viewer/nodes/{nodeId}` and the plant's elements, shows PDF and drawio read-only and
  zooms to the element. A click on another element selects its node; a new selection moves the focus instead of
  reloading. A node of no plant gives a short note.
- The **app** selects the element's node when the user picks an element in the review, so the viewers follow.

Standalone pages for development: `/schema2graph` (`?mapping=1`, `?step=`, `?el=`, `?view=pdf`) and
`/node-viewer?nodeId=…` (plays the viewer bar).

## Data model and API

The graph the app writes, the ontology files and the database: [Data model](03-data-model.md); the REST API and
the inbox events: [Interfaces](02-interfaces.md).

## Limits

- No image recognition: without a drawio no import. Scanned PDFs are rejected.
- Only library symbols and the defined circle and box abbreviations are recognised; new kinds need a mapping change.
- No geometry in the building, no live values (references only).
- One plant per import; multi-page plans: page 1 only.
- Air handling units (air paths) are the target; water and electrical circuits only as far as the schematic shows
  them.
