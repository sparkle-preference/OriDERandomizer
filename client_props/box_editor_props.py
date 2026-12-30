"""The in-game box editor's undo and redo, over a practice segment's boxes."""
import os
import unittest

from hypothesis import given, settings, strategies as st

from client_props.base import HERE, examples
from client_props.cs_bridge import slice_bridge
from client_props.practice_props import EXTRA, SOURCES, box_source, older_source

B = None


def setUpModule():
    global B
    editor = older_source("PracticeEditor.cs",
                          ("newRect.size / box.Rect.size",
                           "new Vector2(newRect.width / box.Rect.width, newRect.height / box.Rect.height)"),
                          ("(p - oldOrigin) * scale", "Vector2.Scale(p - oldOrigin, scale)"))
    B = slice_bridge("box_editor", SOURCES + ["randomizer/RandomizerBoxGeometry.cs"], game=True,
                     extra=EXTRA + [os.path.join(HERE, "cs", "box_editor", "Glue.cs"), box_source(), editor])


def box(x, flags="solid"):
    return "BX|%s|%d,0,%d,4" % (flags, x, x + 4)


box_lines = st.builds(box, st.integers(-50, 50), st.sampled_from(["solid", "kill", "item"]))


class Undo(unittest.TestCase):
    def lines(self):
        self.assertEqual(B.get("Randomizer.Errors"), [], "the editor calls it a bug itself")
        return B.call("BoxEditorGlue.Lines")

    def open(self, lines, name="first"):
        B.call("BoxEditorGlue.Open", name, lines)
        self.assertEqual(self.lines(), lines)

    @settings(max_examples=examples(100))
    @given(st.lists(box_lines, min_size=1, max_size=5), st.data())
    def test_undo_walks_back_through_every_edit_and_redo_forward(self, lines, data):
        B.call("BoxEditorGlue.Launch")
        self.open(lines)
        states = [lines]
        for _ in range(data.draw(st.integers(1, 5))):
            n = data.draw(st.integers(0, len(lines) - 1))
            line = data.draw(box_lines.filter(lambda b: b != states[-1][n]))
            B.call("BoxEditorGlue.Edit", n, line)
            states.append(states[-1][:n] + [line] + states[-1][n + 1:])
            self.assertEqual(self.lines(), states[-1])
        for want in states[-2::-1]:
            B.call("BoxEditorGlue.Undo")
            self.assertEqual(self.lines(), want)
        for want in states[1:]:
            B.call("BoxEditorGlue.Redo")
            self.assertEqual(self.lines(), want)

    def leaves_alone(self, other):
        """Opens a second segment, where neither undo nor redo has anything to do."""
        self.open(other, "second")
        for key in ("Undo", "Redo", "Redo"):
            B.call("BoxEditorGlue." + key)
            self.assertEqual(self.lines(), other, key)

    def test_undo_leaves_another_segment_alone(self):
        for count in (1, 2, 3):
            B.call("BoxEditorGlue.Launch")
            shared = [box(10 * i) for i in range(count - 1)]
            self.open(shared + [box(50)])
            B.call("BoxEditorGlue.Edit", count - 1, box(60))
            self.leaves_alone(shared + [box(80, "kill")])

    def test_undo_leaves_a_copy_of_the_segment_alone(self):
        B.call("BoxEditorGlue.Launch")
        self.open([box(0), box(10)])
        B.call("BoxEditorGlue.Edit", 0, box(20))
        self.leaves_alone([box(20), box(10)])

    def test_redo_leaves_another_empty_segment_alone(self):
        for drawn in (1, 2):
            B.call("BoxEditorGlue.Launch")
            self.open([])
            for i in range(drawn):
                B.call("BoxEditorGlue.Draw", box(10 * i))
            self.leaves_alone([])

    def test_a_rename_ends_the_undo_quietly(self):
        B.call("BoxEditorGlue.Launch")
        self.open([box(0), box(10)])
        B.call("BoxEditorGlue.Edit", 0, box(20))
        B.call("BoxEditorGlue.Rename", "renamed")
        B.call("BoxEditorGlue.Undo")
        self.assertEqual(self.lines(), [box(20), box(10)])

    def test_a_segment_opened_again_keeps_its_undo(self):
        B.call("BoxEditorGlue.Launch")
        self.open([box(0), box(10)])
        B.call("BoxEditorGlue.Edit", 0, box(20))
        self.open([box(20), box(10)])
        B.call("BoxEditorGlue.Undo")
        self.assertEqual(self.lines(), [box(0), box(10)])

    def test_undo_leaves_a_save_from_the_page_alone(self):
        for n in (0, 1):
            B.call("BoxEditorGlue.Launch")
            self.open([box(0), box(10)])
            B.call("BoxEditorGlue.Edit", n, box(20))
            B.call("BoxEditorGlue.EditOnPage", n, box(20, "kill"))
            saved = self.lines()
            B.call("BoxEditorGlue.Undo")
            self.assertEqual(self.lines(), saved)
