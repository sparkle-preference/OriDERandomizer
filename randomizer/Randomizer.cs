using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using B83.Win32;
using Core;
using Game;
using Sein.World;
using UnityEngine;
using Events = Game.Events;
using Random = System.Random;

public static class Randomizer {
    public static string VERSION = "5.0.8";

    // the netcode host this build points at; changing it moves every install (RandomizerSettings)
    public static string NETCODE_HOST = "bf.orirando.com";

    public static void initialize() {
        SaveSoon = false;
        try {
            OHKO = false;
            ZeroXP = false;
            BonusActive = true;
            Chaos = false;
            ChaosVerbose = false;
            Returning = false;
            Sync = false;
            SyncId = "";
            MPWait = false;
            ForceMaps = false;
            SyncMode = 4;
            RandomizerChaosManager.initialize();
            DamageModifier = 1f;
            GridFactor = 4.0;
            Message = "Good luck on your rando!";
            LastMessageCredits = false;
            PlayedGoodLuckOnce = false;
            MessageProvider = (RandomizerMessageProvider)ScriptableObject.CreateInstance(typeof(RandomizerMessageProvider));
            RandomizerUI.Instance.ClearRecentNotifications();
            ForceTrees = false;
            CluesMode = false;
            Shards = false;
            WorldTour = false;
            SeedMeta = "";
            SeedFormat = MIN_SEED_FORMAT;
            PlayerCount = 0;
            MistySim = new WorldEvents();
            MistySim.MoonGuid = new MoonGuid(1061758509, 1206015992, 824243626, -2026069462);
            // the game's own asset starts at 1, and whoever reads the event first creates it
            MistySim.DefaultValue = 1;
            TeleportTable = new Hashtable();
            TeleportTable["Forlorn"] = "forlorn";
            TeleportTable["Grotto"] = "moonGrotto";
            TeleportTable["Sorrow"] = "valleyOfTheWind";
            TeleportTable["Grove"] = "spiritTree";
            TeleportTable["Swamp"] = "swamp";
            TeleportTable["Valley"] = "sorrowPass";
            TeleportTable["Ginso"] = "ginsoTree";
            TeleportTable["Horu"] = "mountHoru";
            TeleportTable["Glades"] = "sunkenGlades";
            TeleportTable["Blackroot"] = "mangroveFalls";
            Entrance = false;
            DoorTable = new Hashtable();
            ColorShift = false;
            MessageQueue = new Queue<RandomizerUI.Message>();
            MessageQueueTime = 0;
            QueueBash = false;
            BashWasQueued = false;
            GrenadeJumpQueued = false;
            fragsEnabled = false;
            LastTick = 10000000L;
            LockedCount = 0;
            ResetTrackerCount = 0;
            HotCold = false;
            HotColdTypes = new HashSet<string> { "EV", "RB17", "RB19", "RB21", "RB28", "SK", "TPForlorn", "TPHoru", "TPGinso", "TPValley", "TPSorrow" };
            HotColdItems = new Dictionary<int, RandomizerHotColdItem>();
            HotColdFrags = new Dictionary<int, RandomizerHotColdItem>();
            HotColdMaps = new List<int>();
            HotColdMapsWithFrags = new List<int>();
            HotColdSaveId = 2000;
            OpenMode = true;
            OpenWorld = false;
            RandomizerAutoplayer.Reset();
            RandomizerColorManager.Initialize();
            RandomizerRebinding.ParseRebinding();
            RandomizerSettings.ParseSettings();
            RandomizerCustomNames.ParseExpNames();
            RandomizerCustomNames.ParsePickupNames();
            RelicZoneLookup = new Dictionary<string, string>();
            RandomizerTrackedDataManager.Initialize();
            RandomizerStatsManager.Initialize();
            RelicCount = 0;
            GrenadeZone = "MIA";
            StompZone = "MIA";
            GrenadeSlot = -1;
            StompSlot = -1;
            StompTriggers = false;
            AltRDisabled = false;
            RandomizerSwitch.SeedSilent = false;
            GoalModeFinish = false;
            SpawnWith = "";
            IgnoreEnemyExp = false;
            RelicCountOverride = false;
            AllowOrbWarps = false;
            NightBerryWarpPosition = new Vector3(-910f, -300f);
            InLogicWarps = false;
            TeleportersLockedByClues = false;
            WarpLogicLocations = new Hashtable();
            Keysanity.Initialize();
            RandomizerMW.Reset();
            RandomizerDeathLink.Reset();
            EnhancedMode = false;
            EnhancedSeinInSeed = false;
            VanillaRespawns = false;
            ShareSaves = false;
            RandomizerEnemies.ResetOptions();
            RandomizerEnemies.Reset();
            SpawnPosition = new Vector3(0, 0, 0);
            SpawnScene = null;
            ShouldHideGladesStart = false;
            RandomizerLocationManager.KeyTiers = null;
            RandomizerLocationManager.ShutPaths = new HashSet<int>();

            // a practice session never reads the seed; its segment brings its own enemy lines
            if (PracticeController.Active) {
                RandomizerLocationManager.ClearPickups();
                BingoController.Active = false;
                RandomizerBoxes.Seed.Clear();
                RandomizerBonusSkill.Reset();
                return;
            }

            if (SeedFilePath == null || IsDefaultSeedFilePath(SeedFilePath)) {
                SeedFilePath = DefaultSeedFilePath();
            }

            var lastLine = "";
            var lastLineNum = -1;
            try {
                if (File.Exists(SeedFilePath)) {
                    var allLines = File.ReadAllLines(SeedFilePath).ToList();
                    // a header that throws must not leave the last seed's items at their locations
                    RandomizerLocationManager.ClearPickups();

                    lastLine = allLines[0];
                    lastLineNum = 0;

                    var flagLine = allLines[0].Split('|');
                    var s = flagLine[1];
                    var flags = flagLine[0].Split(',');
                    SeedMeta = allLines[0];
                    RandomizerSyncManager.SeedHead = new[] { allLines[0] };
                    var doBingo = ParseFlags(s, flags);
                    if (doBingo) {
                        Message = "Good luck on your bingo!";
                        // goals arrive over the goals: channel; a legacy trailing Goals line still loads
                        var goalsLine = allLines[allLines.Count - 1];
                        if (goalsLine.StartsWith("Goals")) {
                            BingoController.Init(goalsLine);
                            allLines.RemoveAt(allLines.Count - 1);
                        } else {
                            BingoController.Init(null);
                        }
                    } else {
                        BingoController.Active = false;
                    }

                    if (CluesMode) {
                        RandomizerClues.initialize();
                    }

                    RandomizerBoxes.Seed.Clear();
                    if (!PracticeEditor.Seed) {
                        SeedBoxes.Current = null;
                    }
                    var badLines = 0;
                    var firstBad = "";
                    foreach (var line in allLines.Skip(1)) {
                        lastLineNum += 1;
                        if (line.Trim().Length == 0) {
                            continue;
                        }

                        // a bad line costs only itself
                        try {
                            ParseSeedLine(line);
                        } catch (Exception e) {
                            if (badLines++ == 0) {
                                firstBad = $"line {lastLineNum + 1}: {e.Message}";
                            }

                            log($"Couldn't parse \"{line}\" (line {lastLineNum + 1} of {SeedFilePath}): {e.Message}");
                        }
                    }

                    if (badLines > 0) {
                        var more = badLines > 1 ? $" (and {badLines - 1} more, see randomizer.log)" : "";
                        printInfo($"Error parsing {SeedFilePath} at {firstBad}{more}", 300);
                    }

                    RandomizerBoxes.SeedLoaded();
                    HotColdMaps.Sort();
                    HotColdMapsWithFrags.Sort();
                    if (CluesMode) {
                        RandomizerClues.FinishClues();
                    }

                    RandomizerLocationManager.InitializeLogic();
                } else {
                    printInfo("Error: " + SeedFilePath + " not found");
                    SeedFilePath = DefaultSeedFilePath();
                }
            } catch (Exception e) {
                printInfo($"Error parsing {SeedFilePath} at line {lastLineNum + 1}: {e.Message}", 300);
                log($"Couldn't parse \"{lastLine}\" (line {lastLineNum + 1} of {SeedFilePath}): {e.Message}\n{e.StackTrace}");
                SeedFilePath = DefaultSeedFilePath();
            }

            RandomizerBonusSkill.Reset();
        } catch (Exception e) {
            log("init: " + e.Message);
        }
    }

    private static void ParseSeedLine(string line) {
        if (line.StartsWith("//")) {
            ParseMetaLine(line.Substring(2).Trim());
            return;
        }

        if (RandomizerBox.IsLine(line)) {
            RandomizerBoxes.Seed.Add(RandomizerBox.Parse(line));
            return;
        }

        var lineParts = line.Split('|');
        if (lineParts.Length < 4) {
            throw new FormatException("expected coords|code|id|zone");
        }

        int.TryParse(lineParts[0], out var coords);

        // MW lines are only readable under format 2; a format 1 one mis-parses silently
        if (lineParts[1] == "MW" && SeedFormat < 2) {
            throw new Exception(
                "this multiworld seed was made before 5.0 - roll a new one");
        }

        if (RandomizerMW.IsManifestLine(coords, lineParts[1])) {
            // multiworld slot manifest: what our slots hold, not a map location
            RandomizerMW.AddManifestEntry(coords, lineParts[2], lineParts[3]);
            return;
        }

        if (lineParts[1] == "MW") {
            RandomizerMW.AddApLine(coords, lineParts[2]);
        }

        GetDataFromSeedLine(coords, lineParts[1], lineParts[2], lineParts[3]);

        if (coords == 2) {
            SpawnWith = lineParts[1] + lineParts[2];
            GetSpawnInformation();
        } else if (lineParts[1] != "EN") {
            var repeatable = lineParts[1] == "RP";
            RandomizerLocationManager.PlacePickup(coords, lineParts[1], lineParts[2], repeatable);
        }
    }

    private static bool IsDefaultSeedFilePath(string path) {
        return path is "randomizer.bfr" or "randomizer.dat";
    }

    private static string DefaultSeedFilePath() {
        var primaryPath = "randomizer.bfr";
        if (File.Exists(primaryPath)) {
            return primaryPath;
        }

        var secondaryPath = "randomizer.dat";
        if (File.Exists(secondaryPath)) {
            return secondaryPath;
        }

        return primaryPath;
    }

