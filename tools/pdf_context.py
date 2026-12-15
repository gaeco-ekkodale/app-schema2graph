# Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
#
# This file is part of the gaeco platform system.
#
# Use of this file is governed by the terms of the license
# in LICENSE.md at the root of this repository.
# Unauthorized copying, modification, distribution, or use of this file,
# via any medium, is strictly prohibited except as expressly permitted
# under that license.

"""Extract the context of a schematic PDF for the separate AI process that draws the s2g drawio.

Writes JSON with the page size, every word with its box (PDF points, origin top left), rotated words
also read forwards (a vertical label "noitalumiS" is "Simulation"), the data point ids found on the
terminal strip with their signal row (DI/DO/AI/AO/24 VDC/230 VAC/400 VAC, from the row labels at the
left edge) and the coloured line segments (air paths per EN 16798-3). See docs/user/12-schematics.md.

    pip install pdfplumber
    python -I tools/pdf_context.py <schematic.pdf> [out.json]
"""

from __future__ import annotations

import json
import re
import sys
from pathlib import Path

import pdfplumber

DATA_POINT = re.compile(r"(?:L|SV)\d+")


def forwards(word: dict) -> str:
    text = word["text"]
    return text if word.get("upright", True) else text[::-1]


def colour(c) -> str | None:
    if c is None or isinstance(c, (int, float)):
        return None
    if len(c) == 3:
        return "#%02X%02X%02X" % tuple(round(v * 255) for v in c)
    return None


def main(pdf_path: Path, out: Path | None) -> None:
    pages = []
    with pdfplumber.open(pdf_path) as pdf:
        if not any(p.chars for p in pdf.pages):
            raise SystemExit("no vector text: scanned PDF, the s2g process needs a vector schematic")
        for no, page in enumerate(pdf.pages, start=1):
            words = page.extract_words()
            items = [{
                "text": forwards(w), "raw": w["text"], "upright": bool(w.get("upright", True)),
                "box": [round(w["x0"], 1), round(w["top"], 1), round(w["x1"] - w["x0"], 1), round(w["bottom"] - w["top"], 1)],
            } for w in words]
            rows = [i for i in items if i["text"] in ("DI", "DO", "AI", "AO") or i["text"] in ("VDC", "VAC")]
            points = []
            for i in items:
                if DATA_POINT.fullmatch(i["text"]):
                    points.append({"id": i["text"], "box": i["box"]})
            segments = []
            for obj in page.lines + page.curves:
                c = colour(obj.get("stroking_color"))
                if c and c not in ("#000000", "#FFFFFF"):
                    segments.append({"colour": c, "box": [round(obj["x0"], 1), round(obj["top"], 1),
                                                          round(obj["x1"] - obj["x0"], 1), round(obj["bottom"] - obj["top"], 1)]})
            pages.append({"page": no, "width": float(page.width), "height": float(page.height),
                          "words": items, "signalRows": rows, "dataPoints": points, "colouredSegments": segments})
    result = {"file": pdf_path.name, "pages": pages}
    text = json.dumps(result, ensure_ascii=False, indent=1)
    if out:
        out.write_text(text + "\n", encoding="utf-8")
        print(f"{out}: {sum(len(p['words']) for p in pages)} words, {sum(len(p['dataPoints']) for p in pages)} data points")
    else:
        print(text)


if __name__ == "__main__":
    if len(sys.argv) not in (2, 3):
        raise SystemExit(__doc__)
    main(Path(sys.argv[1]), Path(sys.argv[2]) if len(sys.argv) == 3 else None)
