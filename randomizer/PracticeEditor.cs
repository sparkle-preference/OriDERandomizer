using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using Clipper2Lib;
using Game;
using JetBrains.Annotations;
using RandoExts;
using UnityEngine;
using HashCode = System.HashCode;

// The in-game box editor: boxes drawn with the mouse over the frozen world, kept as BX lines in a practice
// container's placements.bfr or, outside practice, the loaded seed. Create snapshots a save into a new container.
public static class PracticeEditor {
    private enum EditMode {
        [Description("Create Box (M/E)")] Create,
        [Description("Edit Boxes (E)")] Edit,
        [Description("Adjust Boxes (M)")] Adjust,
        [Description("Delete Boxes")] Delete,
    }

    private enum BoxShape {
        [Description("Rectangle (Ctrl+1)")] Rectangle,
        [Description("Convex (Ctrl+2)")] Convex,
        [Description("Polygon (Ctrl+3)")] Polygon,
    }

    private enum BoxType {
        [Description("None / Repeat Item (1)")] None,
        [Description("Item (Once) (2)")] Item,
        [Description("Solid (3)")] Solid,
        [Description("Kill (4)")] Kill,
        [Description("Unsafe (5)")] Unsafe,
        [Description("Goal (6)")] Goal,
    }

    private class UndoState {
        // all items in `_stack` up to and including `_index` have been (re)done
        private int _index = -1;

        private int _initialHash;

        private readonly List<UndoItem> _stack = new();

        [CanBeNull] private UndoItem _pendingAction;

        public bool CanUndo => _index >= 0;

        public bool CanRedo => _index < _stack.Count - 1;

        private int CurrentHash => _index < 0 ? _initialHash : _stack[_index].Hash;

        public void UpdateState() {
            var hash = ComputeHash();

            if (_pendingAction != null) {
                _pendingAction.Hash = hash;
                _index++;
                _stack.RemoveRange(_index, _stack.Count - _index);
                _stack.Add(_pendingAction);
                _pendingAction = null;
            } else if (hash == CurrentHash) {
                // do nothing in case the same state appears multiple times in history
            } else if (_stack.FindLastIndex(item => item.Hash == hash) is var idx and >= 0) {
                _index = idx;
            } else if (hash == _initialHash) {
                _index = -1;
            } else {
                _index = -1;
                _initialHash = hash;
                _stack.Clear();
            }

            var currentTargets = PracticeEditor.Targets;
            for (var i = _index; i >= 0; i--) {
                if (!currentTargets.Contains(_stack[i].Target)) {
                    _initialHash = _stack[i].Hash;
                    _stack.RemoveRange(0, i + 1);
                    _index -= i + 1;
                    break;
                }
            }

            for (var i = _index + 1; i < _stack.Count; i++) {
                if (!currentTargets.Contains(_stack[i].Target)) {
                    _stack.RemoveRange(i, _stack.Count - i);
                    break;
                }
            }
        }

        private void VerifyState() {
            var hash = ComputeHash();

            if (hash != CurrentHash) {
                Randomizer.LogError("BUG: Unexpected undo state");
                UpdateState();
            }
        }

        public void ClearPending() {
            if (_pendingAction != null) {
                Randomizer.LogError("BUG: A pending action was cleared");
                _pendingAction = null;
            }
        }

        public void PutPending(UndoItem item) {
            _pendingAction = item;
        }

        public bool Undo([CanBeNull] out string target, out int boxIndex, [CanBeNull] out string boxLine) {
            VerifyState();
            if (!CanUndo()) {
                target = null;
                boxIndex = 0;
                boxLine = null;
                return false;
            }

            var item = _stack[_index];
            target = item.Target;
            boxIndex = item.Index;
            boxLine = item.UndoLine;
            _index--;
            return true;
        }

        public bool Redo([CanBeNull] out string target, out int boxIndex, [CanBeNull] out string boxLine) {
            VerifyState();
            if (!CanRedo()) {
                target = null;
                boxIndex = 0;
                boxLine = null;
                return false;
            }

            _index++;
            var item = _stack[_index];
            target = item.Target;
            boxIndex = item.Index;
            boxLine = item.RedoLine;
            return true;
        }

        private static int ComputeHash() {
            var hash = 0;

            void Hash(object o) {
                hash = HashCode.Combine(hash, o);
            }

            Hash(Seed ? SeedBoxes.Current.Path : PracticeController.File.Path);
            var allTargets = Seed ? [] : PracticeController.File.Variants;
            allTargets.Add(null);

            foreach (var target in allTargets) {
                Hash(target);
                var boxes = BoxesOf(target);
                var last = boxes.FindLastIndex(b => !b.Deleted);
                for (var i = 0; i <= last; i++) {
                    Hash(boxes[i].Line);
                }
            }

            return hash;
        }
    }

    private class UndoItem {
        public int Hash;

        [CanBeNull] public readonly string Target;

        public readonly int Index;

        // null == new box
        [CanBeNull] public readonly string UndoLine;

        // null == deleted box
        [CanBeNull] public readonly string RedoLine;

        public UndoItem([CanBeNull] string target, int index, [CanBeNull] string undoLine, [CanBeNull] string redoLine) {
            Target = target;
            Index = index;
            UndoLine = undoLine;
            RedoLine = redoLine;
        }
    }

    public static bool Active;

    // editing the loaded seed's boxes rather than a practice segment's
    public static bool Seed;

    private static Rect guiWindowRect = new(10f, 10f, 500f, 300f);

    private static float guiScale = 1f;

    private static Rect guiButtonRect = new(10f, 10f, 90f, 25f);

    private static bool showWindow = true;

    private static EditMode mode = EditMode.Create;

    private static BoxShape boxShape;

    // the shape being drawn or dragged, in world units
    public static RandomizerBox? DraftObject;

    private static Vector2 dragFrom;

    private static bool dragging;

    private static List<RandomizerBox.PointLoop> points = [];

    private static BoxType boxType;

    // with a variant running its own list takes the boxes, unless Edit Variant? picks the shared one
    private static bool toVariant = true;

    // an adjust drag's box: its list, index and rect when grabbed, and the edges that move
    private static string editTarget;

    private static int editIndex = -1;

    private static RandomizerBox grabBox;

    private static Rect grabFrom;

    private static int grabEdges;

    // what the cursor was last over while moving, read again only once it moves or the boxes change
    private static Vector2 hoverAt;

    // the lists hover reads, and what they were read from: a reparse makes a new segment, a seed edit a new revision
    private static Dictionary<string, List<RandomizerBox>> hoverLists;

    private static object hoverSource;

    private static RandomizerBox hoverBox;

    private static int hoverEdges;

    // what the highlight shows, which outlives the hover while it fades out, and how strongly
    private static RandomizerBox lit;

    private static int litEdges;

    private static float glow;

    // when the fade in finished and the pulse began; negative while fading
    private static float fullAt = -1f;

    // the fade in and out, and the pulse between full and half after it
    private const float FadeSeconds = 0.5f;

    private const float PulseSeconds = 3f;

    // the hover's tint, and the resize preview's fill when its box is invisible
    private static readonly Color Tint = new Color(1f, 1f, 1f, 0.35f);

    private static readonly Color DraftFill = new Color32(255, 255, 153, 64);

    private const int Left = 1, Right = 2, Bottom = 4, Top = 8;

    private static UndoState undoState = new();

