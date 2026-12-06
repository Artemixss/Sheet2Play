from __future__ import annotations

import sys
import tempfile
import unittest
from fractions import Fraction
from pathlib import Path
from types import SimpleNamespace
from unittest import mock

BRIDGE_DIRECTORY = Path(__file__).resolve().parents[1]
if str(BRIDGE_DIRECTORY) not in sys.path:
    sys.path.insert(0, str(BRIDGE_DIRECTORY))

import timing_correction  # noqa: E402
from musicxml_normalizer import combine_score_pages, normalize_musicxml  # noqa: E402

# 2/4. Measure 2 has the fault HOMR's exporter makes: its <backup> is one beat short, so the
# second voice's half note starts on beat 2 and the measure overflows to three beats.
LOST_BACKUP_PAGE = """<?xml version="1.0" encoding="UTF-8"?>
<score-partwise version="4.0">
  <part-list><score-part id="P1"><part-name>Piano</part-name></score-part></part-list>
  <part id="P1">
    <measure number="1">
      <attributes><divisions>1</divisions><time><beats>2</beats><beat-type>4</beat-type></time>
        <clef><sign>G</sign><line>2</line></clef></attributes>
      <note><pitch><step>C</step><octave>4</octave></pitch><duration>2</duration><voice>1</voice><type>half</type></note>
    </measure>
    <measure number="2">
      <note><pitch><step>E</step><octave>4</octave></pitch><duration>1</duration><voice>1</voice><type>quarter</type></note>
      <note><pitch><step>F</step><octave>4</octave></pitch><duration>1</duration><voice>1</voice><type>quarter</type></note>
      <backup><duration>1</duration></backup>
      <note><pitch><step>G</step><octave>3</octave></pitch><duration>2</duration><voice>2</voice><type>half</type></note>
    </measure>
    <measure number="3">
      <note><pitch><step>D</step><octave>4</octave></pitch><duration>2</duration><voice>1</voice><type>half</type></note>
    </measure>
  </part>
</score-partwise>
"""


def page_of(*measures: str) -> str:
    """A 2/4 piano page whose measures hold the given notes, the first carrying the attributes."""
    body = "".join(f'<measure number="{number}">{notes}</measure>' for number, notes in enumerate(measures, start=1))
    body = body.replace('<measure number="1">', '<measure number="1"><attributes><divisions>1</divisions>'
                        '<time><beats>2</beats><beat-type>4</beat-type></time><clef><sign>G</sign><line>2</line>'
                        '</clef></attributes>', 1)
    return ('<?xml version="1.0" encoding="UTF-8"?><score-partwise version="4.0"><part-list>'
            '<score-part id="P1"><part-name>Piano</part-name></score-part></part-list>'
            f'<part id="P1">{body}</part></score-partwise>')


def note(step: str, octave: int, beats: int, voice: int = 1) -> str:
    kind = {1: "quarter", 2: "half"}[beats]
    return (f"<note><pitch><step>{step}</step><octave>{octave}</octave></pitch><duration>{beats}</duration>"
            f"<voice>{voice}</voice><type>{kind}</type></note>")


def backup(beats: int) -> str:
    return f"<backup><duration>{beats}</duration></backup>"


def starts(score) -> dict[int, float]:
    return {note.midi_pitch: note.start_beat for note in score.notes}


