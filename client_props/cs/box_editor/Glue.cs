// Edits a practice segment's boxes through the in-game editor's own undo, without its window, mouse or world.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;

// the open segment, and nothing that needs the game
public static class PracticeController {
    public enum Phase { None, Editing }

    public static Phase Current;

    public static bool Active { get { return File != null; } }

    public static BfrpFile File;

    public static PracticeSegment Segment;

    public const int Held = 1651, FirstStat = 10001, LastStat = 10999;

    public static int Get(int id) { return 0; }

    public static void Freeze() { }

    public static void Resume() { }

    public static void Retry() { }

    public static bool MakeEditable() { return true; }

    // the game's ends in RandomizerBoxes.Use, which tells the editor
    public static void Reparse() {
        Segment = PracticeSegment.Parse(File, File.Variant);
        PracticeEditor.ForgetUndoIfRequired();
    }
}

static class BoxEditorGlue {
    const BindingFlags Private = BindingFlags.Static | BindingFlags.NonPublic;

    static object Call(string method, params object[] args) {
        return typeof(PracticeEditor).GetMethod(method, Private).Invoke(null, args);
    }

    // the game just launched: nothing to undo
    public static void Launch() {
        var state = typeof(PracticeEditor).GetField("undoState", Private);
        state.SetValue(null, Activator.CreateInstance(state.FieldType, true));
        Randomizer.Clear();
    }

    // opens the editor on the segment of this name, holding these box lines
    public static void Open(string name, List<string> lines) {
        var file = BfrpFile.Create(name + ".bfrp", JsonValue.Parse("{}"), new byte[1]);
        file.SetPlacementLines("", lines);
        PracticeController.File = file;
        PracticeEditor.Seed = false;
        PracticeEditor.Active = true;
        PracticeEditor.ForgetUndoIfRequired();
    }

    static List<RandomizerBox> Boxes() { return PracticeController.File.Boxes(""); }

    public static List<string> Lines() { return Boxes().Select(b => b.Line).ToList(); }

    // box n becomes line, by an edit in the game
    public static void Edit(int n, string line) {
        var boxes = Boxes();
        Call("Remember", "", n, boxes[n].Line, line);
        boxes[n] = RandomizerBox.Parse(line);
        Call("Put", "", boxes);
    }

    // a new box, drawn in the game
    public static void Draw(string line) {
        var boxes = Boxes();
        Call("Remember", "", boxes.Count, null, line);
        boxes.Add(RandomizerBox.Parse(line));
        Call("Put", "", boxes);
    }

    // box n becomes line, by a save from the browser page
    public static void EditOnPage(int n, string line) {
        var boxes = Boxes();
        boxes[n] = RandomizerBox.Parse(line);
        PracticeController.File.SetBoxes("", boxes);
        PracticeController.Reparse();
    }

    // the page renames the open segment's folder
    public static void Rename(string name) { PracticeController.File.MovedTo(name); }

    public static void Undo() { Call("Undo"); }

    public static void Redo() { Call("Redo"); }
}
