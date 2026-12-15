# Setting up Schema2Graph in a gaeco environment

Schema2Graph is installed as a package by the AppOrchestrator. Installing the platform is covered by the
[quickstart](https://github.com/gaeco-ekkodale/gaeco); use cases and rights in general by the
[user guide](https://github.com/gaeco-ekkodale/gaeco/tree/main/docs/user).

## Requirements

- The gaeco platform with the event router, the PlatformConfig Server, the PluginHost and the Ontology, Guideline,
  UseCase and Access services.
- A use case that holds the buildings with their IFC model: the location of a plant is an IFC building, storey or
  space.
- Optional: the BACtwin app, to link data points to BACtwin data points.

## Steps

1. Install the package. The AppOrchestrator generates the database password and the secret of the client
   `app-schema2graph`; the platform creates the client and registers the app and the viewer from their labels.
2. The PlatformConfig Server uploads the package's models (`_docker/gaeco/`, declared under `packageFiles` in
   `_docker/manifest.yaml`): the ontologies `s223-subset.ttl`, `mont-schema2graph.ttl`,
   `mont-schema2graph-bactwin.ttl` and the guidelines `mont-s223.guideline`, `mont-schema2graph.guideline`. `mont`
   itself is a model of the platform.
3. Assign the use cases to the app in Platform Config. The app offers their buildings and writes plants only into
   them; a use case assigned later shows up within about 30 seconds.
4. Give the users write rights ([below](#rights)).

## Rights

Users need Write on the 223P classes the app writes and on its three extension classes in the use case. Set them in
the Access Service UI, or with the script (idempotent, standard library only), once the models are uploaded:

```bash
python -I tools/seed-schema2graph.py            # rights, then verify
python -I tools/seed-schema2graph.py verify     # only check models and rights
```

It sets one Write rule of the group `Admin` per class in the use case (default `Demo`) through the Access Service;
the Access Service expands the rules onto the properties and publishes them. `verify` checks the models in the
Ontology and Guideline services and the expanded rights. It logs in as the admin through the PluginHost. Settings
from the environment: `GAECO_USE_CASE` (name), `GAECO_KEYCLOAK`, `GAECO_PLUGINHOST`, `GAECO_ACCESS` (default the
local ports 9345, 5240, 5131).

## Configuration

The package variables, their defaults and what the package fixes:
[Configuration](../developer/04-configuration.md).

## Checking it

1. The gaeco menu shows **Schema2Graph**; it opens the import page.
2. **Symbolzuordnung** (symbol mapping) on that page shows the symbol table: the server is reachable.
3. After the first plant is written, selecting one of its nodes offers the viewer **Schema** in the viewer bar.
