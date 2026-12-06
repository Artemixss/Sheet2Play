"""Bridge entry for MusicXML songs: run the bridge unchanged and keep the MusicXML it read.

Phase 1 of `plans/2026-10-19-musicxml-songs.md`. `bridge.py` writes each HOMR page's MusicXML into
a temporary directory and deletes it when the run ends, so the score was lost after every
conversion. This entry wraps `bridge.normalize_musicxml` to copy each page out as the bridge
reads it, then runs `bridge.main` with the remaining arguments. Every runtime and profile check,
the progress protocol and the schema 2 JSON on stdout are the bridge's own; no pinned file
changes.

    song_entry.py --song-output DIR [--timing-correction] --engine ENGINE INPUT

After a successful run, DIR holds the song package:

    recognition.json                 what produced the pages (engine, source, page hashes)
    pages/page-0001.musicxml ...     HOMR's pages, byte for byte (an import: source.<ext>)
    derived/<interpretation key>/    performance.json and score.musicxml (`song_model`)

The package is written beside DIR and moved into place whole, so DIR is either complete or
absent. Packaging never changes the conversion's outcome: a failure is reported on stderr as
`SHEET2PLAY_SONG_ERROR:` with the bridge's exit status unchanged. A package whose interpretation
failed keeps its pages, so it can be interpreted again without OMR. `--timing-correction` applies
the shipped timing fix both to the stdout JSON and to the interpretation.

For the HOMR engines it also scales down any page image larger than `MAX_PAGE_PIXELS` before
recognition. The pinned renderer draws every PDF page at 300 DPI, so a page box far larger than
paper (one Animenz PDF is 41x58 inches) becomes a 217-megapixel image, and HOMR's autocrop runs
out of memory indexing it. Pages at or below the limit reach HOMR byte for byte as before.

`--engine homr566` and `--engine homr617` are handled here, not in `bridge.py`. The bridge's
engine list is in a pinned file, and editing it would change the identity of HOMR 465 and 480
and hide every song converted with them. So this entry runs the bridge's own HOMR 480 path with
the engine's own launcher and profile in its place, and puts the engine's name back on the
progress lines, the result and the package (`carry_engine`). Every check the bridge makes is
made against that engine's profile.
"""

from __future__ import annotations

import dataclasses
import hashlib
import json
import math
import os
import shutil
import sys
import uuid
from contextlib import contextmanager
from datetime import datetime, timezone
from pathlib import Path
from typing import Any, Iterator, Sequence

import timing_correction

SONG_PREFIX = "SHEET2PLAY_SONG:"
SONG_ERROR_PREFIX = "SHEET2PLAY_SONG_ERROR:"
PACKAGE_SCHEMA_VERSION = 1
# Above A3 at 300 DPI (17.4 megapixels), so no standard sheet size is ever scaled.
MAX_PAGE_PIXELS = 20_000_000
# Engines the pinned bridge does not name: the engine of its own whose path each one runs on, and
# the launcher, profile module and log label that take that engine's place.
CARRIED_ENGINES = {"homr566": ("homr480", ("homr566_native.py", "homr566_profile", "HOMR 566")),
                   "homr617": ("homr480", ("homr617_native.py", "homr617_profile", "HOMR 617"))}


def split_arguments(arguments: Sequence[str]) -> tuple[Path, bool, list[str]]:
    output: Path | None = None
    timing = False
    remaining: list[str] = []
    iterator = iter(arguments)
    for argument in iterator:
        if argument == "--song-output":
            value = next(iterator, None)
            if value is None:
                raise SystemExit("--song-output needs a directory")
            output = Path(value)
        elif argument.startswith("--song-output="):
            output = Path(argument.split("=", 1)[1])
        elif argument == "--timing-correction":
            timing = True
        else:
            remaining.append(argument)
    if output is None:
        raise SystemExit("song_entry.py needs --song-output DIR")
    return output, timing, remaining