    // whether right click has moved Ori since the seed editor opened
    private static bool seedMoved;

    // the bind pressed with unsaved edits asks first; pressed again it drops them
    private static bool leaveArmed;

    private static bool doMotionBlur;

    private const float PanSpeed = 24f;

    // the thinnest side a drawn box or a resize leaves
    private const float MinSide = 0.5f;

    private static bool EditingShape => points.Count > 0;

    private static bool CanUndo() => undoState.CanUndo;

    private static bool CanRedo() => undoState.CanRedo;

    // the attempt freezes where it is and boxes are drawn over it
    public static void Begin() {
        if (!PracticeController.Active || PracticeController.File == null) {
            return;
        }

        var given = !PracticeController.File.IsFolder;
        if (!PracticeController.MakeEditable()) {
            return;
        }

        PracticeController.Current = PracticeController.Phase.Editing;
        PracticeController.Freeze();
        Seed = false;
        Open();
        // the server first, so the help can say where the page is
        PracticeServer.OpenOnce();
        if (given) {
            Say("Extracted to the folder " + PracticeFolder.NameOf(PracticeController.File.Path) + " for editing", 300);
        }
    }

    // The loaded seed's boxes, from the Edit Seed Boxes bind or the debug menu; the bind again leaves.
    public static void ToggleSeed() {
        if (Active && Seed) {
            if (SeedBoxes.Current != null && SeedBoxes.Current.Dirty && !leaveArmed) {
                leaveArmed = true;
                Say("Unsaved box edits: Save keeps them, " + RandomizerRebinding.EditSeedBoxes + " again throws them away", 360);
                return;
            }

            LeaveSeed();
            return;
        }

        BeginSeed();
    }

    public static void BeginSeed() {
        if (Active) {
            return;
        }

        if (PracticeController.Active) {
            Randomizer.printInfo("Seed boxes can't be edited during a practice session", 300);
            return;
        }

        if (Characters.Sein == null || GameController.Instance == null || GameController.Instance.GameInTitleScreen
                || GameController.Instance.IsLoadingGame) {
            return;
        }

        if (SeedBoxes.Synced) {
            Randomizer.printInfo("This seed is synced with the server, so its boxes can't be edited here.\n"
                + "Remove the Sync flag from the seed's first line if you want to do this.", 480);
            return;
        }

        try {
            SeedBoxes.Current = SeedBoxes.Load(Randomizer.SeedFilePath);
        } catch (Exception e) {
            Randomizer.LogError("seed boxes: could not read " + Randomizer.SeedFilePath + ": " + e.Message);
            Randomizer.printInfo("Could not read the seed file; see randomizer.log", 300);
            return;
        }

        Seed = true;
        seedMoved = false;
        PracticeController.Freeze();
        Open();
        SeedBoxes.Current.Apply();
    }

    private static void Open() {
        Active = true;
        showWindow = true;
        DiscardDraft();
        undoState.ClearPending();
        ForgetUndoIfRequired();
        leaveArmed = false;
        hoverLists = null;
        RandomizerBoxes.ShowLines(true);

        if (UberPostProcess.Instance != null) {
            doMotionBlur = UberPostProcess.Instance.DoMotionBlur;
            UberPostProcess.Instance.DoMotionBlur = false;
        }
    }

    // what is drawn over the world goes with the editor, whichever way it is left
    public static void Stop() {
        DropGrab();
        ClearDraftObject();
        Highlight.Hide();
        lit = null;
        Active = false;
        dragging = false;
        RandomizerBoxes.ShowLines(false);

        if (UberPostProcess.Instance != null) {
            UberPostProcess.Instance.DoMotionBlur = doMotionBlur;
        }
    }

    // the retry bind in the seed editor: back to the game, unsaved edits dropped
    public static void LeaveUnsaved() {
        if (!Active || !Seed) {
            return;
        }

        var dropped = SeedBoxes.Current != null && SeedBoxes.Current.Dirty;
        LeaveSeed();
        if (dropped) {
            Randomizer.printInfo("Unsaved box edits thrown away", 180);
        }
    }

    // back to the game, from wherever right click left Ori, the file's own boxes in force
    private static void LeaveSeed() {
        DropSeedEdits();

        Stop();
        Seed = false;
        PracticeController.Resume();
        Randomizer.clearMessage();
        // settles the camera and the scenes on Ori's new spot
        if (seedMoved && Characters.Sein != null) {
            Randomizer.WarpTo(Characters.Sein.Position, 0);
        }
    }

    // a seed file gone or locked must not keep the game frozen in the editor
    private static void DropSeedEdits() {
        if (SeedBoxes.Current == null || !SeedBoxes.Current.Dirty) {
            return;
        }

        try {
            SeedBoxes.Current.Reload();
            SeedBoxes.Current.Apply();
        } catch (Exception e) {
            Randomizer.LogError("seed boxes: could not reload: " + e.Message);
        }
    }

    // quitting to the title mid-edit: nothing is saved and the freeze must not ride along
    public static void OnReturnToTitle() {
        if (!Seed) {
            return;
        }

        DropSeedEdits();

        Stop();
        Seed = false;
        PracticeController.Resume();
    }

    // back to the run on what is on disk, saving first when asked; with nothing to end the run yet, stay
    public static void LeaveEditor(bool save) {
        if (!Active) {
            return;
        }

        if (save) {
            if (!Write()) {
                Say("The segment could not be saved; see randomizer.log", 300);
                return;
            }
        }

        if (Seed) {
            LeaveSeed();
            return;
        }

        if (!save && !Reload()) {
            Say("The segment could not be reloaded; see randomizer.log", 300);
            return;
        }

        if (PracticeController.Segment != null && !PracticeController.Segment.HasEnd) {
            Say((save ? "Saved." : "Reloaded.") + " (Can't run the segment, as it has no defined end: draw a goal box, or set some other end condition in the web helper.)", 600);
            return;
        }

        Stop();
        PracticeController.Retry();
    }

    // save what was drawn and keep editing
    public static void Save() {
        if (Active && Write()) {
            leaveArmed = false;
            Say(Seed ? "Boxes saved to " + Path.GetFileName(SeedBoxes.Current.Path) : "Segment saved", 180);
        }
    }

    private static bool Write() {
        if (CanConfirmPolygon()) {
            ConfirmPolygon();
        }

        try {
            if (Seed) {
                // with nothing unsaved the file is left alone
                if (SeedBoxes.Current.Dirty) {
                    SeedBoxes.Current.Save();
                }

                SeedBoxes.Current.Apply();
            } else {
                PracticeController.File.Save();
            }

            return true;
        } catch (Exception e) {
            Randomizer.LogError("practice: could not save the " + (Seed ? "seed's boxes" : "segment") + ": " + e.Message);
            return false;
        }
    }

    // what is on disk replaces everything drawn since the last save
    public static bool Reload() {
        if (!Active) {
            return false;
        }

        try {
            if (Seed) {
                SeedBoxes.Current.Reload();
                SeedBoxes.Current.Apply();
            } else {
                var fresh = BfrpFile.Load(PracticeController.File.Path);
                fresh.Variant = PracticeController.File.Variant;
                fresh.Edited = PracticeController.File.Edited;
                PracticeController.File = fresh;
                PracticeController.Reparse();
            }

            leaveArmed = false;
            Say(Seed ? "Boxes reloaded from the seed file" : "Segment reloaded from disk", 180);
            return true;
        } catch (Exception e) {
            Randomizer.LogError("practice: could not reload the " + (Seed ? "seed's boxes" : "segment") + ": " + e.Message);
            return false;
        }
    }

