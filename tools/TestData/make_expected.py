# Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
#
# This file is part of the gaeco platform system.
#
# Use of this file is governed by the terms of the license
# in LICENSE.md at the root of this repository.
# Unauthorized copying, modification, distribution, or use of this file,
# via any medium, is strictly prohibited except as expressly permitted
# under that license.

"""Expected values of plant G318 for the tests of the schematic interpreter (PBI 9900).

Input of the app is the schematic drawio testdata/g318/g318.drawio (= DIAG-006, symbols of the
gaeco RLT library). The expected values are taken from independent sources, not from the interpreter:
elements and 223P classes from UC-9 section 6.2, topology from the reviewed 223P diagram gaeco:DIAG-007,
source boxes from the words of the vector PDF.

    pip install pdfplumber
    python -I tools/TestData/make_expected.py         testdata/g318/diagrams/DIAG-007_rlt-g318-223p-topologie-variante-b.drawio         testdata/g318/3_1_1_Lueftungsschema.pdf testdata/g318/expected.json
"""

from __future__ import annotations

import json
import math
import re
import sys
import xml.etree.ElementTree as ET
from pathlib import Path

import pdfplumber

# key: (classes, name, data points, signals, status, anchor words in the PDF [(text, x, y)] or point)
# Anchor text is matched as printed in the PDF (rotated labels read reversed, � = any character,
# used for umlauts); x/y = x0/top of the word.
ELEMENTS: dict[str, tuple[str, str, str, str, str, list]] = {
    # spaces at the ends of the air paths
    "IDA": ("PhysicalSpace", "IDA Raumluft Simulation", "", "", "assumption", [("IDA", 27, 311)]),
    "ODA": ("PhysicalSpace", "ODA Außenluft", "", "", "assumption", [("ODA", 26, 424)]),
    "SUP": ("PhysicalSpace", "SUP Zuluft (versorgter Bereich)", "", "", "assumption", [("SUP", 1141, 420)]),
    "ETA": ("PhysicalSpace", "ETA Abluft (versorgter Bereich)", "", "", "assumption", [("ETA", 1141, 221)]),
    "EHA": ("PhysicalSpace", "EHA Fortluft", "", "", "assumption", [(870, 200)]),
    # IDA / simulation path
    "SF": ("Filter", "Filter Simulation", "", "", "ok", [("retliF", 48, 228), ("noitalumiS", 48, 244)]),
    "SFP": ("PressureSensor", "Drucküberwachung Filter Simulation", "L25", "DI", "ok", [("P", 57, 351), ("gnuhcawreb�kcurD", 57, 219)]),
    "TF1": ("TemperatureSensor HumiditySensor", "TF Simulation Eingang", "L1", "AI", "ok", [("TF", 98, 307), ("gnagniE", 93, 220)]),
    "KS": ("CoolingCoil", "Kühlregister Simulation", "", "", "ok", [("K�hlregister", 121, 371), ("Simulation", 123, 380)]),
    "TF2": ("TemperatureSensor HumiditySensor", "TF Simulation nach Kühler", "L2", "AI", "ok", [("TF", 174, 307), ("relh�K", 167, 208)]),
    "ES": ("HeatingCoil", "Erhitzer Simulation", "", "", "ok", [("Erhitzer", 207, 371), ("Simulation", 202, 380)]),
    "TF3": ("TemperatureSensor HumiditySensor", "TF Simulation nach Erhitzer", "L3", "AI", "ok", [("TF", 255, 307), ("reztihrE", 251, 213)]),
    "DB": ("Humidifier", "Dampfbefeuchter Simulation", "L43", "DI+AO", "ok", [("rethcuefebfpmaD", 303, 223)]),
    "SK": ("Damper", "Klappe Simulation", "", "", "ok", [("eppalK", 343, 223), ("noitalumiS", 343, 245)]),
    "SKM": ("Actuator", "Stellmotor Klappe Simulation", "L48", "DO", "ok", [("M", 374, 342), ("rotomlletS", 352, 245)]),
    "J1": ("Junction", "Verzweigung Simulation", "", "", "ok", [(412, 300)]),
    "TF4": ("TemperatureSensor HumiditySensor", "TF Simulation Ausgang", "L4", "AI", "ok", [("TF", 425, 311), ("Ausgang", 474, 285)]),
    "BK": ("Damper", "Bypass-Klappe", "", "", "ok", [("eppalK", 388, 214), ("ssapyB", 388, 236)]),
    "BKM": ("Actuator", "Stellmotor Bypass-Klappe", "L47", "AO", "ok", [("M", 389, 275), ("rotomlletS", 396, 225)]),
    "TFB": ("TemperatureSensor HumiditySensor", "TF Bypass", "L6", "AI", "ok", [("TF", 551, 212), ("ssapyB", 547, 163)]),
    # ODA -> SUP
    "AK": ("Damper", "Außenluftklappe", "", "", "ok", [("eppalK", 294, 468), ("tfulne�uA", 294, 490)]),
    "AKM": ("Actuator", "Stellmotor Außenluftklappe", "L49", "AO", "ok", [("M", 325, 455), ("rotomlletS", 303, 488)]),
    "AF": ("Filter", "Außenluftfilter", "", "", "ok", [("retliF", 397, 474), ("tfulne�uA", 397, 490)]),
    "AFP": ("PressureSensor", "Drucküberwachung Außenluftfilter", "L24", "AI", "ok", [("P", 382, 464), ("gnuhcawreb�kcurD", 406, 462)]),
    "J2": ("Junction", "Mischkammer", "", "", "ok", [("remmakhcsiM", 430, 347)]),
    "TF5": ("TemperatureSensor HumiditySensor", "TF Mischkammer", "L5", "AI", "ok", [("TF", 435, 419)]),
    "VE": ("HeatingCoil", "Vorerhitzer Zuluft", "", "", "ok", [("Vorerhitzer", 450, 481), ("Zuluft", 458, 489)]),
    "FS": ("TemperatureSensor", "Frostschutz Störung", "L21", "DI", "ok", [("T", 499, 418), ("ztuhcstsorF", 493, 355)]),
    "TF7": ("TemperatureSensor HumiditySensor", "TF Zuluft nach Vorerhitzer", "L7", "AI", "ok", [("TF", 531, 418), ("reztihreroV", 528, 330)]),
    "KZ": ("CoolingCoil", "Kühlregister Zuluft", "", "", "ok", [("K�hlregister", 551, 482), ("Zuluft", 560, 491)]),
    "TF11": ("TemperatureSensor HumiditySensor", "TF Zuluft nach Kühler oben", "L11", "AI", "ok", [("TF", 595, 418), ("nebO", 591, 326)]),
    "TF12": ("TemperatureSensor HumiditySensor", "TF Zuluft nach Kühler Mitte", "L12", "AI", "ok", [("TF", 627, 418), ("ettiM", 623, 326)]),
    "TF13": ("TemperatureSensor HumiditySensor", "TF Zuluft nach Kühler unten", "L13", "AI", "ok", [("TF", 659, 418), ("netnU", 655, 324)]),
    "TM": ("VirtualProperty", "Temperatur Zuluft nach Kühler Mittelwert", "L22", "AI", "ok", [("T", 692, 418), ("trewlettiM", 690, 357)]),
    "J3": ("Junction", "Verzweigung Bypass-Einspeisung", "", "", "ok", [(712, 440)]),
    "LW": ("Humidifier", "Luftwäscher Zuluft", "SV15", "400 VAC", "ok", [(745, 445)]),
    "WP": ("Pump", "Wäscherpumpe", "L46", "DO", "ok", [("epmuprehcs�W", 738, 325)]),
    "NE": ("HeatingCoil", "Nacherhitzer Zuluft", "", "", "ok", [("Nacherhitzer", 781, 478), ("Zuluft", 792, 487)]),
    "TF14": ("TemperatureSensor HumiditySensor", "TF Zuluft nach Nacherhitzer", "L14", "AI", "ok", [("TF", 828, 418), ("reztihrehcaN", 824, 327)]),
    "ZV": ("Fan", "Zuluftventilator", "", "", "ok", [(870, 440)]),
    "ZVP": ("PressureSensor", "Druckgeber Zuluftventilator", "L23", "AI", "ok", [("P", 875, 396), ("rebegkcurD", 878, 354)]),
    "ZFU": ("VariableFrequencyDrive", "FU Zuluft", "L41", "DI+DO+AO", "ok", [("FU", 873, 459), ("Zuluft", 834, 462)]),
    "ZRS": ("ElectricityBreaker", "Rep.-Schalter Zuluft", "SV1", "400 VAC", "assumption", [("retlahcS.peR", 838, 488), ("tfuluZ", 838, 527)]),
    "TPS": ("TemperatureSensor", "Taupunktspiegel", "L30", "AI", "assumption", [("TPS", 945, 418), ("legeipstknupuaT", 951, 342)]),
    "TF15": ("TemperatureSensor HumiditySensor", "TF Zuluft nach Ventilator", "L15", "AI", "ok", [("TF", 979, 418), ("rotalitneV", 975, 334)]),
    "TF16": ("TemperatureSensor HumiditySensor", "TF Zuluft im Kanal", "L16", "AI", "ok", [("TF", 1013, 419), ("lanaK", 1009, 347)]),
    "RZ": ("ParticulateSensor", "Rauchgassensor Zuluft", "L28", "DI", "assumption", [("R", 1047, 418), ("rosnessaghcuaR", 1050, 343)]),
    # ETA -> EHA
    "TF17": ("TemperatureSensor HumiditySensor", "TF Abluft", "L17", "AI", "ok", [("TF", 1122, 217), ("tfulbA", 1117, 164)]),
    "XF": ("Filter", "Abluftfilter", "", "", "ok", [("retliF", 1064, 148), ("tfulbA", 1064, 164)]),
    "XFP": ("PressureSensor", "Druckwächter Abluftfilter", "L26", "DI", "ok", [("P", 1070, 194), ("rethc�wkcurD", 1073, 142)]),
    "XV": ("Fan", "Abluftventilator", "", "", "ok", [("rotalitneV", 1004, 133), ("tfulbA", 1004, 164)]),
    "XVP": ("PressureSensor", "Druckgeber Abluftventilator", "L27", "DI", "ok", [("P", 1010, 195), ("rebegkcurD", 1013, 149)]),
    "XFU": ("VariableFrequencyDrive", "FU Abluft", "L42", "DI+DO+AO", "ok", [("FU", 1008, 258), ("FU", 967, 261)]),
    "XRS": ("ElectricityBreaker", "Rep.-Schalter Abluft", "SV2", "400 VAC", "assumption", [("Rep.", 938, 301), ("Schalter", 953, 301)]),
    "RX": ("ParticulateSensor", "Rauchgassensor Abluft", "L29", "DI", "assumption", [("R", 897, 217), ("rosnessaghcuaR", 899, 136)]),
}

