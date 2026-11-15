"""Pinned, portable HOMR 566 runtime identity and asset validation.

Checkpoint 566 on upstream main `72fdfa8` with open PR #224 applied, the app default since
2026-11-14; HOMR 480 is the secondary engine. Measured on development data in
`Research/omr/reports/timing-flow/phase2/REPORT-566.md`. The checks mirror `homr480_profile.py`.
"""
from __future__ import annotations

import importlib.metadata
import json
from pathlib import Path
from typing import Any

from homr465_profile import ProfileError, asset_path, sha256_file

SOURCE_REVISION = "72fdfa85e59933abb84e5ac2815e5918b28c48d6-pr224-waitfit"
MODEL_REVISION = "566-ccd1cb311c368b5711dd238d2464c615397a3f2b-fp16"
MODEL_HASHES = {
    "encoder": "fdd72c03da0a90d34906e7b7a33b496695161e050aa3a47d255f88c376c4a59f",
    "decoder": "10937988582abfd4dceb97f705ed57802b1baa602034a52731c60e1eddd533f0",
    "segnet": "60f495496cb41473c0521d0811d8f44b9d5cff892d287974a8aebb3eaee2fa83",
}
PROFILE_PATH = Path(__file__).with_name("homr566-profile.json")


def load_profile(path: Path = PROFILE_PATH, *, verify_assets: bool = True) -> tuple[dict[str, Any], str]:
    try:
        profile = json.loads(path.read_text(encoding="utf-8"))
        if profile["schema_version"] != 1 or profile["source_revision"] != SOURCE_REVISION or profile["model_revision"] != MODEL_REVISION:
            raise ProfileError("Unrecognized HOMR 566 profile identity")
        if profile["provider"] != "CUDAExecutionProvider" or profile["threads"] != 8 or profile["inter_op_threads"] != 1 or profile["pdf_dpi"] != 300:
            raise ProfileError("Unapproved HOMR 566 inference settings")
        if profile["processing"]["title_detection"] is not False:
            raise ProfileError("HOMR 566 requires the pinned no-title policy")
        if {name: row["sha256"] for name, row in profile["models"].items()} != MODEL_HASHES:
            raise ProfileError("Unapproved HOMR 566 model hashes")
        if verify_assets:
            root = asset_path(path.parent, profile["runtime_directory"])
            for row in profile["source_files"] + list(profile["models"].values()):
                if sha256_file(asset_path(root, row["path"])) != row["sha256"]:
                    raise ProfileError(f"HOMR 566 asset hash mismatch: {row['path']}")
            for row in profile["bridge_files"]:
                if sha256_file(asset_path(path.parent, row["path"])) != row["sha256"]:
                    raise ProfileError(f"HOMR 566 Bridge hash mismatch: {row['path']}")
            for name, version in profile["package_versions"].items():
                if importlib.metadata.version(name) != version:
                    raise ProfileError(f"HOMR 566 dependency mismatch: {name}; expected {version}")
        return profile, sha256_file(path)
    except (OSError, KeyError, TypeError, ValueError, importlib.metadata.PackageNotFoundError) as error:
        raise ProfileError(f"HOMR 566 runtime profile is unavailable or invalid: {error}") from error
