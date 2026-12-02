"""Runs pyright in strict mode over ``typecheck/sync_rule_samples.py``.

The samples mark every shape the synchronous family must reject with a
rule-specific ``# pyright: ignore``, and the config makes an unnecessary
ignore an error: the check passes only when every rejected shape is still
rejected and every accepted shape still type-checks.
"""

from __future__ import annotations

import json
import subprocess
import sys
from pathlib import Path

_CONFIG = Path(__file__).parent / "typecheck" / "pyrightconfig.json"


def test_pyright_rejects_exactly_the_marked_shapes() -> None:
    completed = subprocess.run(
        [sys.executable, "-m", "pyright", "--outputjson", "-p", str(_CONFIG)],
        capture_output=True,
        text=True,
        check=False,
    )
    report = json.loads(completed.stdout)

    errors = [
        f"{d['file']}:{d['range']['start']['line'] + 1}: {d['message']}"
        for d in report["generalDiagnostics"]
        if d["severity"] == "error"
    ]
    assert errors == []
    assert report["summary"]["filesAnalyzed"] == 1