# Keys of the DIAG-007 diagram -> cell ids of the schematic (g318.drawio = DIAG-006). The air path ends are the
# small terminal points of the schematic.
KEYS = {"IDA": "IDA_p", "ODA": "ODA_p", "SUP": "SUP_p", "ETA": "ETA_p", "EHA": "EHA_p"}



def edge_rel(style: str, value: str) -> tuple[str, str] | None:
    """Relation and medium of a DIAG-007 edge, derived from its style (see the diagram legend)."""
    s = style.replace(" ", "")
    if "endArrow=diamondThin" in s:
        return "contains", ""
    if "dashPattern=13" in s or "dashPattern=1 3" in style:
        return "computedFrom", ""
    if "strokeColor=#B85450" in s:
        return "cnx", "Electricity"
    if "strokeColor=#82B366" in s:
        return "observes", ""
    if "strokeColor=#D79B00" in s:
        return "actuates", ""
    if "strokeWidth=3" in s:
        return "cnx", "Air"
    return None


def pdf_words(pdf: Path) -> tuple[list[dict], float, float]:
    with pdfplumber.open(pdf) as doc:
        page = doc.pages[0]
        return page.extract_words(), float(page.width), float(page.height)


def box_of(anchors: list, words: list[dict]) -> tuple[float, float, float, float]:
    """Union of the anchor words (nearest word with that text) or a 16 pt box around a point."""
    x0 = y0 = math.inf
    x1 = y1 = -math.inf
    for a in anchors:
        if len(a) == 2:
            bx0, by0, bx1, by1 = a[0] - 8, a[1] - 8, a[0] + 8, a[1] + 8
        else:
            text, ax, ay = a
            pat = re.compile(re.escape(text).replace("�", "."))  # � = umlaut, any char
            cands = [w for w in words if pat.fullmatch(w["text"])]
            if not cands:
                raise SystemExit(f"anchor word {text!r} not in the PDF")
            w = min(cands, key=lambda w: (w["x0"] - ax) ** 2 + (w["top"] - ay) ** 2)
            if abs(w["x0"] - ax) > 3 or abs(w["top"] - ay) > 3:
                raise SystemExit(f"anchor word {text!r} not at {ax},{ay} (nearest {w['x0']:.0f},{w['top']:.0f})")
            bx0, by0, bx1, by1 = w["x0"], w["top"], w["x1"], w["bottom"]
        x0, y0, x1, y1 = min(x0, bx0), min(y0, by0), max(x1, bx1), max(y1, by1)
    pad = 3
    return x0 - pad, y0 - pad, x1 - x0 + 2 * pad, y1 - y0 + 2 * pad


