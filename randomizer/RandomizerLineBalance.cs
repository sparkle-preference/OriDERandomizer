// Where to break a run of words: the fewest lines that fit, as even as those lines can be.
public static class RandomizerLineBalance {
    // a preferred break may leave two lines this share of room apart
    private const double PreferredGive = 0.4;

    // starts and ends are each word's edges on one unbroken line; preferred[k] marks a good break after
    // word k. Returns the word each line but the last ends on; null when one line fits or a word can't.
    public static int[] Breaks(float[] starts, float[] ends, float room, bool[] preferred) {
        var n = starts.Length;
        var lines = 1;
        for (int i = 0, first = 0; i < n; i++) {
            if (ends[i] - starts[i] > room) {
                return null;
            }

            if (ends[i] - starts[first] > room) {
                lines++;
                first = i;
            }
        }

        if (lines == 1) {
            return null;
        }

        // unevenness d between two lines adds d * d / 2 to their squared widths
        var bonus = PreferredGive * room * PreferredGive * room / 2;
        // cost[k, i]: the least sum of squared line widths, less bonuses, setting words 0..i in k + 1 lines
        var cost = new double[lines, n];
        var start = new int[lines, n];
        for (var k = 0; k < lines; k++) {
            for (var i = 0; i < n; i++) {
                cost[k, i] = double.PositiveInfinity;
            }
        }

        for (var i = 0; i < n && ends[i] - starts[0] <= room; i++) {
            cost[0, i] = Square(ends[i] - starts[0]);
        }

        for (var k = 1; k < lines; k++) {
            for (var i = k; i < n; i++) {
                for (var j = i; j >= k && ends[i] - starts[j] <= room; j--) {
                    var c = cost[k - 1, j - 1] + Square(ends[i] - starts[j]);
                    if (preferred != null && preferred[j - 1]) {
                        c -= bonus;
                    }

                    if (c < cost[k, i]) {
                        cost[k, i] = c;
                        start[k, i] = j;
                    }
                }
            }
        }

        var breaks = new int[lines - 1];
        for (int k = lines - 1, last = n - 1; k > 0; k--) {
            last = start[k, last] - 1;
            breaks[k - 1] = last;
        }

        return breaks;
    }

    private static double Square(float width) {
        return (double)width * width;
    }
}
