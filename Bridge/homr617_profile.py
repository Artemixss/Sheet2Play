"""Pinned, portable HOMR 617 runtime identity and asset validation.

Checkpoint 617 on upstream main `684dfba` with its `numbers_v1` digit reader and our waitfit
exporter patch, offered beside HOMR 566 since 2026-12-05. Measured in
`plans/2026-12-04-homr617-comparison.md`. The checks mirror `homr566_profile.py`.
"""
from __future__ import annotations

import importlib.metadata
import json
from pathlib import Path
from typing import Any

from homr465_profile import ProfileError, asset_path, sha256_file

SOURCE_REVISION = "684dfba51cb2eecbabb17c57b4159525ac1f111f-waitfit"
MODEL_REVISION = "617-b37c78a93962ecd3b4d64c17c1e4e9452e695497-fp16"
MODEL_HASHES = {
    "encoder": "a61d3617e62845aa32622794c614c57e336b60e58efeae7febf3ab5f44e8c90a",
    "decoder": "abbab5a99dec0b45b8d519419c08ebcfcc27947bbf96977d4262fa7811cea21a",
    "segnet": "60f495496cb41473c0521d0811d8f44b9d5cff892d287974a8aebb3eaee2fa83",
}
PROFILE_PATH = Path(__file__).with_name("homr617-profile.json")


def load_profile(path: Path = PROFILE_PATH, *, verify_assets: bool = True) -> tuple[dict[str, Any], str]:
    try:
        profile = json.loads(path.read_text(encoding="utf-8"))
        if profile["schema_version"] != 1 or profile["source_revision"] != SOURCE_REVISION or profile["model_revision"] != MODEL_REVISION:
            raise ProfileError("Unrecognized HOMR 617 profile identity")
        if profile["provider"] != "CUDAExecutionProvider" or profile["threads"] != 8 or profile["inter_op_threads"] != 1 or profile["pdf_dpi"] != 300:
            raise ProfileError("Unapproved HOMR 617 inference settings")
        if profile["processing"]["title_detection"] is not False:
            raise ProfileError("HOMR 617 requires the pinned no-title policy")
        if {name: row["sha256"] for name, row in profile["models"].items()} != MODEL_HASHES:
            raise ProfileError("Unapproved HOMR 617 model hashes")
        if verify_assets:
            root = asset_path(path.parent, profile["runtime_directory"])
            for row in profile["source_files"] + list(profile["models"].values()):
                if sha256_file(asset_path(root, row["path"])) != row["sha256"]:
                    raise ProfileError(f"HOMR 617 asset hash mismatch: {row['path']}")
            for row in profile["bridge_files"]:
                if sha256_file(asset_path(path.parent, row["path"])) != row["sha256"]:
                    raise ProfileError(f"HOMR 617 Bridge hash mismatch: {row['path']}")
            for name, version in profile["package_versions"].items():
                if importlib.metadata.version(name) != version:
                    raise ProfileError(f"HOMR 617 dependency mismatch: {name}; expected {version}")
        return profile, sha256_file(path)
    except (OSError, KeyError, TypeError, ValueError, importlib.metadata.PackageNotFoundError) as error:
        raise ProfileError(f"HOMR 617 runtime profile is unavailable or invalid: {error}") from error