    public static void InitializeOnce() {
        Events.Scheduler.OnGameSerializeLoad.Add(OnGameSerializeLoad);
        RandomizerUnityLog.Initialize();

        RandomizerSettings.BackupPreV5Files("RandomizerSettings.txt", "RandomizerRebinding.txt", PlayerInputRebinding.KeyRebindingFile);
        RandomizerSettings.ParseSettings();

        // main thread only, so before the location manager starts the logic thread
        NativeWebSocket.Load();

        RandomizerLayers.Initialize();
        RandomizerLocationManager.Initialize();
        RandomizerUI.Initialize();
        RandomizerVersionLabel.Initialize();
        RandomizerUpdater.Initialize();
        PracticeDefaults.Start();
        RandomizerBootstrap.Initialize();
        Inventory = RandomizerInventory.Initialize();
        Keysanity = new RandomizerKeysanity(Inventory);

        unseededRandom = new Random();

        UnityDragAndDropHook.InstallHook();
        UnityDragAndDropHook.OnDroppedFiles += OnDroppedFiles;

        ReadStartupFile();
    }

    public static void OnApplicationQuit() {
        RandomizerUnityLog.OnApplicationQuit();
        RandomizerUpdater.ApplyOnQuit();
        FlushLog();
        UnityDragAndDropHook.UninstallHook();
    }

    private static void ReadStartupFile() {
        try {
            foreach (var line in File.ReadAllLines(SINGLE_USE_STARTUP_FILE, Encoding.UTF8)) {
                if (line == "") {
                } else if (line.StartsWith("dropfile:")) {
                    OnDroppedFiles([line.Substring("dropfile:".Length)], default);
                } else {
                    log($"Invalid line in single-use startup file: {line}");
                }
            }
        } catch (FileNotFoundException) {
            // no file = nothing to do
        } catch (Exception e) {
            log($"Error reading single-use startup file: {e}");
        } finally {
            try {
                File.Delete(SINGLE_USE_STARTUP_FILE);
            } catch (Exception e) {
                log($"Error deleting single-use startup file: {e}");
            }
        }
    }

    // runs inside the native message hook, so nothing may throw out of it
    public static void OnDroppedFiles(List<string> aFiles, POINT aPos) {
        try {
            if (aFiles == null || aFiles.Count != 1) {
                return;
            }

            var filePath = Path.GetFullPath(aFiles[0]);
            var fileName = Path.GetFileName(filePath);
            if (fileName.StartsWith("randomizer") && (fileName.EndsWith(".bfr") || fileName.EndsWith(".dat"))) {
                if (PracticeController.Active) {
                    printInfo("Reload Seed is off during a practice session", 180);
                    return;
                }

                SeedFilePath = aFiles[0];
                initialize();
                showSeedInfo();
            } else if (fileName.EndsWith(PracticeFolder.Extension)) {
                if (GameStateMachine.Instance?.CurrentState is null or <= GameStateMachine.State.TitleScreen) {
                    RandomizerCoroutineUtil.Instance.StartCoroutine(PlayPracticeFile(filePath));
                } else if (Path.GetDirectoryName(filePath) == Path.GetFullPath(PracticeSelect.Folder)) {
                    var fileStem = Path.GetFileNameWithoutExtension(filePath);
                    printInfo($"Loaded Practice File \"{fileStem}\". Start it from the main menu.", 180);
                }
            }
        } catch (Exception e) {
            log("drop: " + e);
        }
    }

    private static IEnumerator PlayPracticeFile(string filePath) {
        while (GameStateMachine.Instance?.CurrentState is null or < GameStateMachine.State.TitleScreen) {
            yield return null;
        }

        PracticeSelect.Open();
        yield return null;

        var saveSelectScreen = SaveSlotsUI.Instance;
        var index = PracticeSelect.Files.FindIndex(f => Path.GetFullPath(f.Path).Equals(filePath, StringComparison.OrdinalIgnoreCase));
        if (index < 0) {
            LogError($"Couldn't find or load practice file {Path.GetFileName(filePath)}");
            yield break;
        }

        // Variant selection doesn't always open without the second selection. (for some reason)
        saveSelectScreen.SetCurrentItemAndScroll(index);
        yield return null;
        saveSelectScreen.SetCurrentItemAndScroll(index);
        saveSelectScreen.ItemsUI.SnapScroll();
        saveSelectScreen.CursorLock();
        PracticeSelect.Choose(saveSelectScreen);
    }

    public static void WarpTo(Vector3 position, int warpDelay) {
        Warping = warpDelay;
        WarpTarget = position;
        if (!Characters.Sein.Controller.CanMove || !Characters.Sein.Active || Characters.Sein.IsSuspended) {
            DelayedWarp = true;
            return;
        }

        if (Characters.Sein.Abilities.Carry.IsCarrying && !AllowOrbWarps) {
            Characters.Sein.Abilities.Carry.CurrentCarryable.Drop();
        }

        if (Characters.Sein.Abilities.Dash && Characters.Sein.Abilities.Dash.IsDashingOrChangeDashing) {
            Characters.Sein.Abilities.Dash.StopDashing();
        }

        if (SafeIsBashing) {
            Characters.Sein.Abilities.Bash.CancelBash();
        }

        BingoController.OnWarp();
        // the practice editor's warp in place doesn't leave the escape
        if (position != Characters.Sein.Position) {
            FixGinsoEscape();
        }

        Characters.Sein.Position = position;
        Characters.Sein.Speed = new Vector3(0f, 0f);
        Characters.Ori.Position = new Vector3(position.x, position.y + 5);
        Scenes.Manager.SetTargetPositions(Characters.Sein.Position);
        UI.Cameras.Current.CameraTarget.SetTargetPosition(Characters.Sein.Position);
        UI.Cameras.Current.MoveCameraToTargetInstantly();
    }

    public static void returnToStart() {
        if (!Characters.Sein.Controller.CanMove || !Characters.Sein.Active) {
            return;
        }

        if (Items.NightBerry != null) {
            Items.NightBerry.transform.position = new Vector3(-755f, -400f);
        }

        if (Characters.Sein.Abilities.Carry.IsCarrying && !AllowOrbWarps) {
            Characters.Sein.Abilities.Carry.CurrentCarryable.Drop();
        }

        DisableMistyVfxTriggers();
        RandomizerStatsManager.WarpedToStart();
        RandomizerBonusSkill.LastAltR = Characters.Sein.Position;
        BingoController.OnWarp();
        FixGinsoEscape();
        Returning = true;
        Characters.Sein.Position = new Vector3(189f, -215f);
        Characters.Sein.Speed = new Vector3(0f, 0f);
        Characters.Ori.Position = new Vector3(190f, -210f);
        Scenes.Manager.SetTargetPositions(Characters.Sein.Position);
        UI.Cameras.Current.CameraTarget.SetTargetPosition(Characters.Sein.Position);
        UI.Cameras.Current.MoveCameraToTargetInstantly();
        ResetMistyState();
    }

    public static WorldEventsRuntime MistyState => World.Events.Find(MistySim);

    public static void ResetMistyState() {
        var state = MistyState;
        if (state.Value < 3) {
            state.Value = 1;
        } else if (state.Value is < 8 or > 10) {
            state.Value = 10;
        }

    }

    public static void DisableMistyVfxTriggers() {
        DisableMistyChangeTrigger("mistyWoodsGetTorch");
        DisableMistyChangeTrigger("mistyWoodsDocksB");
        DisableMistyChangeTrigger("mistyWoodsRopeBridge");
        DisableMistyChangeTrigger("mistyWoodsGetClimb");
        DisableMistyChangeTrigger("mistyWoodsCeilingClimbing");
        DisableMistyChangeTrigger("mistyWoodsMortarBash");
    }

    private static void DisableMistyChangeTrigger(string scene) {
        var obj = GameObject.Find($"/{scene}/*forestChangeSetup/*forestChangeTimeline/trigger");
        if (obj != null) {
            obj.SetActive(false);
        }
    }

    public static void TeleportAnywhere() {
        if (!Characters.Sein.Controller.CanMove || !Characters.Sein.Active) {
            return;
        }

        if (Characters.Sein.IsSuspended || UI.MainMenuVisible) {
            return;
        }

        if (TeleporterController.CanTeleport(null)) {
            var defaultTeleporter = "sunkenGlades";
            var closestTeleporter = Mathf.Infinity;

            var isInGlades = false;
            var isInGrotto = false;

            if (Scenes.Manager.CurrentScene.Scene.StartsWith("sunkenGlades")) {
                isInGlades = true;
            } else if (Scenes.Manager.CurrentScene.Scene.StartsWith("moonGrotto")) {
                isInGrotto = true;
            }

            foreach (var teleporter in TeleporterController.Instance.Teleporters) {
                if (teleporter.Activated) {
                    if (isInGlades && teleporter.Identifier == "sunkenGlades") {
                        defaultTeleporter = teleporter.Identifier;
                        break;
                    }

                    if (isInGrotto && teleporter.Identifier == "moonGrotto") {
                        defaultTeleporter = teleporter.Identifier;
                        break;
                    }

                    var distanceVector = teleporter.WorldPosition - Characters.Sein.Position;
                    if (distanceVector.sqrMagnitude < closestTeleporter) {
                        defaultTeleporter = teleporter.Identifier;
                        closestTeleporter = distanceVector.sqrMagnitude;
                    }
                }
            }

            TeleporterController.Show(defaultTeleporter);
            IsUsingRandomizerTeleportAnywhere = true;
        } else {
            printInfo("No #Spirit Wells# have been activated yet!");
        }
    }

