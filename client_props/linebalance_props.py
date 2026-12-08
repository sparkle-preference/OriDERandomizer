"""Line balancing: the fewest lines that fit, then the least sum of squared widths less preferred-break bonuses."""
import unittest
from itertools import product

from hypothesis import given, settings

from client_props.base import examples
from client_props.cs_bridge import slice_bridge
from client_props.strategies.linebalance import runs

GIVE = 0.4
B = None


def setUpModule():
    global B
    B = slice_bridge("linebalance", ["randomizer/RandomizerLineBalance.cs"])


def score(starts, ends, room, preferred, breaks):
    """(lines, cost) of a split, None when a line is empty or wider than room."""
    bonus = GIVE * room * GIVE * room / 2
    cost, first = 0.0, 0
    for k, last in enumerate(list(breaks) + [len(starts) - 1]):
        if last < first or ends[last] - starts[first] > room:
            return None
        cost += (ends[last] - starts[first]) ** 2
        if k < len(breaks) and preferred and preferred[last]:
            cost -= bonus
        first = last + 1
    return len(breaks) + 1, cost


def best(starts, ends, room, preferred):
    found = None
    for cuts in product((False, True), repeat=max(len(starts) - 1, 0)):
        s = score(starts, ends, room, preferred, [i for i, cut in enumerate(cuts) if cut])
        if s and (found is None or s < found):
            found = s
    return found


class Breaks(unittest.TestCase):
    @settings(max_examples=examples(500))
    @given(runs())
    def test_fewest_lines_then_least_cost(self, run):
        starts, ends, room, preferred = run
        got = B.call("RandomizerLineBalance.Breaks", starts, ends, room, preferred)
        want = best(starts, ends, room, preferred) if starts else None
        if want is None or want[0] == 1:
            self.assertIsNone(got)
            return
        mine = score(starts, ends, room, preferred, got)
        self.assertIsNotNone(mine, "a line is empty or wider than room: %r" % (got,))
        self.assertEqual(mine[0], want[0])
        self.assertAlmostEqual(mine[1], want[1], delta=1e-6)


if __name__ == "__main__":
    unittest.main()
