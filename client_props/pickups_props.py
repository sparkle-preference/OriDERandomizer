"""Pickup codes: multipickup values, cross-world lines, names and RI slot expressions read as the server writes them."""
import logging
import math
import operator
import os
import re
import stat
import tempfile
import unicodedata
import unittest
from decimal import Decimal

from hypothesis import event, given, settings, strategies as st

from client_props.base import CLIENT, HERE, examples
from client_props.cs_bridge import outcome, slice_bridge
from client_props.strategies.pickups import (BROKEN_RULES, INT_MAX, INT_MIN, EDGE_SLOTS, EDGE_VALUES, any_code, any_id,
                                             ACTIONS, bm_stmt, box_offsets, box_rotations, boxes, br_stmt, many_boxes, fixed_boxes, held_actions, degrees, eight_places, emitted, hundredths, inventory,
                                             legacy_value_expr, mouse_at, mw_line, name_query, name_rules, ori_at, ri_stmt, slot_id,
                                             slot_message, value_expr)
from pickups import Event, MultiworldItem, Pickup, Skill, Teleporter, Upgrade
from test.js_bridge import call as js
from test.strategies.wire import line_text, pieces, raw_multi, real_pickup, slashy_text
from util import compose_multi_value, decompose_multi_value, normalize_multi_value

SOURCES = ["randomizer/RandomizerAction.cs", "randomizer/RandomizerItems.cs", "randomizer/RandomizerInventory.cs",
           "randomizer/RandomizerCustomNames.cs"]
MULTI = ("MU", "RP")
CULTURES = ["tr-TR", "fr-FR", "de-DE", "ar-SA"]
B = None


def setUpModule():
    global B
    cs = os.path.join(HERE, "cs", "pickups")
    B = slice_bridge("pickups", SOURCES, extra=[os.path.join(cs, "Stubs.cs"), os.path.join(cs, "Glue.cs")], game=True)


class Quiet(unittest.TestCase):
    """The server's readers log each malformed value they meet."""

    def setUp(self):
        super().setUp()
        self.addCleanup(logging.disable, logging.root.manager.disable)
        logging.disable(logging.CRITICAL)


# .NET's int.TryParse under NumberStyles.Integer (trailing NULs included), and String.Trim
_INT = re.compile(r"[ \t\n\v\f\r]*[+-]?[0-9]+[ \t\n\v\f\r]*\0*\Z")
_TRIM = "".join(map(chr, [9, 10, 11, 12, 13, 32, 0x85, 0xA0, 0x1680, *range(0x2000, 0x200B), 0x2028, 0x2029, 0x202F,
                          0x205F, 0x3000]))


def cs_int(s):
    if s is None or not _INT.match(s):
        return None
    n = int(s.strip(" \t\n\v\f\r\0"))
    return n if INT_MIN <= n <= INT_MAX else None


def cs_trim(s):
    return s.strip(_TRIM)


def wrap(n):
    return (n - INT_MIN) % 2 ** 32 + INT_MIN


def cs_div(a, b):
    q = abs(a) // abs(b)
    return q if (a < 0) == (b < 0) else -q


def lead_safe(id):
    return " " + id if id.startswith("/") else id


def multi_parts(value):
    return [tuple(p) for p in B.call("RandomizerItems.MultiParts", value)]


def decompose(code, value):
    return [tuple(p) for p in B.call("PickupsGlue.Decompose", code, value)]


def construct(code, id):
    got = outcome(B.call, "PickupsGlue.Construct", code, id)
    return tuple(got[1]) if got[0] == "ok" else None


def name(code, id):
    return B.call("RandomizerItems.Name", code, id)


def a_code_with_a_slash(ps):
    """Outside compose's domain: it writes codes as they are."""
    return any("/" in c for c, _ in ps)


# masks: each names the input class of an open finding

def an_empty_id_before_the_last(ps):
    """The server suite's mask of the same name: compose writes it as an escaped slash."""
    return any(i == "" for _, i in ps[:-1])


def _mark(ch):
    return ch == "\N{ARABIC TATWEEL}" or unicodedata.category(ch) in ("Mn", "Me", "Mc", "Cf", "Cc", "Co", "Cn")


def an_id_opening_with_a_marked_slash(ps):
    """An id opening with marks then a slash, or a slash then a mark (combining, format, control)."""
    def marked(i):
        n = next((k for k, c in enumerate(i) if not _mark(c)), len(i))
        return n > 0 and i[n:n + 1] == "/" or i[:1] == "/" and len(i) > 1 and _mark(i[1])
    return any(marked(i) for _, i in ps)


def names_the_lowest_int(code, id, depth=0):
    """An id (or a multipickup piece's id) that reads as -2147483648."""
    if cs_int(id) == INT_MIN:
        return True
    return code in MULTI and depth < 8 and any(names_the_lowest_int(c, i, depth + 1) for c, i in multi_parts(id))


def the_extra_items_counter(slot):
    return slot == EXTRA_ITEMS_APPLIED


def a_bonus_removal(code, id):
    """An RB with a negative id."""
    n = cs_int(id)
    return code == "RB" and n is not None and n < 0


composed = st.lists(real_pickup, max_size=4).map(compose_multi_value)
string_piece = st.tuples(st.sampled_from(["SH", "RI", "BM", "NO", "WT"]), st.one_of(slashy_text, line_text))


class Multipickups(Quiet):

    @settings(max_examples=examples(400))
    @given(pieces)
    def test_the_client_reads_what_compose_writes(self, ps):
        if an_empty_id_before_the_last(ps):
            event("masked: an empty id before the last")
            return
        self.assertEqual(multi_parts(compose_multi_value(ps)), [(c, lead_safe(i)) for c, i in ps])

    @settings(max_examples=examples(300))
    @given(st.one_of(raw_multi, slashy_text, line_text))
    def test_the_client_splits_a_value_as_the_editor_does(self, v):
        self.assertEqual(multi_parts(v), [tuple(p) for p in js("multipickup.js", "decompose_pickup", "MU", v)])

    @settings(max_examples=examples(400))
    @given(st.one_of(raw_multi, slashy_text))
    def test_the_client_splits_a_value_as_the_server_does_but_for_a_bare_message(self, v):
        server = decompose_multi_value(v)
        bare_message = normalize_multi_value(v) != v
        self.assertEqual(multi_parts(v), server[:-1] if bare_message else server)

    @settings(max_examples=examples(400))
    @given(st.one_of(raw_multi, slashy_text))
    def test_the_client_reads_a_normalized_value_as_the_server_reads_the_raw_one(self, v):
        server = decompose_multi_value(v)
        if a_code_with_a_slash(server):
            return
        if an_empty_id_before_the_last(server):
            event("masked: an empty id before the last")
            return
        self.assertEqual(multi_parts(normalize_multi_value(v)), [(c, lead_safe(i)) for c, i in server])

    @settings(max_examples=examples(400))
    @given(st.sampled_from(MULTI), st.one_of(raw_multi, slashy_text, line_text, composed))
    def test_the_grant_and_the_name_read_the_same_pieces(self, code, v):
        B.call("PickupsGlue.Reset", {})
        built = [construct(c, i) for c, i in multi_parts(v)]
        got = decompose(code, v)
        self.assertEqual(got, [b for b in built if b is not None])
        if len(got) < len(built):
            self.assertTrue(B.get("Randomizer.Errors"), "a dropped piece is reported")

    @settings(max_examples=examples(400))
    @given(st.lists(st.one_of(real_pickup, string_piece), min_size=1, max_size=5), st.booleans())
    def test_as_multi_writes_what_compose_writes_and_reads_back(self, ps, repeatable):
        if an_empty_id_before_the_last(ps):
            event("masked: an empty id before the last")
            return
        if an_id_opening_with_a_marked_slash(ps):
            event("masked: an id opening with a marked slash")
            return
        code, value = B.call("PickupsGlue.AsMulti", [c for c, _ in ps], [i for _, i in ps], repeatable)
        self.assertEqual(code, "RP" if repeatable else "MU")
        self.assertEqual(value, compose_multi_value(ps))
        self.assertEqual(decompose(code, value), [(c, lead_safe(i)) for c, i in ps])

    @settings(max_examples=examples(400))
    @given(st.sampled_from(MULTI), st.one_of(raw_multi, slashy_text, composed))
    def test_repacking_a_multipickup_keeps_its_pieces(self, code, v):
        once = decompose(code, v)
        if a_code_with_a_slash(once):
            return
        if an_id_opening_with_a_marked_slash(once):
            event("masked: an id opening with a marked slash")
            return
        packed = B.call("PickupsGlue.Repack", code, v)
        self.assertEqual(packed[0], code)
        self.assertEqual(packed[1], compose_multi_value(once))
        self.assertEqual(decompose(code, packed[1]), [(c, lead_safe(i)) for c, i in once])

    @unittest.expectedFailure
    def test_a_packed_piece_opening_with_a_slash_and_a_mark_reads_back(self):
        code, value = B.call("PickupsGlue.AsMulti", ["SH", "SK"], ["/\N{COMBINING ACUTE ACCENT}", "0"], False)
        self.assertEqual(decompose(code, value), [("SH", " /\N{COMBINING ACUTE ACCENT}"), ("SK", "0")])

    @unittest.expectedFailure
    def test_a_packed_piece_opening_with_a_format_character_keeps_its_text(self):
        code, value = B.call("PickupsGlue.AsMulti", ["SH", "SK"], ["\N{SOFT HYPHEN}/", "0"], False)
        self.assertEqual(decompose(code, value), [("SH", "\N{SOFT HYPHEN}/"), ("SK", "0")])


