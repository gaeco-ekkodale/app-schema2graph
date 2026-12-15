# Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
#
# This file is part of the gaeco platform system.
#
# Use of this file is governed by the terms of the license
# in LICENSE.md at the root of this repository.
# Unauthorized copying, modification, distribution, or use of this file,
# via any medium, is strictly prohibited except as expressly permitted
# under that license.

"""End-to-end check of Schema2Graph against the local-e2e stack (PBIs 9911, 9912).

Run: python -I tools/e2e_local.py   (stdlib only; docker for the Kafka console tools)

Walks the whole path with plant G318 (testdata/g318): upload of the PDF and the schematic drawio
(= gaeco:DIAG-006), interpretation with the mapping file (expected elements, 34 data point ids), PDF check
(36 ids, every element located), open items SV3/SV17 block writing, resolving them in the review (SV3 to
the washer pump, SV17 ignored), location (IFC building of the HQ), SHACL validation, write, confirmation in the graph (InstanceService), writing again sends
nothing, no event for a node outside the plant, BACtwin link, gaeco-mcp (classes, flow order,
external reference of a data point), node viewer endpoints. One line per check, non-zero exit on a
failure. Leaves the plant in the graph (demo data). SCHEMA2GRAPH_E2E_CLEAN=1 removes it first.
"""
import json
import os
import subprocess
import sys
import time
import urllib.error
import urllib.parse
import urllib.request
import uuid

S2G = os.environ.get("SCHEMA2GRAPH_URL", "http://localhost:5710")
BACTWIN = os.environ.get("BACTWIN_URL", "http://localhost:5670")
INSTANCE = "http://localhost:5024"
KEYCLOAK = "http://localhost:9345/realms/gaeco/protocol/openid-connect/token"
GAECO_MCP = "http://localhost:5029/mcp"
PLUGINHOST = "http://localhost:5240"
USE_CASE = "413e3104-521f-4326-b138-398d2c77cb0c"
BROKER = os.environ.get("GAECO_BROKER_CONTAINER", "gaeco-gaeco-broker-1")
CHANGES = "ekkodale.gaeco.graph.public.changes"
HERE = os.path.dirname(os.path.abspath(__file__))
G318 = os.path.join(HERE, "..", "testdata", "g318")
EXPECTED = json.load(open(os.path.join(G318, "expected.json"), encoding="utf-8"))

S223 = "http://data.ashrae.org/standard223#"
MONT = "https://gaeco.ekkodale.com/ontology/mont#"

failures = []


def check(name, ok, detail=""):
    print(f"[{'OK ' if ok else 'FAIL'}] {name}" + (f" - {detail}" if detail else ""), flush=True)
    if not ok:
        failures.append(name)
    return ok


def token():
    data = urllib.parse.urlencode({"client_id": "app-mcp", "client_secret": "change-me", "grant_type": "password",
                                   "username": "admin", "password": "admin", "scope": "openid"}).encode()
    with urllib.request.urlopen(KEYCLOAK, data) as r:
        return json.load(r)["access_token"]


TOKEN = token()


def request(method, url, data=None, headers=None, timeout=180):
    h = {"Authorization": f"Bearer {TOKEN}", **(headers or {})}
    req = urllib.request.Request(url, data, h, method=method)
    try:
        with urllib.request.urlopen(req, timeout=timeout) as r:
            raw = r.read()
            ctype = r.headers.get("Content-Type", "")
            return r.status, (json.loads(raw) if raw and "json" in ctype else raw)
    except urllib.error.HTTPError as e:
        text = e.read().decode(errors="replace")
        try:
            return e.code, json.loads(text)
        except ValueError:
            return e.code, text[:300]


def http(method, url, body=None):
    # Content-Type only with a body: FastEndpoints answers 400 to a JSON GET without one.
    data = json.dumps(body).encode() if body is not None else None
    return request(method, url, data, {"Content-Type": "application/json"} if body is not None else None)


