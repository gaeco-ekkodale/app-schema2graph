# Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
#
# This file is part of the gaeco platform system.
#
# Use of this file is governed by the terms of the license
# in LICENSE.md at the root of this repository.
# Unauthorized copying, modification, distribution, or use of this file,
# via any medium, is strictly prohibited except as expressly permitted
# under that license.

"""Sets up the rights Schema2Graph needs in a running gaeco v3 stack and checks the models and the rights.

    python -I tools/seed-schema2graph.py [rights] [verify]      (default: both)

The models (s223-subset.ttl, mont-schema2graph*.ttl, mont-s223.guideline, mont-schema2graph.guideline)
come with the package in _docker/gaeco; the PlatformConfig Server uploads them when it installs the
package (locally: start.bat models). mont is a model of the platform. Run this script after them.

  rights   Admin group: a Write rule on every 223P class Schema2Graph writes and on
           mont:TimeseriesExternalReference / SchematicDocument / SchematicDiagram in the use case
           (default Demo: the plant is linked to the IFC building there; this is the "223P plant
           view" of the use case). One class rule per class and guideline that holds it
           (PATCH api/AccessRules/...); the AccessService expands the rules onto every property and
           publishes them itself, there is no commit call any more. Waits until the guidelines have
           reached the AccessService.
  verify   the models in the OntologyService and the GuidelineService (the classes the ontologies
           name) and the expanded Write rights of the Admin group on every class (AccessService). The
           relations the ontologies allow are checked by the unit tests on the TTL files
           (Server/Api.Tests, ShaclAndOntologyTests): v3 has no REST endpoint for them.

The script goes the way the browser goes: the admin's token of the PluginHost's login client is
exchanged by the PluginHost (POST api/plugins/{client}/token) for one that names the service in aud -
core-access for the AccessService (the group Admin holds its client role admin, which rules need),
core-platform-config for the OntologyService and GuidelineService (the models' plugin). A GET carries no
content type: the services answer a GET that names a JSON body with 400.

Idempotent; stdlib only. Settings via environment: GAECO_KEYCLOAK, GAECO_PLUGINHOST, GAECO_ACCESS,
GAECO_USE_CASE (name, default Demo), SCHEMA2GRAPH_ONTOLOGY_DIR (default ../ontology next to this
script, for s223-selection.json).
"""

import json
import os
import sys
import time
import urllib.parse
import urllib.request
from urllib.error import HTTPError

HERE = os.path.dirname(os.path.abspath(__file__))
ONTOLOGY_DIR = os.environ.get("SCHEMA2GRAPH_ONTOLOGY_DIR", os.path.join(HERE, "..", "ontology"))
KEYCLOAK = os.environ.get("GAECO_KEYCLOAK", "http://localhost:9345")
USECASE = "http://localhost:5130"
PLUGINHOST = os.environ.get("GAECO_PLUGINHOST", "http://localhost:5240")
ACCESS = os.environ.get("GAECO_ACCESS", "http://localhost:5131")
ACCESS_CLIENT = "core-access"
MODELS_CLIENT = "core-platform-config"  # its token names core-ontology and core-guideline in aud
GUIDELINE = "http://localhost:5008"
ONTOLOGY = "http://localhost:5023"
USE_CASE_NAME = os.environ.get("GAECO_USE_CASE", "Demo")
ADMIN_GROUP = "afc11091-e386-4490-9ea9-00eb02fe6b7f"  # /Admin in the shipped realm (as local-e2e seed.py)
WRITE = "Write"

MONT = "https://gaeco.ekkodale.com/ontology/mont#"
S223 = "http://data.ashrae.org/standard223#"
ONTOLOGIES = ["s223-subset.ttl", "mont-schema2graph.ttl", "mont-schema2graph-bactwin.ttl"]
GUIDELINES = ["mont-s223.guideline", "mont-schema2graph.guideline"]
EXTENSION_CLASSES = [MONT + "TimeseriesExternalReference", MONT + "SchematicDocument", MONT + "SchematicDiagram"]


def selected_classes():
    with open(os.path.join(ONTOLOGY_DIR, "s223-selection.json"), encoding="utf-8") as f:
        return [S223 + c for c in json.load(f)["classes"]]


CLASSES = selected_classes() + EXTENSION_CLASSES

_token = {"value": None, "at": 0.0}
_exchanged = {}


def token():
    if _token["value"] and time.time() - _token["at"] < 120:
        return _token["value"]
    form = urllib.parse.urlencode({
        "grant_type": "password", "client_id": "core-plugin-host-client",
        "username": "admin", "password": "admin"}).encode()
    with urllib.request.urlopen(f"{KEYCLOAK}/realms/gaeco/protocol/openid-connect/token", form) as r:
        _token.update(value=json.load(r)["access_token"], at=time.time())
    return _token["value"]


def exchanged_token(client):
    """A token of the service's client, exchanged by the PluginHost for the admin's; kept for two minutes."""
    value, at = _exchanged.get(client, (None, 0.0))
    if value and time.time() - at < 120:
        return value
    # No body, so no content type: the token to exchange is the one in the header.
    req = urllib.request.Request(f"{PLUGINHOST}/api/plugins/{client}/token", method="POST",
                                 headers={"Authorization": f"Bearer {token()}"})
    try:
        with urllib.request.urlopen(req, timeout=30) as r:
            value = json.load(r)["access_token"]
    except HTTPError as e:
        raise SystemExit(f"token of {client}: HTTP {e.code} {e.read().decode('utf-8', 'replace')[:300]} "
                         "- is the plugin installed and admin in the group Admin?")
    _exchanged[client] = (value, time.time())
    return value


