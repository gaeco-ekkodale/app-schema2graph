# Interfaces

## Kafka

| Topic | Direction | Consumer group / id |
| ----- | --------- | ------------------- |
| `ekkodale.gaeco.graph.public.<useCaseId>.current` | read | `app-schema2graph.graph` |
| the use case topic (`Gaeco.UseCase.Projection`) | read | `app-schema2graph.usecase` |
| `ekkodale.gaeco.app-ifc-importer.public.files` | read | `app-schema2graph.ifc` (positions in `consumer_checkpoint`) |
| `ekkodale.gaeco.graph.inbox.app-schema2graph` | write | `transactional.id` `app-schema2graph.plants` |

There is no return channel for rejections: a rejected batch stays `pending`; the plugin **Event Router** shows the
reasons and conflicts.

## Inbox events

Topic `ekkodale.gaeco.graph.inbox.app-schema2graph` (the app's inbox, created by the platform from the label `app.client.inbox`). Each write is one
snapshot batch in one Kafka transaction (`transactional.id` `app-schema2graph.plants`): `NodeUpserted` for every node,
then `RelationUpserted` for every relation, then `BatchCompleted` (mode snapshot) – the types of `Gaeco.Graph.Contracts` with
CloudEvents headers `ce_*`. Every event carries `useCaseId`, `source` (`plant-{plantKey}` or `plant-{plantKey}-bactwin`), `batchId` and
`actor`. What a snapshot leaves out, the event router withdraws. Confirmation: the `BatchApplied` of the batch on
`ekkodale.gaeco.graph.public.<useCaseId>.current`; rejections and conflicts are shown in the plugin "Event Router".

## REST API (base `/api`, JWT bearer)

JSON camelCase, enums lower case, as `Client/src/types/index.ts`. Errors: `application/problem+json` with `title`,
`status`, `detail`, `issues[]`, `violations[]` at the top level.

| Method | Route | Purpose / shape |
| ------ | ----- | --------------- |
| POST | `/plants` | multipart `pdf`, `drawio`, `plantKey?` → interpret + locate + PDF check, creates an import → `PlantSummary` `{id, plantKey, name, status: draft\|ready\|written\|failed, createdAt, updatedAt?, pdfFileName, drawioFileName, elementCount, openItemCount, locationNodeId?, locationName?, writtenAt?}`. A second import of an already written plant key is refused on write (409) – update that import with `PUT …/drawio`. Limits: PDF ≤ 32 MB with the header `%PDF-`, ≤ 20 pages, ≤ 30 s to read; drawio ≤ 16 MB (also `PUT …/drawio`), no DTD, a compressed page ≤ 32 M characters unpacked (413 / 400). Write, removal and BACtwin link of one plant key run one at a time (409 while another runs). |
| GET | `/plants` | `PlantSummary[]`; status: `failed` (last send failed), `written` (written, nothing pending), `draft` (blocking issues), `ready` |
| GET | `/plants/{id}` | `PlantModel` = summary + `elements: PlantElement[]`, `relations: {cellId, rel, medium?, from, to}[]`, `issues: Issue[]`, `location?: {nodeId, name, classificationIdentifier, kind?}`, `pdfCheck?: {vectorText, pageCount, dataPointIdsInPdf, missingInPdf, missingInModel}`, `ignoredDataPoints: string[]`, `ignoredNote?`, `useCaseId?`, `write?: {status: none\|pending\|confirmed\|failed, sentAt?, confirmedAt?, events, pending, conflicts, nodeCount, relationCount, confirmedNodes, pendingChanges, bactwinLinks, lastError?, batchId?}` (`confirmed` = the batch's `BatchApplied` is on the state topic; `pending` = written nodes the use case does not show yet) |
| – | `PlantElement` | `{key (= cell id of the symbol), cellId, labelCellId?, rule?, kind?, classes[], name, dataPoints[], signals[], status: ok\|assumption\|check\|unclassified\|excluded, note?, container?, quantity?, pdf?: {page,x,y,w,h}, pdfDataPoints: {id, box}[], nodeId?, nodeIds?, overridden?: string[], observes?, actuates?}` – overrides applied |
| – | `Issue` | `{severity: error\|warning\|info, code, message, elementKey?, field?}` (codes e.g. `open-datapoint` error, `ignored-datapoint` info) |
| PATCH | `/plants/{id}/elements/{key}` | only changed fields of `{classes, name, dataPoints, signals, status, container, observes, actuates, pdf}` (`null` clears: lists become empty, `container` back to the plant, `observes`/`actuates` removed, `status` `ok`, `pdf` back to the located box); `{"reset": true}` → `PlantModel` |
| PUT | `/plants/{id}/drawio` | replace the drawio (re-interpret, overrides kept by key) → `PlantModel` |
| PUT | `/plants/{id}/location` | `{nodeId, useCaseId?}` IFC building/storey/space in the graph of an assigned use case, which becomes the plant's target (empty: the plant's, else the only one assigned; 409 for another use case once written or one not assigned) → `PlantModel` |
| PUT | `/plants/{id}/ignored-data-points` | `{ids, note}` replaces the list → `PlantModel` |
| GET | `/plants/{id}/pdf` | original PDF (bytes, with bearer token) |
| GET | `/plants/{id}/diagram?corrected=` | drawio as uploaded or with overrides applied |
| POST | `/plants/{id}/validate` | all checks incl. SHACL → `{ok, issues[], violations: {elementKey?, nodeId?, focusNode, nodeName?, shape, path?, message, severity: error\|warning\|info, constraint}[], shaclRun, tripleCount}` |
| GET | `/plants/{id}/plan` | dry run against the last write (`GraphDiff.Plan`): `{events: {type: node.upserted\|node.deleted\|relation.upserted\|relation.deleted, elementKey?, nodeId?, classificationIdentifier?, name?, subject?, propertyUri?, object?, payload}[], unchanged, nodeCount, relationCount, nodesCreated, nodesChanged, nodesDeleted, relationsCreated, relationsDeleted}` (`node.deleted` = withdrawn; `unchanged` = plant nodes without node change) |
| POST | `/plants/{id}/write` | checks + one snapshot batch of the whole plant → `{status: sent\|unchanged, sent (events of the batch), unchanged, nodesCreated, nodesChanged, nodesDeleted, relationsCreated, relationsDeleted, writtenAt}`; blocked → **422** with `{issues, violations}`; sending failed → **502** |
| GET | `/plants/{id}/bactwin` | `{matched: {dataPointId, elementKey, propertyNodeId, bactwinNodeId, bactwinName, manual?, linked}[], unmatched: {dataPointId, elementKey, propertyNodeId}[], ambiguous: (unmatched + candidates[])[], candidates: {nodeId, name, bas?, description?}[]}` (409 without location) |
| POST | `/plants/{id}/bactwin` | `{pairs: {dataPointId, bactwinNodeId}[]}` (manual pairs; every match is linked as well) → `{linked, unchanged, events}`; sends the snapshot of all links of the plant, a link no longer matched is withdrawn |
| DELETE | `/plants/{id}` | remove the import; `?graph=true` also sends empty snapshot batches for the plant and for its BACtwin links, which removes them from the graph |
| GET | `/use-cases` | `{listed, useCases: {id, name}[]}`: the use cases assigned to the app (`listed` false while the projection does not know them yet) |
| GET | `/buildings?useCaseId=`, `/buildings/{id}/tree?useCaseId=`, `/elements/search?useCaseId=` | location picker in the graph of an assigned use case (409 otherwise; projection, like BACtwin); the client needs `ifcBuildings[]` and `storeys[].spaces[]` (`id`, `name`) |
| GET | `/viewer/nodes/{nodeId}` | `{nodeId, plantId, plantKey, plantName, elementKey (null for the documents), cellId, pdf?, documentNodeId?, diagramNodeId?, neighbours: key[]}`; 404 = node of no plant |
| GET | `/viewer/plants/{id}/elements` | `{key, cellId, labelCellId?, nodeId, nodeIds?, name, classes[], status, pdf?, pdfDataPoints[]}[]` |
| GET | `/mapping` | `schema-mapping.json` plus `libraryStyles: {libraryCellId: style}` |
| GET | `/status`, `/health` | `/health` anonymous, `/status` signed in: graph size and reading state over the assigned use cases (`graphCaughtUp`, `graphPending`, `graphError`, `useCases`), number of imports, ontology, positions of the IFC file reader |

**BACtwin match rule**: candidates are the `mont:BACtwinDataPoint`s `isAbout` the topmost node above the
plant's location (walking up aggregates / containsElement / building-model relations) or anything in its tree. A
candidate matches a data point id when its `bactwinDescription`, `…/Name` or BAS ends with the id as its own token
(`…_L11`, `L11 …`), or when the user paired it manually. Several candidates → not matched, listed as ambiguous.
Written links stay matched after a reload. Every `isAbout` query filters by subject class (`mont:isAbout` is shared
with AASX and BACtwin).

## Progress hub

`/hubs/progress` (SignalR, anonymous) sends `ProgressChanged` with the streams `graph` (reading the assigned use
cases) and `plants` (the snapshot batch being sent), on change and at most every 500 ms. The client shows them in a
snackbar and reloads the open plant once the graph is read.
