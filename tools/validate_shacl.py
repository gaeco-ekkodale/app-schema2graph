# Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
#
# This file is part of the gaeco platform system.
#
# Use of this file is governed by the terms of the license
# in LICENSE.md at the root of this repository.
# Unauthorized copying, modification, distribution, or use of this file,
# via any medium, is strictly prohibited except as expressly permitted
# under that license.

"""Cross-check of a plant graph (RDF/Turtle) against the SHACL shapes of the pinned ASHRAE 223P.

The app validates with dotNetRDF before writing (docs/developer/01-architecture.md). This script runs the
reference implementation pyshacl with SHACL-AF (sh:rule inference, advanced=True) on the same export, so
both validators can be compared (used by the end-to-end check, PBI 9912).

    pip install pyshacl
    python -I tools/validate_shacl.py plant.ttl [--shapes ontology/vendor/223p.ttl] [--extra _docker/gaeco/mont-schema2graph.ttl]
                                                [--warnings] [--json report.json]

Exit code 0 = conforms (violations only; warnings/infos are listed, they fail only with --warnings),
1 = violations, 2 = usage / parse error. The data graph may contain mont: nodes (documents, time series
references); --extra adds their class declarations (subClassOf s223:ExternalReference) so the shapes see them.
"""

import argparse
import json
import os
import sys
from collections import Counter

try:
    import pyshacl
    import rdflib
    from rdflib.namespace import RDF, RDFS, SH
except ImportError:  # pragma: no cover
    raise SystemExit("pip install pyshacl  (rdflib comes with it)")

HERE = os.path.dirname(os.path.abspath(__file__))
DEFAULT_SHAPES = os.path.join(HERE, "..", "ontology", "vendor", "223p.ttl")
DEFAULT_EXTRA = os.path.join(HERE, "..", "ontology", "mont-schema2graph.ttl")
QUDT = rdflib.Namespace("http://qudt.org/schema/qudt/")
QK = rdflib.Namespace("http://qudt.org/vocab/quantitykind/")
UNIT = rdflib.Namespace("http://qudt.org/vocab/unit/")
SEVERITY = {SH.Violation: "Violation", SH.Warning: "Warning", SH.Info: "Info"}


def short(node):
    text = str(node)
    for ns, prefix in (("http://data.ashrae.org/standard223#", "s223:"),
                       ("https://gaeco.ekkodale.com/ontology/mont#", "mont:")):
        if text.startswith(ns):
            return prefix + text[len(ns):]
    return text


def main():
    ap = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    ap.add_argument("data")
    ap.add_argument("--shapes", default=DEFAULT_SHAPES)
    ap.add_argument("--extra", action="append", default=None,
                    help="additional ontology files merged into the ontology graph (default: mont-schema2graph.ttl)")
    ap.add_argument("--warnings", action="store_true", help="fail on warnings too")
    ap.add_argument("--json", help="write the results as JSON")
    a = ap.parse_args()

    try:
        data = rdflib.Graph().parse(a.data)
        shapes = rdflib.Graph().parse(a.shapes)
        ont = rdflib.Graph().parse(a.shapes)
        for extra in a.extra if a.extra is not None else ([DEFAULT_EXTRA] if os.path.exists(DEFAULT_EXTRA) else []):
            # Only the class tree of the extension (e.g. mont:TimeseriesExternalReference subClassOf
            # s223:ExternalReference): its rdfs:domain lists are meant as "one of" for the InstanceService,
            # RDFS inference would read them as "all of" and type every node with every domain class.
            for t in rdflib.Graph().parse(extra).triples((None, RDFS.subClassOf, None)):
                ont.add(t)
    except Exception as e:  # noqa: BLE001
        print(f"cannot read input: {e}", file=sys.stderr)
        return 2
    # 223p.ttl imports the QUDT vocabularies; they are not vendored. Quantity kinds and units used by the
    # data are declared as such so sh:class qudt:QuantityKind / qudt:Unit can be checked.
    for kind, cls in ((QK, QUDT.QuantityKind), (UNIT, QUDT.Unit)):
        for o in set(data.objects()):
            if isinstance(o, rdflib.URIRef) and str(o).startswith(str(kind)):
                ont.add((o, RDF.type, cls))
    own = {s for s in data.subjects() if isinstance(s, rdflib.URIRef)}

    # The ontology is mixed into the data graph explicitly: sh:class checks need the class tree and the
    # punned enumeration values (s223:Fluid-Air a s223:Fluid-Air), and the closed-world QUDT check queries
    # sh:property/sh:path of the classes - all in the data graph. Passing it as ont_graph was not enough.
    combined = rdflib.Graph()
    combined += data
    combined += ont
    _, report, _ = pyshacl.validate(
        combined, shacl_graph=shapes, inference="rdfs", advanced=True,
        abort_on_first=False, allow_warnings=not a.warnings, meta_shacl=False)

    results = []
    for r in report.subjects(RDF.type, SH.ValidationResult):
        # The ontology graph is mixed into the data graph (needed for rdfs:subClassOf); results about the
        # examples inside 223p.ttl itself are not about the plant.
        if report.value(r, SH.focusNode) not in own:
            continue
        results.append({
            "severity": SEVERITY.get(report.value(r, SH.resultSeverity), str(report.value(r, SH.resultSeverity))),
            "focusNode": short(report.value(r, SH.focusNode)),
            "path": short(report.value(r, SH.resultPath)) if report.value(r, SH.resultPath) else None,
            "shape": short(report.value(r, SH.sourceShape)),
            "constraint": short(report.value(r, SH.sourceConstraintComponent)),
            "message": str(report.value(r, SH.resultMessage) or ""),
        })
    results.sort(key=lambda x: (x["severity"] != "Violation", x["focusNode"], x["path"] or "", x["message"]))
    count = Counter(x["severity"] for x in results)
    conforms = count.get("Violation", 0) == 0
    for x in results:
        print(f"{x['severity']:9} {x['focusNode']}  {x['path'] or ''}  {x['message']}")
    print(f"{a.data}: {len(data)} triples, conforms={conforms}, "
          + ", ".join(f"{k} {v}" for k, v in sorted(count.items())) if results else f"{a.data}: {len(data)} triples, conforms={conforms}")
    if a.json:
        with open(a.json, "w", encoding="utf-8") as f:
            json.dump({"conforms": conforms, "results": results}, f, indent=2, ensure_ascii=False)
    failed = count.get("Violation", 0) > 0 or (a.warnings and count.get("Warning", 0) > 0)
    return 1 if failed else 0


if __name__ == "__main__":
    sys.exit(main())