def carry_engine(bridge: Any, engine: str, arguments: Sequence[str]) -> tuple[str, list[str]]:
    """Run `engine` on the path of the bridge engine that carries it; returns that engine's name and
    the bridge arguments naming it. The bridge reports under the carrying name, so its progress
    lines and its result are renamed back before they leave the process."""
    carrier, native = CARRIED_ENGINES[engine]
    bridge.NATIVE_ENGINES = {**bridge.NATIVE_ENGINES, carrier: native}
    emit_json, emit_progress = bridge.emit_json, bridge.emit_progress

    def renamed_json(result: Any) -> None:
        emit_json(dataclasses.replace(result, engine=engine) if result.engine == carrier else result)

    def renamed_progress(*args: Any, **kwargs: Any) -> Any:
        if kwargs.get("engine") == carrier:
            kwargs["engine"] = engine
        return emit_progress(*args, **kwargs)

    bridge.emit_json, bridge.emit_progress = renamed_json, renamed_progress
    renamed: list[str] = []
    for index, argument in enumerate(arguments):
        if index > 0 and arguments[index - 1] == "--engine":
            renamed.append(carrier)
        elif argument.startswith("--engine="):
            renamed.append(f"--engine={carrier}")
        else:
            renamed.append(argument)
    return carrier, renamed


def input_argument(bridge: Any, arguments: Sequence[str]) -> Path | None:
    try:
        return Path(bridge.parse_arguments(list(arguments)).input_path)
    except SystemExit:
        return None


def install_capture(bridge: Any, directory: Path, captured: list[Path], problems: list[str]) -> None:
    """Copy every page the bridge normalizes into `directory`, in the order it reads them.

    A failed copy only costs the package: the conversion itself carries on unchanged.
    """
    normalize = bridge.normalize_musicxml

    def normalize_and_keep(path: Path, *args: Any, **kwargs: Any) -> Any:
        target = directory / f"page-{len(captured) + 1:04d}.musicxml"
        try:
            directory.mkdir(parents=True, exist_ok=True)
            shutil.copyfile(path, target)
            captured.append(target)
        except OSError as error:
            problems.append(f"could not keep {Path(path).name}: {error}")
            captured.append(target)
        return normalize(path, *args, **kwargs)

    bridge.normalize_musicxml = normalize_and_keep


def fit_page(path: Path) -> tuple[tuple[int, int], tuple[int, int]] | None:
    """Scale an oversized page image down in place to `MAX_PAGE_PIXELS`.

    Returns the old and new (width, height), or None when the page was left untouched. An
    unreadable image is left for HOMR to report, as it would have been.
    """
    import cv2
    import numpy

    image = cv2.imdecode(numpy.fromfile(path, numpy.uint8), cv2.IMREAD_UNCHANGED)
    if image is None:
        return None
    height, width = image.shape[:2]
    if width * height <= MAX_PAGE_PIXELS:
        return None
    scale = math.sqrt(MAX_PAGE_PIXELS / (width * height))
    size = (max(1, int(width * scale)), max(1, int(height * scale)))
    written, encoded = cv2.imencode(path.suffix, cv2.resize(image, size, interpolation=cv2.INTER_AREA))
    if not written:
        raise OSError(f"could not encode the scaled page {path.name}")
    encoded.tofile(path)
    return (width, height), size


def install_page_fit(bridge: Any) -> None:
    """Fit every page the bridge prepares for HOMR, rendered PDF pages and image inputs alike."""
    prepare = bridge.prepare_homr_inputs

    @contextmanager
    def prepare_and_fit(input_path: Path) -> Iterator[list[Path]]:
        with prepare(input_path) as pages:
            for number, page in enumerate(pages, 1):
                fitted = fit_page(page)
                if fitted is not None:
                    (width, height), (new_width, new_height) = fitted
                    sys.stderr.write(f"Page {number} is {width}x{height} pixels; scaled to "
                                     f"{new_width}x{new_height} for HOMR\n")
            yield pages

    bridge.prepare_homr_inputs = prepare_and_fit