class CrossWorldLines(Quiet):

    @settings(max_examples=examples(400))
    @given(mw_line())
    def test_inner_reads_the_item_the_server_wrote(self, m):
        players, (code, id), line = m
        self.assertEqual(B.call("RandomizerItems.Inner", line, players), (True, [code, id]))
        mw = MultiworldItem(line, players)
        self.assertEqual((mw.item_code, mw.item_id), (code, id))

    @settings(max_examples=examples(400))
    @given(st.one_of(mw_line().map(lambda m: m[2]),
                     st.text(st.sampled_from("0123456789,,-+ SKAPx\N{ARABIC-INDIC DIGIT ONE}"), max_size=16)),
           st.integers(0, 4))
    def test_where_both_read_a_line_they_read_the_same_item(self, line, players):
        ok, (code, id) = B.call("RandomizerItems.Inner", line, players)
        try:
            mw = MultiworldItem(line, players or None)
        except ValueError:
            # the server raises on an int-coded item whose id isn't an int
            mw = None
        event("client %s, server %s" % ("reads" if ok else "refuses", "reads" if mw else "refuses"))
        if ok and mw is not None:
            self.assertEqual((code, id), (mw.item_code, mw.item_id))

    @settings(max_examples=examples(300))
    @given(mw_line())
    def test_a_cross_world_item_is_named_as_the_server_names_it(self, m):
        players, (code, id), line = m
        if wording_differs(code, id):
            return
        if a_bonus_removal(code, id):
            event("masked: a bonus removal")
            return
        self.assertEqual(name(code, id).lower(), MultiworldItem(line, players).shown.lower())

    @unittest.expectedFailure
    def test_the_server_reads_a_cross_world_line_whose_item_id_is_not_a_number(self):
        self.assertIsNotNone(MultiworldItem("1,0,SK,x", 2))

    @unittest.expectedFailure
    def test_a_cross_world_removal_is_named_as_a_removal(self):
        self.assertEqual(MultiworldItem("2,0,RB,-6", 2).shown, name("RB", "-6"))


# wording the two sides choose differently for one item; the table is in logs/pickups.log
RB_WORDING = {31, 32, 34, 35, 81, 104, 105, 113, 211, 212, 217, 241, 242, 247, 1100, 1110, 1587, 4087}
# codes the client never names: their grant has its own text, or names the item it carries
UNNAMED = {"WT", "WP", "WS", "NO", "HN", "RI", "BM", "MW"}


def wording_differs(code, id):
    # the server names any empty id CODE|
    n = cs_int(id)
    return id == "" or code in UNNAMED or code == "RB" and n is not None and abs(n) in RB_WORDING


def server_pickups():
    items = [("SK", str(i)) for i in Skill.names] + [("EV", str(i)) for i in Event.names]
    items += [("TP", t) for t in Teleporter.bits] + [("RB", str(i)) for i in sorted(Upgrade.names)]
    items += [("RB", "-%d" % i) for i in sorted(Upgrade.names) if i > 0]
    items += [(c, n) for c in ["HC", "EC", "AC", "KS", "MS"] for n in ["1", "-1"]]
    items += [("EX", "15"), ("EX", "-15"), ("SH", "a, b-c"), ("TW", "Warp to Grove,1,-2,Node"), ("NO", "1"),
              ("WT", "#Fil's Bracelet#\\nA band."), ("RI", "8000=5"), ("BM", "3=1"), ("MW", "2,17,SK,0")]
    return items


class Names(Quiet):

    def test_the_client_names_each_server_pickup_as_the_server_does_but_for_known_wording(self):
        differs = set()
        for code, id in server_pickups():
            if name(code, id).lower() != Pickup.name(code, id).lower():
                differs.add((code, id))
        self.assertEqual(differs, {(c, i) for c, i in server_pickups() if wording_differs(c, i)})

    def test_only_codes_that_remove_read_a_minus_as_a_removal(self):
        for code, id in [("SH", "-1"), ("SH", "-5 apples"), ("KS", "-1"), ("RB", "-6"), ("EX", "-15"), ("TW", "-1,2,3,Node")]:
            self.assertEqual(name(code, id).lower(), Pickup.name(code, id).lower(), (code, id))

    @settings(max_examples=examples(400))
    @given(emitted())
    def test_every_pickup_the_server_emits_constructs_and_names(self, cip):
        code, id, ps = cip
        if an_empty_id_before_the_last(ps):
            event("masked: an empty id before the last")
            return
        server = decompose_multi_value(id) if code in MULTI else [(code, id)]
        self.assertIsNotNone(construct(code, id))
        B.call("PickupsGlue.Reset", {})
        self.assertEqual(decompose(code, id), server)
        self.assertEqual(B.get("Randomizer.Errors"), [])
        names = [name(c, i) for c, i in server]
        whole = ", ".join(names)
        self.assertEqual(name(code, id), "Repeatable: " + whole if code == "RP" else whole)
        for (c, i), n in zip(server, names):
            if not wording_differs(c, i):
                self.assertEqual(n.lower(), Pickup.name(c, i).lower())

    @settings(max_examples=examples(500))
    @given(any_code, any_id)
    def test_names_and_messages_never_throw(self, code, id):
        if names_the_lowest_int(code, id):
            event("masked: an id that reads as the lowest int")
            return
        self.assertEqual(outcome(name, code, id)[0], "ok")
        self.assertEqual(outcome(B.call, "PickupsGlue.Message", code, id, False)[0], "ok")

    @settings(max_examples=examples(300))
    @given(st.one_of(st.tuples(any_code, any_id), emitted().map(lambda e: e[:2])))
    def test_text_cues_only_put_a_cue_in_front(self, ci):
        code, id = ci
        if names_the_lowest_int(code, id):
            event("masked: an id that reads as the lowest int")
            return
        plain = B.call("PickupsGlue.Message", code, id, False)
        cued = B.call("PickupsGlue.Message", code, id, True)
        self.assertIn(cued, [plain] + ["(%s) %s" % (cue, plain) for cue in ("Skill", "Key", "World")])

    @unittest.expectedFailure
    def test_removing_the_lowest_int_has_a_name(self):
        self.assertEqual(outcome(name, "HC", "-2147483648")[0], "ok")

    @settings(max_examples=examples(400))
    @given(any_code, any_id)
    def test_a_pickup_fails_to_construct_only_as_a_bad_number(self, code, id):
        got = outcome(B.call, "PickupsGlue.Construct", code, id)
        if code in B.get("RandomizerAction.StringValPickupTypes"):
            self.assertEqual(got, ("ok", [code, id]))
        elif got[0] == "ok":
            self.assertEqual(got[1], [code, str(cs_int(id))])
        else:
            self.assertIn(got[1], ("System.FormatException", "System.OverflowException"))

    @settings(max_examples=examples(300))
    @given(st.text(max_size=16), st.integers(-1, 6))
    def test_inner_never_throws(self, line, players):
        self.assertEqual(outcome(B.call, "RandomizerItems.Inner", line, players)[0], "ok")


COMPARATORS = ["==", "!=", "<=", ">=", "<", ">"]
HOLDS = {"==": operator.eq, "!=": operator.ne, "<=": operator.le, ">=": operator.ge, "<": operator.lt, ">": operator.gt}
BOXES = range(1700, 2000)
EXTRA_ITEMS_APPLIED = 948


class Refused(Exception):
    pass


_LETTERS = re.compile(r"[A-Za-z]+")
_DIGITS = re.compile(r"[0-9]+")
PLACES = 8
UNIT = 10 ** PLACES
HUNDREDTH = UNIT // 100
TICK_SLOT = 11000


# a box read's part after the dot, as the client's BoxPart names it
BOX_PARTS = {"X": "x", "Y": "y", "XI": "i", "YI": "j", "R": "r"}


def action_index(name):
    """Which of ACTIONS name is, any case, or None."""
    return next((i for i, a in enumerate(ACTIONS) if name.upper() == a.upper()), None)


def _read_atom(inner):
    """("s", slot) for {n}, ("t", None) for {T}, ("o", 0 or 1) for {Pos.x} or {Pos.y}, "m" for {mpos.x}, ("a", action) for {[Jump]} and
    the like; ("b", box) for {Bn}, or BOX_PARTS's kind and the box for a read with a dot. A box whose number holds a
    read of its own is that math, parsed."""
    if inner in ("T", "t"):
        return "t", None
    if inner[:-1].upper() in ("POS.", "MPOS.") and inner[-1] in "xXyY":
        return ("m" if inner[0] in "mM" else "o"), int(inner[-1] in "yY")
    if len(inner) > 1 and inner[0] == "[" and inner[-1] == "]":
        if action_index(cs_trim(inner[1:-1])) is None:
            raise Refused
        return "a", action_index(cs_trim(inner[1:-1]))
    if len(inner) > 1 and inner[0] in "Bb" and "{" in inner:
        dot = inner.rfind(".")
        part = BOX_PARTS.get(inner[dot + 1:].upper()) if dot > inner.rfind("}") else None
        parsed = parse_slot_value(inner[1:dot] if part else inner[1:])
        if parsed is None or parsed[0] != "sum":
            raise Refused
        return part or "b", parsed[1]
    if len(inner) > 1 and inner[0] in "Bb":
        dot = inner.find(".")
        num, part = (inner[1:], "") if dot < 0 else (inner[1:dot], inner[dot + 1:])
        if re.fullmatch("[0-9]+\0*", num) and int(num.rstrip("\0")) <= INT_MAX and (dot < 0 or part.upper() in BOX_PARTS):
            return ("b" if dot < 0 else BOX_PARTS[part.upper()]), int(num.rstrip("\0"))
        raise Refused
    n = cs_int(inner)
    if n is None:
        raise Refused
    return "s", n


def closing(t, at):
    """Where the { at `at` ends, past any pair inside it, or -1."""
    depth = 0
    for i in range(at, len(t)):
        depth += {"{": 1, "}": -1}.get(t[i], 0)
        if depth == 0:
            return i
    return -1


