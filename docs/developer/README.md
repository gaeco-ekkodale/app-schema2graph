# app-schema2graph: developer documentation

app-schema2graph turns a plant schematic (vector PDF plus a drawio redrawn with the gaeco RLT symbols) into an
ASHRAE 223P plant graph in gaeco. The .NET server interprets the drawio through a mapping file, checks it against the
PDF and the 223P SHACL shapes and writes each plant as one snapshot batch into its inbox; a React app and a viewer run
in the PluginHost.

- [Architecture](01-architecture.md): layers, parts, rights, data flow, checks, interpreter, locating, writing, SHACL, plugins, limits
- [Interfaces](02-interfaces.md): Kafka topics, inbox events, REST API, progress hub
- [Data model](03-data-model.md): ontology files and vocabulary, the plant graph written, app database, reference plant G318
- [Configuration](04-configuration.md): package variables, server settings, client variables, labels
- [Development](05-development.md): prerequisites, server, client, tests, models and generators, troubleshooting
- [Mapping](06-mapping.md): maintaining the mapping file and the symbol library
