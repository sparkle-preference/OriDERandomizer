using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

// The loaded seed file's boxes, edited in place: a box's number is its place among the file's box
// lines, so an edited box keeps its line, a new one is appended and a deleted one leaves a tombstone.
public class SeedBoxes {
    // the seed the box editor or its page last opened; a seed reload drops it
    public static SeedBoxes Current;

    public readonly string Path;

    public List<RandomizerBox> Boxes = new List<RandomizerBox>();

    public bool Dirty;

    // bumps on every change, so the page can tell its copy is stale
    public int Revision;

    private List<string> lines = new List<string>();

    // the file as it was read, so a save can tell it changed underneath
    private string found = "";

    // the file line each box came from, in box order
    private List<int> at = new List<int>();

    private string eol = "\n";

    private bool endsWithEol;

    private bool backedUp;

    private SeedBoxes(string path) {
        Path = path;
    }

    public static SeedBoxes Load(string path) {
        var seed = new SeedBoxes(path);
        seed.Read();
        return seed;
    }

    // a seed with a sync flag is a netcode game's: its server would never hear about boxes drawn here
    public static bool Synced {
        get { return !string.IsNullOrEmpty(Randomizer.SyncId); }
    }

    private void Read() {
        var text = File.ReadAllText(Path);
        found = text;
        eol = text.Contains("\r\n") ? "\r\n" : "\n";
        endsWithEol = text.EndsWith("\n");
        lines = new List<string>(text.Replace("\r\n", "\n").Split('\n'));
        if (endsWithEol) {
            lines.RemoveAt(lines.Count - 1);
        }

        Boxes = new List<RandomizerBox>();
        at = new List<int>();
        // line 0 is the flags; a box line the game can't read has no number, as in Randomizer.initialize
        for (var i = 1; i < lines.Count; i++) {
            if (!RandomizerBox.IsLine(lines[i])) {
                continue;
            }

            try {
                Boxes.Add(RandomizerBox.Parse(lines[i]));
                at.Add(i);
            } catch (Exception) {
            }
        }

        Dirty = false;
    }

    public const string RollsPrefix = "//EnemyRolls=";

    private static bool IsRolls(string line) {
        return line.StartsWith(RollsPrefix, StringComparison.OrdinalIgnoreCase);
    }

    // the seed's //EnemyRolls= line, or null
    public string EnemyRolls {
        get { return lines.FirstOrDefault(IsRolls); }
    }

    // the paths the seed's own rolls shut
    private static bool IsShut(string line) {
        return line.StartsWith("//EnemyShut=", StringComparison.OrdinalIgnoreCase);
    }

    // rewritten in place, and the old rolls' shut paths go; a seed without the line gets none
    public void SetEnemyRolls(string line) {
        var i = lines.FindIndex(IsRolls);
        if (i >= 0 && lines[i] != line) {
            lines[i] = line;
            var shut = lines.FindIndex(IsShut);
            if (shut >= 0) {
                lines.RemoveAt(shut);
                Shift(shut, -1);
            }

            Dirty = true;
            Revision++;
        }
    }

    public const string MultsPrefix = "//EnemyMults=";

    private static bool IsMults(string line) {
        return line.StartsWith(MultsPrefix, StringComparison.OrdinalIgnoreCase);
    }

    // the seed's //EnemyMults= line, or null
    public string EnemyMults {
        get { return lines.FirstOrDefault(IsMults); }
    }

    // null drops the line; a seed without one gets it after its rolls line, and a seed without rolls gets none
    public void SetEnemyMults(string line) {
        var i = lines.FindIndex(IsMults);
        if (line == null) {
            if (i < 0) {
                return;
            }

            lines.RemoveAt(i);
            Shift(i, -1);
        } else if (i >= 0) {
            if (lines[i] == line) {
                return;
            }

            lines[i] = line;
        } else {
            var rolls = lines.FindIndex(IsRolls);
            if (rolls < 0) {
                return;
            }

            lines.Insert(rolls + 1, line);
            Shift(rolls + 1, 1);
        }

        Dirty = true;
        Revision++;
    }

    // box lines at or past a line that came or went move with it
    private void Shift(int from, int by) {
        for (var j = 0; j < at.Count; j++) {
            if (at[j] >= from) {
                at[j] += by;
            }
        }
    }

    public void SetBoxes(List<RandomizerBox> boxes) {
        Boxes = new List<RandomizerBox>(boxes);
        Dirty = true;
        Revision++;
    }

    // other lines stay byte for byte and a deleted box is written as the tombstone; the first save keeps a backup
    public void Save() {
        if (File.ReadAllText(Path) != found) {
            throw new IOException("the seed file changed on disk since it was read; Reload reads it again");
        }

        var output = new List<string>(lines);
        for (var i = 0; i < at.Count && i < Boxes.Count; i++) {
            output[at[i]] = RandomizerBox.Modern(Boxes[i].Line);
        }

        // an undone box that was already saved gives its line back
        for (var i = at.Count - 1; i >= Boxes.Count; i--) {
            output.RemoveAt(at[i]);
        }

        for (var i = at.Count; i < Boxes.Count; i++) {
            output.Add(RandomizerBox.Modern(Boxes[i].Line));
        }

        if (!backedUp) {
            var backup = Path + ".before-boxes";
            // one backup per seed: a later edit of it keeps the original, another seed replaces it
            if (!File.Exists(backup) || Unboxed(File.ReadAllText(backup)) != Unboxed(found)) {
                File.Copy(Path, backup, true);
            }

            backedUp = true;
        }

        var temp = Path + ".tmp";
        File.WriteAllText(temp, string.Join(eol, output.ToArray()) + (endsWithEol ? eol : ""));
        File.Replace(temp, Path, null);
        Read();
        Revision++;
    }

    // every line but the boxes and the enemy lines, the things saves here change: what tells one seed from another
    private static string Unboxed(string text) {
        return string.Join("\n", text.Replace("\r\n", "\n").Split('\n').Where(line => !RandomizerBox.IsLine(line) && !IsRolls(line) && !IsShut(line) && !IsMults(line)).ToArray());
    }

    // what is on disk replaces every unsaved edit
    public void Reload() {
        Read();
        Revision++;
    }

    // the edited list in force, unless a practice session has the floor
    public void Apply() {
        RandomizerBoxes.Seed.Clear();
        RandomizerBoxes.Seed.AddRange(Boxes);
        RandomizerBoxes.SeedLoaded();
    }

    // every box line in order, tombstones too, so pasting them keeps each box's number
    public string Text() {
        return string.Join("\n", Boxes.Select(box => box.Line).ToArray());
    }
}
