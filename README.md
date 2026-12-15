<div align="center">
  <img src="https://raw.githubusercontent.com/gaeco-ekkodale/.github/main/assets/gaeco_logo_horizontal_color.png" width="200" alt="gaeco logo">

  # app-schema2graph

  <em>HVAC plant schematics (PDF + schematic drawio) as ASHRAE 223P plant graph in gaeco</em>

  [![License](https://img.shields.io/badge/license-fair--code-blue.svg)](LICENSE.md)
  [![Version](https://img.shields.io/github/v/release/gaeco-ekkodale/app-schema2graph)](../../releases)

  [gaeco-ekkodale Organization](https://github.com/gaeco-ekkodale) · [All Repos](https://github.com/orgs/gaeco-ekkodale/repositories)
</div>

---

gaeco (Graphs for Architecture, Engineering, Construction, Operations) is an event-driven microservice platform for BIM data management. It translates external building-industry standards (IFC, IBPDI, Brick Schema, ASHRAE 223 and others) into a shared, versioned classification and relationship model (Guideline + Ontology) and exposes consistent, graph-based building data (Instance) across use cases and departments — without forcing every consumer onto one rigid schema. Built for organizations managing building/portfolio data across disconnected departmental systems (construction, facilities management, leasing, accounting) that need automatic, reliable data propagation instead of manual, error-prone hand-offs.

> This project is licensed under the [Source Available](LICENSE.md). Source code is viewable and usable; commercial use is restricted.

---

# app-schema2graph

In existing buildings, HVAC plants (air handling, heating, cooling) are often documented only as a schematic PDF with
a data point plan. Schema2Graph writes such a plant into the gaeco graph as an **ASHRAE 223P plant graph**:
equipment, air paths, sensors, actuators and data point references, located at a building, storey or space and
linked to BACtwin data points.

- **Input**: the original schematic PDF and a **schematic drawio**, the same schematic redrawn with the gaeco RLT
  symbol library. The drawio comes from a separate
  AI process or is drawn by hand; the app reads nothing from the PDF image.
- **Mapping**: the app interprets the drawio with [`ontology/schema-mapping.json`](ontology/schema-mapping.json)
  (symbol → 223P class, line colour → air type, functional lines, labels) and locates every element in the PDF.
- **Review**: the user checks every element next to the PDF and the schematic, resolves open items, picks the
  location, validates against the 223P SHACL shapes and writes the plant as one snapshot batch into the inbox
  `ekkodale.gaeco.graph.inbox.app-schema2graph`.
- **Viewer "Schema"**: in the PluginHost's viewer bar, the schematic of the selected plant node, PDF and drawio, zoomed
  to the element.

## Running it

The app is part of the gaeco platform and is installed as a package by the AppOrchestrator (`_docker/`, with its
models in `_docker/gaeco/`). To start the platform, see the [quickstart](https://github.com/gaeco-ekkodale/gaeco).
Assigned use cases and write rights: [Setting up Schema2Graph](docs/user/13-setup.md).

## Develop locally

With the gaeco platform running locally (PlatformConfig Server in local mode), from the repository root:

| Command | What it does |
|---|---|
| `start.bat 1 [channel]` | starts the app from images, no build, and uploads the models; channel `1` latest-dev, `2` latest-test, `3` latest, `4` the tags in `_docker/.env` |
| `start.bat 2` | builds the images from local source, starts the app, uploads the models |
| `start.bat 3` | builds the images, starts nothing |
| `start.bat nobuild` | mode 1 with the tags in `_docker/.env` |
| `start.bat models` | only uploads the models of `_docker/gaeco/` |
| `start.bat demo` | demo data: rights in the use case `Demo` and plant G318 written there (`_docker/demo/seed.py`); the schematic PDF and the drawio of the plant are not part of this repository, without them the seed skips the plant |

`start.bat` creates a missing `_docker/.env` from `.env.example`; the server image needs `_docker/nuget.config` (copy
`nuget.config.example`). Without the demo seed, `python -I tools/seed-schema2graph.py` sets the write rights after the
models are uploaded.

| Container | Local port |
|---|---|
| `schema2graph-postgres` | 5501 |
| `schema2graph-server` | 5710 (`/swagger` in Development, `/health`) |
| `schema2graph-client` (app) | 3210 |
| `schema2graph-viewer` (viewer "Schema") | – |

The app opens at http://localhost:5000/schema2graph in the PluginHost. Server and client alone:

```bash
dotnet test Gaeco.Schema2Graph.sln
cd Server && dotnet run --project Api        # http://localhost:5710
cd Client && npm ci && npm run dev           # http://localhost:3210
cd Client && npm run lint && npm test -- --run && npm run build
```

Build as the pipelines do (NUKE, `build/`): `./build.ps1` or `./build.sh`. Details: [development](docs/developer/05-development.md).

## Documentation

- [docs/user/](docs/user/README.md): importing, reviewing, locating, checking and writing a plant, BACtwin link,
  viewer; [schematic requirements](docs/user/12-schematics.md) (what the PDF and the drawio must look like, the AI
  process); [setting up Schema2Graph](docs/user/13-setup.md) (installation, use cases, rights)
- [docs/developer/](docs/developer/README.md): [architecture](docs/developer/01-architecture.md),
  [interfaces](docs/developer/02-interfaces.md) (Kafka, REST API, inbox events),
  [data model](docs/developer/03-data-model.md) (the 223P graph, ontology files, database),
  [configuration](docs/developer/04-configuration.md), [development](docs/developer/05-development.md),
  [mapping](docs/developer/06-mapping.md) (maintaining the mapping file and the symbol library)
- Writing a gaeco app: [modules guide](https://github.com/gaeco-ekkodale/gaeco/tree/main/docs/developer/modules),
  [app template](https://github.com/gaeco-ekkodale/app-boilerplate)

## License

[Source Available](LICENSE.md): the source code is viewable and usable; commercial use is restricted.
