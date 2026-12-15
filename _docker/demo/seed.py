# Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
#
# This file is part of the gaeco platform system.
#
# Use of this file is governed by the terms of the license
# in LICENSE.md at the root of this repository.
# Unauthorized copying, modification, distribution, or use of this file,
# via any medium, is strictly prohibited except as expressly permitted
# under that license.

"""Demo data of Schema2Graph: the air handling unit G318, imported from its schematic and written to the graph.

Run by start.bat demo (and Gaeco start-all.bat) after the core demo seed of gaeco-ext.

1. Rights of the group Admin in the demo use case: Write on every property of the 223P classes and of the
   classes mont:TimeseriesExternalReference, SchematicDocument and SchematicDiagram (what the app writes).
2. The import of g318.drawio with its schematic PDF (testdata/g318, without the name of the drawer), plant
   key G318, unless the app has it.
3. The review as testdata/g318/README.md states it: SV3 to the washer pump, SV17 (lifting station) ignored,
   L26 confirmed at the exhaust air filter. Location: the IfcBuilding of the ekkodale Headquarter.
4. Writes the plant, unless the graph confirmed it already, and waits for the confirmation; a write that is not
   confirmed (e.g. the router got it before the rights) is sent again.
"""
import json
import os
import uuid
from pathlib import Path
from urllib.parse import quote, urlencode
from urllib.request import Request, urlopen
from urllib.error import HTTPError

import gaeco_demo as g

APP = os.environ.get("SCHEMA2GRAPH_URL", "http://schema2graph-server").rstrip("/")
HERE = Path(__file__).resolve().parent
PDF = HERE / "3_1_1_Lueftungsschema.pdf"
DRAWIO = HERE / "g318.drawio"
PLANT_KEY = "G318"
BUILDING_NAME = "ekkodale Headquarter"
S223 = "http://data.ashrae.org/standard223#"
MONT = "https://gaeco.ekkodale.com/ontology/mont#"
EXTENSION_CLASSES = [MONT + "TimeseriesExternalReference", MONT + "SchematicDocument", MONT + "SchematicDiagram"]
WRITE_ATTEMPTS = 3
CONFIRM_SECONDS = 180

# The review: element key -> the fields a reviewer sets.
ELEMENTS = {
    "WP": {"dataPoints": ["L46", "SV3"], "signals": ["DO", "400 VAC"]},
    "XFP": {"status": "ok", "name": "Druckwächter Abluftfilter"},
}
IGNORED = {"ids": ["SV17"], "note": "Hebeanlage, nicht Teil der RLT-Anlage"}


def app(admin, method, path, body=None):
    return g.call(method, f"{APP}/api{path}", admin.get(), body=body, timeout=180)


def app_ok(admin, method, path, body=None):
    status, answer = app(admin, method, path, body)
    if status != 200:
        raise SystemExit(f"ERROR: Schema2Graph answered {method} {path.split('?')[0]} with HTTP {status}: {g.short(answer)}")
    return answer


# ---------------------------------------------------------------------------------------------
# 1. Rights
# ---------------------------------------------------------------------------------------------
def rights_file(admin):
    def classes():
        status, answer = g.call("GET", f"{g.ACCESS}/api/Classifications", admin.get(), timeout=120)
        if status != 200:
            return "wait", f"GET /api/Classifications: HTTP {status} {g.short(answer)}"
        known = {c["id"] for c in answer.get("classifications", [])}
        missing = [c for c in EXTENSION_CLASSES if c not in known]
        s223 = sorted(c for c in known if c.startswith(S223))
        if missing or not s223:
            return "wait", "the app's guidelines are not in the Access Service yet"
        return s223 + EXTENSION_CLASSES

    rights = []
    for classification in g.wait_until("the 223P classes in the Access Service", classes):
        properties = g.access_get(admin, f"/api/Classifications/classification/{quote(classification, safe='')}/properties")
        if isinstance(properties, tuple):
            raise SystemExit(f"ERROR: reading the properties of {classification} failed: {properties[1]}")
        rights += [{"classificationId": classification, "propertyId": p["id"], "name": p.get("name"), "right": "Write"}
                   for p in properties]
    return {"format": "gaeco.access-rights", "version": 1, "accessRights": rights}


# ---------------------------------------------------------------------------------------------
# 2. Import
# ---------------------------------------------------------------------------------------------
def upload(admin):
    """POST /api/plants with the PDF, the drawio and the plant key as multipart/form-data."""
    boundary = f"----gaeco-seed-{uuid.uuid4().hex}"
    parts = [f"--{boundary}\r\nContent-Disposition: form-data; name=\"plantKey\"\r\n\r\n{PLANT_KEY}\r\n".encode()]
    for field, path, kind in (("pdf", PDF, "application/pdf"), ("drawio", DRAWIO, "application/xml")):
        parts.append(f"--{boundary}\r\nContent-Disposition: form-data; name=\"{field}\"; filename=\"{path.name}\"\r\n"
                     f"Content-Type: {kind}\r\n\r\n".encode() + path.read_bytes() + b"\r\n")
    body = b"".join(parts) + f"--{boundary}--\r\n".encode()
    request = Request(f"{APP}/api/plants", data=body, method="POST", headers={
        "Authorization": f"Bearer {admin.get()}", "Accept": "application/json",
        "Content-Type": f"multipart/form-data; boundary={boundary}"})
    try:
        with urlopen(request, timeout=300) as response:
            return g.parse(response.read())
    except HTTPError as error:
        raise SystemExit(f"ERROR: Schema2Graph refused the import with HTTP {error.code}: {g.short(g.parse(error.read()))}")


