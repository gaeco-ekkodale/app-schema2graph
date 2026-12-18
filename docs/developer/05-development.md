# Development

The local start with `start.bat` is in the [README](../../README.md#develop-locally); installing the package in
[Setting up Schema2Graph](../user/13-setup.md), its variables and settings in [Configuration](04-configuration.md).

## Prerequisites

- .NET 10 SDK, Node 26 (as the client image), Python 3.12+ for the tools (`pip install pdfplumber rdflib pyshacl`),
  Docker.
- The `Gaeco.*` packages come from the gaeco feed (GitHub Packages), which needs a GitHub token with `read:packages`:
  copy `_docker/nuget.config.example` to `_docker/nuget.config` (git-ignored) and paste the token. The server image
  gets it as build secret `nugetconfig`, a local restore with `dotnet restore --configfile _docker/nuget.config`.

## Server

```bash
dotnet build Gaeco.Schema2Graph.sln
dotnet test Gaeco.Schema2Graph.sln
cd Server && dotnet run --project Api       # http://localhost:5710, Swagger /swagger (Development)
docker build --secret id=nugetconfig,src=_docker/nuget.config -f Server/Api/Dockerfile .   # from the repository root
```

Migrations run at start. A new one: `cd Server && dotnet tool restore && dotnet ef migrations add <Name> -p
Infrastructure -s Api -o Migrations`.

## Client

```bash
cd Client
npm ci
npm run dev           # http://localhost:3210 against the server; .env from .env.example
npm run dev:mock      # without a server: mock API with the reference plant from public/mock/
npm run lint && npm test -- --run && npm run build
```

`/node-viewer?nodeId=…` plays the PluginHost's viewer bar (in mock mode node ids are `mock-<plant>-<key>`).

The mock (`src/mocks/mockApi.ts`) implements the API shapes of `src/types/index.ts` with the files in
`Client/public/mock/` (PDF, drawio, `model.snapshot.json`, mapping, library); the build removes them from `dist/`.
`public/mock/` holds a third-party plan and is not part of the public repository, so `npm run dev:mock` and the
tests that read it only run internally.

## Tests

| Level | Where | Content |
| ----- | ----- | ------- |
| Server | `Server/Api.Tests` | G318 against `expected.json` (elements, classes, data points, relations, flow order, PDF boxes), open items, planner idempotence, SHACL 0 violations, vocabulary against the published TTL files, BACtwin matching, input limits |
| Client | `Client/src/**/*.test.ts` | drawio parser, stencils, geometry and rotation, PDF boxes, review patches, mock flow |
| SHACL cross-check | `python -I tools/validate_shacl.py plant.ttl [--json report.json]` | pyshacl with SHACL-AF against `ontology/vendor/223p.ttl`, about 5 minutes |

`testdata/` (the reference plant G318, a third-party plan), the tests that read it and the tools working on it
(`tools/TestData/`, `tools/e2e_local.py`) are not part of the public repository. The expected values come from
independent sources (the reviewed 223P topology, the PDF words) and are generated, never copied from the interpreter
output:

```bash
pip install pdfplumber
python -I tools/TestData/make_expected.py testdata/<plant>/diagrams/<reviewed topology>.drawio \
    testdata/<plant>/<schematic>.pdf testdata/<plant>/expected.json
```

Adding a reference plant: PDF and reviewed drawio to `testdata/<plant>/`, the expected values as a table, extend
`make_expected.py`, a test fixture like `G318Fixture`; resolve differences in the mapping ([mapping](06-mapping.md))
or the drawing.

`tools/e2e_local.py` walks the whole flow with the reference plant against a local stack (upload, review, location,
SHACL, write, confirmation, BACtwin link, gaeco-mcp queries). It uses fixed local addresses and older Instance Service endpoints and
is not adapted to the current platform. `SCHEMA2GRAPH_SNAPSHOT=1` writes `model.snapshot.json` for the mock.

## Models and generators

| File | Produced by |
| ---- | ----------- |
| `ontology/vendor/223p.ttl` | download of open223 commit `b4c8e937` (pinned). To change it: replace the file, adjust `source` in `s223-selection.json`, regenerate everything |
| `ontology/s223-selection.json` | by hand: the 223P classes the app writes, relations, enum relations, QUDT quantity kinds |
| `ontology/mont-schema2graph.json` | by hand: the extension, 3 classes and their properties |
| `_docker/gaeco/s223-subset.ttl`, `mont-s223.guideline`, `mont-schema2graph.guideline` | `cd tools/S223Guideline && dotnet run`; `dotnet run -- --verify` regenerates into a temp folder, compares byte by byte and reads the guidelines back |
| `_docker/gaeco/mont-schema2graph.ttl`, `mont-schema2graph-bactwin.ttl` | `python -I tools/MontSchema2Graph/generate_mont_schema2graph_ttl.py` |

Identifiers are UUIDv5 of fixed names, so regenerating gives byte-identical files.

**Domain and range from SHACL.** `223p.ttl` has no `rdfs:domain`/`rdfs:range`. For a relation P the generator
collects every node shape C with a property shape `sh:path P` and its target classes (`sh:class`, also inside
`sh:or`, `sh:xone`, `sh:and`, `sh:qualifiedValueShape`, anonymous `sh:node`). Domain = selected classes that are C or
below; range = selected classes below a target class. Both lists are explicit, because the ontology topic pairs every
subject with every object per predicate and ontology.

A new 223P class or relation: add it to `s223-selection.json`, generate, release a new package version (models),
grant the rights ([setup](../user/13-setup.md#rights)). The test `ShaclAndOntologyTests` checks that the planner writes only
vocabulary of `_docker/gaeco/*.ttl`.

## Troubleshooting

| Topic | What to know |
| ----- | ------------ |
| Stencils | compared byte-exactly with the library; a symbol edited in draw.io becomes `unclassified` |
| Rotated PDF text | pdfplumber reads it backwards (`11L`), PdfPig forwards; both are handled |
| gaeco relations | exact domain/range lists, no subclass inference; `mont:isAbout` for BACtwin is in its own TTL |
| Shared `mont:isAbout` | AASX, BACtwin and Schema2Graph use it; always filter queries by subject class |
| RDF-only triples | `mapsTo`, `hasEnumerationKind` are never sent as events |
| SHACL | dotNetRDF needs the `rdfs:Class` typing; no RDFS inference over the gaeco TTL domain lists |
| Rejected batch | the write stays `pending`; the reasons are in the plugin **Event Router** (batch id in the write details) |
| Class in the node id | an element with a changed class becomes a new node; the old one is withdrawn |
| Mapping change | takes effect with a new server image; read plants again with "Neue Fassung des Schemas einlesen…" |
| Token audience | a REST token must name `app-schema2graph` in `aud` and carry its client role `user`, else 403 |
| Second plant key | a second import of an already written plant key is refused on write (409); update the existing import |