def call(url, method="GET", body=None, content_type="application/json", timeout=120, raw=False, client=None):
    data = json.dumps(body).encode() if body is not None and content_type == "application/json" else body
    headers = {"Authorization": f"Bearer {exchanged_token(client) if client else token()}"}
    # Only with a body: a GET that names a JSON body gets 400 (GET api/Guidelines/{id}/classes).
    if data is not None:
        headers["Content-Type"] = content_type
    req = urllib.request.Request(url, data=data, method=method, headers=headers)
    try:
        with urllib.request.urlopen(req, timeout=timeout) as r:
            content = r.read()
            if raw:
                return content
            text = content.decode("utf-8-sig")
            return json.loads(text) if text.strip()[:1] in "[{" else text
    except HTTPError as e:
        raise SystemExit(f"{method} {url}: HTTP {e.code} {e.read().decode('utf-8', 'replace')[:500]}")


def short(classes):
    return [c.rsplit("#", 1)[-1] for c in classes]


def use_case_id():
    for u in call(f"{USECASE}/api/usecases"):
        if u["name"] == USE_CASE_NAME:
            return u["id"]
    raise SystemExit(f"use case {USE_CASE_NAME} not found - create it first (local-e2e seed.py)")


def holders():
    """{class: [ids of the guidelines that hold it]} as the AccessService knows them."""
    wanted = set(CLASSES)
    held = {}
    for _ in range(60):  # the guidelines reach the AccessService through Kafka
        held = {}
        for g in call(f"{ACCESS}/api/Guidelines", client=ACCESS_CLIENT):
            for c in call(f"{ACCESS}/api/Guidelines/{g['id']}/classes", client=ACCESS_CLIENT):
                if c["id"] in wanted:
                    held.setdefault(c["id"], set()).add(g["id"])
        if len(held) == len(wanted):
            return held
        time.sleep(5)
    raise SystemExit(f"no guideline of the AccessService holds {short(sorted(wanted - set(held)))} - "
                     "models not uploaded (start.bat models / package install) or not propagated yet?")


def rights(uc):
    held = holders()
    changes = [{"guidelineId": g, "classificationId": cls, "right": WRITE}
               for cls in CLASSES for g in sorted(held[cls])]
    result = call(f"{ACCESS}/api/AccessRules/usecase/{uc}/usergroup/{ADMIN_GROUP}", "PATCH",
                  {"changes": changes}, timeout=300, client=ACCESS_CLIENT)
    print(f"{USE_CASE_NAME}: Write rules for Admin on {len(CLASSES)} classes ({len(changes)} class rules, "
          f"{result.get('added', 0)} added, {result.get('changed', 0)} changed); "
          "the AccessService expands and publishes them")


def writable(uc, cls):
    quoted = urllib.parse.quote(cls, safe="")
    rows = call(f"{ACCESS}/api/AccessRights/usecase/{uc}/usergroup/{ADMIN_GROUP}/classification/{quoted}",
                client=ACCESS_CLIENT)
    return bool(rows) and all(r.get("right") in (WRITE, 1) for r in rows)


def verify(uc):
    ontologies = {o["fileName"]: o["id"] for o in call(f"{ONTOLOGY}/ontologies", client=MODELS_CLIENT) if o.get("fileName") in ONTOLOGIES}
    print("OntologyService:", sorted(ontologies.items()))
    guidelines = {g["fileName"]: g["id"] for g in call(f"{GUIDELINE}/guidelines", client=MODELS_CLIENT) if g.get("fileName") in GUIDELINES}
    print("GuidelineService:", sorted(guidelines.items()))
    named = set()
    for oid in ontologies.values():
        named.update(call(f"{ONTOLOGY}/Ontology/{oid}/classes", client=MODELS_CLIENT))
    unnamed = [c for c in CLASSES if c not in named]
    print(f"Ontologies: {len(CLASSES) - len(unnamed)}/{len(CLASSES)} classes named"
          + (f", missing {short(unnamed)}" if unnamed else ""))

    pending = list(CLASSES)
    for _ in range(30):  # the AccessService expands the rules right before it publishes them
        pending = [c for c in pending if not writable(uc, c)]
        if not pending:
            break
        time.sleep(5)
    print(f"AccessService {USE_CASE_NAME}: Admin may write {len(CLASSES) - len(pending)}/{len(CLASSES)} classes"
          + (f", not {short(pending)}" if pending else ""))
    if len(ontologies) < len(ONTOLOGIES) or len(guidelines) < len(GUIDELINES) or unnamed or pending:
        raise SystemExit(1)


if __name__ == "__main__":
    steps = sys.argv[1:] or ["rights", "verify"]
    uc = use_case_id() if {"rights", "verify"} & set(steps) else None
    if "rights" in steps:
        rights(uc)
    if "verify" in steps:
        verify(uc)
