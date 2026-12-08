using System;
using Game;

// The Horu escape's end with the bingo board unfinished: back to the last save, from before the escape began.
public class RandomizerHoruResetAction : ActionMethod {
    public static bool Wanted => BingoController.Active && !BingoController.Won && !BingoController.UpdateGone && !BingoController.GoalsGone
        && !PracticeController.InPracticeSave && GameController.Instance.SaveGameController.SaveFileExists;

    private static RandomizerLocationManager.Location StartPickup => RandomizerLocationManager.LocationsByName["FinalEscape"];

    public override void Perform(IContext context) {
        GameController.Instance.LockInput = true;
        // the restore fades back in itself once it lands
        UI.Fader.Fade(0.5f, 10f, 0.5f, Load, null);
    }

    private static void Load() {
        try {
            owed = StartPickup.Collected;
            if (GameController.Instance.SaveGameController.PerformLoad()) {
                PracticeController.DropScenesTheSaveLacks();
                pending = true;
                return;
            }
        } catch (Exception e) {
            Randomizer.LogError("Horu reset: " + e.Message);
        }

        GameController.Instance.ResetInputLocks();
        UI.Fader.FadeOut(0.5f);
    }

    public static void Tick() {
        if (!pending || GameController.Instance.IsLoadingGame || InstantLoadScenesController.Instance.LockFinishingLoading) {
            return;
        }

        pending = false;
        if (owed) {
            GiveBack();
        }

        // the load keeps the escape's goals in memory only; this save puts them in the file
        GameController.Instance.CreateCheckpoint();
        RandomizerStatsManager.OnSave(false);
        GameController.Instance.SaveGameController.PerformSave();
        Randomizer.QueueWinMessage("Horu escaped! Keep working on your bingo board.");
    }

    // The save predates the escape's start pickup. Given back, it is already collected when the escape next starts.
    private static void GiveBack() {
        var silent = RandomizerSwitch.SilentMode;
        RandomizerSwitch.SilentMode = true;
        try {
            StartPickup.Give();
        } finally {
            RandomizerSwitch.SilentMode = silent;
        }
    }

    private static bool pending;

    private static bool owed;
}