    public static void FixGinsoEscape() {
        // This fixes the ginso escape after an alt-r.
        // Check alt-r fix disabled item.
        if (Characters.Sein.Inventory.GetRandomizerItem(1103) != 0) {
            return;
        }
        var ginsoTreeWorldEvent = new WorldEvents();
        ginsoTreeWorldEvent.MoonGuid = new MoonGuid(687998245, 1199897005, -1787166542, 576748618);
        ginsoTreeWorldEvent.DefaultValue = 23;
        var currentValue = World.Events.Find(ginsoTreeWorldEvent).Value;
        if (!Randomizer.Inventory.FinishedGinsoEscape && (currentValue == 21 || currentValue == 25)) {
            World.Events.Find(ginsoTreeWorldEvent).Value = 23;
            TriggerByString.Register("ResetginsoTreeResurrection");
            TriggerByString.Register("ResetginsoTreeWaterRisingBackground");
            TriggerByString.Register("ResetginsoTreeWaterRisingBtm");
            TriggerByString.Register("ResetginsoTreeWaterRisingMid");
            TriggerByString.Register("ResetginsoTreeWaterRisingEnd");
            return;
        }
        // If you rekindle and then alt-r you can do it before the values above are set.
        // So... starting waterless and immediately bailing out.
        SceneManagerScene scene = Scenes.Manager.GetSceneManagerScene("ginsoTreeResurrection");
        if (scene != null && scene.SceneRoot != null) {
            var startSequenceTransform = scene.SceneRoot.transform.FindChild("*heartResurrection/restoringHeartWaterRising/waterSequenceStartAction");
            var startSequence = startSequenceTransform.gameObject.GetComponent<ActionSequence>();
            if (startSequence.IsRunning) {
                World.Events.Find(ginsoTreeWorldEvent).Value = 23;
                TriggerByString.Register("ResetginsoTreeResurrection");
                TriggerByString.Register("ResetginsoTreeWaterRisingBackground");
                TriggerByString.Register("ResetginsoTreeWaterRisingBtm");
                TriggerByString.Register("ResetginsoTreeWaterRisingMid");
                TriggerByString.Register("ResetginsoTreeWaterRisingEnd");
            }
        }
    }

    //  more reliable hook for game end / credit starts
    public static void onNaruDestroyed() {
        if (Scenes.Manager.CurrentScene.Scene == "theSacrifice" && RandomizerStatsManager.Active) {
            RandomizerStatsManager.Finish();
            RandomizerSyncManager.SendGameComplete();
            RandomizerCreditsManager.Initialize();
        }
    }

    public static void showHint(RandomizerUI.Message message) {
        LastMessageCredits = false;
        PlayedGoodLuckOnce = false;
        Message = message.MessageString;
        MessageBgColor = message.BgColor;

        if (RandomizerSettings.Customization.MultiplePickupMessages) {
            RandomizerUI.Instance.QueueSideNotification(message);
        } else {
            MessageQueue.Enqueue(message);
            if (RandomizerUI.Instance != null) {
                RandomizerUI.Instance.RecordRecentNotification(message);
            }
        }
    }

    public static void printInfo(string message) {
        MessageQueue.Enqueue(RandomizerUI.Message.InfoMessage(message));
    }

    public static void printInfo(string message, int frames) {
        MessageQueue.Enqueue(RandomizerUI.Message.InfoMessage(message, frames / 60f));
    }

    // Stays up until something takes it down: for a message the player is meant to answer.
    public static void pinMessage(string message) {
        Pinned = message;
        pinnedBox = null;
        // the queue's leftover time would hold the box shut for seconds; this cannot wait
        clearMessage();
    }

    public static void unpinMessage() {
        if (Pinned == null) {
            return;
        }

        Pinned = null;
        pinnedBox = null;
        clearMessage();
    }

    public static bool MessagePinned { get { return Pinned != null; } }

    // The box is held open rather than shown again: its hide is put off every frame, so it
    // never replays its arrival. Anything else may take the screen; the pin returns after.
    private static void HoldPinned() {
        if (Pinned == null) {
            return;
        }

        if (pinnedBox != null && UI.Hints.CurrentHint == pinnedBox && pinnedBox.Visibility != null) {
            // re-arms the box's hide timer; its show curve has already finished, so nothing moves
            pinnedBox.Visibility.ShowMessageScreen();
            return;
        }

        // a higher hint layer can refuse us the box; do not ask every frame while it does
        if (Time.unscaledTime - pinnedTry < 0.25f) {
            return;
        }

        pinnedTry = Time.unscaledTime;
        ShowPinned();
    }

    private static float pinnedTry;

    private static void ShowPinned() {
        if (!HintsReady) {
            return;
        }

        MessageProvider.SetMessage(Bound(Pinned));
        var hush = Hush();
        pinnedBox = UI.Hints.Show(MessageProvider, HintLayer.Randomizer, 4f);
        if (hush != null) {
            hush.enabled = true;
        }

        if (pinnedBox != null) {
            pinnedBox.SetBackgroundColor(RandomizerUI.Message.VanillaBgColor);
        }
    }

    private static string Pinned;

    private static MessageBox pinnedBox;

    // [[Bind Name]] in any message becomes the key it is bound to.
    private static string Bound(string message) {
        if (message == null || message.IndexOf("[[") < 0) {
            return message;
        }

        var open = message.IndexOf("[[");
        while (open >= 0) {
            var close = message.IndexOf("]]", open + 2);
            if (close < 0) {
                break;
            }

            var action = message.Substring(open + 2, close - open - 2);
            message = message.Substring(0, open) + RandomizerRebinding.NameOf(action) + message.Substring(close + 2);
            open = message.IndexOf("[[");
        }

        return message;
    }

    // For a message that is no longer true: off the screen now, and out of the way of the next.
    public static void clearMessage() {
        UI.Hints.HideExistingHint(true);
        MessageQueueTime = 0f;
    }

    // For a message that comes back again and again: the box, without the noise.
    public static void printQuiet(string message, int frames) {
        var note = RandomizerUI.Message.InfoMessage(message, frames / 60f);
        note.Quiet = true;
        MessageQueue.Enqueue(note);
    }

    // The hint box plays a sound as it comes up, off the box's own SoundSource; a component
    // that is off when the box wakes never gets to.
    private static SoundSource Hush() {
        var hint = UI.MessageController == null ? null : UI.MessageController.HintMessage;
        var sound = hint == null ? null : hint.GetComponent<SoundSource>();
        if (sound == null || !sound.enabled) {
            return null;
        }

        sound.enabled = false;
        return sound;
    }

    public static void playLastMessage() {
        if (LastMessageCredits) {
            showCredits(Message, 5);
        } else if (Message == "Good luck on your rando!" || Message == "Good luck on your bingo!") {
            if (PlayedGoodLuckOnce) {
                var split = Message.Substring(0, Message.Length - 1).ToLower().Split(' ');
                var n = split.Count();
                while (n > 1) {
                    var k = unseededRandom.Next(n--);
                    var value = split[k];
                    split[k] = split[n];
                    split[n] = value;
                }

                split[0] = split[0][0].ToString().ToUpper() + split[0].Substring(1);
                var shuffled = String.Join(" ", split) + "!";
                MessageQueue.Enqueue(RandomizerUI.Message.PickupMessage(shuffled));
            } else {
                MessageQueue.Enqueue(RandomizerUI.Message.PickupMessage(Message));
            }

            PlayedGoodLuckOnce = true;
        } else {
            MessageQueue.Enqueue(new RandomizerUI.Message(Message, MessageBgColor));
        }
    }

    // Flushed once a second by Tick; locked because the logic thread logs too.
    private static readonly List<string> pendingLog = new List<string>();

    private static readonly object logGate = new object();

    private static readonly object flushGate = new object();

    public static void log(string message) {
        lock (logGate) {
            pendingLog.Add(DateTime.Now + ": " + message);
        }
    }

    public static void FlushLog() {
        // one writer at a time, in order: Unity's log callback flushes from any thread
        lock (flushGate) {
            string[] lines;
            lock (logGate) {
                if (pendingLog.Count == 0) {
                    return;
                }

                lines = pendingLog.ToArray();
                pendingLog.Clear();
            }

            try {
                File.AppendAllText("randomizer.log",
                    string.Join(Environment.NewLine, lines) + Environment.NewLine);
            } catch (Exception) {
                // a log line is never worth taking the game down for
            }
        }
    }

    public static bool WindRestored() {
        return Sein.World.Events.WindRestored && Scenes.Manager.CurrentScene != null && Scenes.Manager.CurrentScene.Scene != "forlornRuinsResurrection" && Scenes.Manager.CurrentScene.Scene != "forlornRuinsRotatingLaserFlipped";
    }

    public static void hintAndLog(float x, float y) {
        var message = (int)x + " " + (int)y;
        showHint(RandomizerUI.Message.PickupMessage(message));
        log(message);
    }

    public static void FixedUpdate() {
        RandomizerBoxes.FixedUpdate();
    }

    public static void OnGUI() {
        PracticeEditor.OnGUI();
    }