def parse_slot_value(text):
    """(kind, body, trig): ("sum", (atoms, ops)) or ("any", [[(not, left, op, right)]]), ORs of ANDs, and whether a
    sin or cos is in it; None when refused.

    An atom is (kind, n, minus): ("n", units of 1e-8), ("f", (cosine?, sum)), or a read as _read_atom has it;
    whitespace is Trim's set, keywords any case. Only a value opening with ( or NOT is comparisons."""
    t, at, trig = text or "", 0, False

    def skip():
        nonlocal at
        while at < len(t) and t[at] in _TRIM:
            at += 1
        return t[at:at + 1]

    def word():
        nonlocal at
        skip()
        m = _LETTERS.match(t, at)
        if not m:
            return None
        at = m.end()
        return m.group().upper()

    def atom():
        nonlocal at, trig
        sign = skip()
        if sign in ("+", "-"):
            at += 1
        w = word()
        if w is not None:
            if w not in ("SIN", "COS") or skip() != "(":
                raise Refused
            at += 1
            inner = sum_()
            if skip() != ")":
                raise Refused
            at += 1
            trig = True
            return "f", (w == "COS", inner), sign == "-"
        if skip() == "{":
            close = closing(t, at)
            if close < 0:
                raise Refused
            kind, n = _read_atom(cs_trim(t[at + 1:close]))
            at = close + 1
            return kind, n, sign == "-"
        m = _DIGITS.match(t, at)
        if not m:
            raise Refused
        at = m.end()
        whole = m.group().lstrip("0")
        if len(whole) > 10 or len(whole) == 10 and whole > ("2147483648" if sign == "-" else "2147483647"):
            raise Refused
        n = int(whole or "0") * UNIT
        if t[at:at + 1] == ".":
            p = _DIGITS.match(t, at + 1)
            if not p or len(p.group()) > PLACES:
                raise Refused
            at = p.end()
            n += int(p.group().ljust(PLACES, "0"))
        return "n", -n if sign == "-" else n, False

    def sum_():
        nonlocal at
        atoms, ops = [atom()], []
        while (c := skip()) and c in "+-*/%":
            at += 1
            ops.append(c)
            atoms.append(atom())
        return atoms, ops

    def clause():
        nonlocal at
        neg = False
        while (w := word()) is not None:
            if w != "NOT":
                raise Refused
            neg = not neg
        if skip() != "(":
            raise Refused
        at += 1
        left = sum_()
        skip()
        op = next((o for o in COMPARATORS if t.startswith(o, at)), None)
        if op is None:
            raise Refused
        at += len(op)
        right = sum_()
        if skip() != ")":
            raise Refused
        at += 1
        return neg, left, op, right

    try:
        skip()
        lead = _LETTERS.match(t, at)
        if t[at:at + 1] == "(" or lead and lead.group().upper() == "NOT":
            groups = [[clause()]]
            while (w := word()) is not None:
                if w == "AND":
                    groups[-1].append(clause())
                elif w == "OR":
                    groups.append([clause()])
                else:
                    raise Refused
            parsed = "any", groups
        else:
            parsed = "sum", sum_()
        if skip():
            raise Refused
        return parsed + (trig,)
    except Refused:
        return None


class LegacyModel:
    """The grammar before math and AND/OR/NOT: a number, {n}, or (a OP b)."""

    def __init__(self, inv):
        self.inv = dict(inv)

    def operand(self, text):
        t = cs_trim(text)
        if len(t) > 2 and t[0] == "{" and t[-1] == "}":
            slot = cs_int(cs_trim(t[1:-1]))
            if slot is not None:
                return self.inv.get(slot, 0) if slot >= 0 else 0
        return cs_int(t)

    def parse_value(self, text):
        t = cs_trim(text or "")
        if not (len(t) > 2 and t[0] == "(" and t[-1] == ")"):
            return self.operand(t)
        for op in COMPARATORS:
            at = t.find(op, 1, len(t) - 1)
            if at < 0:
                continue
            left = self.operand(t[1:at])
            right = None if left is None else self.operand(t[at + len(op):-1])
            return None if right is None else int(HOLDS[op](left, right))
        return None


def writable(slot):
    """Seeds keep off the MW and AP bookkeeping (940-948) and the client's own block (10000-19999)."""
    return slot >= 0 and not 940 <= slot <= EXTRA_ITEMS_APPLIED and not 10000 <= slot <= 19999


BIGGEST = 10 ** 19 * UNIT
TURN = 360 * UNIT


def round_away(n, unit):
    """n / unit to a whole number, halves away from zero."""
    q, r = divmod(abs(n), unit)
    q += 2 * r >= unit
    return -q if n < 0 else q


def sin_cos(degrees, cosine):
    """SinCos in units: the turn exact, then double math in C#'s order, rounded to eight places by hand."""
    n = degrees - TURN * cs_div(degrees, TURN)
    scaled = (math.cos if cosine else math.sin)(float(n) / 1e8 * math.pi / 180) * 1e8
    whole = float(math.trunc(scaled))
    if abs(scaled - whole) >= 0.5:
        whole += math.copysign(1, scaled)
    return int(whole)


