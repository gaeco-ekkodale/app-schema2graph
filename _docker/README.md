# Schema2Graph

Writes HVAC plants as ASHRAE 223P plant graph into the gaeco graph. Input per plant: the schematic PDF
(original source) and the schematic redrawn as drawio with the gaeco RLT symbol library (made separately,
e.g. by an AI process). In the menu entry **Schema2Graph** the user uploads both, reviews the elements next to the PDF and
the diagram, resolves open items, picks the building, storey or space of the plant, validates against the
223P SHACL shapes and writes the plant (equipment, connections, sensors, actuators, data point references).
Data points are linked to BACtwin data points (`mont:BACtwinDataPoint` —`mont:isAbout`→ `s223:Property`).

## Installation

1. Install the package from the App Registry (`-local` variant on a developer machine).
2. The database password is generated. The server is reachable at
   `schema2graph.api.${DOMAIN}`; `DOMAIN`, Keycloak and Kafka are shared variables of the environment. The AppOrchestrator generates `KEYCLOAK_CLIENT_SECRET`; the platform host creates the client `app-schema2graph` with it.
3. The models in `gaeco/` (`s223-subset.ttl`, `mont-schema2graph.ttl`, `mont-schema2graph-bactwin.ttl`,
   `mont-s223.guideline`, `mont-schema2graph.guideline`) are declared under `packageFiles` in `manifest.yaml`; the
   PlatformConfig Server uploads them at install. The use case needs write rights on the 223P classes
   (`tools/seed-schema2graph.py` in the repository).
4. Assign the use cases in PlatformConfig: the app reads their graphs and writes plants only into them. With one
   assigned use case the app takes it; with several the user picks one per plant.

## Services

| Service (= container) | Purpose | Local port |
|---|---|---|
| `schema2graph-server` | REST API (.NET), inbox writer, graph projection, IFC file reader, SHACL validation; labels `app.client=app-schema2graph`, `app.client.kafka=true`, `app.client.inbox=true` | 5710 |
| `schema2graph-client` | Plugin "Schema2Graph" (menu entry, `app.mfe.*` labels, exposed module `Schema2GraphApp`) | 3210 |
| `schema2graph-viewer` | Viewer "Schema" in the PluginHost's viewer bar (`app.mfe.viewer.*` labels, exposed module `Schema2GraphViewer`), same image as the client | – |
| `schema2graph-postgres` | Database of the service (graph projection, plant imports, written state, checkpoints) | 5501 |

## Local start

```
cp .env.example .env    # KEYCLOAK_CLIENT_SECRET is the dev secret of the PluginHost's local mode
cp nuget.config.example nuget.config   # NuGet feeds for the server build
docker compose --env-file .env -f docker-compose.yml -f docker-compose.override.yml up -d --build
```

Documentation: https://github.com/gaeco-ekkodale/app-schema2graph/tree/main/docs