def plant(admin):
    """The id of the import of G318, uploaded when the app has none."""
    existing = next((p for p in app_ok(admin, "GET", "/plants") if p["plantKey"] == PLANT_KEY), None)
    if existing:
        g.log(f"  {PLANT_KEY} is imported already ({existing['status']})")
        return existing["id"]
    summary = upload(admin)
    g.log(f"  imported {DRAWIO.name} with {PDF.name} as {summary['plantKey']}")
    return summary["id"]


# ---------------------------------------------------------------------------------------------
# 3. Review and location
# ---------------------------------------------------------------------------------------------
def review(admin, plant_id):
    model = app_ok(admin, "GET", f"/plants/{plant_id}")
    elements = {e["key"]: e for e in model["elements"]}
    for key, wanted in ELEMENTS.items():
        if key not in elements:
            raise SystemExit(f"ERROR: the import of {PLANT_KEY} has no element {key}.")
        if any(elements[key].get(field) != value for field, value in wanted.items()):
            app_ok(admin, "PATCH", f"/plants/{plant_id}/elements/{key}", wanted)
            g.log(f"  {key}: {', '.join(f'{k} {v}' for k, v in wanted.items())}")
    if model.get("ignoredDataPoints") != IGNORED["ids"]:
        app_ok(admin, "PUT", f"/plants/{plant_id}/ignored-data-points", IGNORED)
        g.log(f"  ignored: {', '.join(IGNORED['ids'])} ({IGNORED['note']})")


def ifc_building(admin, use_case):
    """The IfcBuilding of the HQ as Schema2Graph knows it."""
    def attempt():
        status, buildings = app(admin, "GET", "/buildings?" + urlencode({"useCaseId": use_case}))
        if status != 200:
            return "wait", f"GET /api/buildings: HTTP {status} {g.short(buildings)}"
        for building in buildings:
            if building.get("name") != BUILDING_NAME:
                continue
            tree = app_ok(admin, "GET", f"/buildings/{building['id']}/tree?" + urlencode({"useCaseId": use_case}))
            if tree.get("ifcBuildings"):
                return tree["ifcBuildings"][0]["id"]
        return "wait", f"no {BUILDING_NAME} with an IFC model in Schema2Graph yet"

    return g.wait_until(f"the IFC model of {BUILDING_NAME} in Schema2Graph", attempt)


def locate(admin, plant_id, use_case):
    model = app_ok(admin, "GET", f"/plants/{plant_id}")
    target = ifc_building(admin, use_case)
    if (model.get("location") or {}).get("nodeId") == target and model.get("useCaseId") == use_case:
        return
    app_ok(admin, "PUT", f"/plants/{plant_id}/location", {"nodeId": target, "useCaseId": use_case})
    g.log(f"  location: IfcBuilding {BUILDING_NAME}")


# ---------------------------------------------------------------------------------------------
# 4. Write
# ---------------------------------------------------------------------------------------------
def write(admin, plant_id):
    write_state = app_ok(admin, "GET", f"/plants/{plant_id}")["write"]
    if write_state["status"] == "confirmed":
        g.log(f"  the graph has {PLANT_KEY}: {write_state['nodeCount']} nodes, {write_state['relationCount']} relations")
        return
    validation = app_ok(admin, "POST", f"/plants/{plant_id}/validate")
    if not validation.get("ok"):
        raise SystemExit(f"ERROR: {PLANT_KEY} does not pass the checks of Schema2Graph: {g.short(validation)}")

    def confirmed():
        state = app_ok(admin, "GET", f"/plants/{plant_id}")["write"]
        if state["status"] == "failed":
            raise SystemExit(f"ERROR: writing {PLANT_KEY} failed: {state.get('lastError')}")
        return state if state["status"] == "confirmed" else ("wait", f"{state['confirmedNodes']}/{state['nodeCount']} nodes confirmed")

    for attempt in range(1, WRITE_ATTEMPTS + 1):
        written = app_ok(admin, "POST", f"/plants/{plant_id}/write")
        g.log(f"  write: {written['status']}, {written.get('sent', '?')} events, waiting for the graph ...")
        state = g.wait_until(f"the graph to confirm {PLANT_KEY}", confirmed, timeout=CONFIRM_SECONDS, fatal=False)
        if state is not None:
            g.log(f"  confirmed: {state['nodeCount']} nodes, {state['relationCount']} relations")
            return
    raise SystemExit(f"ERROR: the graph did not confirm {PLANT_KEY} within {CONFIRM_SECONDS} s. "
                     "The plugin Event Router shows whether the batch was rejected and why.")


def main():
    admin = g.Admin(["core-use-case", "core-access", "app-schema2graph"])
    use_case = g.use_case_id(admin)
    g.wait_for_http("the Schema2Graph server", f"{APP}/health")
    g.log(f"Demo data of Schema2Graph in '{g.USE_CASE}': plant {PLANT_KEY} in {BUILDING_NAME}.")

    g.log("[1/4] Rights of the group Admin on the 223P classes")
    g.import_rights(admin, use_case, rights_file(admin))
    g.log(f"[2/4] Import of {DRAWIO.name}")
    if not (PDF.exists() and DRAWIO.exists()):
        g.log(f"  {PDF.name} and {DRAWIO.name} are not part of this repository. Put the schematic PDF and the drawio "
              f"of the plant next to seed.py to import {PLANT_KEY}; skipped.")
        return
    plant_id = plant(admin)
    g.log("[3/4] Review and location")
    review(admin, plant_id)
    locate(admin, plant_id, use_case)
    g.log("[4/4] Graph")
    write(admin, plant_id)
    g.log(f"Done. Open http://localhost:5000, app Schema2Graph, plant {PLANT_KEY}.")


if __name__ == "__main__":
    main()