def show(h):
    """A number in hundredths as C#'s "0.##" writes it."""
    if h == 0:
        return "0"
    frac = "%02d" % (abs(h) % 100)
    return ("-" if h < 0 else "") + str(abs(h) // 100) + ("." + frac.rstrip("0") if frac != "00" else "")


class Model:
    """RI Format.txt and the comments in RandomizerInventory, as Python: one instance per expression.

    Numbers are exact integers in units of 1e-8; boxes are (x, y, deleted, off), middles in hundredths; offsets
    are each moved box's (x, y) in hundredths; ori and mouse are (x, y) in hundredths, or None for no Ori or camera; rotations
    are each turned box's turn in hundredths of a degree; fixed holds the goal and unsafe boxes; held the actions held."""

    def __init__(self, inv, boxes=(), offsets=None, ori=None, rotations=None, fixed=(), held=(), mouse=None):
        self.inv, self.errors, self.logs, self.masks, self.moves = dict(inv), 0, 0, [], []
        self.boxes, self.offsets, self.ori, self.mouse = list(boxes), dict(offsets or {}), ori, mouse
        self.rotations, self.fixed, self.held = dict(rotations or {}), set(fixed), set(held)
        self.now, self.complained = 0, {}

    def complain(self, key):
        """At most once per 5 s per key."""
        if key in self.complained and self.now - self.complained[key] < 5000:
            return
        self.complained[key] = self.now
        self.errors += 1

    def read_box(self, n, part):
        if not 0 <= n < len(self.boxes):
            self.complain("{B%d}" % n)
            return 0
        x, y, gone, off = self.boxes[n]
        if part == "b":
            return 0 if gone or off else UNIT
        if part == "r":
            return self.rotations.get(n, 0) * HUNDREDTH
        if not (abs(x) < 10 ** 9 and abs(y) < 10 ** 9):
            self.complain("{B%d}" % n)
            return 0
        if part in "ij":
            return (x if part == "i" else y) * HUNDREDTH
        dx, dy = self.offsets.get(n, (0, 0))
        return (x + dx if part == "x" else y + dy) * HUNDREDTH

    def whole_box(self, u):
        """The box a computed number names, or None when it isn't whole or there is none."""
        return u // UNIT if u is not None and u % UNIT == 0 and 0 <= u // UNIT < len(self.boxes) else None

    def named_boxes(self, name):
        """The boxes the left of a BM or BR names: n, a..b, or math with a read in it; None when refused."""
        n, span = cs_int(name), re.fullmatch(r"([0-9]+)\s*\.\.\s*([0-9]+)", name)
        if n is None and span and max(int(g) for g in span.groups()) <= INT_MAX:
            lo, hi = (int(g) for g in span.groups())
            return range(lo, hi + 1) if lo <= hi < len(self.boxes) else None
        if n is None and "{" in name:
            parsed = parse_slot_value(name)
            n = self.whole_box(self.sum(parsed[1])) if parsed and parsed[0] == "sum" else None
        return range(n, n + 1) if n is not None and 0 <= n < len(self.boxes) else None

    def switch_box(self, text):
        """Bare, flips each box named; with =v, on when v > 0."""
        key = "BM|" + text
        eq = text.find("=")
        named = self.named_boxes(cs_trim(text if eq < 0 else text[:eq]))
        if named is None:
            return self.complain(key)
        live = [n for n in named if not self.boxes[n][2]]
        if not live:
            return
        on = self.number(text[eq + 1:]) if eq >= 0 else 0
        if on is None:
            return self.complain(key)
        for n in live:
            x, y, gone, off = self.boxes[n]
            self.boxes[n] = (x, y, gone, not off if eq < 0 else on <= 0)

    def read_position(self, kind, part):
        at = self.ori if kind == "o" else self.mouse
        if at is None:
            self.complain("{Pos}" if kind == "o" else "{mpos}")
            return 0
        return at[part] * HUNDREDTH

    def read(self, slot):
        if slot < 0:
            self.complain("slot %d" % slot)
            return 0
        return self.inv.get(slot, 0)

    @staticmethod
    def arith(a, op, b):
        """/ drops the remainder, % is what it dropped, * rounds to eight places, halves away from zero; None at 1e19."""
        if op in "/%" and b == 0:
            return None
        r = {"+": lambda: a + b, "-": lambda: a - b, "*": lambda: round_away(a * b, UNIT),
             "/": lambda: cs_div(a, b) * UNIT, "%": lambda: a - b * cs_div(a, b)}[op]()
        return r if abs(r) < BIGGEST else None

    def atom(self, a):
        """None when the math inside a sin or cos is refused."""
        kind, n, minus = a
        if kind == "f":
            v = self.sum(n[1])
            if v is None:
                return None
            v = sin_cos(v, n[0])
        elif kind == "n":
            v = n
        elif kind in "st":
            v = self.read(TICK_SLOT if kind == "t" else n) * UNIT
        elif isinstance(n, tuple):
            box = self.whole_box(self.sum(n))
            if box is None:
                return None
            v = self.read_box(box, kind)
        else:
            v = self.read_position(kind, n) if kind in "om" else (UNIT if n in self.held else 0) if kind == "a" else self.read_box(n, kind)
        return -v if minus else v

    def sum(self, s):
        """Left to right, a * / % run folded into its term; reads stop at the first refusal."""
        atoms, ops = s
        total, pending, term = 0, "+", self.atom(atoms[0])
        if term is None:
            return None
        for op, a in zip(ops, atoms[1:]):
            v = self.atom(a)
            if v is None:
                return None
            if op in "+-":
                total = self.arith(total, pending, term)
                if total is None:
                    return None
                pending, term = op, v
            else:
                term = self.arith(term, op, v)
                if term is None:
                    return None
        return self.arith(total, pending, term)

    def number(self, text):
        """The value in units, or None when refused."""
        return self.value(parse_slot_value(text))

    def value(self, parsed):
        if parsed is None:
            return None
        kind, body, _ = parsed
        if kind == "sum":
            return self.sum(body)
        for group in body:
            for neg, left, op, right in group:
                a = self.sum(left)
                b = None if a is None else self.sum(right)
                if b is None:
                    return None
                if HOLDS[op](a, b) == neg:
                    break
            else:
                return UNIT
        return 0

    @staticmethod
    def to_slot(u):
        """(whole, rounded?): halves away from zero, then wrapped to 32 bits."""
        return wrap(round_away(u, UNIT)), u % UNIT != 0

    def parse_value(self, text):
        """The value as a slot takes it."""
        u = self.number(text)
        return None if u is None else self.to_slot(u)[0]

    def apply(self, text):
        key = "RI|" + text
        eq = text.find("=")
        if eq < 1:
            return self.complain(key)
        left = cs_trim(text[:eq])
        op = left[-1] if left and left[-1] in "+-*/%" else "="
        slot = cs_int(cs_trim(left[:-1]) if op != "=" else left)
        if slot is None:
            return self.complain(key)
        parsed = parse_slot_value(text[eq + 1:])
        value = self.value(parsed)
        if value is not None and op != "=":
            value = self.arith(self.read(slot) * UNIT, op, value)
        if value is None:
            return self.complain(key)
        whole, rounded = self.to_slot(value)
        # a value with sin or cos in it rounds silently
        if rounded and not parsed[2]:
            self.complain(key)
        if not writable(slot):
            return self.complain(key)
        self.inv[slot] = whole
        if slot in BOXES:
            self.masks.append(slot)

    def move_box(self, text):
        """x, y, r: the middle in hundredths and the turn in hundredths of a degree, kept in [0, 360)."""
        key = "BR|" + text
        eq = text.find("=")
        name = cs_trim(text if eq < 0 else text[:eq])
        op = name[-1] if eq >= 0 and name and name[-1] in "+-" else "="
        if op != "=":
            name = cs_trim(name[:-1])
        named = self.named_boxes(name)
        if named is None:
            return self.complain(key)
        live = [n for n in named if not self.boxes[n][2]]
        if not live:
            return
        h = None
        if eq >= 0:
            fields = text[eq + 1:].split(",")
            if len(fields) > 3 or all(not cs_trim(f) for f in fields):
                return self.complain(key)
            h = [0, 0, 0]
            for i, f in enumerate(fields):
                if cs_trim(f):
                    v = self.number(f)
                    if v is None:
                        return self.complain(key)
                    h[i] = round_away(v, HUNDREDTH)
        spots = [self.destination(n, op, h) for n in live]
        if None in spots:
            return self.complain(key)
        for n, (x, y, turn) in zip(live, spots):
            for table, value in ((self.offsets, (x, y)), (self.rotations, turn)):
                if value in ((0, 0), 0):
                    table.pop(n, None)
                else:
                    table[n] = value
            self.moves.append(n)

    def destination(self, n, op, h):
        """Box n's (x, y) offset and turn after a move, h None for a move back to its line; None when refused."""
        if h is None:
            return 0, 0, 0
        mx, my = self.boxes[n][:2]
        if not (abs(mx) < 10 ** 9 and abs(my) < 10 ** 9):
            return None
        wx, wy = self.offsets.get(n, (0, 0))
        sign = -1 if op == "-" else 1
        x, y = (h[0] - mx, h[1] - my) if op == "=" else (wx + sign * h[0], wy + sign * h[1])
        turn = (h[2] if op == "=" else self.rotations.get(n, 0) + sign * h[2]) % 36000
        if turn and n in self.fixed or not (INT_MIN <= x <= INT_MAX and INT_MIN <= y <= INT_MAX):
            return None
        return x, y, turn

    def resolve(self, text):
        if "{" not in text:
            return text

        def one(m):
            name = m.group(1)
            if "{" in name:
                parsed = parse_slot_value(m.group())
                if parsed is None:
                    return "{" + self.resolve(m.group()[1:])
                v = self.value(parsed)
                if v is None:
                    self.complain(m.group())
                return show((v or 0) // HUNDREDTH)
            if name in ("T", "t"):
                return str(self.read(TICK_SLOT))
            if name[0] in "PpMm":
                return show(self.read_position("m" if name[0] in "Mm" else "o", int(name[-1] in "yY")) // HUNDREDTH)
            if name[0] == "[":
                return "1" if action_index(name[1:-1]) in self.held else "0"
            if name[0] in "Bb":
                dot = name.find(".")
                num = name[1:] if dot < 0 else name[1:dot]
                if not re.fullmatch("[0-9]+", num) or int(num) > INT_MAX:
                    self.logs += 1
                    return "0"
                return show(self.read_box(int(num), "b" if dot < 0 else BOX_PARTS[name[dot + 1:].upper()]) // HUNDREDTH)
            slot = cs_int(name)
            if slot is None:
                self.logs += 1
                return "0"
            return str(self.read(slot))
        actions = "|".join("".join("[%s%s]" % (c.upper(), c.lower()) for c in a) for a in ACTIONS)
        return re.sub(r"\{(-?\d+|[Bb]\d+(?:\.(?:[XxYy][Ii]?|[Rr]))?|[Tt]|[Mm]?[Pp][Oo][Ss]\.[XxYy]|\[(?:" + actions
                      + r")\]|[Bb][^{}]*\{[^{}]*\}(?:[^{}]|\{[^{}]*\})*)\}", one, text)


def errors():
    return len(B.get("Randomizer.Errors"))


def reset(inv, bxs=(), moved=None, at=None, turned=None, fixed=(), held=(), mouse=None):
    B.call("PickupsGlue.Reset", inv)
    if bxs:
        B.call("PickupsGlue.Boxes", *([b[i] for b in bxs] for i in range(4)))
    if moved:
        B.call("PickupsGlue.SetOffsets", list(moved), [x for x, _ in moved.values()], [y for _, y in moved.values()])
    if at is not None:
        B.call("PickupsGlue.Ori", at[0] / 100, at[1] / 100)
    if mouse is not None:
        B.call("PickupsGlue.PointAt", mouse[0] / 100, mouse[1] / 100)
    if turned:
        B.call("PickupsGlue.SetRotations", list(turned), list(turned.values()))
    if fixed:
        B.call("PickupsGlue.Fix", list(fixed))
    if held:
        B.call("PickupsGlue.Hold", sorted(held))


def offsets():
    return {n: (x, y) for n, x, y in B.call("PickupsGlue.Offsets")}


def rotations():
    return {int(k): v for k, v in B.call("PickupsGlue.Rotations").items()}


def typed(u):
    """Units as a number typed with eight decimals."""
    return "%s%d.%08d" % ("-" if u < 0 else "", abs(u) // UNIT, abs(u) % UNIT)


def snapshot():
    return {int(k): v for k, v in B.call("PickupsGlue.Snapshot").items()}


def statement_slot(text):
    eq = text.find("=")
    left = cs_trim(text[:max(eq, 0)])
    return cs_int(cs_trim(left[:-1]) if left and left[-1] in "+-*/%" else left)


class SlotExpressions(Quiet):

    def test_the_stubbed_ranges_match_the_source(self):
        mw = open(os.path.join(CLIENT, "randomizer", "RandomizerMW.cs"), encoding="utf-8-sig").read()
        box = open(os.path.join(CLIENT, "randomizer", "RandomizerBox.cs"), encoding="utf-8-sig").read()
        const = lambda text, name: int(re.search(r"const int %s = (\d+);" % name, text).group(1))
        for text, member in [(mw, "RandomizerMW.GrantedSlotsBase"), (mw, "RandomizerMW.GrantedSlotsLast"),
                             (box, "RandomizerBoxes.FirstBitId"), (box, "RandomizerBoxes.LastBitId")]:
            self.assertEqual(const(text, member.split(".")[1]), B.get(member), member)
        self.assertEqual(const(mw, "ExtraItemsApplied"), EXTRA_ITEMS_APPLIED)
        self.assertEqual(B.get("RandomizerInventory.TickSlot"), TICK_SLOT)

    @settings(max_examples=examples(500))
    @given(st.one_of(st.sampled_from(EDGE_SLOTS), slot_id, st.integers(930, 960), st.integers(9990, 10010),
                     st.integers(19990, 20010)))
    def test_a_seed_writes_only_its_own_slots(self, slot):
        if the_extra_items_counter(slot):
            event("masked: the extra items counter")
            return
        self.assertEqual(B.call("RandomizerInventory.Writable", slot), writable(slot))

    @unittest.expectedFailure
    def test_a_seed_cannot_write_the_extra_items_counter(self):
        self.assertFalse(B.call("RandomizerInventory.Writable", EXTRA_ITEMS_APPLIED))

    @settings(max_examples=examples(600))
    @given(value_expr(), inventory, boxes, box_offsets, ori_at, box_rotations, held_actions)
    def test_parse_value_matches_the_format(self, text, inv, bxs, moved, at, turned, held):
        reset(inv, bxs, moved, at, turned, held=held)
        model = Model(inv, bxs, moved, at, turned, held=held)
        want = model.parse_value(text)
        event("parses" if want is not None else "refused")
        self.assertEqual(B.call("RandomizerInventory.ParseValue", text), (want is not None, [want or 0]))
        self.assertEqual(errors(), model.errors)

    @settings(max_examples=examples(600))
    @given(value_expr(), inventory, boxes, box_offsets, ori_at, box_rotations, held_actions)
    def test_a_number_matches_the_format(self, text, inv, bxs, moved, at, turned, held):
        reset(inv, bxs, moved, at, turned, held=held)
        model = Model(inv, bxs, moved, at, turned, held=held)
        want = model.number(text)
        event("a number" if want is None or want % UNIT == 0 else "a fraction")
        if want is not None and parse_slot_value(text)[2]:
            event("with sin or cos")
        ok, value, _ = B.call("PickupsGlue.Evaluate", text)
        self.assertEqual((ok == "ok", Decimal(value) * UNIT if ok == "ok" else None), (want is not None, want))
        self.assertEqual(errors(), model.errors)

    def test_the_format_examples(self):
        inv, moved = {8000: 2, 8001: 0, 20000: 5}, {1: (150, -50)}
        bxs = [(10050, -4000, False, False), (-200, 300, False, True), (0, 0, True, False)]
        for text, want in [("{20000}*2 - 1", 9), ("1 + {8000}*3", 7), ("7 - 2 - 1", 4), ("-7/2", -3), ("-7%2", -1),
                           ("-2147483648", INT_MIN), ("-{8000}", -2), ("2147483647+1", INT_MIN),
                           ("({8000}>=2) AND NOT ({8001}==0)", 0), ("not ({8001}==0) or ({8000}*2 > 3)", 1),
                           ("(1==1) OR (1==1) AND (1==0)", 1), ("({8001}==0) OR (10/{8001}>2)", 1),
                           ("(5=={8000})", 0), ("{8000} AND (1==1)", None), ("({8000}==2 AND {8001}==0)", None),
                           ("({8000})", None), ("{8000}*(2+1)", None), ("(1==1) NOT (1==1)", None),
                           ("(1==1) AND", None), ("1/{8001}", None), ("2147483648", None), ("", None),
                           ("0.65", 1), ("2.5", 3), ("-2.5", -3), ("0.49", 0), ("-0.5", -1), ("0.65*{20000}/1", 3), ("2.5*2", 5), ("7.5/2", 3), ("7.5%2*2", 3),
                           ("{B0.x}*100", 10050), ("{b0.Y}", -40), ("{B1.x}*100", -50), ("{B1.y}*2", 5),
                           ("{B0}+{B1}+{B2}", 1), ("({B0.x} > 100.25)", 1), ("{B3}", 0), ("{B0.z}", None),
                           ("1.234", 1), ("1.", None), (".5", None), ("2147483647.5*2/1", INT_MAX * 2 + 1 - 2 ** 32),
                           ("({B0.x}+{B1.x})*0.5", None), ("{B0.x}*0.5+{B1.x}*0.5", 50), ("1.23456789", 1),
                           ("1.234567891", None), ("sin(30)", 1), ("sin(30)*2", 1), ("2*sin(45)", 1), ("cos(90)", 0),
                           ("-sin(30)", -1), ("SIN(30)+1", 2), ("Cos (0) + sin(cos(0)*90)", 2), ("(sin(30) == 0.5)", 1),
                           ("NOT (sin(30) > 0.5)", 1), ("sin(30) AND (1==1)", None), ("tan(30)", None),
                           ("sin 30", None), ("sin(30", None), ("sin()", None), ("sin((30))", None),
                           ("sin(1==1)", None), ("sin(1/0)", None), ("sin(2147483647*2147483647*3)", None),
                           ("and (1==1)", None), ("x", None)]:
            reset(inv, bxs, moved)
            self.assertEqual(B.call("RandomizerInventory.ParseValue", text), (want is not None, [want or 0]), text)
            self.assertEqual(Model(inv, bxs, moved).parse_value(text), want, text)

    def test_the_number_examples(self):
        reset({})
        for text, want in [("sin(30)", "0.5"), ("cos(90)", "0"), ("sin(-30)", "-0.5"), ("sin(390)", "0.5"),
                           ("cos(0)", "1"), ("sin(cos(0)*90)", "1"), ("2*sin(45)", "1.41421356"), ("cos(60)", "0.5"),
                           ("-cos(180)", "1"), ("sin(30)+1", "1.5"), ("0.12345678", "0.12345678"),
                           ("0.12345678*2", "0.24691356"), ("0.00000005*0.1", "0.00000001"),
                           ("-0.00000005*0.1", "-0.00000001"), ("0.00000004*0.1", "0"), ("0.05*0.1", "0.005"),
                           ("1.99*0.5", "0.995"), ("0.33333333*3", "0.99999999"), ("1.5*-1.5", "-2.25"),
                           ("7.5%2", "1.5"), ("1/3*3", "0"), ("2147483647*2147483647*2", "9223372028264841218"),
                           ("2147483647*2147483647*3", None), ("100000000*100000000*999.99999999", "9999999999900000000"),
                           ("100000000*100000000*1000", None), ("100000000*100000000*1000-1", None)]:
            ok, value, _ = B.call("PickupsGlue.Evaluate", text)
            self.assertEqual(Decimal(value) if ok == "ok" else None, want and Decimal(want), text)
            self.assertEqual(Model({}).number(text), want and int(Decimal(want) * UNIT), text)
        self.assertEqual(errors(), 0)

    @settings(max_examples=examples(500))
    @given(st.lists(eight_places, min_size=2, max_size=3), st.lists(st.sampled_from("+-*/%"), min_size=2, max_size=2))
    def test_arithmetic_at_eight_places_matches_the_format(self, nums, ops):
        text = typed(nums[0]) + "".join(op + typed(n) for op, n in zip(ops, nums[1:]))
        reset({})
        want = Model({}).number(text)
        event("refused" if want is None else "past hundredths" if want % HUNDREDTH else "hundredths")
        ok, value, _ = B.call("PickupsGlue.Evaluate", text)
        self.assertEqual((ok == "ok", Decimal(value) * UNIT if ok == "ok" else None), (want is not None, want), text)

    @settings(max_examples=examples(500))
    @given(degrees, st.booleans(), st.booleans())
    def test_sin_and_cos_match_the_format(self, u, cosine, minus):
        text = ("-" if minus else "") + ("cos(" if cosine else "sin(") + typed(u) + ")"
        reset({})
        ok, value, _ = B.call("PickupsGlue.Evaluate", text)
        self.assertEqual((ok, Decimal(value) * UNIT), ("ok", Model({}).number(text)), text)

    @settings(max_examples=examples(300))
    @given(hundredths, hundredths, hundredths, hundredths)
    def test_pos_and_mpos_read_to_the_hundredth(self, x, y, mx, my):
        reset({}, at=(x, y), mouse=(mx, my))
        reads = ("{Pos.x}", "{Pos.y}", "{mpos.x}", "{mpos.y}")
        self.assertEqual([Decimal(B.call("PickupsGlue.Evaluate", t)[1]) * 100 for t in reads], [x, y, mx, my])

    def test_the_tick_count_reads_as_T(self):
        reset({})
        for _ in range(3):
            B.call("PickupsGlue.CountTick")
        self.assertEqual(snapshot(), {TICK_SLOT: 3})
        for text, want in [("{T}", 3), ("{t}*2", 6), ("{ T }-{11000}", 0), ("sin({T}*10)*2", 1)]:
            self.assertEqual(B.call("RandomizerInventory.ParseValue", text), (True, [want]), text)
        self.assertEqual(B.call("RandomizerInventory.ResolveSlots", "tick {T}, {t}, { T}"), "tick 3, 3, { T}")
        B.call("RandomizerInventory.Apply", "11000=0")
        self.assertEqual((snapshot(), errors()), ({TICK_SLOT: 3}, 1))

    def test_pos_reads_where_ori_is(self):
        reset({})
        for text, want in [("{Pos.x}", 0), ("{pos.Y}+1", 1), ("{POS.X}*{Pos.y}", 0)]:
            self.assertEqual(B.call("RandomizerInventory.ParseValue", text), (True, [want]), text)
        self.assertEqual(B.call("RandomizerInventory.ResolveSlots", "at {Pos.x},{Pos.y}"), "at 0,0")
        self.assertEqual(errors(), 1, "every read without Ori complains under one key")
        reset({}, at=(1234, -550))
        for text, want in [("{Pos.x}", "12.34"), ("{pOS.y}", "-5.5"), ("{Pos.x}+{Pos.y}*2", "1.34")]:
            ok, value, _ = B.call("PickupsGlue.Evaluate", text)
            self.assertEqual((ok, Decimal(value)), ("ok", Decimal(want)), text)
        self.assertEqual(B.call("RandomizerInventory.ResolveSlots", "at {Pos.x},{POS.Y}"), "at 12.34,-5.5")
        self.assertEqual(errors(), 0)

    def test_mpos_reads_where_the_mouse_is(self):
        reset({}, at=(700, 800))
        for text, want in [("{mpos.x}", 0), ("{MPos.Y}+1", 1), ("{MPOS.X}*{mpos.y}", 0)]:
            self.assertEqual(B.call("RandomizerInventory.ParseValue", text), (True, [want]), text)
        self.assertEqual(B.call("RandomizerInventory.ResolveSlots", "at {mpos.x},{mpos.y}"), "at 0,0")
        self.assertEqual(errors(), 1, "every read without a camera complains under one key")
        reset({}, at=(700, 800), mouse=(1234, -550))
        for text, want in [("{mpos.x}", "12.34"), ("{mPOS.y}", "-5.5"), ("{mpos.x}-{Pos.x}", "5.34")]:
            ok, value, _ = B.call("PickupsGlue.Evaluate", text)
            self.assertEqual((ok, Decimal(value)), ("ok", Decimal(want)), text)
        self.assertEqual(B.call("RandomizerInventory.ResolveSlots", "at {mpos.x},{MPOS.Y}"), "at 12.34,-5.5")
        self.assertEqual(errors(), 0)

    def test_a_value_with_sin_or_cos_rounds_into_a_slot_silently(self):
        for text, want, warned in [("8000=sin(30)*2", 1, 0), ("8000=sin(30)", 1, 0), ("8000=sin(45)*10", 7, 0),
                                   ("8000=-sin(30)", -1, 0), ("8000+=cos(60)", 3, 0), ("8000=sin(30)/1", 0, 0),
                                   ("8000=0.5", 1, 1), ("8000=1.25*{8000}", 3, 1)]:
            reset({8000: 2})
            model = Model({8000: 2})
            model.apply(text)
            B.call("RandomizerInventory.Apply", text)
            self.assertEqual((snapshot(), errors()), ({8000: want}, warned), text)
            self.assertEqual((model.inv, model.errors), ({8000: want}, warned), text)

    def test_errors_are_capped_per_statement_for_five_seconds(self):
        reset({})
        for _ in range(3):
            B.call("RandomizerInventory.Apply", "8000=1/0")
            B.call("RandomizerInventory.Apply", "8000=0.5")
        self.assertEqual((errors(), snapshot()), (2, {8000: 1}))
        B.call("PickupsGlue.Tick", 4999)
        B.call("RandomizerInventory.Apply", "8000=1/0")
        self.assertEqual(errors(), 2)
        B.call("PickupsGlue.Tick", 1)
        B.call("RandomizerInventory.Apply", "8000=1/0")
        self.assertEqual(errors(), 3)

    @settings(max_examples=examples(300))
    @given(st.lists(st.one_of(ri_stmt().map(lambda t: ("RI", t)), br_stmt().map(lambda t: ("BR", t))), min_size=1, max_size=3),
           st.lists(st.tuples(st.integers(0, 2), st.sampled_from([0, 0, 1000, 4999, 5000])), max_size=8), inventory, boxes,
           box_offsets, ori_at, box_rotations, fixed_boxes)
    def test_the_error_cap_matches_the_format(self, pool, picks, inv, bxs, moved, at, turned, fixed):
        if any(code == "RI" and the_extra_items_counter(statement_slot(text)) for code, text in pool):
            event("masked: the extra items counter")
            return
        reset(inv, bxs, moved, at, turned, fixed)
        model = Model(inv, bxs, moved, at, turned, [i for i, f in enumerate(fixed) if f])
        for k, ms in picks:
            code, text = pool[k % len(pool)]
            B.call("PickupsGlue.Tick", ms)
            model.now += ms
            B.call("RandomizerInventory.Apply" if code == "RI" else "RandomizerInventory.MoveBox", text)
            (model.apply if code == "RI" else model.move_box)(text)
        self.assertEqual(snapshot(), model.inv)
        self.assertEqual(offsets(), model.offsets)
        self.assertEqual(rotations(), model.rotations)
        self.assertEqual(errors(), model.errors)

    def test_a_box_move_example(self):
        bxs = [(10050, -4000, False, False), (0, 0, True, False)]
        for text, want in [("0=120,-40", (1950, 0)), ("0=120.5,-39.99", (2000, 1)), ("0+=3,0.5", (300, 50)),
                           ("0-=1,1", (-100, -100)), ("0", None), ("0={B0.x}+1,{B0.y}", (100, 0)),
                           ("0=sin(30),0", (-10000, 4000)), ("0+=0.005,-0.005", (1, -1)),
                           ("0+=0.00499999,0.01499999", (0, 1)), ("0-=0.125,0", (-13, 0)), ("0=100.5,-40", None)]:
            reset({}, bxs)
            model = Model({}, bxs)
            model.move_box(text)
            B.call("RandomizerInventory.MoveBox", text)
            self.assertEqual(offsets(), {} if want is None else {0: want}, text)
            self.assertEqual(model.offsets, offsets(), text)
            self.assertEqual((snapshot(), errors()), ({}, 0), text)
        for text in ["1=5,5", "7=1,1", "0=1x", "0=1,0.5x", "0=99999999,0", "0=sin(1/0),0", "0=sin(1/0)", "0=", "0=,,",
                     "0=1,2,3,4", "0+=1,,,"]:
            reset({}, bxs)
            B.call("RandomizerInventory.MoveBox", text)
            self.assertEqual((offsets(), snapshot(), errors()), ({}, {}, 0 if text.startswith("1=") else 1), text)

    def test_box_and_action_read_examples(self):
        self.assertEqual(B.get("RandomizerInventory.Actions"), ACTIONS)
        bxs = [(10050, -4000, False, False), (0, 0, True, False)]
        reset({}, bxs, {0: (150, -50)}, turned={0: 9050}, held={0, 2, 7})
        for text, want in [("{B0.x}", "102"), ("{B0.xi}", "100.5"), ("{b0.YI}", "-40"), ("{B0.y}", "-40.5"),
                           ("{B0.r}", "90.5"), ("{B1.r}", "0"), ("{[Jump]}", "1"), ("{[BASH]}", "1"), ("{ [ dash ] }", "1"),
                           ("{[Grenade]}", "0"), ("{[Jump]}+{[Bash]}*2+{[Glide]}", "3")]:
            ok, value, _ = B.call("PickupsGlue.Evaluate", text)
            self.assertEqual((ok, Decimal(value)), ("ok", Decimal(want)), text)
        self.assertEqual(B.call("RandomizerInventory.ResolveSlots", "{[Jump]}{[Glide]} at {B0.r} {Jump} {[Jumps]}"),
                         "10 at 90.5 {Jump} {[Jumps]}")
        self.assertEqual(B.call("RandomizerInventory.HighestBoxRead", "{B3.xi} {b5.R} {B9.z}"), 5)
        self.assertEqual(errors(), 0)
        for text in ["{Jump}", "{Bash}", "{[Jumps]}", "{[]}", "{[Jump}", "{[Jump]]}"]:
            self.assertEqual(B.call("PickupsGlue.Evaluate", text)[0], "refused", text)

    def test_a_box_turn_example(self):
        bxs = [(10050, -4000, False, False), (0, 0, True, False), (0, 0, False, False)]
        for text, was, moved, turned in [
                ("0=100.5,-40,90", 0, None, 9000), ("0+=,,45", 9000, (5, 5), 13500), ("0-=,,45", 4500, (5, 5), None),
                ("0-=0,0,1", 0, (5, 5), 35900), ("0=100.5,-40", 9000, None, None), ("0=100.5,-40,720.005", 0, None, 1),
                ("0=100.5,-40,720.004", 0, None, None), ("0+=1", 9000, (105, 5), 9000), ("0+=,,sin(30)*10", 35900, (5, 5), 400),
                ("0=1,2,-90", 0, (-9950, 4200), 27000), ("0=,,90", 0, (-10050, 4000), 9000), ("0", 9000, None, None)]:
            was = {0: was} if was else None
            reset({}, bxs, {0: (5, 5)}, turned=was)
            model = Model({}, bxs, {0: (5, 5)}, rotations=was)
            model.move_box(text)
            B.call("RandomizerInventory.MoveBox", text)
            self.assertEqual((offsets(), rotations()), ({} if moved is None else {0: moved}, {} if turned is None else {0: turned}), text)
            self.assertEqual((model.offsets, model.rotations, model.moves), (offsets(), rotations(), B.get("RandomizerBoxes.Moves")), text)
            self.assertEqual(errors(), 0, text)
        for text, fixed, errs, moved in [("1=,,90", [], 0, {}), ("2=0,0,90", [False, False, True], 1, {}),
                                         ("2+=1,1", [False, False, True], 0, {2: (100, 100)}), ("2=,,1x", [False, False, True], 1, {})]:
            reset({}, bxs, fixed=fixed)
            B.call("RandomizerInventory.MoveBox", text)
            self.assertEqual((offsets(), rotations(), errors()), (moved, {}, errs), text)

    @settings(max_examples=examples(400))
    @given(st.sampled_from(["", "+", "-"]), eight_places, eight_places, boxes.filter(len), box_offsets)
    def test_a_move_rounds_to_hundredths(self, op, dx, dy, bxs, moved):
        text = "0%s=%s,%s" % (op, typed(dx), typed(dy))
        reset({}, bxs, moved)
        model = Model({}, bxs, moved)
        model.move_box(text)
        B.call("RandomizerInventory.MoveBox", text)
        self.assertEqual((offsets(), errors()), (model.offsets, model.errors), text)

    def test_every_box_can_move(self):
        reset({}, [(0, 0, False, False)] * 4501)
        B.call("RandomizerInventory.MoveBox", "4500+=1,2")
        self.assertEqual((offsets(), snapshot(), errors()), ({4500: (100, 200)}, {}, 0))

    @settings(max_examples=examples(600))
    @given(bm_stmt(), inventory, st.one_of(many_boxes, many_boxes, boxes), box_offsets, ori_at, box_rotations)
    def test_a_box_switch_matches_the_format(self, text, inv, bxs, moved, at, turned):
        reset(inv, bxs, moved, at, turned)
        model = Model(inv, bxs, moved, at, turned)
        model.switch_box(text)
        event("refused" if model.errors else "left alone" if model.boxes == bxs else "switched")
        B.call("RandomizerInventory.SwitchBox", text)
        self.assertEqual(B.get("RandomizerBoxes.Off"), [off for *_, off in model.boxes])
        self.assertEqual((snapshot(), errors()), (model.inv, model.errors))

    def test_box_range_and_computed_number_examples(self):
        #      0 on, 1 off, 2 deleted, 3 on, 4 on
        bxs = [(100 * n, -100 * n, n == 2, n == 1) for n in range(5)]
        for text, off, errs in [
                ("0..4=0", [0, 1, 3, 4], 0), ("0 .. 1=1", [], 0), ("0..1", [0], 0), ("2..2=0", [1], 0), ("3..3", [1, 3], 0),
                ("0..5=0", [1], 1), ("4..3=0", [1], 1), ("0..3=1/0", [1], 1), ("2..2=1/0", [1], 0),
                ("0-4=0", [1], 1), ("4-1=0", [1], 1), ("{8000}..4=0", [1], 1), ("0..{8000}=0", [1], 1),
                ("{8000}=0", [1, 3], 0), ("{8000}", [1, 3], 0), ("{8000}+1=0", [1, 4], 0), ("{8000}-2=1", [], 0),
                ("{8000}-1=0", [1], 0), ("{8000}*0.5=0", [1], 1), ("{8000}+2=0", [1], 1), ("{8000}-4=0", [1], 1),
                ("({8000}>2)=1", [1], 1), ("1+2=0", [1], 1), ("{B{8000}.x}=0", [1, 3], 0), ("{8000}/0=1", [1], 1)]:
            reset({8000: 3}, bxs)
            model = Model({8000: 3}, bxs)
            model.switch_box(text)
            B.call("RandomizerInventory.SwitchBox", text)
            self.assertEqual(([n for n, o in enumerate(B.get("RandomizerBoxes.Off")) if o and n != 2], errors()), (off, errs), text)
            self.assertEqual(([n for n, b in enumerate(model.boxes) if b[3] and n != 2], model.errors), (off, errs), text)
        for text, fixed, want in [
                ("0..3+=1,0", [], {0: (100, 0), 1: (100, 0), 3: (100, 0)}), ("3..4-=0,1", [], {3: (0, -100), 4: (0, -100)}),
                ("3..4+=0,0,90", [4], {}), ("3..4+=1,0", [4], {3: (100, 0), 4: (100, 0)}), ("0..5+=1,0", [], {}),
                ("{8000}+1+=0,-0.5", [], {4: (0, -50)}), ("{8000}-=0,0.5", [], {3: (0, -50)}),
                ("{8000}=0,{B{8000}+1.y}", [], {3: (-300, -100)}), ("{8000}=0,{B{8000}+2.y}", [], {})]:
            reset({8000: 3}, bxs, fixed=[n in fixed for n in range(5)])
            model = Model({8000: 3}, bxs, fixed=fixed)
            model.move_box(text)
            B.call("RandomizerInventory.MoveBox", text)
            self.assertEqual((offsets(), rotations(), errors()), (want, {}, 0 if want else 1), text)
            self.assertEqual((model.offsets, model.rotations, model.errors), (want, {}, 0 if want else 1), text)

    def test_a_refused_box_number_says_what_it_came_to(self):
        for text, want in [("{8000}+12=1", "{8000}+12 is 69, and this seed has no box 69"), ("9=1", "this seed has no box 9"),
                           ("{8000}*0.5=1", "{8000}*0.5 is 28.5, and a box number is whole"), ("1..9=1", "this seed has no box 9"),
                           ("8..9=1", "this seed has no box 8"), ("1..0=1", "a range goes from low to high"),
                           ("0={B{8000}.x}", "{8000} is 57, and this seed has no box 57")]:
            reset({8000: 57}, [(0, 0, False, False)] * 2)
            B.call("RandomizerInventory.SwitchBox", text)
            self.assertEqual(B.get("Randomizer.Errors"), ["BM|" + text + ": " + want])

    def test_the_highest_box_a_statement_names(self):
        for name, want in [("3", 3), ("3..7", 7), ("{8000}", INT_MAX), ("x", -1), ("", -1)]:
            self.assertEqual(B.call("RandomizerInventory.HighestBoxNamed", name), want, name)
        for text, want in [("{B{8000}.x}", INT_MAX), ("{ b2+{8000}}", INT_MAX), ("{B2} {8000}", 2), ("{8000}", -1)]:
            self.assertEqual(B.call("RandomizerInventory.HighestBoxRead", text), want, text)

    @settings(max_examples=examples(600))
    @given(br_stmt(), inventory, st.one_of(many_boxes, many_boxes, boxes), box_offsets, ori_at, box_rotations, fixed_boxes)
    def test_a_box_move_matches_the_format(self, text, inv, bxs, moved, at, turned, fixed):
        reset(inv, bxs, moved, at, turned, fixed)
        model = Model(inv, bxs, moved, at, turned, [i for i, f in enumerate(fixed) if f])
        model.move_box(text)
        event("refused" if model.errors else "moved" if model.moves else "left alone")
        B.call("RandomizerInventory.MoveBox", text)
        self.assertEqual(offsets(), model.offsets)
        self.assertEqual(rotations(), model.rotations)
        self.assertEqual(snapshot(), model.inv)
        self.assertEqual(errors(), model.errors)
        self.assertEqual(B.get("RandomizerBoxes.Moves"), model.moves)

    @settings(max_examples=examples(400))
    @given(legacy_value_expr(), inventory)
    def test_a_value_the_old_grammar_took_reads_the_same(self, text, inv):
        old = LegacyModel(inv).parse_value(text)
        if old is None:
            event("the old grammar refused it")
            return
        B.call("PickupsGlue.Reset", inv)
        self.assertEqual(B.call("RandomizerInventory.ParseValue", text), (True, [old]))

    @settings(max_examples=examples(600))
    @given(ri_stmt(), inventory, ori_at, mouse_at)
    def test_a_slot_write_matches_the_format(self, text, inv, at, mouse):
        if the_extra_items_counter(statement_slot(text)):
            event("masked: the extra items counter")
            return
        reset(inv, at=at, mouse=mouse)
        model = Model(inv, ori=at, mouse=mouse)
        model.apply(text)
        event("refused" if model.errors else "written")
        B.call("RandomizerInventory.Apply", text)
        self.assertEqual(snapshot(), model.inv)
        self.assertEqual(errors(), model.errors)
        self.assertEqual(B.get("RandomizerBoxes.Masks"), model.masks)

    @settings(max_examples=examples(400))
    @given(st.sampled_from([0, 8000, 9999, 20000, INT_MAX]), st.sampled_from("+-*/%"),
           st.one_of(st.sampled_from(EDGE_VALUES), st.integers(-9, 9), st.integers(INT_MIN, INT_MAX)),
           st.one_of(st.sampled_from(EDGE_VALUES), st.integers(-9, 9), st.integers(INT_MIN, INT_MAX)))
    def test_slot_arithmetic_wraps_and_refuses_division_by_zero(self, slot, op, was, value):
        B.call("PickupsGlue.Reset", {slot: was})
        model = Model({slot: was})
        text = "%d%s=%d" % (slot, op, value)
        model.apply(text)
        B.call("RandomizerInventory.Apply", text)
        self.assertEqual(snapshot(), model.inv)
        self.assertEqual(errors(), model.errors)

    @settings(max_examples=examples(400))
    @given(slot_message, inventory, boxes, box_offsets, ori_at, box_rotations, held_actions, mouse_at)
    def test_a_message_reads_the_slots_it_names(self, text, inv, bxs, moved, at, turned, held, mouse):
        reset(inv, bxs, moved, at, turned, held=held, mouse=mouse)
        model = Model(inv, bxs, moved, at, turned, held=held, mouse=mouse)
        self.assertEqual(B.call("RandomizerInventory.ResolveSlots", text), model.resolve(text))
        self.assertEqual(errors(), model.errors)
        self.assertEqual(len(B.get("Randomizer.Logs")), model.logs)

    @settings(max_examples=examples(300))
    @given(st.one_of(st.text(max_size=20), value_expr()), inventory, boxes, ori_at)
    def test_slot_expressions_never_throw(self, text, inv, bxs, at):
        reset(inv, bxs, at=at)
        for fn in ("ParseValue", "Apply", "ResolveSlots", "MoveBox", "SwitchBox"):
            self.assertEqual(outcome(B.call, "RandomizerInventory." + fn, text)[0], "ok", fn)


WIDEST = 2 ** 63 - 1


def rule_names(keys, code, id, count):
    """PickupNames.txt's order: exact id, narrowest range, *; then the narrower count; then the later key."""
    best = None
    for order, k in enumerate(keys):
        n = cs_int(id)
        hit = k["code"] == code and (k["kind"] == "any" or k["kind"] == "id" and k["id"] == id
                                     or k["kind"] == "range" and n is not None and k["lo"] <= n <= k["hi"])
        if "count" in k:
            hit = hit and count is not None and k["count"][0] <= count <= k["count"][1]
        if not hit:
            continue
        width = {"id": 0, "any": WIDEST}.get(k["kind"]) if k["kind"] != "range" else k["hi"] - k["lo"] + 1
        rank = (width, k["count"][1] - k["count"][0] if "count" in k else WIDEST, -order)
        if best is None or rank < best[0]:
            best = (rank, k["names"])
    return best and best[1]


class PickupNameFile(Quiet):

    @settings(max_examples=examples(300))
    @given(name_rules(), st.lists(name_query, min_size=1, max_size=6))
    def test_the_most_specific_rule_names_a_pickup(self, rules, queries):
        lines, keys = rules
        self.assertEqual(len(B.call("PickupsGlue.NameProblems", lines)), sum(l in BROKEN_RULES for l in lines))
        parsed = B.keep("PickupNameRules.Parse", lines, [])
        self.assertEqual(parsed.get("Count"), len(keys))
        for code, id, count in queries:
            self.assertEqual(parsed.call("For", code, id, count), rule_names(keys, code, id, count), (code, id, count))

    @settings(max_examples=examples(300))
    @given(st.lists(st.one_of(st.text(st.sampled_from("SKRB|*=-:,\\ 05/"), max_size=14), st.text(max_size=10)),
                    max_size=5), any_code, any_id, st.one_of(st.none(), st.integers(INT_MIN, INT_MAX)))
    def test_reading_a_names_file_never_throws(self, lines, code, id, count):
        self.assertEqual(outcome(B.call, "PickupsGlue.NameProblems", lines)[0], "ok")
        self.assertEqual(outcome(B.keep("PickupNameRules.Parse", lines, []).call, "For", code, id, count)[0], "ok")


def released_names_files():
    """What each wording of the instructions looked like as a new PickupNames.txt; a release that rewords them adds one."""
    folder = os.path.join(HERE, "pickup_names")
    out = {}
    for name in sorted(os.listdir(folder)):
        with open(os.path.join(folder, name), encoding="utf-8") as f:
            out[name[:-len(".txt")]] = f.read()
    return out


RELEASED = released_names_files()
# lines a player might write: rules, notes, blanks, an example with its // off or reworded
player_line = st.one_of(
    st.sampled_from(["", "  ", "EX|1: Thanks, Torin", "// EX|1: Thanks, Bob", "SK|*:<style fontscale=1.5>{name}</>", "// my notes",
                     "no colon here", " EV|3 : a | b", "// =====", "EN|527,-43: d\N{LATIN SMALL LETTER O WITH DIAERESIS}\N{LATIN SMALL LETTER O WITH DIAERESIS}r"]),
    st.text(st.characters(exclude_characters="\r\n\N{REPLACEMENT CHARACTER}", exclude_categories=("Cs", "Zl", "Zp", "Cc")), max_size=12))


class PickupNamesInstructions(Quiet):
    def setUp(self):
        super().setUp()
        folder = tempfile.TemporaryDirectory()
        self.addCleanup(folder.cleanup)
        self.path = os.path.join(folder.name, "PickupNames.txt")
        B.set("RandomizerCustomNames.PickupNamesFile", self.path)
        self.divider = B.get("PickupNameRules.Divider")
        self.new = self.load(None).decode("utf-8")
        self.instructions = self.new.split(self.divider + "\n\n")[1]
        self.ours = {l for t in [self.instructions, *RELEASED.values()] for l in t.split("\n") if l}

    def load(self, data):
        """The file's bytes once the game has read it; None starts without one."""
        if os.path.exists(self.path):
            os.remove(self.path)
        if data is not None:
            with open(self.path, "wb") as f:
                f.write(data)
        B.call("RandomizerCustomNames.ParsePickupNames")
        with open(self.path, "rb") as f:
            return f.read()

    def players(self, text):
        return [l for l in text.split("\n") if l.strip() and l.rstrip() not in self.ours and l != self.divider]

    def test_a_released_file_nobody_edited_becomes_a_new_one(self):
        self.assertIn("4.9.12", RELEASED)
        for version, text in RELEASED.items():
            self.assertEqual(self.load(text.encode()).decode(), self.new, version)
            crlf = self.load(text.replace("\n", "\r\n").encode()).decode()
            self.assertEqual(crlf, self.new.replace("\n", "\r\n"), version)

    def test_examples_edited_in_place_move_above_the_line(self):
        text = RELEASED["4.9.12"].replace("// EX|1: Thanks, Torin", "EX|1: One Entire Experience")
        text = text.replace("// MS|1=5: A", "MS|1=5: A").replace("// EV|3: {name} |", "// EV|3: windy |")
        above, below = self.load(text.encode()).decode().split(self.divider + "\n\n")
        self.assertEqual(self.players(above)[1:], ["EX|1: One Entire Experience", "// EV|3: windy | #It Fucken Wimdy#",
                                                   "MS|1=5: A suspicious number of mapstones"])
        self.assertEqual(below, self.instructions)

    @settings(max_examples=examples(300))
    @given(st.data())
    def test_everything_a_player_wrote_stays_in_order(self, data):
        lines = data.draw(st.sampled_from([self.new, *RELEASED.values()])).split("\n")
        for _ in range(data.draw(st.integers(0, 6))):
            at = data.draw(st.integers(0, len(lines) - 1))
            change = data.draw(st.sampled_from(["add", "add", "uncomment", "reword", "delete"]))
            if change == "add":
                lines[at:at] = data.draw(st.lists(player_line, min_size=1, max_size=4))
            elif lines[at] == self.divider:
                continue
            elif change == "uncomment":
                lines[at] = re.sub("^// ?", "", lines[at])
            elif change == "reword":
                lines[at] += data.draw(player_line)
            else:
                del lines[at:at + data.draw(st.integers(1, 10))]
        text = "\n".join(lines)
        newline = data.draw(st.sampled_from(["\n", "\r\n"]))
        after = self.load(text.replace("\n", newline).encode("utf-8"))
        got = after.decode("utf-8").replace("\r\n", "\n")
        event("refreshed" if self.divider in got else "left alone")
        intro = [] if self.divider in lines else self.players(self.new)
        if any(l in self.ours for l in lines):
            above, below = got.split(self.divider + "\n\n", 1)
            self.assertEqual(below, self.instructions)
            # above a divider nothing is touched, whoever wrote it
            top = lines[:lines.index(self.divider)] if self.divider in lines else []
            want = [l for l in top if l.strip()] + self.players("\n".join(lines[len(top):]))
            self.assertEqual([l for l in above.split("\n") if l.strip()], intro + want)
        else:
            self.assertEqual(got, text)
        rules = [l for l in lines if l.strip() and not l.strip().startswith("//")]
        self.assertEqual([l for l in got.split("\n") if l.strip() and not l.strip().startswith("//")], rules)
        self.assertEqual(self.load(after), after, "a second launch changes nothing")

    def test_a_file_without_instructions_is_left_alone(self):
        for text in ("", "SK|0: Bonk\n", "// just my notes\r\n\r\nSK|0: Bonk", self.divider + "\nSK|0: Bonk\n"):
            self.assertEqual(self.load(text.encode()), text.encode())

    def test_other_encodings_lose_nothing(self):
        text = RELEASED["4.9.12"] + "SK|0: Bönk\n"
        want = self.new.replace("\n\n" + self.divider, "\n\nSK|0: Bönk\n\n" + self.divider)
        for encoding in ("utf-8", "utf-8-sig", "utf-16"):
            self.assertEqual(self.load(text.encode(encoding)).decode(encoding), want, encoding)
        self.assertEqual(self.load(text.encode("cp1252")), text.encode("cp1252"))

    def test_a_file_that_cant_be_written_is_still_read(self):
        text = RELEASED["4.9.12"].replace("// EX|1:", "EX|1:").encode()
        with open(self.path, "wb") as f:
            f.write(text)
        os.chmod(self.path, stat.S_IREAD)
        self.addCleanup(lambda: os.path.exists(self.path) and os.chmod(self.path, stat.S_IWRITE))
        B.call("RandomizerCustomNames.ParsePickupNames")
        with open(self.path, "rb") as f:
            self.assertEqual(f.read(), text)
        self.assertEqual(os.listdir(os.path.dirname(self.path)), ["PickupNames.txt"])
        B.call("PickupsGlue.UseNames", True)
        self.addCleanup(B.call, "PickupsGlue.UseNames", False)
        self.assertEqual(B.call("RandomizerCustomNames.Rename", "EX", "1", 0, "1 Experience"), "Thanks, Torin")


class Cultures(Quiet):
    """Mono's culture tables are not .NET's: a difference here is confirmed in game before it counts."""

    def tearDown(self):
        B.culture("")
        super().tearDown()

    def results(self, code, id, multi, expr, inv):
        B.call("PickupsGlue.Reset", inv)
        out = [outcome(name, code, id), outcome(B.call, "PickupsGlue.Construct", code, id),
               outcome(B.call, "PickupsGlue.Decompose", "MU", multi), outcome(B.call, "PickupsGlue.Repack", "MU", multi),
               outcome(B.call, "RandomizerItems.Inner", "2,7,%s,%s" % (code, id), 2),
               outcome(B.call, "RandomizerInventory.ParseValue", expr),
               outcome(B.call, "RandomizerInventory.ResolveSlots", "{8000} {-1} " + expr)]
        B.call("RandomizerInventory.Apply", "8000+=" + expr)
        return out + [snapshot()]

    @settings(max_examples=examples(100))
    @given(st.one_of(emitted().map(lambda e: e[:2]), real_pickup,
                     st.tuples(any_code, st.one_of(st.sampled_from(["-1", "-15", "+3", " 7"]), any_id))),
           st.one_of(raw_multi, st.lists(real_pickup, max_size=3).map(compose_multi_value)), value_expr(), inventory)
    def test_pickups_read_the_same_in_every_culture(self, ci, multi, expr, inv):
        code, id = ci
        if names_the_lowest_int(code, id):
            event("masked: an id that reads as the lowest int")
            return
        B.culture("")
        want = self.results(code, id, multi, expr, inv)
        for culture in CULTURES:
            B.culture(culture)
            self.assertEqual(self.results(code, id, multi, expr, inv), want, culture)