    public static void Update() {
        // before anything asks for a key's icon: the game caches a missing cap for the session
        RandomizerKeyIcons.Register();
        RandomizerHoldRing.Prepare();
        PracticeController.Tick();
        PracticeEditor.Update();

        PracticeSelect.Tick();
        RandomizerLobby.Tick();
        PracticeServer.Tick();
        RandomizerBoxes.Update();
        RandomizerPreloader.Tick();
        RandomizerDirtyWater.Tick();
        RandomizerEnemies.Tick();
        RandomizerMapLayers.Tick();
        RandomizerGhost.Update();
        UpdateMessages();
        UpdatePendingWin();
        RandomizerHoruResetAction.Tick();
        RandomizerDeathLink.Update();
        RandomizerTempResourceUI.EnsureRows();
        Tick();
        RandomizerSyncManager.Announce();
        RandomizerSyncManager.ReadSuspended();

        if (GameStateMachine.Instance?.CurrentState == GameStateMachine.State.Prologue) {
            RandomizerHints.TryShowPrologueHint();
            return;
        }

        if (Characters.Sein && SkillTreeManager.Instance != null && SkillTreeManager.Instance.NavigationManager.IsVisible) {
            if (Characters.Sein.IsSuspended) {
                SkillTreeManager.Instance.NavigationManager.FadeAnimator.SetParentOpacity(1f);
                UberPostProcess.Instance.SetDoBlur(true);
            } else {
                SkillTreeManager.Instance.NavigationManager.FadeAnimator.SetParentOpacity(RandomizerSettings.QOL.AbilityMenuOpacity);
                UberPostProcess.Instance.SetDoBlur(!RandomizerSettings.Accessibility.DisableMenuBlur);
            }
        }

        // parent opacity multiplies the menu's own fade, so 1.0 leaves the pause menu alone
        var pauseMenu = InventoryManager.Instance;
        if (pauseMenu != null && pauseMenu.NavigationManager.IsVisible && pauseMenu.NavigationManager.FadeAnimator) {
            pauseMenu.NavigationManager.FadeAnimator.SetParentOpacity(RandomizerSettings.QOL.PauseMenuOpacity);
        }

        if (Characters.Sein && !Characters.Sein.IsSuspended) {
            RandomizerBonus.Update();
            if (!ColorShift) {
                RandomizerColorManager.UpdateColors();
            }

            if (get(82) > 0 && Items.NightBerry != null) {
                Items.NightBerry.transform.position = NightBerryWarpPosition;
                set(82, 0);
            }

            if (RandomizerBonusSkill.LevelExplosionCooldown > 0) {
                RandomizerBonusSkill.LevelExplosionCooldown--;
                if (RandomizerBonusSkill.LevelExplosionCooldown > 10) {
                    Characters.Sein.Energy.SetCurrent(RandomizerBonusSkill.OldEnergy);
                    Characters.Sein.Mortality.Health.SetAmount(RandomizerBonusSkill.OldHealth);
                }
            }

            if (Chaos) {
                RandomizerChaosManager.Update();
            }

            // A practice save has none of the team's items and stands where its segment starts:
            // ticking would grant it the team's kit and hand the server that state as the player's.
            if (Sync && !PracticeController.InPracticeSave) {
                RandomizerSyncManager.Update();
            } else {
                RandomizerSyncManager.Idle();
            }

            if (Warping > 0) {
                if (DelayedWarp) {
                    DelayedWarp = false;
                    WarpTo(WarpTarget, Warping);
                } else {
                    Characters.Sein.Position = WarpTarget;
                    Characters.Sein.Speed = new Vector3(0f, 0f);
                    Characters.Ori.Position = new Vector3(WarpTarget.x, WarpTarget.y - 5);
                    var loading = false;
                    foreach (var sms in Scenes.Manager.ActiveScenes) {
                        if (sms.CurrentState == SceneManagerScene.State.Loading) {
                            loading = true;
                            break;
                        }
                    }

                    if (!loading) {
                        Warping--;
                    }

                    if (Warping == 0) {
                        TeleporterController.Landed(null);
                    }

                    if (Warping == 0 && SaveAfterWarp) {
                        GameController.Instance.CreateCheckpoint();
                        RandomizerStatsManager.OnSave(false);
                        GameController.Instance.SaveGameController.PerformSave();
                        SaveAfterWarp = false;
                    }
                }
            } else if (Returning) {
                Characters.Sein.Position = new Vector3(189f, -215f);
                if (Scenes.Manager.CurrentScene?.Scene == "sunkenGladesRunaway") {
                    Returning = false;
                }
            }

            // a practice save is not the run's to overwrite, nor a death the save to keep
            if (SaveSoon && Warping == 0 && !GameController.Instance.IsLoadingGame) {
                SaveSoon = false;
                if (!PracticeController.InPracticeSave && Characters.Sein.Mortality.Health.Amount > 0f) {
                    GameController.Instance.CreateCheckpoint();
                    GameController.Instance.SaveGameController.PerformSave();
                    GameController.Instance.PerformSaveGameSequence();
                }
            }
        }

        if (CreditsActive) {
            return;
        }

        // IsPressed clears its edge only on a call that finds the key up, so a bind skipped on
        // the frame it was pressed fires on the next one. Read every frame, whoever acts on it.
        var reload = RandomizerRebinding.ReloadSeed.IsPressed();
        if (PracticeKeys()) {
            return;
        }

        // Editing a segment: every other bind would change the world the boxes are drawn on,
        // so the practice ones above are all there is.
        if (PracticeEditor.Active) {
            return;
        }

        if (reload) {
            // a practice session is the seed's guest: throwing it away underneath one is not a run
            if (PracticeController.Active) {
                printInfo("Reload Seed is off during a practice session", 180);
                return;
            }

            initialize();
            if (RandomizerSettings.Dev) {
                log("Reset and loaded seed: " + SeedMeta);
            }

            showSeedInfo();
            return;
        }

        if (Characters.Sein) {
            if (RandomizerRebinding.GrantTestPickup.IsPressed()) {
                RandomizerAutoplayer.GrantTestPickup();
                return;
            }

            if (RandomizerRebinding.SpawnEcho.IsPressed()) {
                RandomizerGhost.SpawnEcho();
                return;
            }

            if (RandomizerRebinding.ClearAllEchoes.IsPressed()) {
                RandomizerGhost.ClearEchoes();
                return;
            }

            if (RandomizerRebinding.ShowStats.IsPressed()) {
                RandomizerStatsManager.ShowStats(10);
                if (BingoController.Active) {
                    log("Current bingo state: \n" + BingoController.GetJson());
                }

                return;
            }

            if (RandomizerRebinding.ListTrees.IsPressed()) {
                MessageQueueTime = 0;
                RandomizerTrackedDataManager.ListTrees();
                return;
            }

            if (RandomizerRebinding.ListRelics.IsPressed()) {
                MessageQueueTime = 0;
                RandomizerTrackedDataManager.ListRelics();
                return;
            }

            if (RandomizerRebinding.ListMapAltars.IsPressed()) {
                MessageQueueTime = 0;
                RandomizerTrackedDataManager.ListMapstones();
                return;
            }

            if (RandomizerRebinding.ListTeleporters.IsPressed()) {
                MessageQueueTime = 0;
                RandomizerTrackedDataManager.ListTeleporters();
                return;
            }

            if (RandomizerRebinding.ShowBonuses.IsPressed()) {
                RandomizerBonus.ListBonuses();
                return;
            }

            if (RandomizerRebinding.BonusSwitch.IsPressed()) {
                RandomizerBonusSkill.SwitchBonusSkill();
                return;
            }

            if (RandomizerRebinding.BonusToggle.IsPressed()) {
                RandomizerBonusSkill.ActivateBonusSkill();
                return;
            }

            if (RandomizerRebinding.Bonus1.IsPressed()) {
                RandomizerBonusSkill.BonusSkillSlot(0);
                return;
            }

            if (RandomizerRebinding.Bonus2.IsPressed()) {
                RandomizerBonusSkill.BonusSkillSlot(1);
                return;
            }

            if (RandomizerRebinding.Bonus3.IsPressed()) {
                RandomizerBonusSkill.BonusSkillSlot(2);
                return;
            }

            if (RandomizerRebinding.Bonus4.IsPressed()) {
                RandomizerBonusSkill.BonusSkillSlot(3);
                return;
            }

            if (RandomizerRebinding.Bonus5.IsPressed()) {
                RandomizerBonusSkill.BonusSkillSlot(4);
                return;
            }

            if (RandomizerRebinding.Bonus6.IsPressed()) {
                RandomizerBonusSkill.BonusSkillSlot(5);
                return;
            }

            if (RandomizerRebinding.Bonus7.IsPressed()) {
                RandomizerBonusSkill.BonusSkillSlot(6);
                return;
            }

            if (RandomizerRebinding.Bonus8.IsPressed()) {
                RandomizerBonusSkill.BonusSkillSlot(7);
                return;
            }

            if (RandomizerRebinding.Bonus9.IsPressed()) {
                RandomizerBonusSkill.BonusSkillSlot(8);
                return;
            }
        }

        if (RandomizerRebinding.ReturnToStart.IsPressed() && Characters.Sein && !SafeIsBashing && Warping <= 0) {
            if (CanWarp > 0 && Vector3.Distance(WarpSource, Characters.Sein.Position) < 7) {
                WarpTo(WarpTarget, 15);
                CanWarp = 0;
                return;
            }

            if (AltRDisabled || RandomizerBonus.AltRDisabled()) {
                printInfo("Return to start is disabled!");
                return;
            }

            if (get(1104) > 0) {
                returnToStart();
            } else {
                TeleportAnywhere();
            }

            return;
        }

        if (RandomizerRebinding.ShowProgress.IsPressed() && Characters.Sein) {
            MessageQueueTime = 0;
            showProgress();
            return;
        }

        if (RandomizerRebinding.ColorShift.IsPressed()) {
            var obj = "Color shift enabled";
            if (ColorShift) {
                obj = "Color shift disabled";
            } else {
                changeColor();
            }

            ColorShift = !ColorShift;
            printInfo(obj);
        }

        if (RandomizerRebinding.ShowKeysanityProgress.IsPressed()) {
            Keysanity.ShowKeyProgress();
        }

        if (RandomizerRebinding.ToggleChaos.IsPressed() && Characters.Sein) {
            if (Chaos) {
                showChaosMessage("Chaos deactivated");
                Chaos = false;
                RandomizerChaosManager.ClearEffects();
                return;
            }

            showChaosMessage("Chaos activated");
            Chaos = true;
        } else if (RandomizerRebinding.ChaosVerbosity.IsPressed() && Chaos) {
            ChaosVerbose = !ChaosVerbose;
            if (ChaosVerbose) {
                showChaosMessage("Chaos messages enabled");
                return;
            }

            showChaosMessage("Chaos messages disabled");
        } else {
            if (RandomizerRebinding.ForceChaosEffect.IsPressed() && Chaos && Characters.Sein) {
                RandomizerChaosManager.SpawnEffect();
            }
        }
    }

    public static void showChaosEffect(string message) {
        if (ChaosVerbose) {
            printInfo(message);
        }
    }

    public static void showChaosMessage(string message) {
        printInfo(message);
    }

    // the bought Archipelago hint if any, else the seed's baked zone (often "MIA")
    public static string StompHint() {
        return RandomizerMW.ApHintOr(StompSlot, StompZone);
    }

    public static string GrenadeHint() {
        return RandomizerMW.ApHintOr(GrenadeSlot, GrenadeZone);
    }

