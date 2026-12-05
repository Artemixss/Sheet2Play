# Pinned HOMR 465 runtime

The home screen offers [HOMR 566](#homr-566), the default, and [HOMR 617](#homr-617); each
one's error screen offers the other. HOMR 480, 465, 426 and Zeus stay in the backend for their
cached songs. The 480 runtime is described [below](#homr-480).

`homr465-profile.json` pins local source revision
`33baa326900faa12702df8c4bdcbea034a3d6a34`, the 465 FP16 encoder/decoder, segmentation
308 FP16, processing settings, dependencies and Bridge code. The native launcher
uses no title detection, CUDA, 300-DPI PDFs and 8/1 ONNX threads. It validates every
declared file and dependency before inference and rejects provider/import drift.

Use the existing `Bridge/.venv-homr-gpu/Scripts/python.exe`. A fresh environment
requires the pinned versions in `requirements-homr465.txt`, including PyMuPDF for
PDF rendering and psutil for
the portable Windows supervisor. Install dependencies explicitly before setup;
inference never downloads assets or silently switches to CPU/426. This machine
reused its already-local dependencies and model bytes.

Provision from a local checkout of the pinned source and the three local model
files using `setup_homr465.py --source --encoder --decoder --segnet`, supplying
one filesystem path after each option. The setup checks hashes before copying
into `Bridge/.runtime/homr-465`, refuses conflicting existing files, preserves
upstream LICENSE and verifies the completed profile. Published Bridge contains
this external runtime and requires no Research imports. Preserve 426 site-packages
and model caches. Model payloads and environments are excluded from Git.

The upstream source is Christian Liebhardt's
[HOMR repository](https://github.com/liebharc/homr/tree/33baa326900faa12702df8c4bdcbea034a3d6a34),
declared AGPL-3.0. Its unmodified LICENSE and package attribution are retained in
the external source directory. Use that exact commit, rather than a current
branch. The three filenames in the profile are upstream ONNX checkpoint assets
under `https://github.com/liebharc/homr/releases/download/onnx_checkpoints/`.
Their full SHA-256 values are recorded in the profile and checked by setup.
Provision Python3.11 x64, install `requirements-homr465.txt` into the managed
GPU environment, acquire the exact source/model files explicitly, then run setup.
The provisioner copies only the declared source files and weights; the installed
recognition path blocks implicit downloads. CUDA requires a compatible installed
NVIDIA driver; missing CUDA fails explicitly. This implementation reused local
bytes and incurred no downloads or cloud charges.

Bridge schema2 uses `homr465` with required source/model/profile identities;
`homr` retains its legacy426 meaning. A frontend hash mismatch rejects the profile.
Changing profile contents requires deliberate regeneration and a matching frontend
pin, fresh qualification and release. Do not edit frozen research configurations.

New465 caches use full source and profile SHA-256 values. Existing426 versions and
retained PDF/images remain available. Use both `SHEET2PLAY_HOME` and an absolute
`SHEET2PLAY_SETTINGS_PATH` for scratch runs. Native job logs/resource receipts live
under the selected library's `omr-jobs`; retain failed receipts for diagnosis. Cancelling a
conversion kills the bridge before it releases `omr-jobs\.worker.lock`, so the app removes the
lock before the next native conversion when its owner is dead and wrote no `result.json`
(`OmrPipeline.ReleaseAbandonedJobLock`). That lives in the app, not `guarded_execution.py`,
because editing a pinned Bridge file re-pins both profiles and hides every song converted
under the old identity.

For a retained HOMR library, the published EXE accepts:

```powershell
dist\Sheet2Play.exe --reconvert inventory C:\absolute\inventory.json
dist\Sheet2Play.exe --reconvert resume C:\absolute\inventory.json C:\absolute\journal.json
```

Inventory reads only legacy HOMR manifests and source hashes, counts complete PDF
pages, and records missing sources. It never recognizes pages. Resume uses the
normal465 app/cache path, preserves426 entries and sources, validates committed
MIDI/profile identities, and maps successful recent references without changing
their order or timestamps. Failed/unavailable items remain accounted for; completed
successes are validated and reused. Resource, CUDA, identity, filesystem or deadline
failures interrupt the batch with pending work retained. Resume requires the same
inventory, profile and executable. Keep the journal and per-page job receipts local;
they can contain private paths. Run substantial batches through the recorded
supervisor with its four-hour maximum. Legacy `--reconvert Homr` remains an explicit
forced legacy rescan; use inventory/resume for this migration.

Windows containment retains 4GiB worker/commit reserve, 16 processes, 85% RAM/commit
stops and a bounded deadline. GPU admission/monitoring stops at90% VRAM. Pressure
or identity failures require review before another job. The observed aggregate
recognition improvement does not eliminate the known extra A5 in `three_voices`,
the `tuplet_aligned` regression or the independent-voice tie limitation.

Execution status and acceptance evidence:
[main plan](../plans/archive/2026-10-09-homr-465-app-integration.done.md),
[handoff](../Research/omr/reports/homr-465-app-integration/handoff.md).

## HOMR 480

`homr480-profile.json` pins upstream main `ab369ac54277afab582afa4725441f7cbba76593`, run
480's FP16 encoder and FP32 decoder (upstream publishes no FP16 decoder for 480) and 465's
segnet 308 FP16, with 465's settings, threads, dependencies and no-title policy. The runtime
lives in `.runtime/homr-480` and `homr480_native.py` runs it like `homr465_native.py`, except
that the decoder's precision is read from its own inputs, because upstream's CUDA path assumes
an FP16 decoder. `bridge.py` runs both engines through the same guarded per-page path.

Provision it with `Research/omr/homr480_provision.py`, from the hash-checked acquisition in
`Research/omr/.runtime/homr-480-upstream` (receipts in `Research/omr/reports/upstream-480/`). Both
profiles pin `bridge.py` and the shared Bridge files, so editing any of them invalidates both:
rerun the provisioner, which refreshes both profiles, then update `Homr465ProfileSha256` and
`Homr480ProfileSha256` in `OmrPipeline.cs`; existing caches of that engine then re-run. Adding
480 changed `bridge.py` this way on 2026-10-19 (465 profile `1fd5b26e…` to `c06852f3…`).

On the held-out engraved set 480 raised onset F1 with the timing fix from 0.680 to 0.747
and pitch from 0.958 to 0.973, with occasional large single-score losses; see the
[upstream handoff](../Research/omr/reports/upstream-480/handoff.md).

## HOMR 566

The default engine since 2026-11-14. `homr566-profile.json` pins
upstream main `72fdfa85e59933abb84e5ac2815e5918b28c48d6` with open PR #224 applied and this repository's exporter
change `waitfit` (the profile names the revision `…-pr224-waitfit`), checkpoint 566's FP16 encoder and decoder, and the shipped
segnet 308 FP16, with 465's settings, threads, dependencies and no-title policy. The runtime
lives in `.runtime/homr-566`. Upstream main groups staffs with two small models it runs on the
CPU; they sit in the source tree, are hashed as source files, and are the only models
`homr566_native.py` lets run off CUDA.

**The pinned `bridge.py` does not name this engine.** Adding it there would change the
identity of 465 and 480 and hide every song converted with them. `song_entry.py`, which is
not pinned, runs `--engine homr566` on the bridge's own 480 path with 566's launcher and
profile in its place, and puts the name `homr566` back on the progress lines, the result and
the package (`carry_engine`). Every check the bridge makes is made against the 566 profile.
So 566 converts only through `song_entry.py`: the app refuses to start it without a song
package folder, and `bridge.py --engine homr566` and `timing_correction.py --engine homr566`
are rejected by the bridge's argument parser. The timing fix applies as it does to 480. When
the 465 and 480 identities are next re-pinned for another reason, give 566 a first-class
entry in `bridge.py` and remove the carrying.

Provision it with `Research/omr/homr566_provision.py`, from the candidate
`homr566-72fdfa8-pr224-waitfit` exactly as it was measured (receipts in
`Research/omr/reports/timing-flow/phase2/`; `Research/omr/homr_566_waitfit.py` builds it). The provisioner checks that the 465 and 480
profiles still match their pinned files. The 566 profile pins `homr566_profile.py` and
`homr566_native.py` with the shared Bridge files: after editing any of them, rerun the
provisioner and update `Homr566ProfileSha256` in `OmrPipeline.cs`; 566's caches then re-run.

On the development sets (60 engraved scores) 566 with the timing fix scored onset F1 0.708
against 480's 0.585, and pitch F1 0.978 against 0.954; see the
[report](../Research/omr/reports/timing-flow/phase2/REPORT-566.md). It was adopted on that
development result, at the user's request, without a held-out run.

`waitfit`, shipped 2026-11-15 at the user's request, changes one file,
`homr/music_xml_generator.py`. Upstream's exporter holds a note until the earlier note of its
own voice has ended; when the model gives a short note the voice of a long one, the measure
grows past its time signature and the timing fix squeezes it. `waitfit` drops, one at a time,
the waits of a too-long measure whose removal brings it closer to the time signature. On the
same 60 scores, from the same decoded symbols, onset F1 with the timing fix went from 0.708
to 0.741 and pitch F1 stayed 0.978 (`score-waitfit-60.json` in the receipts folder). Songs
converted with the earlier 566 identity convert again.

## HOMR 617

Offered beside 566 since 2026-12-05, in place of 480 ("add 617 as a new engine alongside 566
and 480 remove 480"); 566 stays the default. `homr617-profile.json` pins upstream main
`684dfba51cb2eecbabb17c57b4159525ac1f111f` with `waitfit` ported to its new exporter
(`homr/music_xml/builder.py` and `tokens.py`; the revision is `…-waitfit`), checkpoint 617's FP16
encoder and decoder, and the shipped segnet 308 FP16, with 465's settings. The runtime lives in
`.runtime/homr-617`. Besides the two staff relation models, 617 reads time signature digits with
`numbers_v1`; all three sit in the source tree, are hashed as source files, and are the only
models `homr617_native.py` lets run off CUDA. `song_entry.py` carries it on the 480 path exactly
as it carries 566.

Provision it with `Research/omr/homr617_provision.py`, from the candidate
`homr617-684dfba-waitfit` (receipts in `Research/omr/reports/homr617-comparison/`;
`Research/omr/homr_617_waitfit.py` builds it). The one difference from the measured candidate
is that `homr/main.py` loses the research lines that pickle each page's symbols, which change
nothing in the MusicXML; the provisioner checks that. It also checks that the 465, 480 and 566
profiles still match their pinned files. After editing `homr617_profile.py`,
`homr617_native.py` or a shared Bridge file, rerun it and update `Homr617ProfileSha256` in
`OmrPipeline.cs`.

On the 60 development scores 617 with waitfit and the timing fix scored onset F1 0.806 against
the app's 566 at 0.741; on the 30 held-out scores 0.816 against 0.788 (interval −0.016 to
+0.102), with pitch F1 level. See the
[comparison handoff](../Research/omr/reports/homr617-comparison/handoff.md).

The profiles hash Bridge files byte for byte, so `.gitattributes` keeps checkout from changing
the line ends of the 566 and 617 launcher and profile files.