def upload(fields, files):
    boundary = uuid.uuid4().hex
    parts = []
    for name, value in fields.items():
        parts.append(f'--{boundary}\r\nContent-Disposition: form-data; name="{name}"\r\n\r\n{value}\r\n'.encode())
    for name, (filename, content, ctype) in files.items():
        parts.append(f'--{boundary}\r\nContent-Disposition: form-data; name="{name}"; filename="{filename}"\r\n'
                     f'Content-Type: {ctype}\r\n\r\n'.encode() + content + b"\r\n")
    parts.append(f"--{boundary}--\r\n".encode())
    return request("POST", f"{S2G}/api/plants", b"".join(parts), {"Content-Type": f"multipart/form-data; boundary={boundary}"})


def wait_for(predicate, timeout=60, step=2.0):
    end = time.time() + timeout
    while time.time() < end:
        value = predicate()
        if value:
            return value
        time.sleep(step)
    return None


def kafka(tool, *args):
    cmd = ["docker", "exec", "-i", BROKER, f"/opt/kafka/bin/{tool}", "--bootstrap-server", "localhost:9092", *args]
    return subprocess.run(cmd, capture_output=True, text=True, encoding="utf-8", env={**os.environ, "MSYS_NO_PATHCONV": "1"})


def end_offsets(topic):
    out = kafka("kafka-get-offsets.sh", "--topic", topic).stdout
    return {int(p): int(o) for _, p, o in (line.rsplit(":", 2) for line in out.split() if line)}


def read_from(topic, offsets):
    records = []
    for partition, offset in offsets.items():
        out = kafka("kafka-console-consumer.sh", "--topic", topic, "--partition", str(partition), "--offset", str(offset),
                    "--timeout-ms", "10000", "--property", "print.headers=true", "--property", "print.key=true",
                    "--property", "key.separator=|KEY|").stdout
        for line in out.splitlines():
            parts = line.split("|KEY|")
            if len(parts) == 3:
                records.append(tuple(parts))
    return records


class Mcp:
    """One MCP session over streamable HTTP (the use case chosen in gaeco-mcp lives in the session)."""

    def __init__(self, url):
        self.url, self.session, self.next_id = url, None, 0
        self._rpc("initialize", {"protocolVersion": "2025-03-26", "capabilities": {},
                                 "clientInfo": {"name": "schema2graph-e2e", "version": "1"}})
        self._rpc("notifications/initialized", notify=True)

    def _rpc(self, method, params=None, notify=False):
        msg = {"jsonrpc": "2.0", "method": method, **({"params": params} if params is not None else {})}
        if not notify:
            self.next_id += 1
            msg["id"] = self.next_id
        h = {"Content-Type": "application/json", "Accept": "application/json, text/event-stream", "Authorization": f"Bearer {TOKEN}"}
        if self.session:
            h["Mcp-Session-Id"] = self.session
        with urllib.request.urlopen(urllib.request.Request(self.url, json.dumps(msg).encode(), h), timeout=120) as r:
            self.session = r.headers.get("Mcp-Session-Id") or self.session
            raw = r.read().decode("utf-8")
        if notify:
            return None
        if raw.lstrip().startswith("{"):
            return json.loads(raw)
        for line in raw.splitlines():
            if line.startswith("data:"):
                m = json.loads(line[5:])
                if m.get("id") == msg["id"]:
                    return m

    def call(self, tool, args=None):
        res = self._rpc("tools/call", {"name": tool, "arguments": args or {}})["result"]
        return "".join(c.get("text", "") for c in res.get("content", [])), res.get("isError", False)


# ---------------------------------------------------------------------------------------------- status
status, st = http("GET", f"{S2G}/api/status")
check("Schema2Graph server status", status == 200, json.dumps(st)[:200])

if os.environ.get("SCHEMA2GRAPH_E2E_CLEAN") == "1":
    _, plants = http("GET", f"{S2G}/api/plants")
    for p in plants or []:
        if p["plantKey"] == "G318":
            http("DELETE", f"{S2G}/api/plants/{p['id']}?graph=true")
    time.sleep(10)