    private static bool menuWasOpen;

    public static void Update() {
        undoState.ClearPending();

        var underMenu = UI.MainMenuVisible || menuWasOpen;
        menuWasOpen = UI.MainMenuVisible;

        if (Active && showWindow && UI.SeinUI) {
            // The window opens over the map stone count and can be moved over the keystone count.
            // SeinUI enables them again every fixed update.
            if (UI.SeinUI.MapStoneUI) {
                UI.SeinUI.MapStoneUI.SetActive(false);
            }

            if (UI.SeinUI.KeystoneUI) {
                UI.SeinUI.KeystoneUI.SetActive(false);
            }
        }

        ClearDraftObject();
        Highlight.Hide();

        if (!Active || Characters.Sein == null || GameController.Instance == null || GameController.Instance.GameInTitleScreen) {
            return;
        }

        if (!Seed && PracticeController.Current != PracticeController.Phase.Editing) {
            return;
        }

        // Core.Input *must* be used from FixedUpdate, while Input *must* be used from Update,
        // otherwise edges (pressed/released this frame) don't always work.
        // Cursor position is an exception since it doesn't have an edge.
        var at = World(Core.Input.CursorPosition);

        if (!underMenu) {
            HandleKeys(at);
        }

        // Unfortunately OnGUI runs after Update, so we can't consume/block any events there
        var mousePos = Input.mousePosition;
        mousePos.y = Screen.height - mousePos.y;
        var guiRect = showWindow ? guiWindowRect : guiButtonRect;
        guiRect = new Rect(guiRect.min * guiScale, guiRect.size * guiScale);
        var overGui = guiRect.Contains(mousePos) || underMenu;

        // right click stands Ori where you are looking, which is how the scenes there load
        if (Input.GetMouseButtonDown(1) && !overGui) {
            Characters.Sein.Position = at;
            seedMoved = Seed;
        }

        if (Input.GetMouseButtonDown(0) && !overGui) {
            switch (mode) {
                case EditMode.Adjust:
                    Grab(at);
                    break;
                case EditMode.Create when boxShape == BoxShape.Rectangle:
                    dragFrom = at;
                    dragging = true;
                    break;
                case EditMode.Edit when editIndex < 0:
                    EditBox(at);
                    break;
                case EditMode.Create:
                case EditMode.Edit:
                    if (points.Count == 0) {
                        points.Add([]);
                    }

                    points[^1].Add(at);
                    dragging = true;
                    break;
                case EditMode.Delete:
                    DeleteUnderCursor();
                    break;
            }
        }

        if (mode == EditMode.Adjust && editIndex >= 0) {
            Adjust(at);
            return;
        }

        if (mode == EditMode.Adjust && !overGui) {
            Hover(at, true, true);
        } else if (mode == EditMode.Delete && !overGui) {
            Hover(at, false, true);
        } else if (mode == EditMode.Edit && !overGui && editIndex < 0) {
            Hover(at, false, false);
        } else {
            lit = null;
        }

        if (boxShape != BoxShape.Rectangle) {
            SetDraftObject(RenderShape(true));
        }

        if (!dragging) {
            return;
        }

        if (points.Count > 0) {
            points[^1][^1] = at;
        }

        // a press that barely moved is a click, not a box
        var moved = false;
        if (boxShape == BoxShape.Rectangle) {
            moved = Mathf.Max(Mathf.Abs(at.x - dragFrom.x), Mathf.Abs(at.y - dragFrom.y)) >= Least();
            var drawn = Drawn(dragFrom, at);
            if (moved) {
                SetDraftObject(RenderRect(drawn));
            }
        }

        if (Input.GetMouseButton(0)) {
            return;
        }

        dragging = false;
        if (boxShape == BoxShape.Rectangle) {
            if (moved) {
                CommitDraftObject();
            }

            ClearDraftObject();
        }
    }

