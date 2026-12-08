"""Word runs for RandomizerLineBalance, edges on a 1/64 grid so the client's float32 math is exact."""
from hypothesis import strategies as st

GRID = 64


@st.composite
def runs(draw, max_words=10):
    n = draw(st.integers(0, max_words))
    x = draw(st.integers(0, 2 * GRID)) / GRID
    starts, ends = [], []
    for _ in range(n):
        starts.append(x)
        x += draw(st.integers(1, 4 * GRID)) / GRID
        ends.append(x)
        x += draw(st.integers(1, GRID)) / GRID
    room = draw(st.integers(GRID, 20 * GRID)) / GRID
    gaps = max(n - 1, 0)
    preferred = draw(st.none() | st.lists(st.booleans(), min_size=gaps, max_size=gaps))
    return starts, ends, room, preferred