class TimingCorrectionTests(unittest.TestCase):
    def test_a_late_voice_moves_back_into_its_bar(self) -> None:
        with tempfile.TemporaryDirectory() as temporary:
            path = Path(temporary) / "page.musicxml"
            path.write_text(LOST_BACKUP_PAGE, encoding="utf-8")
            page = normalize_musicxml(path)
            self.assertEqual(starts(page)[55], 3.0)  # G3, a beat late
            self.assertEqual(page.total_beats, 7.0)
            corrected = timing_correction.correct_page(path, page, first_page=False)
        self.assertEqual(starts(corrected), {60: 0.0, 64: 2.0, 65: 3.0, 55: 2.0, 62: 4.0})
        self.assertEqual(corrected.total_beats, 6.0)
        # The next page starts on the corrected bar line, through the bridge's own stitching.
        self.assertEqual(combine_score_pages([corrected, corrected]).notes[-1].start_beat, 10.0)

    def correct(self, xml: str):
        with tempfile.TemporaryDirectory() as temporary:
            path = Path(temporary) / "page.musicxml"
            path.write_text(xml, encoding="utf-8")
            page = normalize_musicxml(path)
            return page, timing_correction.correct_page(path, page, first_page=False)

    def test_an_overlong_bar_without_holes_is_anchored(self) -> None:
        # Measure 2 reads an extra quarter in its upper voice: three beats against the lower
        # voice's two, no hole, too long to fit. Its voices end unevenly, so it is anchored.
        page, corrected = self.correct(page_of(
            note("C", 4, 2),
            note("E", 4, 1) + note("F", 4, 1) + note("G", 4, 1) + backup(3) + note("G", 3, 2, voice=2),
            note("D", 4, 2)))
        self.assertEqual(page.total_beats, 7.0)
        self.assertEqual(corrected.total_beats, 6.0)
        self.assertEqual(starts(corrected)[62], 4.0)

    def test_a_short_bar_whose_voices_end_together_keeps_its_length(self) -> None:
        # A real one-beat bar: both voices end on beat one, so it is not stretched to the meter.
        page, corrected = self.correct(page_of(
            note("C", 4, 2), note("C", 4, 2),
            note("E", 4, 1) + backup(1) + note("G", 3, 1, voice=2),
            note("D", 4, 2)))
        self.assertEqual(corrected.total_beats, page.total_beats)
        self.assertEqual(starts(corrected)[62], 5.0)

    def test_a_page_that_cannot_be_matched_keeps_the_app_reading(self) -> None:
        page = SimpleNamespace(name="page")
        fake_bridge = SimpleNamespace(normalize_musicxml=lambda path: page)
        timing_correction.install(fake_bridge)
        with mock.patch.object(timing_correction, "correct_page", side_effect=ValueError("no match")):
            self.assertIs(fake_bridge.normalize_musicxml(Path("page-0001.musicxml")), page)

    def test_only_homr_engines_are_wrapped(self) -> None:
        self.assertEqual(timing_correction.engine_argument(["--engine", "homr465", "a.pdf"]), "homr465")
        self.assertEqual(timing_correction.engine_argument(["--engine=homr", "a.pdf"]), "homr")
        fake_bridge = SimpleNamespace(normalize_musicxml=object(), main=lambda arguments: 0)
        original = fake_bridge.normalize_musicxml
        with mock.patch.dict(sys.modules, {"bridge": fake_bridge}):
            self.assertEqual(timing_correction.main(["--engine", "zeus", "a.pdf"]), 0)
            self.assertIs(fake_bridge.normalize_musicxml, original)
            timing_correction.main(["--engine", "homr", "a.pdf"])
            self.assertIsNot(fake_bridge.normalize_musicxml, original)


def run_of(staff: int, values: list[Fraction], xs: list[int] | None = None) -> list[timing_correction.Item]:
    """A voice of consecutive notes with the given values from beat 0, with page positions."""
    items, at = [], Fraction(0)
    for index, value in enumerate(values):
        items.append(timing_correction.Item((staff, 0), at, value, None if xs is None else xs[index], True))
        at += value
    return items


def onsets_of(placed, items, staff: int) -> list[Fraction]:
    return [placed[index][0] for index, item in enumerate(items) if item.voice[0] == staff]


