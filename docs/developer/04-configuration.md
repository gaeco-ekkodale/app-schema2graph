# Configuration

## Package variables

| Variable | Default | What |
| --- | --- | --- |
| `DOMAIN` | – | Domain of the environment; the server runs at `schema2graph.api.<DOMAIN>` |
| `SCHEMA2GRAPH_MOUNT_ROUTE` | `/schema2graph` | Route of the menu entry; must differ from every other plugin route |
| `KEYCLOAK_SERVER_HOSTNAME` | – | Keycloak as the browser reaches it, without scheme |
| `KEYCLOAK_REALM` | `gaeco` | Realm |
| `KEYCLOAK_CLIENT_SECRET` | generated | Secret of `app-schema2graph` |
| `KAFKA_ADDRESS` | `gaeco-broker:29092` | Kafka bootstrap address |
| `KEYCLOAK_URL` | `http://keycloak-server:8080` | Keycloak inside the Docker network, without `/realms`, for the Kafka login |
| `SCHEMA2GRAPH_POSTGRES_PASSWORD` | generated | Database password |
| `IMAGE_BASE_PATH` | the environment's | Registry the images are pulled from |

The full list with groups and descriptions is `_docker/.env.schema.yaml`. Fixed in the package: client id
`app-schema2graph`, database and user `schema2graph`, `ASPNETCORE_ENVIRONMENT=Production`. Topics, consumer groups
and the sources of the plants are fixed in the code.

## Server settings

`Server/Api/appsettings.Development.json` points at the local platform: Kafka `localhost:9092` with the login of
`app-schema2graph`, Keycloak `localhost:9345`, PostgreSQL `localhost:5501` (database, user and password
`schema2graph`).

| Settings | Keys (environment) |
| -------- | ------------------ |
| Database | `Database__Host`, `Database__Port`, `Database__Name`, `Database__User`, `Database__Password` |
| Keycloak | `Keycloak__ServerUrl`, `Keycloak__Realm`, `Keycloak__Authority` (issuer, kept apart from the metadata address), `Keycloak__AdditionalIssuers`, `Keycloak__RequireAuthentication` (false only for local experiments) |
| Kafka | `Kafka__Address`, `Kafka__TokenEndpoint` |
| Client | `KEYCLOAK_CLIENT_ID` (required in `aud` of user tokens, Kafka login), `KEYCLOAK_CLIENT_SECRET` |

## Client

`Client/.env.example`: `VITE_API_URL`, `VITE_SCHEMA2GRAPH_PATH`; `VITE_KEYCLOAK_AUTHORITY` and
`VITE_KEYCLOAK_CLIENT_ID` for the standalone app only (an empty authority runs without login against a server with
`Keycloak__RequireAuthentication=false`).

## Labels

In `_docker/docker-compose.yml`. The server carries `app.client=app-schema2graph`, `app.client.secret`,
`app.client.kafka=true` and `app.client.inbox=true` (the platform creates the app's inbox from it). Both client
containers carry `app.client=app-schema2graph` and:

| Container | Labels |
| --------- | ------ |
| `schema2graph-client` | `app.mfe.exposedModule=Schema2GraphApp`, `app.mfe.displayName=Schema2Graph`, `app.mfe.route` (`SCHEMA2GRAPH_MOUNT_ROUTE`) |
| `schema2graph-viewer` | `app.mfe.exposedModule=Schema2GraphViewer`, `app.mfe.viewer.title=Schema`, `app.mfe.viewer.classifications` (`http://data.ashrae.org/standard223#*`, `mont#SchematicDocument`, `mont#SchematicDiagram`), `app.mfe.viewer.indicator=incoming:…/mont#isAbout`, `app.mfe.viewer.keepMounted=true` |