    public static void showProgress() {
        try {
            var text = "";
            var g = "";
            if (ForceTrees || CluesMode) {
                var trees = RandomizerBonus.SkillTreeProgression();
                g = trees >= 10 ? "$" : "";
                text += $"{g}Trees ({trees}/10){g}  ";
            }

            if (WorldTour && Characters.Sein) {
                var relics = get(402);
                g = relics >= RelicCount ? "$" : "";
                text += $"{g}Relics ({relics}/{RelicCount}){g}  ";
            }

            var maps = RandomizerBonus.MapStoneProgression();
            g = maps >= 9 ? "$" : "";
            text += $"{g}Maps ({maps}/9){g}  ";
            var pickups = get(1600);
            g = pickups >= 256 ? "$" : "";

            text += $"{g}Total ({pickups}/256){g}\n";
            if (CluesMode) {
                text += RandomizerClues.GetClues();
            } else if (Shards) {
                if (Keys.GinsoTree) {
                    text += $"*WV ({RandomizerBonus.WaterVeinShards()}/3)*  ";
                } else {
                    text += $"*WV* ({RandomizerBonus.WaterVeinShards()}/3)  ";
                }

                if (Keys.ForlornRuins) {
                    text += $"#GS ({RandomizerBonus.GumonSealShards()}/3)#  ";
                } else {
                    text += $"#GS# ({RandomizerBonus.GumonSealShards()}/3)  ";
                }

                if (Keys.MountHoru) {
                    text += $"@SS ({RandomizerBonus.SunstoneShards()}/3)@  ";
                } else {
                    text += $"@SS@ ({RandomizerBonus.SunstoneShards()}/3)  ";
                }
            } else // the below is ugly code, but otoh it's also code that will only run for people who are playing clueless shardless seeds, and. :orishrug: they had it coming, or something.
            {
                text += $"*WV{(Keys.GinsoTree ? ": Found*" : "*: ????")}  #GS{(Keys.ForlornRuins ? ": Found#" : "#: ????")}  @SS{(Keys.MountHoru ? ": Found@" : "@: ????")}";
            }

            if (fragsEnabled) {
                var frags = RandomizerBonus.WarmthFrags();
                g = frags >= fragKeyFinish ? "$" : "";
                text += $" {g}Frags: ({RandomizerBonus.WarmthFrags()}/{fragKeyFinish}){g}";
            }

            if (RandomizerBonus.ForlornEscapeHint()) {
                var s = "";
                var g_color = "";
                if (Characters.Sein) {
                    s = Characters.Sein.PlayerAbilities.HasAbility(AbilityType.Stomp) ? "$" : "";
                    g = Characters.Sein && Characters.Sein.PlayerAbilities.HasAbility(AbilityType.Grenade) ? "$" : "";
                }

                text += $"\n{s}Stomp: {StompHint()}{s}{g}    Grenade: {GrenadeHint()}{g}";
            }

            printInfo(text);
        } catch (Exception e) {
            LogError("ShowProgress: " + e.Message);
        }
    }

    public static void showSeedInfo() {
        var problem = SeedFormatProblem;
        if (problem != null) {
            log($"seed format {SeedFormat}, this dll reads {MIN_SEED_FORMAT}-{MAX_SEED_FORMAT}");
            MessageQueue.Enqueue(new RandomizerUI.Message(problem, RandomizerUI.Message.ErrorBgColor, 8f));
            return;
        }

        var seedInfo = "v" + VERSION;
        seedInfo += "- seed loaded: " + DisplayMeta();
        // both default files present and nothing handed in: say which one won
        if (IsDefaultSeedFilePath(SeedFilePath) && File.Exists("randomizer.bfr") && File.Exists("randomizer.dat")) {
            seedInfo = SeedFilePath + " - " + seedInfo;
        }

        printInfo(seedInfo);
    }

    public static string SeedFormatProblem {
        get {
            if (SeedFormat > MAX_SEED_FORMAT) {
                return "Error: loaded seed requires a newer DLL.\nPlease update from the title screen.";
            }

            if (SeedFormat < MIN_SEED_FORMAT) {
                return "Error: loaded seed is too old for this DLL.\nPlease roll a new seed or inform the author.";
            }

            return null;
        }
    }

    public static void changeColor() {
        if (Characters.Sein) {
            Characters.Sein.PlatformBehaviour.Visuals.SpriteRenderer.material.color = new Color(FixedRandom.Values[0], FixedRandom.Values[1], FixedRandom.Values[2], 0.5f);
        }
    }

    // Held until Ori is upright and in control. Survives initialize(); NewGameAction clears it.
    public static void QueueWinMessage(string message) {
        PendingWinMessage = message;
        WinMessageStableFrames = 0;
    }

    public static void UpdatePendingWin() {
        if (PendingWinMessage == null) {
            return;
        }

        var stable = Characters.Sein && Characters.Sein.Active && Characters.Sein.Controller.CanMove
            && !Characters.Sein.IsSuspended && !UI.MainMenuVisible;
        // a run of stable frames: CanMove returns before the respawn fade ends
        WinMessageStableFrames = stable ? WinMessageStableFrames + 1 : 0;
        if (WinMessageStableFrames >= 60) {
            PrintImmediately(PendingWinMessage, 15, false, true, false);
            PendingWinMessage = null;
        }
    }

    // The binds practice keeps for itself. They run before every other bind and are the only
    // ones left while the editor is up.
    private static bool PracticeKeys() {
        if (!Characters.Sein) {
            return false;
        }

        if (RandomizerRebinding.OpenPracticeMenu.IsPressed()) {
            PracticeMenu.Open();
            return true;
        }

        if (RandomizerRebinding.CreatePracticeSegment.IsPressed()) {
            PracticeEditor.Create();
            return true;
        }

        if (RandomizerRebinding.CreatePracticeSegmentWithSeed.IsPressed()) {
            PracticeEditor.Create(true);
            return true;
        }

        if (RandomizerRebinding.EditSeedBoxes.IsPressed()) {
            PracticeEditor.ToggleSeed();
            return true;
        }

        if (RandomizerRebinding.OpenPracticeEditorPage.IsPressed()) {
            if (!PracticeServer.Open()) {
                printInfo("Refreshed the editor page you already have open", 180);
            }

            return true;
        }

        // shares Alt+L with Reload Seed, which is off during a session and in the seed editor anyway
        if (RandomizerRebinding.RetryPracticeSegment.IsPressed()) {
            if (PracticeController.Active) {
                PracticeController.RetryOrStart();
                return true;
            }

            if (PracticeEditor.Seed) {
                PracticeEditor.LeaveUnsaved();
                return true;
            }
        }

        return false;
    }

    // a hint shown before the game's screen anchors load makes a bare stand-in, and the real ones then destroy themselves
    private static bool HintsReady {
        get {
            if (!screenAnchors) {
                var found = UnityEngine.Object.FindObjectOfType<OnScreenPositions>();
                screenAnchors = found && found.TopCenterTransform ? found : null;
            }

            return screenAnchors;
        }
    }

    private static OnScreenPositions screenAnchors;

    public static void UpdateMessages() {
        if (MessageQueueTime <= 0f) {
            if (MessageQueue.Count == 0) {
                HoldPinned();
                return;
            }

            if (!HintsReady) {
                return;
            }

            var queueItem = MessageQueue.Dequeue();
            var message = Bound(queueItem.MessageString);
            MessageQueueTime += queueItem.BaseDuration * 0.5f;
            MessageBgColor = queueItem.BgColor;
            if (message != "") {
                MessageProvider.SetMessage(message);
                var hush = queueItem.Quiet ? Hush() : null;
                var msgBox = UI.Hints.Show(MessageProvider, HintLayer.Randomizer, queueItem.BaseDuration + 1f);
                if (hush != null) {
                    hush.enabled = true;
                }

                // null while a story message or a higher hint layer holds the screen
                if (msgBox != null) {
                    msgBox.SetBackgroundColor(MessageBgColor);
                }
            }
        }

        MessageQueueTime -= Time.unscaledDeltaTime;
    }

    public static void OnDeath() {
        RandomizerBonusSkill.OnDeath();
        RandomizerStatsManager.OnDeath();
        RandomizerDeathLink.OnDeath();
        PracticeController.OnDeath();

        if (IsUsingRandomizerTeleportAnywhere) {
            TeleporterController.Instance.CancelTeleport();
            UI.Menu.HideMenuScreen();
        }
    }

    public static void OnGameSerializeLoad() {
        ResetTrackerCount = 0;
        RandomizerStatsManager.MoveOldBlock();
        // DebugMenuB serializes its own copy of this, so a load can drop what the
        // pickup granted. Only ever turn it on -- the debug menu's own toggle stays
        // usable as the off switch.
        if (Characters.Sein && Characters.Sein.Inventory != null && Characters.Sein.Inventory.GetRandomizerItem(1107) > 0) {
            DebugMenuB.DebugControlsEnabled = true;
        }

        if (Characters.Sein && Characters.Sein.Inventory != null) {
            RandomizerEnemies.Want(RandomizerBonusSkill.Pokeball - 1);
        }

        if (Scenes.Manager.CurrentScene?.Scene != "titleScreenSwallowsNest") {
            RandomizerTrackedDataManager.Reset();
            RandomizerTrackedDataManager.UpdateBitfields();

            RandomizerLocationManager.UpdateReachable();
        }
    }

    public static void OnSave() {
        RandomizerBonusSkill.OnSave();
    }

    public static bool canFinalEscape() {
        return canFinalEscape(true);
    }

    // goal modes on and not yet met; the Horu gate and the map's objective line share these
    public static int RelicsFound => get(402);
    public static bool RelicsShort => WorldTour && RelicsFound < RelicCount;
    public static bool TreesShort => ForceTrees && RandomizerBonus.SkillTreeProgression() < 10;
    public static bool FragsShort => fragsEnabled && RandomizerBonus.WarmthFrags() < fragKeyFinish;
    public static bool MapsShort => ForceMaps && RandomizerBonus.MapStoneProgression() < 9;

    public static bool canFinalEscape(bool verbose) {
        if (FragsShort) {
            if (verbose) {
                printInfo(
                    string.Concat(
                        "Frags: (",
                        RandomizerBonus.WarmthFrags().ToString(),
                        "/",
                        fragKeyFinish.ToString(),
                        ")"
                    )
                );
            }

            return false;
        }

        if (RelicsShort) {
            if (verbose) {
                printInfo("Relics (" + RelicsFound + "/" + RelicCount + ")");
            }

            return false;
        }

        if (TreesShort) {
            if (verbose) {
                printInfo("Trees (" + RandomizerBonus.SkillTreeProgression() + "/10)");
            }

            return false;
        }

        if (MapsShort) {
            if (verbose) {
                printInfo("Maps (" + RandomizerBonus.MapStoneProgression() + "/9)");
            }

            return false;
        }

        return true;
    }

    public static void EnterDoor(Vector3 position) {
        if (!Entrance) {
            return;
        }

        if (DoorKeyAt(position, out var key)) {
            UseDoor(key);
            return;
        }

        printInfo("Error using door at " + (int)position.x + ", " + (int)position.y);
    }