# ---------------------------------------------------------------------------------------------- upload
_, plants = http("GET", f"{S2G}/api/plants")
existing = next((p for p in plants or [] if p["plantKey"] == "G318"), None)
if existing:
    plant_id = existing["id"]
    print(f"plant G318 exists ({existing['status']}), continuing with it")
else:
    pdf = open(os.path.join(G318, "3_1_1_Lueftungsschema.pdf"), "rb").read()
    drawio = open(os.path.join(G318, "g318.drawio"), "rb").read()
    status, summary = upload({"plantKey": "G318"}, {"pdf": ("3_1_1_Lueftungsschema.pdf", pdf, "application/pdf"),
                                                    "drawio": ("g318.drawio", drawio, "application/xml")})
    check("upload PDF + drawio creates the import", status in (200, 201) and isinstance(summary, dict), str(summary)[:200])
    plant_id = summary["id"]

status, model = http("GET", f"{S2G}/api/plants/{plant_id}")
if os.environ.get("SCHEMA2GRAPH_SNAPSHOT") == "1" and not existing:
    # GET /plants/{id} after the interpretation, before the review: the mock of the client serves it
    with open(os.path.join(G318, "model.snapshot.json"), "w", encoding="utf-8", newline="\n") as f:
        json.dump(model, f, ensure_ascii=False, indent=2)
        f.write("\n")
    print("snapshot written: testdata/g318/model.snapshot.json")
elements = {e["key"]: e for e in model["elements"]}
wrong = [f"{x['key']}:{','.join(elements[x['key']]['classes']) if x['key'] in elements else 'missing'}"
         for x in EXPECTED["elements"] if x["key"] not in elements or elements[x["key"]]["classes"] != x["classes"]]
check("interpretation: every expected element with its 223P classes", not wrong, ", ".join(wrong)[:200] or f"{len(elements)} elements")
ids = sorted({d for e in model["elements"] for d in e["dataPoints"]})
# a plant imported before carries the review (SV3 assigned to WP): compare with that
reviewed = sorted(set(EXPECTED["dataPointIds"]) | ({"SV3"} if existing else set()))
check("interpretation: the 34 data point ids of the schematic" + (" (+ SV3 of the review)" if existing else ""), ids == reviewed, f"{len(ids)}")
pc = model.get("pdfCheck") or {}
check("PDF check: vector text, 36 ids, SV3/SV17 only in the PDF",
      pc.get("vectorText") and len(pc.get("dataPointIdsInPdf", [])) == 36 and not pc.get("missingInPdf")
      and sorted(pc.get("missingInModel", [])) == sorted(d for d in EXPECTED["missingInModel"] if not (existing and d == "SV3")),
      json.dumps({k: (v if k == "missingInModel" else len(v) if isinstance(v, list) else v) for k, v in pc.items()}))
check("every element is located in the PDF",
      all(e.get("pdf") for e in model["elements"] if e["classes"][0] != "Plant"))

# ---------------------------------------------------------------------------------------------- blocked
if model["status"] != "written":
    http("PUT", f"{S2G}/api/plants/{plant_id}/ignored-data-points", {"ids": [], "note": None})
    http("PATCH", f"{S2G}/api/plants/{plant_id}/elements/WP", {"reset": True})
    status, blocked = http("POST", f"{S2G}/api/plants/{plant_id}/write")
    open_items = [i for i in (blocked or {}).get("issues", []) if isinstance(blocked, dict) and i.get("code") == "open-datapoint"]
    check("write blocked while SV3/SV17 are open items", status == 422 and len(open_items) == 2, f"HTTP {status}, {len(open_items)} open items")

# ---------------------------------------------------------------------------------------------- review
status, model = http("PATCH", f"{S2G}/api/plants/{plant_id}/elements/WP", {"dataPoints": ["L46", "SV3"], "signals": ["DO", "400 VAC"]})
check("review assigns SV3 to the washer pump", status == 200 and next(e for e in model["elements"] if e["key"] == "WP")["dataPoints"] == ["L46", "SV3"])
status, model = http("PUT", f"{S2G}/api/plants/{plant_id}/ignored-data-points", {"ids": ["SV17"], "note": "Hebeanlage, nicht Teil der RLT-Anlage"})
check("review ignores SV17 (Hebeanlage)", status == 200 and model.get("ignoredDataPoints") == ["SV17"]
      and not any(i["code"] == "open-datapoint" for i in model["issues"]), json.dumps(model.get("ignoredDataPoints")))