    private static void HandleKeys(Vector2 at) {
        var shift = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
        if (Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl)) {
            if (Input.GetKeyDown(KeyCode.Return)) {
                LeaveEditor(false);
            }

            if (!EditingShape) {
                if (Input.GetKeyDown(KeyCode.C)) {
                    CopyLines();
                }

                HandleBoxShapeKeys();
            }
        } else {
            if (Input.GetKeyDown(KeyCode.Return)) {
                LeaveEditor(true);
            }

            if (Input.GetKeyDown(KeyCode.Z)) {
                if (CanUndoLastPoint()) {
                    UndoLastPoint();
                } else if (!EditingShape) {
                    if (shift) {
                        Redo();
                    } else {
                        Undo();
                    }
                }
            }

            if (Input.GetKeyDown(KeyCode.L) && boxShape == BoxShape.Polygon && CanConfirmLoop()) {
                dragging = false;
                points.Add([]);
                if (shift) {
                    points[^1].Subtract = true;
                }
            }

            if (Input.GetKeyDown(KeyCode.C) && CanConfirmPolygon()) {
                ConfirmPolygon();
            }

            if (Input.GetKeyDown(KeyCode.X)) {
                if (EditingShape || editIndex >= 0) {
                    DiscardDraft();
                } else if (!EditingShape) {
                    DeleteUnderCursor();
                }
            }

            if (!EditingShape) {
                if (Input.GetKeyDown(KeyCode.M)) {
                    mode = mode == EditMode.Adjust ? EditMode.Create : EditMode.Adjust;
                    DiscardDraft();
                }

                if (Input.GetKeyDown(KeyCode.E)) {
                    mode = mode == EditMode.Edit ? EditMode.Create : EditMode.Edit;
                    DiscardDraft();
                }

                if (mode == EditMode.Adjust && Input.GetKeyDown(KeyCode.F)) {
                    FlipBox(at, shift);
                }

                HandleBoxTypeKeys();
            }

            HandlePan();
        }
    }

    private static void HandleBoxShapeKeys() {
        var typeKeys = new[] {
            (KeyCode.Alpha1, BoxShape.Rectangle),
            (KeyCode.Alpha2, BoxShape.Convex),
            (KeyCode.Alpha3, BoxShape.Polygon),
        };

        foreach (var (key, shape) in typeKeys) {
            if (Input.GetKeyDown(key) && IsBoxShapeValid(shape, out _)) {
                mode = EditMode.Create;
                boxShape = shape;
                DiscardDraft();
            }
        }
    }

    private static void HandleBoxTypeKeys() {
        var typeKeys = new[] {
            (KeyCode.Alpha1, BoxType.None),
            (KeyCode.Alpha2, BoxType.Item),
            (KeyCode.Alpha3, BoxType.Solid),
            (KeyCode.Alpha4, BoxType.Kill),
            (KeyCode.Alpha5, BoxType.Unsafe),
            (KeyCode.Alpha6, BoxType.Goal),
        };

        foreach (var (key, type) in typeKeys) {
            if (Input.GetKeyDown(key)) {
                mode = EditMode.Create;
                boxType = type;
                FixBoxShapeType(out _);
            }
        }
    }

    private static void SetDraftObject([CanBeNull] string shape) {
        DraftObject?.DeInit();

        if (shape == null) {
            return;
        }

        DraftObject = CreateBox(shape, "renderDepth=-99", "ffff99", "");
        DraftObject!.Init(-1);
    }

    private static void ClearDraftObject() {
        DraftObject?.DeInit();
        DraftObject = null;
    }

    public static void OnGUI() {
        if (!Active || Characters.Sein == null || GameController.Instance == null || GameController.Instance.GameInTitleScreen || UI.MainMenuVisible) {
            return;
        }

        var oldMatrix = GUI.matrix;
        guiScale = Screen.height / 1080f;
        GUI.matrix = Matrix4x4.Scale(new Vector3(guiScale, guiScale, guiScale));
        if (showWindow) {
            guiWindowRect = GUILayout.Window(491819877, guiWindowRect, EditWindow, "Edit Boxes");
        } else {
            showWindow = GUI.Button(guiButtonRect, "Show Menu");
        }

        GUI.matrix = oldMatrix;
    }

    private static void EditWindow(int windowId) {
        showWindow = !GUILayout.Button("Minimize");

        MenuRow();
        GUILayout.Label("WASD to move camera. Right click to teleport Ori (and load world around).");
        GUILayout.Label("");

        if (!Seed && HasVariant) {
            GUILayout.BeginHorizontal();
            GUILayout.Label("Edit Variant?");
            EnumButton(ref toVariant, false, "Shared");
            EnumButton(ref toVariant, true, $"Variant {VariantLabel()}");
            GUILayout.EndHorizontal();
        }

        if (!EditingShape) {
            if (EnumButtonRow(ref mode, [EditMode.Create, EditMode.Adjust, EditMode.Edit, EditMode.Delete])) {
                DiscardDraft();
            }

            switch (mode) {
                case EditMode.Create:
                    BoxCreateGui();
                    break;
                case EditMode.Adjust:
                    GUILayout.Label("Move & Resize boxes by clicking & dragging them or their edges.");
                    GUILayout.Label("While hovering over a box:");
                    GUILayout.Label("(F) to flip it horizontally.");
                    GUILayout.Label("(Shift+F) to flip it vertically.");
                    break;
                case EditMode.Edit:
                    GUILayout.Label("Modify existing boxes by clicking on them.");
                    break;
                case EditMode.Delete:
                    GUILayout.Label("Delete boxes by clicking on them.");
                    GUILayout.Label("Pressing X while in any (other) mode also deletes boxes.");
                    break;
                default:
                    Randomizer.log($"PracticeEditor.mode has invalid value {mode}");
                    break;
            }
        }

        if (mode == EditMode.Create || mode == EditMode.Edit && editIndex >= 0) {
            var helpLabel = boxShape switch {
                BoxShape.Rectangle => "Click & Drag to draw a box.",
                BoxShape.Convex => "The polygon will grow to include all points clicked on.",
                BoxShape.Polygon => (EditingShape || boxType != BoxType.None ? null : "CANNOT have an item.\n")
                    + "Each loop produces a polygon connecting all points clicked on.\nThe final box is the union of all loops.",
                _ => throw new ArgumentOutOfRangeException(),
            };
            var prefix = EditingShape ? "Draw shape: " : null;
            GUILayout.Label(prefix + helpLabel);
        }

        if (EditingShape) {
            GUILayout.BeginHorizontal();
            GUI.enabled = points.Count > 0;
            if (GUILayout.Button("Discard (X)")) {
                DiscardDraft();
            }

            GUI.enabled = CanUndoLastPoint();
            if (GUILayout.Button("Undo Last Point (Z)")) {
                UndoLastPoint();
            }

            GUI.enabled = CanConfirmLoop();
            if (boxShape == BoxShape.Polygon && GUILayout.Button("Add Loop (L)")) {
                dragging = false;
                points.Add([]);
            }

            if (boxShape == BoxShape.Polygon && GUILayout.Button("Subtract Loop (Shift+L)")) {
                dragging = false;
                points.Add([]);
                points[^1].Subtract = true;
            }

            GUI.enabled = CanConfirmPolygon();
            if (GUILayout.Button("Confirm (C)")) {
                ConfirmPolygon();
            }

            GUILayout.EndHorizontal();
            if (!GUI.enabled) {
                GUILayout.Label("Box must contain at least 3 points.");
            }

            GUI.enabled = true;
        }

        GUI.DragWindow();
    }

    private static void MenuRow() {
        GUILayout.BeginHorizontal();
        if (GUILayout.Button("Save")) {
            DiscardDraft();
            Save();
        }

        var buttonText = Seed ? "Save & Continue (Enter)" : "Save & Retry (Enter)";
        if (GUILayout.Button(buttonText)) {
            LeaveEditor(true);
        }

        if (GUILayout.Button("Reload")) {
            DiscardDraft();
            Reload();
        }

        buttonText = Seed ? "Reload & Continue (Ctrl+Enter)" : "Reload & Retry (Ctrl+Enter)";
        if (GUILayout.Button(buttonText)) {
            LeaveEditor(false);
        }

        GUILayout.EndHorizontal();

        if (!EditingShape) {
            GUILayout.BeginHorizontal();
            GUI.enabled = CanUndo();
            if (GUILayout.Button("Undo (Z)")) {
                Undo();
            }

            GUI.enabled = CanRedo();
            if (GUILayout.Button("Redo (Shift+Z)")) {
                Redo();
            }

            GUI.enabled = true;
            if (GUILayout.Button("Copy Lines (Ctrl+C)")) {
                CopyLines();
            }

            if (GUILayout.Button("Open in Browser")) {
                PracticeServer.Open();
            }

            GUILayout.EndHorizontal();
        }
    }

    private static void BoxCreateGui() {
        GUILayout.Label("Box Type");
        BoxType[] boxTypes = [BoxType.None, BoxType.Item, BoxType.Solid, BoxType.Kill, BoxType.Unsafe];
        if (!Seed) {
            boxTypes = [.. boxTypes, BoxType.Goal];
        }

        EnumButtonRow(ref boxType, boxTypes);
        FixBoxShapeType(out var availableShapes);

        GUILayout.Label("Box Shape");
        if (EnumButtonRow(ref boxShape, availableShapes)) {
            DiscardDraft();
        }
    }

    private static bool IsBoxShapeValid(BoxShape shape, out BoxShape[] availableShapes) {
        availableShapes = boxType switch {
            BoxType.None or BoxType.Solid => [BoxShape.Rectangle, BoxShape.Convex, BoxShape.Polygon],
            BoxType.Item or BoxType.Kill => [BoxShape.Rectangle, BoxShape.Convex],
            BoxType.Unsafe or BoxType.Goal => [BoxShape.Rectangle],
            _ => throw new ArgumentOutOfRangeException(),
        };

        return availableShapes.Contains(shape);
    }

    private static void FixBoxShapeType(out BoxShape[] availableShapes) {
        if (!IsBoxShapeValid(boxShape, out availableShapes)) {
            DiscardDraft();
            boxShape = availableShapes[0];
        }
    }

    private static bool CanUndoLastPoint() {
        return points.Count > 0 && points[^1].Count > 0;
    }

    private static void UndoLastPoint() {
        if (!CanUndoLastPoint()) {
            return;
        }

        points[^1].RemoveAt(points[^1].Count - 1);
        if (points.Count == 1 && points[0].Count == 0) {
            DiscardDraft();
        }
    }

    private static bool CanConfirmPolygon() {
        if (!CanConfirmLoop()) {
            return false;
        }

        if (boxShape != BoxShape.Polygon) {
            return true;
        }

        // Subtraction can cause an empty shape, even with multiple `points`
        RandomizerBoxGeometry.ProcessShape(RandomizerBox.BoxShapeType.Polygon, points, Vector2.zero, out var outerPaths, out _);
        return outerPaths.Count > 0;
    }

    private static bool CanConfirmLoop() {
        return points.Count > 0 && points[^1].Count >= 3;
    }

    private static void ConfirmPolygon() {
        SetDraftObject(RenderShape(false));
        if (mode == EditMode.Edit) {
            CommitShapeEdit(_ => MapShape(DraftObject!.SimplifiedShape, p => p));
            Conceal(null);
        } else {
            CommitDraftObject();
        }

        points.Clear();
    }

    private static bool EnumButton<T>(ref T currentValue, T buttonValue) where T : Enum =>
        EnumButton(ref currentValue, buttonValue, buttonValue.Desc());

    private static bool EnumButton<T>(ref T currentValue, T buttonValue, string label) where T : IComparable {
        var guiEnabled = GUI.enabled;
        GUI.enabled &= currentValue.CompareTo(buttonValue) != 0;

        var clicked = GUILayout.Button(label);
        if (clicked) {
            currentValue = buttonValue;
        }

        GUI.enabled = guiEnabled;
        return clicked;
    }

    private static bool EnumButtonRow<T>(ref T currentValue, T[] buttonValues) where T : Enum {
        GUILayout.BeginHorizontal();
        var changed = false;
        foreach (var value in buttonValues) {
            changed |= EnumButton(ref currentValue, value);
        }

        GUILayout.EndHorizontal();
        return changed;
    }

    private static bool HasVariant {
        get { return !Seed && PracticeController.File != null && !string.IsNullOrEmpty(PracticeController.File.Variant); }
    }

    private static bool TargetVariant {
        get { return toVariant && HasVariant; }
    }

    // the list a new box joins
    private static string Target {
        get { return TargetVariant ? PracticeController.File.Variant : ""; }
    }

    // the lists the cursor finds boxes in, the variant's first
    private static string[] Targets {
        get { return HasVariant ? new[] { PracticeController.File.Variant, "" } : new[] { "" }; }
    }

    // a segment's shared list or a variant's, or the seed's own
    private static List<RandomizerBox> BoxesOf(string target) {
        return Seed ? new List<RandomizerBox>(SeedBoxes.Current.Boxes) : PracticeController.File.Boxes(target);
    }

    private static void Put(string target, List<RandomizerBox> boxes) {
        leaveArmed = false;
        if (Seed) {
            SeedBoxes.Current.SetBoxes(boxes);
            SeedBoxes.Current.Apply();
        } else {
            PracticeController.File.SetBoxes(target, boxes);
            PracticeController.Reparse();
        }
    }

    private static void Say(string text, int frames) {
        Randomizer.clearMessage();
        Randomizer.printInfo(text, frames);
    }

    // the running variant's name, or its id, cut to fit its button
    private static string VariantLabel() {
        var id = PracticeController.File.Variant;
        var name = PracticeController.File.VariantSegment(id)["name"];
        var label = name.IsString && name.Str.Trim().Length > 0 ? name.Str.Trim() : id;
        return label.Length > 16 ? label.Substring(0, 16) : label;
    }

    // WASD walks the camera's own root, which the frozen chase leaves alone
    private static void HandlePan() {
        var cameras = Game.UI.Cameras.Current;
        if (cameras == null || cameras.Transform == null) {
            return;
        }

        var move = Vector3.zero;
        if (Input.GetKey(KeyCode.W)) { move.y += 1f; }
        if (Input.GetKey(KeyCode.S)) { move.y -= 1f; }
        if (Input.GetKey(KeyCode.A)) { move.x -= 1f; }
        if (Input.GetKey(KeyCode.D)) { move.x += 1f; }
        if (move == Vector3.zero) {
            return;
        }

        var from = cameras.Transform.position;
        var step = move.normalized * PanSpeed * Time.unscaledDeltaTime;
        var to = from + step;
        // past the loaded scenes there is nothing to draw on, so the pan slides along their edge
        if (!Loaded(to)) {
            to = new Vector3(from.x + step.x, from.y, from.z);
            if (!Loaded(to)) {
                to = new Vector3(from.x, from.y + step.y, from.z);
                if (!Loaded(to)) {
                    return;
                }
            }
        }

        cameras.Transform.position = to;
        if (cameras.Controller != null) {
            cameras.Controller.UpdateCamera();
        }
    }

    private static bool Loaded(Vector3 at) {
        var manager = Core.Scenes.Manager;
        if (manager == null) {
            return true;
        }

        var point = new Vector2(at.x, at.y);
        foreach (var scene in manager.ActiveScenes) {
            if (scene != null && scene.MetaData != null && scene.IsLoadingComplete && scene.MetaData.SceneBounds.Contains(point)) {
                return true;
            }
        }

        return false;
    }

    private static Vector2 World(Vector2 cursor) {
        var camera = Game.UI.Cameras.Current == null ? null : Game.UI.Cameras.Current.Camera;
        if (camera == null) {
            return Vector2.zero;
        }

        var point = camera.ViewportToWorldPoint(new Vector3(cursor.x, cursor.y, -camera.transform.position.z));
        return new Vector2(point.x, point.y);
    }

    // the dragged rect, a side too thin grown to MinSide the way the drag went
    private static Rect Drawn(Vector2 from, Vector2 to) {
        return Between(from, new Vector2(Stretch(from.x, to.x), Stretch(from.y, to.y)));
    }

    private static float Stretch(float from, float to) {
        return Mathf.Abs(to - from) >= MinSide ? to : from + (to < from ? -MinSide : MinSide);
    }

    private static Rect Between(Vector2 a, Vector2 b) {
        var min = Vector2.Min(a, b);
        var max = Vector2.Max(a, b);
        return new Rect(min.x, min.y, max.x - min.x, max.y - min.y);
    }

    // The goal is shared and single; other boxes join the target list.
    private static void CommitDraftObject() {
        if (DraftObject == null) {
            Randomizer.LogError("Cannot commit box, because the draft object is not set");
            return;
        }

        var shape = MapShape(DraftObject.SimplifiedShape, p => p);
        var box = CreateBox(shape, BoxFlag(boxType), "", "");

        var target = boxType != BoxType.Goal ? Target : "";
        var boxes = BoxesOf(target);
        if (box.Goal) {
            for (var i = 0; i < boxes.Count; i++) {
                if (boxes[i].Goal && !boxes[i].Deleted) {
                    boxes[i] = Buried();
                }
            }
        }

        boxes.Add(box);
        Remember(target, boxes.Count - 1, null, box.Line);
        Put(target, boxes);
    }

    private static void DiscardDraft() {
        dragging = false;
        points.Clear();
        ClearDraftObject();
        DropGrab();
    }

    private static string RenderPoint(Vector2 point) =>
        string.Format(CultureInfo.InvariantCulture, "{0:0.##},{1:0.##}", point.x, point.y);

    [CanBeNull]
    private static string RenderShape(bool allowPreview) {
        if (boxShape == BoxShape.Rectangle) {
            Randomizer.LogError("RenderShape() may not be called for a rectangle");
            return null;
        }

        if (points.Count == 0) {
            return null;
        }

        var sb = new StringBuilder();
        switch (boxShape) {
            case BoxShape.Polygon when allowPreview:
            case BoxShape.Convex when allowPreview && points[^1].Count < 3:
                sb.Append("previewLoop");
                break;
            case BoxShape.Convex:
                sb.Append("convex");
                break;
            case BoxShape.Polygon:
                sb.Append("loop");
                break;
            default:
                throw new ArgumentOutOfRangeException();
        }

        for (var i = 0; i < points.Count; i++) {
            if (i > 0) {
                sb.Append(points[i].Subtract ? ",subtract" : ",loop");
            }

            foreach (var point in points[i]) {
                sb.Append(',');
                sb.Append(RenderPoint(point));
            }
        }

        return sb.ToString();
    }

    private static string BoxFlag(BoxType type) => type switch {
        BoxType.None => "",
        BoxType.Item => "item",
        BoxType.Solid => "solid",
        BoxType.Kill => "kill",
        BoxType.Unsafe => "unsafe",
        BoxType.Goal => "goal",
        _ => throw new ArgumentOutOfRangeException(nameof(type), type, null)
    };

    // empty trailing fields are left off, as the page writes them
    private static RandomizerBox CreateBox(string shape, string flags, string color, string item) {
        var line = $"BX|{flags}|{shape}";
        if (color != "" || item != "") {
            line += "|" + color;
        }

        if (item != "") {
            line += "|" + item;
        }

        return RandomizerBox.Parse(line);
    }

    private static string RenderRect(Rect area) {
        return string.Format(CultureInfo.InvariantCulture, "{0:0.##},{1:0.##},{2:0.##},{3:0.##}", area.min.x, area.min.y, area.max.x, area.max.y);
    }

    private static string TransformBox(RandomizerBox box, Rect newRect) {
        var oldOrigin = box.Rect.min;
        var newOrigin = newRect.min;
        var scale = newRect.size / box.Rect.size;

        return MapShape(box.SimplifiedShape, p => newOrigin + (p - oldOrigin) * scale);
    }

    private static string MapShape(List<object> rawShape, Func<Vector2, Vector2> mapPoint) {
        string MapPart(object part) {
            switch (part) {
                case Vector2 point:
                    return RenderPoint(mapPoint(point));
                case string str:
                    return str;
                default:
                    Randomizer.LogError($"PracticeEditor.ModifyShape encountered a part of unknown type {part?.GetType().Name}");
                    return "" + part;
            }
        }

        return string.Join(",", rawShape.Select(MapPart));
    }

    // a grip's reach either side of an edge: one drawn edge width
    private static float Reach() => RandomizerBoxPrefab.EdgeWidth;

    private static float Least() => RandomizerBoxPrefab.EdgeWidth / 3f;

    // the topmost box under the cursor, by an edge or corner when the cursor is near one (edges), else whole
    private static bool Hit(Vector2 at, bool rectangles, Func<string, List<RandomizerBox>> read, out string target, out int index, out RandomizerBox box, out int edges) {
        float reach = Reach(), least = Least();
        foreach (var each in Targets) {
            var boxes = read(each);
            for (var i = boxes.Count - 1; i >= 0; i--) {
                if (!rectangles && boxes[i].ShapeType == RandomizerBox.BoxShapeType.Rectangle) {
                    continue;
                }

                var r = boxes[i].Rect;
                var x = Grip(at.x, r.xMin, r.xMax, reach, least, Left, Right);
                var y = Grip(at.y, r.yMin, r.yMax, reach, least, Bottom, Top);
                if (boxes[i].Deleted || x < 0 || y < 0) {
                    continue;
                }

                target = each;
                index = i;
                box = boxes[i];
                edges = x | y;
                return true;
            }
        }

        target = "";
        index = -1;
        box = null;
        edges = 0;
        return false;
    }

    // One axis of a grab, or -1: grips straddle each edge, shrinking with the box to `least`;
    // a box too thin for three of those gets three centered on it.
    private static int Grip(float at, float min, float max, float reach, float least, int low, int high) {
        var size = max - min;
        var grip = Mathf.Clamp(size / 3f, least, reach);
        if (size >= 3f * grip) {
            if (at < min - grip || at > max + grip) {
                return -1;
            }

            return Mathf.Abs(at - min) < grip ? low : Mathf.Abs(at - max) < grip ? high : 0;
        }

        var from = (min + max) * 0.5f - 1.5f * least;
        if (at < from || at > from + 3f * least) {
            return -1;
        }

        return at < from + least ? low : at > from + 2f * least ? high : 0;
    }

    private static void Grab(Vector2 at) {
        if (Hit(at, true, BoxesOf, out editTarget, out editIndex, out grabBox, out grabEdges)) {
            grabFrom = grabBox.Rect;
            dragFrom = at;
        }
    }

    private static void EditBox(Vector2 at) {
        if (!Hit(at, false, BoxesOf, out editTarget, out editIndex, out grabBox, out _)) {
            return;
        }

        if (grabBox.ShapeType == RandomizerBox.BoxShapeType.Rectangle) {
            return;
        }

        // force shape to be simplified
        grabBox.Init(-1);
        grabBox.DeInit();

        boxShape = grabBox.ShapeType == RandomizerBox.BoxShapeType.ConvexHull ? BoxShape.Convex : BoxShape.Polygon;
        points.Clear();
        foreach (var part in grabBox.SimplifiedShape) {
            switch (part) {
                case string str:
                    points.Add([]);

                    switch (str) {
                        case "convex":
                        case "loop":
                        case "orientedLoop":
                        case "previewLoop":
                            break;
                        case "subtract":
                            points[^1].Subtract = true;
                            break;
                        default:
                            Randomizer.LogError($"PracticeEditor.EditBox encountered an unknown string as part: '{str}'");
                            break;
                    }

                    break;
                case Vector2 point:
                    points[^1].Add(point);
                    break;
                default:
                    Randomizer.LogError($"PracticeEditor.EditBox encountered a part of unknown type {part?.GetType().Name}");
                    break;
            }
        }

        if (grabBox.ShapeType == RandomizerBox.BoxShapeType.OrientedPolygon) {
            foreach (var loop in points) {
                loop.Subtract = !Clipper.IsPositive([.. loop.Select(p => new PointD(p.x, p.y))]);
            }
        }

        Conceal(grabBox.Line);
    }

    private static void FlipBox(Vector2 at, bool vertical) {
        if (!Hit(at, false, BoxesOf, out editTarget, out editIndex, out grabBox, out _)) {
            return;
        }

        CommitShapeEdit(box => {
                var center = box.Rect.center;
                return MapShape(
                    box.SimplifiedShape,
                    p => {
                        if (vertical) {
                            p.y = 2 * center.y - p.y;
                        } else {
                            p.x = 2 * center.x - p.x;
                        }

                        return p;
                    }
                );
            }
        );
    }

    // what a click would take: the whole box tinted, or the edges it would drag lit
    private static void Hover(Vector2 at, bool edges, bool rectangles) {
        var source = Seed ? (object)SeedBoxes.Current.Revision : PracticeController.Segment;
        var fresh = hoverLists == null || !Equals(source, hoverSource);
        if (fresh) {
            hoverSource = source;
            hoverLists = new Dictionary<string, List<RandomizerBox>>();
            foreach (var target in Targets) {
                hoverLists[target] = BoxesOf(target);
            }
        }

        // fresh lists re-hit where the cursor is; no NaN sentinel for that, as Unity's != is false against NaN
        if (fresh || at != hoverAt) {
            hoverAt = at;
            Hit(at, rectangles, target => hoverLists[target], out _, out _, out hoverBox, out hoverEdges);
        }

        Glow(hoverBox, edges ? hoverEdges : 0);
    }

    // Fades the highlight in on what the cursor is on, pulses it there, and fades it out once the cursor leaves.
    private static void Glow(RandomizerBox box, int edges) {
        var step = Time.unscaledDeltaTime / FadeSeconds;
        if (box != null && (lit == null || box.Line != lit.Line || edges != litEdges)) {
            lit = box;
            litEdges = edges;
            glow = 0f;
            fullAt = -1f;
        }

        if (box == null) {
            fullAt = -1f;
            glow = Mathf.Max(0f, glow - step);
        } else if (fullAt < 0f) {
            glow = Mathf.Min(1f, glow + step);
            if (glow >= 1f) {
                fullAt = Time.unscaledTime;
            }
        } else {
            glow = 0.75f + 0.25f * Mathf.Cos((Time.unscaledTime - fullAt) * 2f * Mathf.PI / PulseSeconds);
        }

        if (lit == null || glow <= 0f) {
            lit = null;
            return;
        }

        // a box too thin to show its middle lights its whole outline instead
        var sides = litEdges != 0 ? litEdges : Slight(lit.Rect) ? Left | Right | Bottom | Top : 0;
        Highlight.Show(lit.Rect, sides == 0 ? Tint : Color.clear, sides, lit.ParallaxDepth, glow);
    }

    // the middle inside a box's drawn edges is narrower than an edge
    private static bool Slight(Rect area) {
        return Mathf.Min(area.width, area.height) < 3f * RandomizerBoxPrefab.EdgeWidth;
    }

    // an adjust drag dropped before its release: the box it hid comes back
    private static void DropGrab() {
        if (editIndex >= 0) {
            Conceal(null);
        }

        editIndex = -1;
    }

    // the live boxes drawn from this line hide while a resize draws it; null brings every box back
    private static void Conceal(string line) {
        foreach (var box in RandomizerBoxes.LoadedBoxes) {
            if (box.UnityObject == null) {
                continue;
            }

            if (line != null && box.Line == line) {
                box.UnityObject.gameObject.SetActive(false);
            } else {
                box.UnityObject.UpdateActive();
            }
        }
    }

    private static void Adjust(Vector2 at) {
        var d = at - dragFrom;
        float x1 = grabFrom.xMin, y1 = grabFrom.yMin, x2 = grabFrom.xMax, y2 = grabFrom.yMax;
        if (grabEdges == 0) {
            x1 += d.x;
            x2 += d.x;
            y1 += d.y;
            y2 += d.y;
        } else {
            // a dragged side stops where the box would get thinner than MinSide, or than it already was
            var w = Mathf.Min(MinSide, grabFrom.width);
            var h = Mathf.Min(MinSide, grabFrom.height);
            if ((grabEdges & Left) != 0) { x1 = Mathf.Min(x1 + d.x, x2 - w); }
            if ((grabEdges & Right) != 0) { x2 = Mathf.Max(x2 + d.x, x1 + w); }
            if ((grabEdges & Bottom) != 0) { y1 = Mathf.Min(y1 + d.y, y2 - h); }
            if ((grabEdges & Top) != 0) { y2 = Mathf.Max(y2 + d.y, y1 + h); }
        }

        var area = Between(new Vector2(x1, y1), new Vector2(x2, y2));

        Conceal(grabBox.Line);
        if (grabBox.ShapeType == RandomizerBox.BoxShapeType.Rectangle && grabEdges != 0) {
            // a resize shows the box itself with only the edges it drags, in white
            Highlight.Show(area, grabBox.Invisible ? DraftFill : grabBox.Color, grabEdges, grabBox.ParallaxDepth);
        } else {
            SetDraftObject(TransformBox(grabBox, area));
            if (grabBox.ShapeType != RandomizerBox.BoxShapeType.Rectangle) {
                Highlight.Show(area, new Color(), grabEdges, grabBox.ParallaxDepth);
            }
        }

        if (Input.GetMouseButton(0)) {
            return;
        }

        ClearDraftObject();
        Highlight.Hide();
        Conceal(null);
        if (area != grabFrom) {
            CommitShapeEdit(box => TransformBox(box, area));
        } else {
            editIndex = -1;
        }
    }

    private static void CommitShapeEdit(Func<RandomizerBox, string> transform) {
        CommitEdit(box => {
                var parts = box.Line.Split('|');
                parts[2] = transform(box);
                return RandomizerBox.Parse(string.Join("|", parts));
            }
        );
    }

    private static void CommitEdit(Func<RandomizerBox, RandomizerBox> transform) {
        var target = editTarget;
        var index = editIndex;
        editIndex = -1;
        var boxes = BoxesOf(target);
        if (index >= boxes.Count) {
            return;
        }

        var oldBox = boxes[index];
        var newBox = transform(oldBox);
        boxes[index] = newBox;
        Remember(target, index, oldBox.Line, newBox.Line);
        Put(target, boxes);
    }

    // Drawn over the boxes on a mesh of its own: a fill, and white strips along the chosen edges.
    private static class Highlight {
        private static GameObject shown;

        private static Mesh mesh;

        private static Renderer renderer;

        private static MaterialPropertyBlock properties = new();

        private static Rect rect;

        private static Color fill;

        private static int edges = -1;

        private static float depth;

        private static readonly Color color;

        private static float opacity = -1f;

        private static readonly int InnerColor = Shader.PropertyToID("_InnerColor");

        private static readonly int OuterColor = Shader.PropertyToID("_OuterColor");

        // over the new-box draft's depth
        private const float Depth = -99f;

        public static void Show(Rect area, Color tint, int sides, float z, float strength = 1f) {
            if (shown == null) {
                // the scene took the object; the mesh is an asset and outlives it
                if (mesh != null) {
                    UnityEngine.Object.Destroy(mesh);
                }

                shown = new GameObject("practiceEditorHighlight") { layer = RandomizerLayers.Solids };
                mesh = new Mesh();
                shown.AddComponent<MeshFilter>().sharedMesh = mesh;
                renderer = shown.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = RandomizerBoxPrefab.GetMaterial(true, Depth);
                UberShaderRenderQueue.SetRenderQueueExplicit(shown, Depth);
                edges = -1;
            }

            shown.SetActive(true);
            var refill = (tint.a > 0f) != (fill.a > 0f);

            if (strength != opacity || tint != fill) {
                opacity = strength;
                fill = tint;

                var factor = new Color(1f, 1f, 1f, opacity);
                properties.SetColor(InnerColor, fill * factor);
                properties.SetColor(OuterColor, Color.white * factor);
                renderer.SetPropertyBlock(properties);
            }

            if (refill || !(area == rect && sides == edges && z == depth)) {
                Build(area, sides, z);
            }
        }

        private static void Build(Rect area, int sides, float z) {
            rect = area;
            edges = sides;
            depth = z;
            shown.transform.position = area.center;
            var verts = new List<Vector3>();
            var edgeValues = new List<Vector4>();
            var tris = new List<int>();
            float x = area.width * 0.5f, y = area.height * 0.5f;
            // strips are the box's own edge width, inside it, or just outside a box too thin to hold two
            var w = RandomizerBoxPrefab.EdgeWidth;
            float left = x > w ? -x : -x - w, right = x > w ? x - w : x, bottom = y > w ? -y : -y - w, top = y > w ? y - w : y;
            if (fill.a > 0f) {
                Quad(verts, edgeValues, tris, -x, -y, x, y, z, false);
            }

            if ((sides & Left) != 0) {
                Quad(verts, edgeValues, tris, left, -y, left + w, y, z, true);
            }

            if ((sides & Right) != 0) {
                Quad(verts, edgeValues, tris, right, -y, right + w, y, z, true);
            }

            if ((sides & Bottom) != 0) {
                Quad(verts, edgeValues, tris, -x, bottom, x, bottom + w, z, true);
            }

            if ((sides & Top) != 0) {
                Quad(verts, edgeValues, tris, -x, top, x, top + w, z, true);
            }

            mesh.Clear();
            mesh.SetVertices(verts);
            mesh.triangles = tris.ToArray();
            mesh.tangents = edgeValues.ToArray();
            mesh.RecalculateBounds();
            opacity = -1f;
        }

        public static void Hide() {
            if (shown != null) {
                shown.SetActive(false);
            }
        }

        private static void Quad(List<Vector3> verts, List<Vector4> edgeValues, List<int> tris, float x0, float y0, float x1, float y1, float z, bool edge) {
            var at = verts.Count;
            verts.Add(new Vector3(x0, y0, z));
            verts.Add(new Vector3(x0, y1, z));
            verts.Add(new Vector3(x1, y1, z));
            verts.Add(new Vector3(x1, y0, z));

            for (var i = 0; i < 4; i++) {
                edgeValues.Add(new Vector4(1f, 1f, 1f, edge ? 1f : 0f));
            }

            tris.AddRange(new[] { at, at + 2, at + 1, at, at + 3, at + 2 });
        }
    }

    // Must be called *immediately before* Put (or similar)
    private static void Remember([CanBeNull] string target, int index, [CanBeNull] string oldLine, [CanBeNull] string newLine) {
        undoState.PutPending(new UndoItem(target, index, oldLine, newLine));
    }

    public static void ForgetUndoIfRequired() {
        if (Active) {
            undoState.UpdateState();
        }
    }

    // an added box goes; a moved or deleted one comes back as it was
    private static void Undo() {
        if (!undoState.Undo(out var target, out var index, out var line)) {
            return;
        }

        var boxes = BoxesOf(target);
        if (line == null) {
            if (index != boxes.Count - 1) {
                return;
            }

            boxes.RemoveAt(index);
        } else if (index < boxes.Count) {
            boxes[index] = RandomizerBox.Parse(line);
        } else {
            boxes.Add(RandomizerBox.Parse(line));
        }

        Put(target, boxes);
    }

    private static void Redo() {
        if (!undoState.Redo(out var target, out var index, out var line)) {
            return;
        }

        var boxes = BoxesOf(target);
        if (line == null) {
            boxes[index] = Buried();
        } else if (index < boxes.Count) {
            boxes[index] = RandomizerBox.Parse(line);
        } else {
            boxes.Add(RandomizerBox.Parse(line));
        }

        Put(target, boxes);
    }

    // the variant's boxes first, then the shared ones, the goal among them
    // the box a click would take, thin ones included
    private static void DeleteUnderCursor() {
        string target;
        int index;
        RandomizerBox old;
        if (!Hit(World(Core.Input.CursorPosition), true, BoxesOf, out target, out index, out old, out _)) {
            return;
        }

        var boxes = BoxesOf(target);
        boxes[index] = Buried();
        Remember(target, index, old.Line, null);
        Put(target, boxes);
    }

    // a deleted box keeps a line, so the boxes after it keep their numbers
    private static RandomizerBox Buried() {
        return RandomizerBox.Parse(RandomizerBox.Tombstone);
    }

    // for pasting into the plando builder: the list being drawn into, tombstones and all
    private static void CopyLines() {
        var boxes = BoxesOf(Target);
        GUIUtility.systemCopyBuffer = string.Join("\n", boxes.Select(box => box.Line).ToArray());
        Say("Copied " + boxes.Count + " box line" + (boxes.Count == 1 ? "" : "s"), 180);
    }

    // from a normal game: the current state becomes a new, empty segment's save; the seed carries on
    public static void Create() {
        Create(false);
    }

    // withSeed: the seed's pickups and boxes become the new segment's own placements
    public static void Create(bool withSeed) {
        if (Characters.Sein == null) {
            return;
        }

        if (PracticeController.Active) {
            Randomizer.printInfo("Practice: end the current session before creating a segment", 300);
            return;
        }

        try {
            var path = CreateFrom(CheckpointHere(), null);
            if (withSeed) {
                var file = BfrpFile.Load(path);
                file.SetPlacementLines("", SeedPlacements());
                file.Save();
            }

            Randomizer.printInfo("Practice segment saved: " + path + (withSeed ? ", with the seed's placements" : "")
                + "\nStart it from PRACTICE MODE: it opens in the editor", 600);
        } catch (Exception e) {
            Randomizer.LogError("practice: could not create a segment: " + e.Message);
        }
    }

    // the seed file's lines an attempt can use, as the page's paste takes them: no flags, doors or other players' items
    private static List<string> SeedPlacements() {
        var skipped = new List<string>();
        var kept = PracticeSegment.ReadPlacements(File.ReadAllText(Randomizer.SeedFilePath), false, skipped);
        if (skipped.Count > 0) {
            Randomizer.log("practice: the new segment leaves out " + skipped.Count + " seed line(s), first " + skipped[0]);
        }

        return kept;
    }

    // The save a checkpoint here would write, box contact cleared; the game's checkpoint and save file stay as they were.
    private static byte[] CheckpointHere() {
        var checkpoint = Game.Checkpoint.SaveGameData;
        // SaveToWriter disposes its writer, and the stream with it; ToArray still works after that
        var stream = new MemoryStream();
        checkpoint.SaveToWriter(new BinaryWriter(stream));
        var kept = stream.ToArray();
        // scenes left since the last checkpoint: SaveToWriter skips them and LoadFromReader clears them
        var pending = new Dictionary<MoonGuid, SaveScene>(checkpoint.PendingScenes);

        try {
            GameController.Instance.CreateCheckpoint(false);
            SaveSlotsManager.CurrentSaveSlot.FillData();
            return GameController.Instance.SaveGameController.SaveToBytes();
        } finally {
            checkpoint.LoadFromReader(new BinaryReader(new MemoryStream(kept)));
            foreach (var pair in pending) {
                checkpoint.PendingScenes[pair.Key] = pair.Value;
            }
        }
    }

    // a new segment folder around a save, with no end yet, named "New Segment N" unless given a name
    public static string CreateFrom(byte[] save, string name) {
        if (string.IsNullOrEmpty(name)) {
            name = PracticeSelect.NextName();
        }

        var path = PracticeSelect.PathFor(name);
        var segment = JsonValue.NewObject();
        segment.Set("version", JsonValue.Of(1));
        segment.Set("end", JsonValue.NewObject());
        BfrpFile.Create(path, segment, save).Save();
        Randomizer.log("practice: created " + path + " (" + save.Length + " byte save)");
        return path;
    }
}