    // a door's line is keyed on its grid cell: the one Ori stands in, or one near it
    public static bool DoorKeyAt(Vector3 position, out int key) {
        var num = (int)(Math.Floor((int)position.x / GridFactor) * GridFactor) * 10000 + (int)(Math.Floor((int)position.y / GridFactor) * GridFactor);
        key = num;
        if (DoorTable.ContainsKey(key)) {
            return true;
        }

        for (var i = -1; i <= 1; i++) {
            for (var j = -1; j <= 1; j++) {
                key = num + (int)GridFactor * (10000 * i + j);
                if (DoorTable.ContainsKey(key)) {
                    return true;
                }
            }
        }

        for (var k = -2; k <= 2; k += 4) {
            for (var l = -1; l <= 1; l++) {
                key = num + (int)GridFactor * (10000 * k + l);
                if (DoorTable.ContainsKey(key)) {
                    return true;
                }
            }
        }

        return false;
    }

    private static void UseDoor(int key) {
        Characters.Sein.Position = (Vector3)DoorTable[key];
        RandomizerEntrances.Used(key);
    }

    public static int ordHash(string s) {
        var num = 0;
        foreach (var c in s) {
            num += c;
        }

        return num;
    }

    public static void PrintImmediately(string text, int seconds, bool mute, bool setMessage, bool devOnly) {
        Print(text, seconds, mute, setMessage, devOnly, true);
    }

    public static void Print(string text, int seconds, bool mute, bool setMessage, bool devOnly, bool immediate) {
        if (devOnly && !RandomizerSettings.Dev) {
            return;
        }

        // before the UI exists a message can only brick the boot; the log keeps it
        if (MessageQueue == null || MessageProvider == null) {
            log(text);
            return;
        }

        if (immediate && HintsReady) {
            MessageProvider.SetMessage(text);
            var hush = mute ? Hush() : null;
            UI.Hints.Show(MessageProvider, HintLayer.Randomizer, seconds);
            if (hush != null) {
                hush.enabled = true;
            }

            if (setMessage) {
                Message = text;
                MessageBgColor = RandomizerUI.Message.VanillaBgColor;
                LastMessageCredits = true;
            }
        } else {
            MessageQueue.Enqueue(RandomizerUI.Message.InfoMessage(text, seconds));
            LastMessageCredits = false;
        }
    }

    public static void LogError(string errorText) {
        log(errorText);
        FlushLog();
        PrintImmediately(errorText, 15, false, false, true);
    }

    public static void showCredits(string text, int seconds) {
        PrintImmediately(text, seconds, true, true, false);
    }

    private static bool s_cursorConfined;

    // confined only while Ori is the foreground window, so a tab-out frees the cursor
    private static void UpdateCursorLock(bool reapply) {
        var confine = RandomizerSettings.QOL.CursorLock && SaveSlotsUI.WindowInFront;
        if (confine != s_cursorConfined || confine && reapply) {
            Cursor.lockState = confine ? CursorLockMode.Confined : CursorLockMode.None;
            s_cursorConfined = confine;
        }
    }

    public static void Tick() {
        try {
            // ahead of the prologue return: the run's clock starts at New Game
            RandomizerStatsManager.IncTime();
            var old_tick = LastTick;
            LastTick = DateTime.Now.Ticks % 10000000L;
            UpdateCursorLock(LastTick < old_tick);
            if (LastTick < old_tick) {
                if (GameStateMachine.Instance?.CurrentState == GameStateMachine.State.Prologue) {
                    return;
                }

                BingoController.Tick();
                if (CanWarp > 0) {
                    CanWarp--;
                }

                if (RepeatableCooldown > 0) {
                    RepeatableCooldown--;
                }

                if (RandomizerStatsManager.StatsTimer > 0) {
                    RandomizerStatsManager.StatsTimer--;
                }

                FlushLog();
                if (Scenes.Manager.CurrentScene != null) {
                    var scene = Scenes.Manager.CurrentScene.Scene;
                    if (scene == "thornfeltSwampActTwoStart" && NeedGinsoEscapeCleanup) {
                        try {
                            GameController.Instance.CreateCheckpoint();
                            RandomizerStatsManager.OnSave(false);
                            GameController.Instance.SaveGameController.PerformSave();
                            GameController.Instance.SaveGameController.PerformLoad();
                        } catch (Exception e) {
                            LogError("GinsoEscapeCleanup: " + e.Message);
                        }

                        NeedGinsoEscapeCleanup = false;
                    }

                    if (scene == "titleScreenSwallowsNest") {
                        ResetTrackerCount++;
                        if (ResetTrackerCount > 10) {
                            RandomizerTrackedDataManager.Reset();
                            ResetTrackerCount = 0;
                        }

                        if (RandomizerCreditsManager.CreditsDone) {
                            RandomizerCreditsManager.CreditsDone = false;
                        }
                    } else if (scene == "forlornRuinsNestC" && get(1105) == 0) {
                        RandomizerBonus.UpgradeID(81);
                    } else if (scene == "creditsScreen") {
                        if (!CreditsActive && !RandomizerCreditsManager.CreditsDone) {
                            CreditsActive = true;
                        }
                    }
                }

                if (CreditsActive && !RandomizerCreditsManager.CreditsDone) {
                    RandomizerCreditsManager.Tick();
                }

                if (Characters.Sein) {
                    if (!Characters.Sein.IsSuspended && Scenes.Manager.CurrentScene != null) {
                        if (GoalModeFinish && RandomizerSyncManager.NetworkFree && canFinalEscape(false)) {
                            RandomizerBonusSkill.UnlockCreditWarp("Goal mode(s) completed!");
                        }

                        RandomizerTrackedDataManager.UpdateBitfields();
                        RandomizerColorManager.UpdateHotColdTarget();

                        // grant only where a player could: not suspended, not mid-scene-load
                        RandomizerAutoplayer.Tick();
                        // a warp it just dropped has unloaded the scene the checks below read
                        if (Scenes.Manager.CurrentScene == null) {
                            return;
                        }

                        if (Characters.Sein.Position.y > 935f && Inventory.FinishedGinsoEscape && Scenes.Manager.CurrentScene.Scene == "ginsoTreeWaterRisingEnd") {
                            if (SafeIsBashing) {
                                Characters.Sein.Abilities.Bash.CancelBash();
                            }

                            Characters.Sein.Position = new Vector3(750f, -120f);
                            return;
                        }

                        if (Scenes.Manager.CurrentScene.Scene == "catAndMouseResurrectionRoom" && !canFinalEscape()) {
                            if (Entrance) {
                                EnterDoor(new Vector3(-242f, 489f));
                                return;
                            }

                            Characters.Sein.Position = new Vector3(20f, 105f);
                            return;
                        }

                        if (!Characters.Sein.Controller.CanMove && Scenes.Manager.CurrentScene.Scene == "moonGrottoGumosHideoutB") {
                            LockedCount++;
                            if (LockedCount >= 4) {
                                GameController.Instance.ResetInputLocks();
                                return;
                            }
                        } else {
                            LockedCount = 0;
                        }
                    }

                    // the controller is gone for a moment around a warp
                    if (RandomizerSyncManager.NetworkFree && TeleporterController.Instance != null) {
                        foreach (var gameMapTP in TeleporterController.Instance.Teleporters) {
                            if (gameMapTP.Activated) {
                                continue;
                            }

                            if (gameMapTP.Identifier == "ginsoTree" && get(1024) == 1 && (RandomizerBonus.WaterVeinShards() >= 2 || RandomizerClues.IsClueActive("WV"))) {
                                TeleporterController.Activate(TeleportTable["Ginso"].ToString(), false);
                                if (RandomizerSettings.Customization.MultiplePickupMessages) {
                                    RandomizerSwitch.PickupMessage("*Ginso teleporter activated*");
                                } else {
                                    MessageQueue.Enqueue(RandomizerUI.Message.PickupMessage("*Ginso teleporter activated*"));
                                }
                            } else if (gameMapTP.Identifier == "forlorn" && get(1025) == 1 && (RandomizerBonus.GumonSealShards() >= 2 || RandomizerClues.IsClueActive("GS"))) {
                                TeleporterController.Activate(TeleportTable["Forlorn"].ToString(), false);
                                if (RandomizerSettings.Customization.MultiplePickupMessages) {
                                    RandomizerSwitch.PickupMessage("#Forlorn teleporter activated#");
                                } else {
                                    MessageQueue.Enqueue(RandomizerUI.Message.PickupMessage("#Forlorn teleporter activated#"));
                                }
                            } else if (gameMapTP.Identifier == "mountHoru" && get(1026) == 1 && (RandomizerBonus.SunstoneShards() >= 2 || RandomizerClues.IsClueActive("SS"))) {
                                TeleporterController.Activate(TeleportTable["Horu"].ToString(), false);
                                if (RandomizerSettings.Customization.MultiplePickupMessages) {
                                    RandomizerSwitch.PickupMessage("@Horu teleporter activated@");
                                } else {
                                    MessageQueue.Enqueue(RandomizerUI.Message.PickupMessage("@Horu teleporter activated@"));
                                }
                            }
                        }
                    }

                    TeleporterController.RetireGladesRescue();
                }
            }
        } catch (Exception e2) {
            LogError("Tick: " + e2.Message);
            log("Tick: " + e2);
        }
    }

    public static Vector3 HashKeyToVector(int key) {
        if (key >= 0) {
            if (key % 10000 > 5000) {
                return new Vector3(key / 10000f, -(float)(10000 - key % 10000));
            }

            return new Vector3(key / 10000f, key % 10000);
        }

        if (-key % 10000 > 5000) {
            return new Vector3(key / 10000f, 10000 - -(float)key % 10000);
        }

        return new Vector3(key / 10000f, -(-(float)key % 10000));
    }

    public static bool RepeatableCheck() {
        if (RepeatableCooldown <= 0) {
            RepeatableCooldown = 2;
            return true;
        }

        return false;
    }

    private static string cct(IEnumerable<char> cs) => new String(cs.ToArray());