status, model = http("PATCH", f"{S2G}/api/plants/{plant_id}/elements/XFP", {"status": "ok", "name": "Druckwächter Abluftfilter"})
check("review confirms L26 at the exhaust filter", status == 200)

# ---------------------------------------------------------------------------------------------- location
status, use_cases = http("GET", f"{S2G}/api/use-cases")
check("use case assigned", status == 200 and any(u["id"] == USE_CASE for u in (use_cases or {}).get("useCases", [])), json.dumps(use_cases)[:200])
status, buildings = http("GET", f"{S2G}/api/buildings?useCaseId={USE_CASE}")
check("building list", status == 200 and buildings, f"{len(buildings or [])} buildings")
location = None
for b in buildings or []:
    status, tree = http("GET", f"{S2G}/api/buildings/{b['id']}/tree?useCaseId={USE_CASE}")
    if status == 200 and tree.get("ifcBuildings"):
        location = tree["ifcBuildings"][0]["id"]
        break
check("IFC building found as location", location is not None)
status, model = http("PUT", f"{S2G}/api/plants/{plant_id}/location", {"nodeId": location, "useCaseId": USE_CASE})
check("location set", status == 200 and (model.get("location") or {}).get("nodeId") == location, json.dumps(model.get("location"))[:200])

# ---------------------------------------------------------------------------------------------- validate
status, val = http("POST", f"{S2G}/api/plants/{plant_id}/validate")
violations = [v for v in (val or {}).get("violations", []) if v.get("severity", "Violation").lower() == "violation"]
check("SHACL validation: no violations", status == 200 and val.get("ok") and not violations,
      f"{len(violations)} violations: " + "; ".join(v["message"][:60] for v in violations[:3]))

# ---------------------------------------------------------------------------------------------- write
status, plan = http("GET", f"{S2G}/api/plants/{plant_id}/plan")
planned = (plan or {}).get("events", [])
plan_nodes = {e["nodeId"] for e in planned if e.get("nodeId")}
start = end_offsets(CHANGES)
status, written = http("POST", f"{S2G}/api/plants/{plant_id}/write")
check("write sends the plant", status == 200 and written["status"] in ("sent", "unchanged"), json.dumps(written)[:200])


def confirmed():
    _, m = http("GET", f"{S2G}/api/plants/{plant_id}")
    w = (m or {}).get("write") or {}
    return m if w.get("status") == "confirmed" else None


model = wait_for(confirmed, 180, 3) or http("GET", f"{S2G}/api/plants/{plant_id}")[1]
check("graph confirms every node (state topic)", (model.get("write") or {}).get("status") == "confirmed", json.dumps(model.get("write")))

records = read_from(CHANGES, start)
ours = [r for r in records if "sourceSystem:Schema2Graph" in r[0]]
_, viewer_elements = http("GET", f"{S2G}/api/viewer/plants/{plant_id}/elements")
plant_node_ids = set(plan_nodes)
for e in viewer_elements or []:
    plant_node_ids.update([e.get("nodeId")] + (e.get("nodeIds") or []))
foreign = [r for r in ours if "eventType:node." in r[0] and r[1] not in plant_node_ids]
check("no node event outside the plant", not foreign, f"{len(ours)} events, {len(foreign)} foreign")

status, again = http("POST", f"{S2G}/api/plants/{plant_id}/write")
check("writing the same plant again sends no event", status == 200 and again["status"] == "unchanged" and again.get("sent", 0) == 0,
      json.dumps(again)[:160])