class SquashRepairTests(unittest.TestCase):
    """`repair_bar`, the port of the frozen research method `knee` (`Research/omr/squash_repair.py`)."""

    def test_a_bar_that_fits_or_is_not_played_shorter_is_left_alone(self) -> None:
        items = run_of(0, [Fraction(1)] * 4)
        unchanged = [(item.offset, item.duration) for item in items]
        self.assertEqual(timing_correction.repair_bar(items, Fraction(4), Fraction(4)), unchanged)
        self.assertEqual(timing_correction.repair_bar(items, Fraction(4), Fraction(5)), unchanged)

    def test_a_voice_that_fits_lends_its_onsets_to_the_voice_that_does_not(self) -> None:
        # Left hand: quarter, three triplet eighths read as plain eighths, two quarters (4.5 for 4).
        # The right hand fits; its quarters stand where the left hand's beats stand on the page.
        right = run_of(0, [Fraction(1)] * 4, [100, 200, 300, 400])
        left = run_of(1, [Fraction(1)] + [Fraction(1, 2)] * 3 + [Fraction(1)] * 2, [101, 199, 233, 266, 302, 400])
        placed = timing_correction.repair_bar(right + left, Fraction(9, 2), Fraction(4))
        self.assertEqual(onsets_of(placed, right + left, 1),
                         [Fraction(0), Fraction(1), Fraction(4, 3), Fraction(5, 3), Fraction(2), Fraction(3)])
        self.assertEqual(onsets_of(placed, right + left, 0), [Fraction(0), Fraction(1), Fraction(2), Fraction(3)])

    def test_the_excess_comes_out_of_the_one_step_the_page_shows_short(self) -> None:
        # 5057851 bar 10 on HOMR 566, simplified: triplet eighths about 40 px apart; the note on beat
        # 2 was read two quarters long, yet stands 39 px from the next one.
        onsets = [Fraction(value, 3) for value in (0, 1, 2, 3, 4, 5, 6, 12, 13, 14, 15, 16)]
        xs = [1378, 1419, 1458, 1498, 1537, 1581, 1626, 1665, 1705, 1745, 1784, 1824]
        ends = onsets[1:] + [Fraction(17, 3)]
        right = [timing_correction.Item((0, 0), onset, end - onset, x, True) for onset, end, x in zip(onsets, ends, xs)]
        placed = timing_correction.repair_bar(right, Fraction(17, 3), Fraction(4))
        self.assertEqual([start for start, _ in placed], [Fraction(value, 3) for value in range(12)])
        self.assertEqual(placed[6], (Fraction(2), Fraction(1, 3)))  # keeps its start, loses the excess

    def test_without_a_step_to_blame_only_the_notes_past_the_bar_line_move(self) -> None:
        # Quarters 120 px apart and eighths 60 px apart, half a quarter too long somewhere the page
        # does not show: no step reads as shorter, so only the note on the bar line moves.
        onsets = [Fraction(0), Fraction(1), Fraction(2), Fraction(5, 2), Fraction(3), Fraction(7, 2), Fraction(4)]
        ends = onsets[1:] + [Fraction(9, 2)]
        xs = [100, 220, 340, 400, 460, 520, 580]
        voice = [timing_correction.Item((0, 0), onset, end - onset, x, True) for onset, end, x in zip(onsets, ends, xs)]
        reference = [(value, distance) for _, value, distance in timing_correction.gaps(voice)]
        self.assertIsNone(timing_correction.knee(voice, reference, Fraction(9, 2), Fraction(4)))
        placed = timing_correction.repair_bar(voice, Fraction(9, 2), Fraction(4))
        self.assertEqual([start for start, _ in placed][:6], onsets[:6])
        self.assertEqual(placed[6], (Fraction(15, 4), Fraction(1, 4)))

    def test_a_note_tied_over_the_bar_line_does_not_make_its_voice_over_long(self) -> None:
        left = run_of(1, [Fraction(2), Fraction(6)])  # a half note, then one tied into the next bar
        self.assertTrue(timing_correction.fits(left, Fraction(5), Fraction(4)))
        right = run_of(0, [Fraction(1)] * 5)
        placed = timing_correction.repair_bar(right + left, Fraction(5), Fraction(4))
        self.assertEqual(placed[5:], [(Fraction(0), Fraction(2)), (Fraction(2), Fraction(6))])

    def test_through_is_piecewise_linear_and_keeps_distance_past_the_last_point(self) -> None:
        points = [(Fraction(0), Fraction(0)), (Fraction(3, 2), Fraction(1)), (Fraction(5), Fraction(4))]
        self.assertEqual(timing_correction.through(points, Fraction(3, 4)), Fraction(1, 2))
        self.assertEqual(timing_correction.through(points, Fraction(5)), Fraction(4))
        self.assertEqual(timing_correction.through(points, Fraction(6)), Fraction(5))

    def test_page_positions_are_read_from_homrs_comments_without_moving_anything(self) -> None:
        text = ("<note><pitch><step>C</step><octave>4</octave></pitch><duration>1</duration>"
                "<!-- imgpos: 120, 45 --></note><note><rest/><duration>1</duration></note>")
        self.assertEqual(timing_correction.positioned_text(text),
                         '<note default-x="120"><pitch><step>C</step><octave>4</octave></pitch><duration>1</duration>'
                         "</note><note><rest/><duration>1</duration></note>")


if __name__ == "__main__":
    unittest.main()
