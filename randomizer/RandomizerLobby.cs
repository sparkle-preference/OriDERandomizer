using System;
using System.Collections.Generic;
using UnityEngine;

// MPWait: New Game holds on a prompt over the card until the server starts every player together.
public static class RandomizerLobby {
    // false once this game has started: a later New Game on the same seed goes straight in
    public static bool Holds {
        get {
            return Randomizer.MPWait && Randomizer.Sync && Randomizer.SyncId != startedGame
                && !PracticeController.Active && !PracticeSelect.Choosing;
        }
    }

    public static bool Waiting { get; private set; }

    // After the difficulty pick; true when the New Game is held here.
    public static bool Begin(SaveSlotsUI screen) {
        if (!Holds) {
            return false;
        }

        // no netcode this session: nothing could ever start us
        if (RandomizerSyncManager.Dead) {
            return false;
        }

        if (!PracticeSelect.Prompt(screen, new[] { "CANCEL" }, Canceled)) {
            return false;
        }

        Waiting = true;
        goAt = -1f;
        roster = null;
        readyOn = -1;
        shown = null;
        return true;
    }

    public static void Tick() {
        if (!Waiting) {
            return;
        }

        var screen = SaveSlotsUI.Instance;
        if (screen == null || !screen.IsVisible || !screen.SelectingDifficulty) {
            Leave();
            return;
        }

        // a new socket has not heard that we are ready
        if (RandomizerSyncManager.WsOpen && RandomizerSyncManager.WsOpens != readyOn
            && RandomizerSyncManager.SendReady(true)) {
            readyOn = RandomizerSyncManager.WsOpens;
        }

        RandomizerSyncManager.PumpTitle();
        if (!Waiting) {
            return;
        }

        // the native side gave up: nothing could ever start us
        if (RandomizerSyncManager.Dead) {
            Go(screen);
            return;
        }

        // a dropped socket calls the start off on the server; the reconnect's ready asks again
        if (!RandomizerSyncManager.WsOpen) {
            goAt = -1f;
        }

        if (goAt >= 0f && Time.realtimeSinceStartup >= goAt) {
            Go(screen);
            return;
        }

        Show();
    }

    // "<go>|<pid>:<1|0>:<name>;..." with <go> empty while waiting, else ms until the start
    public static void OnWait(string body) {
        if (!Waiting) {
            return;
        }

        var bar = body.IndexOf('|');
        var go = bar < 0 ? body : body.Substring(0, bar);
        roster = bar < 0 ? "" : body.Substring(bar + 1);
        int ms;
        if (go == "") {
            goAt = -1f;
        } else if (int.TryParse(go, out ms)) {
            goAt = Time.realtimeSinceStartup + Mathf.Max(0, ms) / 1000f;
        }
    }

    // a server that does not know the frame holds nobody
    public static void OnUnsupported() {
        if (Waiting) {
            goAt = Time.realtimeSinceStartup;
        }
    }

    // Back on the prompt, or the save select going away under it.
    public static void Leave() {
        if (!Waiting) {
            return;
        }

        Waiting = false;
        goAt = -1f;
        Randomizer.unpinMessage();
        RandomizerSyncManager.SendReady(false);
    }

    public static void Decorate(SaveSlotUI card) {
        if (card != null && card.SaveSlot == null && card.EmptySlot != null && Holds) {
            card.EmptySlot.SetMessage(new MessageDescriptor("*" + (card.SaveSlotIndex + 1) + ":* Ready Up"));
        }
    }

    private static void Canceled(int row) {
        var screen = SaveSlotsUI.Instance;
        if (screen != null) {
            screen.ClosePrompt();
        }

        PracticeSelect.PromptCancelled();
        Leave();
    }

    private static void Go(SaveSlotsUI screen) {
        Waiting = false;
        goAt = -1f;
        startedGame = Randomizer.SyncId;
        Randomizer.unpinMessage();
        screen.ClosePrompt();
        PracticeSelect.PromptCancelled();
        screen.StartNewGame();
    }

    private static void Show() {
        var text = Words();
        if (text == shown) {
            return;
        }

        shown = text;
        Randomizer.pinMessage(text);
    }

    private static string Words() {
        if (goAt >= 0f) {
            return "Starting in " + Mathf.Max(1, Mathf.CeilToInt(goAt - Time.realtimeSinceStartup));
        }

        if (roster == null) {
            return "Waiting for the server...";
        }

        var ready = new List<string>();
        var missing = new List<string>();
        foreach (var entry in roster.Split(';')) {
            var parts = entry.Split(new[] { ':' }, 3);
            if (parts.Length == 3) {
                (parts[1] == "1" ? ready : missing).Add(parts[2]);
            }
        }

        var lines = new List<string>();
        if (missing.Count > 0) {
            lines.Add("Waiting for: " + String.Join(", ", missing.ToArray()));
        }

        if (ready.Count > 0) {
            lines.Add("Ready: $" + String.Join(", ", ready.ToArray()) + "$");
        }

        return String.Join("\n", lines.ToArray());
    }

    private static float goAt = -1f;
    private static string roster;
    private static string shown;
    // the socket open count ready was last sent on
    private static int readyOn = -1;
    private static string startedGame;
}