# ---------------------------------------------------------------------------------------------- graph
plant_el = next(e for e in viewer_elements if e["classes"][0] == "Plant")
status, node = http("GET", f"{INSTANCE}/{USE_CASE}/Instances/{plant_el['nodeId']}")
check("InstanceService has the plant node", status == 200 and "G318" in json.dumps(node, ensure_ascii=False), f"HTTP {status}")
query = urllib.parse.quote(f"MATCH (a)-[r]->(e) WHERE a.id = '{plant_el['nodeId']}' RETURN a, r, e")


def located():
    # the graph store of the InstanceService may lag behind the state topic for a moment
    s, g = http("GET", f"{INSTANCE}/{USE_CASE}/Instances/filteredGraph?query={query}")
    return (s, g) if s == 200 and location in json.dumps(g) and "hasPhysicalLocation" in json.dumps(g) else None


status, graph = wait_for(located, 90, 3) or http("GET", f"{INSTANCE}/{USE_CASE}/Instances/filteredGraph?query={query}")
check("plant hasPhysicalLocation -> selected building", status == 200 and location in json.dumps(graph) and "hasPhysicalLocation" in json.dumps(graph),
      f"HTTP {status}")

# ---------------------------------------------------------------------------------------------- viewer
tf11 = next(e for e in viewer_elements if e["key"] == "TF11")
status, vctx = http("GET", f"{S2G}/api/viewer/nodes/{tf11['nodeId']}")
check("node viewer resolves node -> element key, cell, PDF box, documents",
      status == 200 and vctx["elementKey"] == "TF11" and vctx.get("pdf") and vctx.get("documentNodeId") and vctx.get("diagramNodeId"),
      json.dumps(vctx)[:200])
for doc in ("documentNodeId", "diagramNodeId"):
    q = urllib.parse.quote(f"MATCH (a)-[r]->(e) WHERE a.id = '{vctx[doc]}' RETURN a, r, e")
    status, g = http("GET", f"{INSTANCE}/{USE_CASE}/Instances/filteredGraph?query={q}")
    check(f"{doc[:-6]} isAbout the element TF11", status == 200 and tf11["nodeId"] in json.dumps(g) and "isAbout" in json.dumps(g), f"HTTP {status}")

# ---------------------------------------------------------------------------------------------- BACtwin
status, match = http("GET", f"{S2G}/api/plants/{plant_id}/bactwin")
check("BACtwin match lists matched/unmatched data points", status == 200 and "unmatched" in match,
      f"matched {len(match.get('matched', []))}, unmatched {len(match.get('unmatched', []))}, candidates {len(match.get('candidates', []))}")
pairs = []
cands = match.get("candidates", [])
unmatched = match.get("unmatched", [])
if not match.get("matched"):  # demo pairs only once: the links stay matched afterwards
    for u, c in zip(unmatched, cands[:2]):
        pairs.append({"dataPointId": u["dataPointId"], "bactwinNodeId": c["nodeId"]})
if pairs or match.get("matched"):
    status, linked = http("POST", f"{S2G}/api/plants/{plant_id}/bactwin", {"pairs": pairs})
    check("BACtwin links written (mont:isAbout data point -> property)", status == 200, json.dumps(linked)[:160])
    time.sleep(8)
    _, match = http("GET", f"{S2G}/api/plants/{plant_id}/bactwin")
    check("BACtwin links present", any(m.get("linked") for m in match.get("matched", [])), f"{sum(1 for m in match.get('matched', []) if m.get('linked'))} linked")
else:
    check("BACtwin data points in the location's building (needed for the link)", False, "no candidates - run BACtwin e2e first")

# ---------------------------------------------------------------------------------------------- gaeco-mcp
try:
    mcp = Mcp(GAECO_MCP)
    mcp.call("list_use_cases", {"useCase": USE_CASE})
    schema, err = mcp.call("describe_schema", {})
    views = {c["classification"]: c["view"] for c in json.loads(schema)["classifications"]} if not err else {}
    wanted = [S223 + c for c in ("AirHandlingUnit", "Fan", "Filter", "TemperatureSensor", "Damper")] + [MONT + "TimeseriesExternalReference"]
    check("gaeco-mcp lists the 223P plant classes of G318", all(w in views for w in wanted),
          ", ".join(w.split("#")[-1] for w in wanted if w not in views) or f"{sum(1 for k in views if k.startswith(S223))} s223 views")
    rels = json.loads(schema).get("relations", []) if not err else []
    print("  relation views:", ", ".join(sorted({r.get("view", "") for r in rels if isinstance(r, dict)}))[:300])
    MCP = mcp
    MCP_VIEWS = views