def _sha256(path: Path) -> str:
    digest = hashlib.sha256()
    with path.open("rb") as stream:
        for block in iter(lambda: stream.read(1024 * 1024), b""):
            digest.update(block)
    return digest.hexdigest()


def _report(prefix: str, payload: dict[str, Any]) -> None:
    sys.stderr.write(prefix + json.dumps(payload, ensure_ascii=False, separators=(",", ":")) + "\n")
    sys.stderr.flush()


def write_package(staging: Path, output: Path, *, engine: str, source: Path, kind: str,
                  sources: list[Path], timing: bool) -> dict[str, Any]:
    import song_model

    recognition = {
        "package_schema_version": PACKAGE_SCHEMA_VERSION,
        "kind": kind,
        "engine": engine,
        "source_name": source.name,
        "source_sha256": _sha256(source),
        "song_entry_sha256": _sha256(Path(__file__)),
        "files": [{"name": path.relative_to(staging).as_posix(), "sha256": _sha256(path)} for path in sources],
        "created_utc": datetime.now(timezone.utc).isoformat(timespec="seconds"),
    }
    (staging / "recognition.json").write_text(json.dumps(recognition, indent=1) + "\n", encoding="utf-8")
    key = song_model.interpretation_key(timing and kind == song_model.OMR_PAGES)
    summary: dict[str, Any] = {"path": str(output), "interpretation_key": key}
    try:
        performance = song_model.write_song(sources, staging / "derived" / key, kind=kind,
                                            timing_correction_enabled=timing, engine=engine)
        summary["features"] = performance["features"]
    except Exception as error:  # noqa: BLE001 - the pages are kept so it can be interpreted again
        shutil.rmtree(staging / "derived", ignore_errors=True)
        summary["interpretation_error"] = f"{type(error).__name__}: {error}"
    if output.exists():
        retired = output.with_name(f".{output.name}.{uuid.uuid4().hex}.old")
        os.replace(output, retired)
        os.replace(staging, output)
        shutil.rmtree(retired, ignore_errors=True)
    else:
        os.replace(staging, output)
    return summary


def run(arguments: Sequence[str], bridge: Any) -> int:
    output, timing, bridge_arguments = split_arguments(arguments)
    engine = named = timing_correction.engine_argument(bridge_arguments) or "homr"
    if engine in CARRIED_ENGINES:
        engine, bridge_arguments = carry_engine(bridge, engine, bridge_arguments)
    output = output.resolve()
    output.parent.mkdir(parents=True, exist_ok=True)
    staging = output.with_name(f".{output.name}.{uuid.uuid4().hex}.tmp")
    captured: list[Path] = []
    problems: list[str] = []
    if engine in timing_correction.HOMR_ENGINES:
        install_capture(bridge, staging / "pages", captured, problems)
        install_page_fit(bridge)
        if timing:
            timing_correction.install(bridge)
    status = bridge.main(bridge_arguments)
    try:
        if status != 0:
            return status
        source = input_argument(bridge, bridge_arguments)
        if source is None or engine not in timing_correction.HOMR_ENGINES | {"musicxml"}:
            return status
        if engine == "musicxml":
            staging.mkdir(parents=True, exist_ok=True)
            kept = staging / f"source{source.suffix.lower()}"
            shutil.copyfile(source, kept)
            sources, kind = [kept], "musicxml"
        else:
            if problems or not captured:
                raise OSError("; ".join(problems) or "the bridge read no page MusicXML")
            sources, kind = captured, "omr-pages"
        _report(SONG_PREFIX, write_package(staging, output, engine=named, source=source, kind=kind,
                                           sources=sources, timing=timing))
    except Exception as error:  # noqa: BLE001 - packaging must not change the conversion's outcome
        _report(SONG_ERROR_PREFIX, {"path": str(output), "error": f"{type(error).__name__}: {error}"})
    finally:
        shutil.rmtree(staging, ignore_errors=True)
    return status


def main(arguments: Sequence[str] | None = None) -> int:
    import bridge

    return run(list(sys.argv[1:] if arguments is None else arguments), bridge)


if __name__ == "__main__":
    sys.exit(main())