    public static bool ParseFlags(string seed, string[] rawFlags) {
        var doBingo = false;

        foreach (var rawFlag in rawFlags) {
            var flag = rawFlag.ToLower();

            if (flag == "ohko") {
                OHKO = true;
            } else if (flag == "race") {
                SeedMeta = $"{String.Join(",", rawFlags.Select(f => f.ToLower().StartsWith("sync") ? "Sync" + cct(f.Skip(f.IndexOf('.') - 1)) : f).ToArray())}|{cct(seed.Skip(1).SkipWhile(c => Char.IsLower(c)))}"; // yeah that's right we're LINQ wizards baby anyways this is just a bit of censorship to make things a bit harder for people trying to cheat
            } else if (flag.StartsWith("worldtour")) {
                WorldTour = true;
                if (flag.Contains("=")) {
                    RelicCountOverride = true;
                    RelicCount = int.Parse(flag.Substring(10));
                }
            } else if (flag.StartsWith("sync")) {
                Sync = true;
                SyncId = flag.Substring(4);
                RandomizerSyncManager.Initialize();
            } else if (flag.StartsWith("frags/")) {
                fragsEnabled = true;
                var fragParams = flag.Split('/');
                maxFrags = int.Parse(fragParams[2]);
                fragKeyFinish = int.Parse(fragParams[1]);
            } else if (flag.StartsWith("mode=")) {
                var modeStr = flag.Substring(5).ToLower();
                int syncMode;
                if (modeStr == "shared") {
                    syncMode = 1;
                } else if (modeStr == "none") {
                    syncMode = 4;
                } else if (modeStr == "multiworld") {
                    syncMode = 5;
                } else if (!int.TryParse(modeStr, out syncMode)) {
                    // the client tells only multiworld apart; SplitShards and Bingo games sync like none
                    syncMode = 4;
                }

                SyncMode = syncMode;
            } else if (flag == "bingo") {
                doBingo = true;
            } else if (flag == "mpwait") {
                MPWait = true;
            } else if (flag == "noextraexp") {
                IgnoreEnemyExp = true;
            } else if (flag == "0xp") {
                IgnoreEnemyExp = true;
                ZeroXP = true;
            } else if (flag == "nobonus") {
                BonusActive = false;
            } else if (flag == "forcetrees") {
                ForceTrees = true;
            } else if (flag == "forcemaps") {
                ForceMaps = true;
            } else if (flag == "clues") {
                CluesMode = true;
            } else if (flag == "shards") {
                Shards = true;
            } else if (flag == "entrance") {
                Entrance = true;
            } else if (flag == "closeddungeons") {
                OpenMode = false;
            } else if (flag == "openworld") {
                OpenWorld = true;
            } else if (flag.StartsWith("hotcold=")) {
                HotCold = true;
                HotColdTypes = new HashSet<string>(rawFlag.Substring(8).Split('+').ToList());
            } else if (flag.StartsWith("sense=")) {
                HotColdTypes = new HashSet<string>(rawFlag.Substring(6).Split('+').ToList());
            } else if (flag == "noaltr") {
                AltRDisabled = true;
            } else if (flag == "stomptriggers") {
                StompTriggers = true;
            } else if (flag == "goalmodefinish") {
                GoalModeFinish = true;
            } else if (flag == "orbwarp") {
                AllowOrbWarps = true;
            } else if (flag == "inlogicwarps") {
                InLogicWarps = true;
            } else if (flag == "cluelockedtps") {
                TeleportersLockedByClues = true;
            } else if (flag == "deathlink") {
                RandomizerDeathLink.Enabled = true;
            } else if (flag == "keysanity") {
                Keysanity.IsActive = true;
            } else if (flag == "enhanced") {
                EnhancedMode = true;
            } else if (flag == "vanillarespawns") {
                VanillaRespawns = true;
            } else if (flag == "enemyrando") {
                RandomizerEnemies.Active = true;
            } else if (flag.StartsWith("share=") || flag.StartsWith("shared=")) {
                ShareSaves = flag.Substring(flag.IndexOf('=') + 1).Split('+').Contains("saves");
            }

            if (flag == "seintalks") {
                EnhancedSeinInSeed = true;
            }
        }

        return doBingo;
    }

    public static void GetSenseFromSeedLine(int coords, string code, string id, string area) {
        // Prepare sense information, but not for pickups at spawn, and we only need at most 1 addition for each coordinate.
        if (coords == 2) {
            return;
        }

        // sense classifies a cross-world line by the item it carries, not by the MW wrapper
        if (code == "MW" && RandomizerItems.Inner(id, PlayerCount, out var innerCode, out var innerId)) {
            GetSenseFromSeedLine(coords, innerCode, innerId, area);
            return;
        }

        // past EV|5 are plando's world-state switches, which sense has no business finding
        if (code == "EV" && int.TryParse(id, out var ev) && ev > 5) {
            return;
        }

        if (HotColdTypes.Contains(code) || HotColdTypes.Any(t => (code + id).StartsWith(t))) {
            if (Math.Abs(coords) > 100) {
                if (!HotColdItems.ContainsKey(coords)) {
                    HotColdItems.Add(coords, new RandomizerHotColdItem(HashKeyToVector(coords), HotColdSaveId));
                    HotColdSaveId++;
                }
            } else {
                if (!HotColdMaps.Contains(coords)) {
                    HotColdMaps.Add(coords);
                }

                if (!HotColdMapsWithFrags.Contains(coords)) {
                    HotColdMapsWithFrags.Add(coords);
                }
            }
        } else if (code == "MS") {
            if (Math.Abs(coords) > 100) {
                if (!HotColdFrags.ContainsKey(coords)) {
                    HotColdFrags.Add(coords, new RandomizerHotColdItem(HashKeyToVector(coords), HotColdSaveId));
                    HotColdSaveId++;
                }
            } else {
                if (!HotColdMapsWithFrags.Contains(coords)) {
                    HotColdMapsWithFrags.Add(coords);
                }
            }
        }
    }

    // "//key: value" or "//key=value" lines after the flagline; unknown keys are ignored
    public static void ParseMetaLine(string meta) {
        // "// SEED_FORMAT: n" -- seed file layout, not a dll version
        if (meta.ToLower().StartsWith("seed_format:")) {
            if (int.TryParse(meta.Substring("seed_format:".Length).Trim(), out var format)) {
                SeedFormat = format;
            }

            return;
        }

        if (meta.ToLower().StartsWith("players:")) {
            int.TryParse(meta.Substring("players:".Length).Trim(), out PlayerCount);
            return;
        }

        if (meta.ToLower().StartsWith("enemies=")) {
            RandomizerEnemies.ParseOptions(meta.Substring("enemies=".Length));
            return;
        }

        if (meta.ToLower().StartsWith("enemyrolls=")) {
            RandomizerEnemies.SetRolls(meta.Substring("enemyrolls=".Length));
            return;
        }

        if (meta.ToLower().StartsWith("enemymults=")) {
            RandomizerEnemies.SetMults(meta.Substring("enemymults=".Length));
            return;
        }

        if (meta.ToLower().StartsWith("enemyshut=")) {
            RandomizerLocationManager.ShutPaths = Protogen.OriParse.ReadShut(meta.Substring("enemyshut=".Length));
            return;
        }

        if (meta.ToLower().StartsWith("keytiers=")) {
            // per-door thresholds for exported-keystone seeds, positional
            // (0 = door absent); a malformed line just disables tiers
            try {
                var tierParts = meta.Substring("keytiers=".Length).Split('+');
                var tiers = new int[tierParts.Length];
                for (var ti = 0; ti < tierParts.Length; ti++) {
                    tiers[ti] = int.Parse(tierParts[ti]);
                }

                RandomizerLocationManager.KeyTiers = tiers;
            } catch (Exception) {
                RandomizerLocationManager.KeyTiers = null;
            }
        }
    }

    public static void GetDataFromSeedLine(int coords, string code, string id, string area) {
        int.TryParse(id, out var id_number);
        // If we are processing a repeatable or multipickup recur over items in them.
        if (code == "RP" || code == "MU") {
            // Check the full pickup code + id for sense. This is for sense=MUEC cases. Otherwise processed in the recursion.
            GetSenseFromSeedLine(coords, code, id, area);
            foreach (var action in new RandomizerAction(code, id).Decompose()) {
                GetDataFromSeedLine(coords, action.Action, action.Value.ToString(), area);
            }

            return;
        }

        GetSenseFromSeedLine(coords, code, id, area);

        if (code == "WT") {
            RelicZoneLookup[id] = area;
            if (!RelicCountOverride) {
                RelicCount++;
            }
        }

        if (code == "EN") {
            // door entries are coord|EN|targetX|targetY
            int.TryParse(area, out var doorY);
            DoorTable[coords] = new Vector3(id_number, doorY);
        }

        if (code == "SK") {
            if (id_number == 51) {
                GrenadeZone = area;
            } else if (id_number == 4) {
                StompZone = area;
            }
        }

        // the dungeon keys are EV 0, 2 and 4
        if (CluesMode && code == "EV" && id_number % 2 == 0 && id_number >= 0 && id_number <= 4) {
            RandomizerClues.AddClue(area, id_number / 2);
        }

        if (Keysanity.IsActive && code == "RB") {
            Keysanity.AddClue(id_number, coords, area);
        }

        if (code == "RB" && id_number == 410) {
            EnhancedSeinInSeed = true;
        }

        if (code == "TW") {
            //6399872|TW|Warp to Spirit Cavern AC,-219,-176,SpiritCavernsACWarp|Swamp
            var Pieces = id.Split(',');
            if (Pieces.Length > 3 && !WarpLogicLocations.ContainsKey(Pieces[0])) {
                WarpLogicLocations.Add(Pieces[0], Pieces[3]);
            }
        }
    }

    private static int get(int item) {
        return Characters.Sein.Inventory.GetRandomizerItem(item);
    }

    private static int set(int item, int value) {
        return Characters.Sein.Inventory.SetRandomizerItem(item, value);
    }

    private static HashSet<int> knownUnknowns = new HashSet<int> { -1, 2, -1640264 }; // remove -1640264 once appropriate seedgen changes happen ig?

    public static bool SeenCoord(int coord) {
        if (!RandomizerTrackedDataManager.CoordsMap.ContainsKey(coord)) {
            if (!knownUnknowns.Contains(coord)) {
                LogError("Unknown coord: " + coord);
            }

            return false;
        }

        var locID = RandomizerSyncManager.SeenBase + RandomizerTrackedDataManager.CoordsMap[coord] / 32;
        return 0 != (get(locID) >> (RandomizerTrackedDataManager.CoordsMap[coord] % 32)) % 2;
    }

    public static bool HaveCoord(int coord) {
        if (!RandomizerTrackedDataManager.CoordsMap.ContainsKey(coord)) {
            if (!knownUnknowns.Contains(coord)) {
                LogError("Unknown coord: " + coord);
            }

            return false;
        }

        var locID = 930 + RandomizerTrackedDataManager.CoordsMap[coord] / 32;
        return 0 != (get(locID) >> (RandomizerTrackedDataManager.CoordsMap[coord] % 32)) % 2;
    }