except Exception as e:  # noqa: BLE001 - report and continue
    check("gaeco-mcp reachable", False, str(e)[:200])
    MCP = None

if MCP:
    # flow order: walk ODA -> SUP through outlet CP -> connection -> inlet CP using the node ids of the app
    by_key = {e["key"]: e for e in viewer_elements}
    names = []
    try:
        # equipment order of the air path ODA -> SUP from the graph: equipment -hasConnectionPoint-> outlet CP
        # -connectsThrough-> duct -connectsAt-> inlet CP -isConnectionPointOf-> next equipment. The spaces at
        # the ends have no CPs (boundary CPs of the plant), so the walk starts at the first equipment.
        flow = [k for k in EXPECTED["flowOrder"]["ODA->SUP"] if elements[k]["classes"][0] != "PhysicalSpace"]
        hop = """
SELECT DISTINCT nxt.object_id FROM r_has_connection_point hc
JOIN %s o ON o.id = hc.object_id
JOIN r_connects_through ct ON ct.subject_id = hc.object_id
JOIN r_connects_at ca ON ca.subject_id = ct.object_id AND ca.object_id <> hc.object_id
JOIN r_is_connection_point_of nxt ON nxt.subject_id = ca.object_id
WHERE hc.subject_id = '%s'"""
        key_of = {e["nodeId"]: e["key"] for e in viewer_elements}
        names, node, err, rows = [flow[0]], by_key[flow[0]]["nodeId"], False, ""
        for _ in range(len(flow) + 2):
            rows, err = MCP.call("query_properties", {"sql": hop % (MCP_VIEWS[S223 + "OutletConnectionPoint"], node)})
            if err:
                break
            nxt = [key_of.get(r[0]) for r in json.loads(rows)["rows"]]
            # at a junction with two outlets (J1: bypass and mix) follow the one on the expected path
            step = next((k for k in nxt if k in flow[len(names):len(names) + 1]), nxt[0] if nxt else None)
            if not step:
                break
            names.append(step)
            node = by_key[step]["nodeId"]
        check("gaeco-mcp returns the components of ODA -> SUP in flow order", names[:len(flow)] == flow,
              " > ".join(filter(None, names))[:200] if not err else rows[:200])
    except Exception as e:  # noqa: BLE001
        check("gaeco-mcp flow order query", False, str(e)[:200])
    ext_view = MCP_VIEWS.get(MONT + "TimeseriesExternalReference")
    if ext_view:
        rows, err = MCP.call("query_properties", {"sql": f"SELECT * FROM {ext_view}"})
        check("gaeco-mcp returns the external reference of data point L11", not err and "L11" in rows, rows[:200])

# ---------------------------------------------------------------------------------------------- PluginHost
status, plugins = http("GET", f"{PLUGINHOST}/api/plugins/my-plugins")
plugin_ids = [p["id"] for p in plugins or []] if status == 200 else []
check("PluginHost lists schema2graph", "schema2graph" in plugin_ids, ", ".join(plugin_ids))
status, iface = request("GET", "http://localhost:3210/assets/interface.json")
viewers = json.loads(iface).get("nodeViewers", []) if status == 200 and isinstance(iface, bytes) else (iface or {}).get("nodeViewers", []) if status == 200 else []
check("client offers the node viewer Schema2GraphViewer", any(v.get("module") == "Schema2GraphViewer" for v in viewers), f"HTTP {status}")

print(f"\n{len(failures)} failure(s)" + (": " + ", ".join(failures) if failures else ""))
sys.exit(1 if failures else 0)