def main(topology: Path, pdf: Path, expected: Path) -> None:
    words, _, _ = pdf_words(pdf)
    cells = list(ET.parse(topology).getroot().iter("mxCell"))

    def key(k: str) -> str:
        return KEYS.get(k, k)

    elements = []
    for k, (classes, name, dps, signals, status, anchors) in ELEMENTS.items():
        e = {"key": key(k), "classes": classes.split(), "name": name,
             "dataPoints": [d for d in dps.split(";") if d], "signals": [x for x in signals.split(";") if x],
             "status": status}
        if anchors:
            x, y, w, h = box_of(anchors, words)
            e["pdf"] = {"page": 1, "x": round(x, 1), "y": round(y, 1), "w": round(w, 1), "h": round(h, 1)}
        elements.append(e)

    edges = []
    for c in cells:
        if c.get("edge") != "1" or c.get("source") not in ELEMENTS or c.get("target") not in ELEMENTS:
            continue
        rel = edge_rel(c.get("style", ""), c.get("value", ""))
        if rel and rel[0] != "computedFrom":
            edges.append({"rel": rel[0], "medium": rel[1] or None, "from": key(c.get("source")), "to": key(c.get("target"))})

    def order(start: str) -> list[str]:
        nxt: dict[str, list[str]] = {}
        for e in edges:
            if e["rel"] == "cnx" and e["medium"] == "Air":
                nxt.setdefault(e["from"], []).append(e["to"])
        seq, cur = [start], start
        while cur in nxt:
            cur = nxt[cur][-1]
            if cur in seq:
                break
            seq.append(cur)
        return seq

    def ids(items):
        return sorted(set(items), key=lambda s: (s[0], int(re.sub(r"\D", "", s))))

    in_pdf = ids(w["text"][::-1] for w in words if re.fullmatch(r"\d+(L|VS)", w["text"]) and w["top"] > 500)
    in_model = ids(d for e in elements for d in e["dataPoints"])
    data = {
        "plantKey": "G318",
        "input": "g318.drawio",
        "pdf": pdf.name,
        "sources": "elements/classes: UC-9 6.2; topology: gaeco:DIAG-007; boxes: PDF words",
        "dataPointIdsInPdf": in_pdf,
        "dataPointIds": in_model,
        "missingInModel": [d for d in in_pdf if d not in in_model],
        "elements": elements,
        "edges": edges,
        "flowOrder": {
            "ODA->SUP": order("ODA_p"),
            "ETA->EHA": order("ETA_p"),
            "IDA->bypass": ["IDA_p", "SF", "KS", "ES", "DB", "SK", "J1", "BK", "J3"],
            "IDA->mix": ["IDA_p", "SF", "KS", "ES", "DB", "SK", "J1", "J2"],
        },
    }
    expected.write_text(json.dumps(data, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    print(f"{expected}: {len(elements)} elements, {len(edges)} relations, {len(in_model)} data point ids "
          f"(PDF: {len(in_pdf)}, only in the PDF: {data['missingInModel']})")


if __name__ == "__main__":
    if len(sys.argv) != 4:
        raise SystemExit(__doc__)
    main(*(Path(a) for a in sys.argv[1:]))