    public static void OnCoord(int coord) {
        if (!RandomizerTrackedDataManager.CoordsMap.ContainsKey(coord)) {
            if (!knownUnknowns.Contains(coord)) {
                LogError("Unknown coord: " + coord);
            }

            return;
        }

        var locID = RandomizerSyncManager.SeenBase + RandomizerTrackedDataManager.CoordsMap[coord] / 32;
        var offset = RandomizerTrackedDataManager.CoordsMap[coord] % 32;
        var current = get(locID);
        // set Seen
        if ((current >> offset) % 2 == 0) {
            set(locID, current + (1 << offset));
        }

        // set Have
        locID = 930 + RandomizerTrackedDataManager.CoordsMap[coord] / 32;
        current = get(locID);
        if ((current >> offset) % 2 == 0) {
            set(locID, current + (1 << offset));
        }
    }

    public static void ApplyGrabForgiveness() {
        if (!RandomizerSettings.DevSettings.BlackrootOrbRoomClimbAssist) {
            GrabForgivenessFrames = 0f;
            return;
        }

        // XP orb jump in Blackroot lantern room, right side (initial crappy slope)
        if (new Rect(152.26f, -298.6f, 0.02f, 0.7f).Contains(Characters.Sein.PlatformBehaviour.PlatformMovement.Position2D)) {
            GrabForgivenessFrames = 4f;
            return;
        }

        // XP orb jump in Blackroot lantern room, left side (*extra* crappy slope)
        if (new Rect(147.2f, -296.5f, 0.1f, 1f).Contains(Characters.Sein.PlatformBehaviour.PlatformMovement.Position2D)) {
            GrabForgivenessFrames = 8f;
            return;
        }

        GrabForgivenessFrames = 0f;
    }

    public static bool DoesGrabForgivenessExpire(float time) {
        var scaledTime = Mathf.Round(time * 120f);
        var expires = GrabForgivenessFrames < scaledTime;
        GrabForgivenessFrames -= Mathf.Min(GrabForgivenessFrames, Mathf.Round(time * 120f));
        return expires;
    }

    public static void SetupNewGame() {
        Inventory.Clear();
        RandomizerBoxes.Serialize(null);
        TeleporterController.RemoveCustomTeleporters();
        var spawnHCs = 0;
        var spawnECs = 0;

        // relaxed difficulty players start with +1 health and +1 energy, plus the first ability in each tree
        if (DifficultyController.Instance.Difficulty == DifficultyMode.Easy) {
            spawnHCs += 1;
            spawnECs += 1;
            Characters.Sein.PlayerAbilities.Rekindle.HasAbility = true;
            Characters.Sein.PlayerAbilities.Magnet.HasAbility = true;
            Characters.Sein.PlayerAbilities.QuickFlame.HasAbility = true;
        }

        // flag this save file for OpenWorld/ClosedDungeons flags
        if (OpenWorld) {
            set(800, 1);
            set(72, 1); // mark the first keystone door as already opened
        }

        if (!OpenMode) {
            set(801, 1);
        }

        // grant other spawn items determined by the seed
        if (SpawnWith != "") {
            RandomizerAction spawnItem;

            // horrible idea thanks
            spawnItem = new RandomizerAction(SpawnWith.Substring(0, 2), SpawnWith.Substring(2));

            var spawnItems = spawnItem.Decompose();
            // is it stupid to do it this way? yes. does it technically cover the edge case where your spawn item has HC/1/HC/1/HC/-1? also yes
            // does it make HC|4 valid but literally only on spawn? haha don't even worry about that my friends
            spawnHCs += spawnItems.Where(item => item.Action == "HC").Select(item => (int)item.Value).Aggregate(0, (acc, next) => acc + next);
            spawnECs += spawnItems.Where(item => item.Action == "EC").Select(item => (int)item.Value).Aggregate(0, (acc, next) => acc + next);
            // let the survivors regroup
            spawnItems = spawnItems.Where(item => item.Action != "HC" && item.Action != "EC").ToList();
            if (spawnItems.Count == 1) {
                RandomizerSwitch.GivePickup(spawnItems[0], 2);
            } else if (spawnItems.Count > 1) {
                RandomizerSwitch.GivePickup(RandomizerAction.AsMulti(spawnItems), 2);
            }
        }

        // top off without erasing over-max (temporary) amounts the spawn
        // items just granted (mega/mini health and energy)
        var healthOverflow = Mathf.Max(0f, Characters.Sein.Mortality.Health.Amount - Characters.Sein.Mortality.Health.MaxHealth);
        var energyOverflow = Mathf.Max(0f, Characters.Sein.Energy.Current - Characters.Sein.Energy.Max);
        Characters.Sein.Energy.Max += spawnECs;
        Characters.Sein.Mortality.Health.MaxHealth += 4 * spawnHCs;
        Characters.Sein.Mortality.Health.SetAmount(Characters.Sein.Mortality.Health.MaxHealth + healthOverflow);
        Characters.Sein.Energy.SetCurrent(Characters.Sein.Energy.Max + energyOverflow);
        RandomizerLocationManager.UpdateReachable();
    }

    public static void GetSpawnInformation() {
        if (!Randomizer.SpawnWith.Contains("WS")) {
            return;
        }
        if (Core.Scenes.Manager == null) {
            return;
        }
        var warp = new RandomizerAction(SpawnWith.Substring(0, 2), SpawnWith.Substring(2)).Decompose().FirstOrDefault(a => a.Action == "WS");
        if (warp == null) {
            return;
        }
        string[] pieces = ((string)warp.Value).Split(',');
        int warpX;
        int warpY;
        if ((pieces.Length < 2) || !int.TryParse(pieces[0], out warpX) || !int.TryParse(pieces[1], out warpY)) {
            return;
        }

        SpawnPosition = new Vector3(warpX, warpY, 0);
        SpawnScene = Core.Scenes.Manager.GetSceneNameAtPosition(SpawnPosition);
        ShouldHideGladesStart = true;
    }

    private const string SINGLE_USE_STARTUP_FILE = ".SafeToDelete.RandomizerOneTimeStartupInfo.txt";

    public static bool SafeIsBashing => (Characters.Sein.Abilities.Bash && Characters.Sein.Abilities.Bash.IsBashing) || false;

    public static RandomizerInventory Inventory { get; private set; }
    public static RandomizerKeysanity Keysanity { get; private set; }

    public static double GridFactor;
    public static RandomizerMessageProvider MessageProvider;
    public static bool OHKO;
    public static bool ZeroXP;
    public static bool BonusActive;
    public static string Message;
    public static bool Chaos;
    public static bool ChaosVerbose;
    public static float DamageModifier;
    public static bool ForceTrees;
    public static string SeedMeta;

    // the header as the player reads it; "balanced" was every seed's fill before 5.0 and says nothing
    private static string DisplayMeta() {
        var parts = (SeedMeta ?? "").Split('|');
        parts[0] = String.Join(",", parts[0].Split(',').Where(f => f.ToLower() != "balanced").ToArray());
        return String.Join("|", parts);
    }

    // Seed file layout, tracked separately from the dll version: it moves only
    // when the format stops being readable, in either direction.
    public const int MIN_SEED_FORMAT = 1;

    public const int MAX_SEED_FORMAT = 2;

    // seeds predating the SEED_FORMAT line are format 1
    public static int SeedFormat = MIN_SEED_FORMAT;

    // worlds this seed was rolled for; 0 means the seed never said
    public static int PlayerCount;

    public static Hashtable TeleportTable;
    public static WorldEvents MistySim;
    public static bool Returning;
    public static bool CluesMode;
    public static bool Shards;
    public static bool ColorShift;
    public static Queue<RandomizerUI.Message> MessageQueue;
    public static float MessageQueueTime;
    public static string PendingWinMessage;
    public static int WinMessageStableFrames;
    public static Color MessageBgColor;
    public static bool Sync;

    // New Game waits for the server to start every player together
    public static bool MPWait;
    public static string SyncId;
    public static int SyncMode;
    public static bool ForceMaps;
    public static bool Entrance;
    public static Hashtable DoorTable;
    public static bool QueueBash;
    public static bool BashWasQueued;
    public static bool WorldTour;
    public static bool fragsEnabled;
    public static int fragKeyFinish;
    public static int maxFrags;
    public static bool OpenMode;

    public static long LastTick;

    public static int LockedCount;

    public static int ResetTrackerCount;

    public static Vector3 WarpTarget;

    public static int Warping;

    public static bool HotCold;

    public static HashSet<string> HotColdTypes;

    public static Dictionary<int, RandomizerHotColdItem> HotColdItems;

    public static Dictionary<int, RandomizerHotColdItem> HotColdFrags;

    public static List<int> HotColdMaps;

    public static List<int> HotColdMapsWithFrags;

    public static Dictionary<string, string> RelicZoneLookup;

    public static int RelicCount;

    public static string GrenadeZone;

    // welcome to the...
    public static string StompZone;

    // the manifest slots holding them when they left our world, -1 otherwise
    public static int GrenadeSlot;

    public static int StompSlot;

    public static bool CreditsActive;

    public static bool LastMessageCredits;

    public static bool sacrificeStarted;

    public static bool AltRDisabled;

    public static int RepeatableCooldown;

    public static bool OpenWorld;

    public static bool StompTriggers;

    public static string SpawnWith;

    public static bool DelayedWarp;

    public static bool SaveAfterWarp;

    // set by the Save Game pickup, RB|5
    public static bool SaveSoon;

    public static bool IgnoreEnemyExp;

    public static bool NeedGinsoEscapeCleanup;

    public static bool RelicCountOverride;

    public static Vector3 WarpSource;

    public static int CanWarp;

    public static bool GoalModeFinish;

    public static bool AllowOrbWarps;

    public static bool GrenadeJumpQueued;

    public static float GrabForgivenessFrames;

    public static bool IsUsingRandomizerTeleportAnywhere;

    public static string SeedFilePath;

    public static Vector3 NightBerryWarpPosition;

    public static int HotColdSaveId;

    public static bool InLogicWarps;

    public static Hashtable WarpLogicLocations;

    public static bool TeleportersLockedByClues;

    public static bool PlayedGoodLuckOnce;

    private static Random unseededRandom;

    public static bool EnhancedMode;

    public static bool EnhancedSeinInSeed;

    public static bool VanillaRespawns;

    public static bool ShareSaves;

    public static Vector3 SpawnPosition;

    public static string SpawnScene;

    public static bool ShouldHideGladesStart;
}
