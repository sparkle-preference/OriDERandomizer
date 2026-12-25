using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using System.Threading;
using Game;
using JetBrains.Annotations;
using Protogen;
using UnityEngine;

public class RandomizerLocationManager {
    public static void Initialize() {
        var reader = new StringReader(RandomizerLocationData.All);
        var line = reader.ReadLine();
        while (line != null) {
            var newLocation = new Location(line.Trim());
            LocationsByName[newLocation.Name] = newLocation;
            LocationsByKey[newLocation.Key] = newLocation;

            if (newLocation.Type == Location.LocationType.ProgressiveMap) {
                ProgressiveMapLocations[newLocation.Difficulty] = newLocation;
            } else {
                LocationsByGuid[newLocation.MoonGuid] = newLocation;
                LocationsByWorldMapGuid[newLocation.WorldMapGuid] = newLocation;
            }

            line = reader.ReadLine();
        }

        for (var index = 0; index < RandomizerLocationData.KeystoneDoors.Count; ++index) {
            var ksDoor = new KeystoneDoor(index, RandomizerLocationData.KeystoneDoors[index]);
            KeystoneDoors[ksDoor.MoonGuid] = ksDoor;
            KeystoneDoorMapGuidToMoonGuid[ksDoor.MapGuid] = ksDoor.MoonGuid;
        }

        if (!HaveDownloadedAreas && DLThread == null) {
            DLThread = new Thread(DownloadAreas);
            DLThread.Start();
        }
    }

    public static void InitializeLogic() {
        HasLogic = false;
        NoLogicReason = "Logic hasn't been calculated yet";
        ShowNoLogicHint = false;
        DoorsInLogicMask = 0;
        DoorsInSpendLogicMask = 0;
        RandomizerEntrances.ReachableMask = 0;
        warnedDoors.Clear();

        if (!HaveDownloadedAreas) {
            return; //Areas thread hasn't returned yet, skip. It'll run this on its own on completion.
        }

        var paths = InitializePaths();

        if (paths == null || !File.Exists("areas.ori")) {
            Areas = null;
            s_logicLastUpdated = DateTime.MinValue;
            s_lastLogicPaths = paths;
            Randomizer.log(paths == null ? "No logic specified for seed, will not update logic." : "No areas.ori found, will not update logic.");
            NoLogicReason = paths == null ? "the seed doesn't specify logic" : "no logic file (areas.ori) was found";
            if (RandomizerSettings.CurrentFilter == RandomizerSettings.MapFilterMode.InLogic) {
                RandomizerSettings.CurrentFilter = RandomizerSettings.MapFilterMode.Uncollected;
                ShowNoLogicHint = true;
            }

            return;
        }

        spawnNodeName = "SunkenGladesRunaway";
        if (Randomizer.SpawnWith.Contains("WS")) {
            foreach (var kvp in stupidBullshit) {
                if (Randomizer.SpawnWith.EndsWith(kvp.Key)) {
                    spawnNodeName = kvp.Value;
                    break;
                }
            }
        }

        var entrance = Randomizer.Entrance;
        var shards = Randomizer.Shards;
        var shut = ShutPaths ?? new HashSet<int>();
        if (s_logicLastUpdated == DateTime.MinValue || File.GetLastWriteTime("areas.ori") > s_logicLastUpdated || !paths.SetEquals(s_lastLogicPaths)
                || entrance != s_lastLogicEntrance || shards != s_lastLogicShards || !shut.SetEquals(s_lastLogicShut)) {
            Areas = OriParse.Parse("areas.ori", paths, entrance ? RandomizerEntrances.Names : null, shards, shut);
            s_logicLastUpdated = File.GetLastWriteTime("areas.ori");
            s_lastLogicPaths = paths;
            s_lastLogicEntrance = entrance;
            s_lastLogicShards = shards;
            s_lastLogicShut = shut;

            foreach (var location in LocationsByName.Values) {
                location.Reachable = false;
            }
        }

        if (Characters.Sein) {
            UpdateReachable();
        }
    }

    [CanBeNull]
    private static HashSet<string> InitializePaths() {
        var paths = (HashSet<string>)null;

        var flags = Randomizer.SeedMeta.Split('|')[0].Split(',');

        foreach (var flag in flags) {
            if (PathsForFlag(flag) is { } newPaths) {
                if (paths != null) {
                    Randomizer.LogError("More than one logic flag specified, ignoring all but the first");
                    break;
                }

                paths = newPaths;
            }
        }

        // without an //EnemyShut= line nothing says which lure paths still have their enemy
        if (paths != null && ShutPaths == null && Array.Exists(flags, f => f.ToLower() == "enemyrando")) {
            paths.RemoveWhere(p => p.EndsWith("-lure"));
        }

        return paths;
    }

    [CanBeNull]
    private static HashSet<string> PathsForFlag(string flag) {
        flag = flag.ToLower();
        switch (flag) {
            case "casual":
                return [
                    "casual-core",
                    "casual-dboost",
                ];
            case "standard":
                return [
                    "casual-core",
                    "casual-dboost",
                    "standard-core",
                    "standard-dboost",
                    "standard-lure",
                    "standard-abilities",
                ];
            case "expert":
                return [
                    "casual-core",
                    "casual-dboost",
                    "standard-core",
                    "standard-dboost",
                    "standard-lure",
                    "standard-abilities",
                    "expert-core",
                    "expert-dboost",
                    "expert-lure",
                    "expert-abilities",
                    "dbash",
                ];
            case "master":
                return [
                    "casual-core",
                    "casual-dboost",
                    "standard-core",
                    "standard-dboost",
                    "standard-lure",
                    "standard-abilities",
                    "expert-core",
                    "expert-dboost",
                    "expert-lure",
                    "expert-abilities",
                    "dbash",
                    "master-core",
                    "master-dboost",
                    "master-lure",
                    "master-abilities",
                    "gjump",
                ];
            case "glitched":
                return [
                    "casual-core",
                    "casual-dboost",
                    "standard-core",
                    "standard-dboost",
                    "standard-lure",
                    "standard-abilities",
                    "expert-core",
                    "expert-dboost",
                    "expert-lure",
                    "expert-abilities",
                    "dbash",
                    "glitched",
                    "timed-level",
                ];
            default:
                if (flag.StartsWith("custom")) {
                    if (int.TryParse(flag.Remove(0, "custom".Length), out var pathMask)) {
                        return OriParse.PathMaskToPathSet(pathMask);
                    }
                }

                break;
        }

        return null;
    }

    public static RandomizerPickupAction AddPickupAction(GameObject parentObj, string pickupName, string actionName = null) {
        if (!LocationsByName.ContainsKey(pickupName)) {
            return null;
        }

        var obj = new GameObject(actionName != null ? actionName : "pickupAction");
        obj.transform.parent = parentObj.transform;

        var pickupAction = obj.AddComponent<RandomizerPickupAction>();
        pickupAction.MoonGuid = new MoonGuid(LocationsByName[pickupName].MoonGuid);
        pickupAction.LocationName = pickupName;
        return pickupAction;
    }

    public static void PlacePickup(int key, string action, object value, bool repeatable = false) {
        if (!LocationsByKey.ContainsKey(key)) {
            Randomizer.printInfo("Error: Unknown location key " + key + " in seed file " + Randomizer.SeedFilePath);
            return;
        }

        var pickupLocation = LocationsByKey[key];
        pickupLocation.Pickup = new RandomizerAction(action, value);
        pickupLocation.Repeatable = repeatable;
    }

    // a seed names only the locations it fills; the rest must not keep the last seed's items
    public static void ClearPickups() {
        foreach (var location in LocationsByKey.Values) {
            location.Pickup = null;
            location.Repeatable = false;
        }
    }

    public static bool IsPickupCollected(MoonGuid pickupGuid) {
        if (LocationsByGuid.ContainsKey(pickupGuid)) {
            return LocationsByGuid[pickupGuid].Collected;
        }

        return false;
    }

    public static bool HasPickupBeenTouched(MoonGuid pickupGuid) {
        if (LocationsByGuid.ContainsKey(pickupGuid)) {
            return LocationsByGuid[pickupGuid].Touched;
        }

        return false;
    }

    public static bool IsPickupRepeatable(MoonGuid pickupGuid) {
        if (LocationsByGuid.ContainsKey(pickupGuid)) {
            return LocationsByGuid[pickupGuid].Repeatable;
        }

        return false;
    }

    public static void GivePickup(MoonGuid pickupGuid) {
        if (LocationsByGuid.ContainsKey(pickupGuid)) {
            LocationsByGuid[pickupGuid].Give();
        }
    }

    public static void GivePickupByWorldMapGuid(MoonGuid pickupMapGuid) {
        if (LocationsByWorldMapGuid.ContainsKey(pickupMapGuid)) {
            LocationsByWorldMapGuid[pickupMapGuid].Give();
        }
    }

    public static void OpenDoorByGuid(MoonGuid doorGuid) {
        var door = KeystoneDoors[doorGuid];
        var current = Randomizer.Inventory.GetRandomizerItem(72);
        Randomizer.Inventory.SetRandomizerItem(72, current | (1 << door.Index));
        UpdateReachable();
    }

    public static bool IsDoorOpen(MoonGuid doorGuid) => 1 == (1 & Randomizer.Inventory.GetRandomizerItem(72) >> KeystoneDoors[doorGuid].Index);

    public static void UpdateReachable() {
        if (LogicThread != null && LogicThread.IsAlive) {
            LogicThread.Abort();
            Randomizer.log("Killing existing logic thread");
        }

        LogicThread = new Thread(UpdateReachableWorker);
        LogicThread.Start();
    }

    // runs on DLThread: Randomizer.log only, since LogError draws on screen
    public static void DownloadAreas() {
        if (RandomizerSettings.DevSettings.AreasOri) {
            // areas.ori is only ever swapped for a whole download, never written into
            const string temp = "areas.ori.tmp";
            try {
                // The logic thread can block, so the sidecar's download is free here.
                // A first TLS request can lose a race with the ws handshake: two tries.
                var fetched = false;
                for (var attempt = 0; attempt < 2 && NativeWebSocket.Loaded && NativeWebSocket.HttpAvailable; attempt++) {
                    var status = NativeWebSocket.HttpDownload(AreasURL(), temp);
                    if (status == 200) {
                        fetched = true;
                        break;
                    }

                    Randomizer.log($"areas.ori: sidecar attempt {attempt + 1} gave {status} "
                        + $"({NativeWebSocket.GetLastHttpError()})");
                    Thread.Sleep(500);
                }

                if (!fetched) {
                    Randomizer.log("areas.ori: no transport could fetch it; keeping the existing file");
                } else {
                    if (File.Exists("areas.ori")) {
                        File.Replace(temp, "areas.ori", null);
                    } else {
                        File.Move(temp, "areas.ori");
                    }

                    Randomizer.log($"areas.ori: fetched from {AreasURL()}");
                }
            } catch (Exception e) {
                Randomizer.log($"Failed to download areas.ori: {e}");
            }

            try {
                File.Delete(temp);
            } catch (Exception) {
            }
        }

        HaveDownloadedAreas = true;
        InitializeLogic();
    }

    public static void UpdateReachableWorker() {
        if (Areas == null) {
            return;
        }

        var currentInventory = Inventory.FromCharacter();
        currentInventory.Unlocks.Add("Mapstone");

        if (Randomizer.Inventory.GetRandomizerItem(71) > currentInventory.Mapstones) {
            currentInventory.Mapstones = Randomizer.Inventory.GetRandomizerItem(71);
        }

        if (Randomizer.OpenMode) {
            currentInventory.Unlocks.Add("Open");
        }

        if (Randomizer.OpenWorld) {
            currentInventory.Unlocks.Add("OpenWorld");
        }

        var primedPaths = new Dictionary<string, HashSet<string>>();
        var keystoneDoorsOpened = Randomizer.Inventory.GetRandomizerItem(72);

        foreach (var ksDoor in KeystoneDoors.Values) {
            if ((keystoneDoorsOpened & (1 << ksDoor.Index)) == 0) {
                continue;
            }

            if (!primedPaths.ContainsKey(ksDoor.Source)) {
                primedPaths[ksDoor.Source] = new HashSet<string>();
            }

            primedPaths[ksDoor.Source].Add(ksDoor.Destination);
        }

        var entrance = Randomizer.Entrance;
        if (entrance) {
            RandomizerEntrances.PrimeKnownDoors(primedPaths, Areas);
        }

        if (Randomizer.InLogicWarps) {
            foreach (var teleporter in TeleporterController.Instance.Teleporters) {
                if (Randomizer.WarpLogicLocations.Contains(teleporter.Identifier)) {
                    if (!primedPaths.ContainsKey(spawnNodeName)) {
                        primedPaths[spawnNodeName] = new HashSet<string>();
                    }

                    primedPaths[spawnNodeName].Add((string)Randomizer.WarpLogicLocations[teleporter.Identifier]);
                }
            }
        }

        // the spend model's inputs, kept so tiered seeds can tell which warnings only tiers raise
        Dictionary<string, HashSet<string>> spendPaths = null;
        var heldKeystones = currentInventory.Keystones;
        if (KeyTiers != null) {
            spendPaths = new Dictionary<string, HashSet<string>>();
            foreach (var kvp in primedPaths) {
                spendPaths[kvp.Key] = new HashSet<string>(kvp.Value);
            }

            // tiered seeds: a door is passable once lifetime keystones clear its tier
            // and never by spending, so the engine's keystone routes are switched off
            var ksLifetime = Randomizer.Inventory.GetRandomizerItem(70);
            foreach (var ksDoor in KeystoneDoors.Values) {
                var pos = DoorWirePos[ksDoor.Source];
                if (pos >= KeyTiers.Length || KeyTiers[pos] <= 0 || ksLifetime < KeyTiers[pos]) {
                    continue;
                }

                if (!primedPaths.ContainsKey(ksDoor.Source)) {
                    primedPaths[ksDoor.Source] = new HashSet<string>();
                }

                primedPaths[ksDoor.Source].Add(ksDoor.Destination);
            }

            currentInventory.Keystones = 0;
        }

        var reachable = OriReachable.Reachable(Areas, currentInventory, spawnNodeName, primedPaths);

        if (reachable.Contains("FronkeyFight")) {
            // hacky hack hack
            reachable.Add("FirstEnergyCell");
            reachable.Add("Sein");
        }

        foreach (var item in LocationsByName) {
            item.Value.Reachable = reachable.Contains(item.Key);
        }

        RandomizerEntrances.ReachableMask = entrance ? RandomizerEntrances.MaskOf(reachable) : 0;

        var spendMask = 0;
        if (KeyTiers != null) {
            currentInventory.Keystones = heldKeystones;
            spendMask = DoorMask(OriReachable.Reachable(Areas, currentInventory, spawnNodeName, spendPaths), false);
        }

        DoorsInLogicMask = DoorMask(reachable, KeyTiers != null);
        DoorsInSpendLogicMask = KeyTiers != null ? spendMask : DoorsInLogicMask;
        HasLogic = true;
        /* can toggle this on for debugging but logging in a thread is spoopy and the conditionals are more work than overwriting bools
                {
                    if (reachable.Contains(item.Key))
                    {
                        item.Value.Reachable = true;
                    }
                    else if (item.Value.Reachable)
                    {
                        Randomizer.log("!!!! " + item.Key + " became unreachable!"); // can toggle this on for debugging but logging in a thread is spoopy
                        item.Value.Reachable = false;
                    }
                }*/
    }

    public static Dictionary<MoonGuid, Location> LocationsByGuid = new Dictionary<MoonGuid, Location>();

    public static Dictionary<MoonGuid, Location> LocationsByWorldMapGuid = new Dictionary<MoonGuid, Location>();

    public static Dictionary<string, Location> LocationsByName = new Dictionary<string, Location>();

    public static Dictionary<int, Location> LocationsByKey = new Dictionary<int, Location>();

    public static Location[] ProgressiveMapLocations = new Location[9];

    public static AreaGraph Areas;

    public static bool HasLogic;

    public static string NoLogicReason;

    public static bool ShowNoLogicHint;

    public static Thread LogicThread;

    public static Thread DLThread;

    public static bool HaveDownloadedAreas;

    public static string AreasURL() => $"{RandomizerSyncManager.WebBase()}/netcode/areas";

    private static DateTime s_logicLastUpdated = DateTime.MinValue;

    private static HashSet<string> s_lastLogicPaths;

    private static bool s_lastLogicEntrance;

    private static bool s_lastLogicShards;

    private static HashSet<int> s_lastLogicShut;

    // the paths this seed's enemies shut, from its //EnemyShut= line; null without one
    [CanBeNull]
    public static HashSet<int> ShutPaths;

    private static Dictionary<string, string> stupidBullshit = new Dictionary<string, string> {
        { "-159,-114,force", "SpiritTreeRefined" },
        { "491,-73,force", "SwampTeleporter" },
        { "519,-174,force", "MoonGrotto" },
        { "-914,-298,force", "ForlornTeleporter" },
        { "-430,0,force", "ValleyTeleporter" },
        { "88,142,force", "HoruTeleporter" },
        { "570,539,force", "GinsoTeleporter" },
        { "-594,496,force", "SorrowTeleporter" },
        { "381,-297,force", "BlackrootGrottoConnection" }
    };

    private static string spawnNodeName;

    public static Dictionary<MoonGuid, KeystoneDoor> KeystoneDoors = new Dictionary<MoonGuid, KeystoneDoor>();

    // key-lock warnings (non-keysanity): RAM-only, recomputed with reachability, so nothing
    // warns before a loaded save's first sweep
    public static int DoorsInLogicMask;

    // the non-tiered verdict on tiered seeds; equals DoorsInLogicMask elsewhere
    public static int DoorsInSpendLogicMask;

    // key-lock warning mask: tiered charges lifetime keystones (item 70) against tiers;
    // otherwise a door is in logic when its far side is reachable
    private static int DoorMask(HashSet<string> reachable, bool tiered) {
        var doorMask = 0;
        var opened = Randomizer.Inventory.GetRandomizerItem(72);
        var ksCollected = Randomizer.Inventory.GetRandomizerItem(70);
        foreach (var ksDoor in KeystoneDoors.Values) {
            if ((opened & (1 << ksDoor.Index)) != 0 || !reachable.Contains(ksDoor.Source)) {
                continue;
            }

            var pos = DoorWirePos[ksDoor.Source];
            if (Randomizer.OpenWorld && pos == 0) {
                continue; // the Glades door is pre-opened
            }

            if (tiered) {
                if (pos < KeyTiers.Length && KeyTiers[pos] > 0 && ksCollected >= KeyTiers[pos]) {
                    doorMask |= 1 << ksDoor.Index;
                }
            } else if (reachable.Contains(ksDoor.Destination)) {
                doorMask |= 1 << ksDoor.Index;
            }
        }

        return doorMask;
    }

    // wire order, from the seed's KeyTiers line (AP seeds)
    public static int[] KeyTiers;

    private static HashSet<MoonGuid> warnedDoors = new HashSet<MoonGuid>();

    // wire position by home node -- archipelago shared.KEYSTONE_DOORS order --
    // and in-game key costs by wire position
    private static readonly Dictionary<string, int> DoorWirePos = new Dictionary<string, int> {
        { "GladesFirstKeyDoor", 0 }, { "SpiritCavernsDoor", 1 }, { "GumoHideout", 2 },
        { "SwampKeyDoorPlatform", 3 }, { "SpiritTreeDoor", 4 }, { "BashTreeDoorClosed", 5 },
        { "UpperGinsoDoorClosed", 6 }, { "MistyBeforeMiniBoss", 7 }, { "ForlornKeyDoor", 8 },
        { "LowerSorrow", 9 }, { "LeftSorrowMiddleDoorClosed", 10 }, { "ChargeJumpDoor", 11 }
    };

    private static readonly int[] DoorCosts = { 2, 2, 2, 2, 4, 4, 4, 4, 4, 4, 4, 4 };

    public static readonly string[] DoorNames = {
        "Glades Pool", "Lower Spirit Caverns", "Grotto", "Swamp", "Upper Spirit Caverns", "Lower Ginso",
        "Upper Ginso", "Misty", "Forlorn", "Lower Sorrow", "Mid Sorrow", "Upper Sorrow"
    };

    // keys sunk into opened doors; refunds mean partial fills never count
    public static int SpentKeystones() {
        var opened = Randomizer.Inventory.GetRandomizerItem(72);
        var spent = 0;
        foreach (var ksDoor in KeystoneDoors.Values) {
            if ((opened & (1 << ksDoor.Index)) != 0) {
                spent += DoorCosts[DoorWirePos[ksDoor.Source]];
            }
        }

        return spent;
    }

    /// <summary>Advice before a door's first key, never a block: silent under keysanity, once per
    /// door, while the player can't pay yet, and forever on a keyduped save (item 73).</summary>
    public static void WarnIfDoorOutOfLogic(MoonGuid doorGuid) {
        if (!RandomizerSettings.Customization.KeyLockWarnings.Value || Randomizer.Keysanity.IsActive
            || !HasLogic || !KeystoneDoors.ContainsKey(doorGuid)) {
            return;
        }

        var door = KeystoneDoors[doorGuid];
        if (IsDoorOpen(doorGuid) || warnedDoors.Contains(doorGuid)) {
            return;
        }

        // a cleared tier is safe from anywhere, so only untiered seeds ask where Ori stands
        var pos = DoorWirePos[door.Source];
        if (KeyTiers != null
                ? pos < KeyTiers.Length && KeyTiers[pos] > 0 && Randomizer.Inventory.GetRandomizerItem(70) >= KeyTiers[pos]
                : (DoorsInLogicMask & (1 << door.Index)) != 0) {
            return;
        }

        if (Randomizer.Inventory.GetRandomizerItem(73) != 0) {
            return;
        }

        if (Characters.Sein.Inventory.Keystones + SpentKeystones() > Randomizer.Inventory.GetRandomizerItem(70)) {
            Randomizer.Inventory.SetRandomizerItem(73, 1);
            return;
        }

        if (Characters.Sein.Inventory.Keystones < DoorCosts[DoorWirePos[door.Source]]) {
            return;
        }

        warnedDoors.Add(doorGuid);
        var next = NextExpectedDoor(door);
        if ((DoorsInSpendLogicMask & (1 << door.Index)) != 0) {
            Randomizer.printInfo("This door is out-of-sequence for your Archipelago World."
                + (next == null ? "" : $"\n#{next}# is the next in-sequence door.")
                + "\nOpening this door first may render your multiworld uncompletable.", 480);
        } else {
            Randomizer.printInfo("This door is not currently in logic.\n Opening it at this time might render your seed uncompletable."
                + (next == null ? "" : $"\n(next logically expected door: {next})"), 300);
        }
    }

    // tiered seeds only: the cheapest unopened tier, null when that is this door
    private static string NextExpectedDoor(KeystoneDoor current) {
        if (KeyTiers == null) {
            return null;
        }

        var opened = Randomizer.Inventory.GetRandomizerItem(72);
        KeystoneDoor best = null;
        var bestRank = int.MaxValue;
        foreach (var ksDoor in KeystoneDoors.Values) {
            if ((opened & (1 << ksDoor.Index)) != 0) {
                continue;
            }

            var pos = DoorWirePos[ksDoor.Source];
            if (pos >= KeyTiers.Length || KeyTiers[pos] <= 0) {
                continue;
            }

            if (KeyTiers[pos] < bestRank) {
                bestRank = KeyTiers[pos];
                best = ksDoor;
            }
        }

        return best == null || best == current ? null : DoorNames[DoorWirePos[best.Source]];
    }

    public static Dictionary<MoonGuid, MoonGuid> KeystoneDoorMapGuidToMoonGuid = new Dictionary<MoonGuid, MoonGuid>();

    public class Location {
        public Location(string locationData) {
            var parts = locationData.Split();
            Name = parts[0];
            FriendlyName = Regex.Replace(Name, "([A-Z0-9]+)", " $1") + "\n" + parts[5];
            Position = new Vector2(float.Parse(parts[1]), float.Parse(parts[2]));
            Type = (LocationType)Enum.Parse(typeof(LocationType), parts[3]);
            Difficulty = int.Parse(parts[4]);
            Zone = parts[5];

            MoonGuid = new MoonGuid(int.Parse(parts[6]), int.Parse(parts[7]), int.Parse(parts[8]), int.Parse(parts[9]));

            if (parts.Length >= 14) {
                WorldMapGuid = new MoonGuid(int.Parse(parts[10]), int.Parse(parts[11]), int.Parse(parts[12]), int.Parse(parts[13]));
            } else {
                WorldMapGuid = MoonGuid;
            }

            if (Type == LocationType.Skill || Type == LocationType.Map) {
                SpecialIndex = int.Parse(parts[parts.Length - 1]);
            }
        }

        public void Give() {
            // special case for Sein pickup because it doesn't technically have a valid location key
            if (Type == LocationType.Skill && SpecialIndex == 0) {
                RandomizerTrackedDataManager.SetTree(0);
                Characters.Sein.PlayerAbilities.SetAbility(AbilityType.SpiritFlame, true);
                if (Randomizer.EnhancedMode) {
                    RandomizerBonus.UpgradeID(410);
                }

                TeleporterController.Activate("sunkenGlades");
                return;
            }

            if (Collected) {
                return;
            }

            // a practice segment places and counts its own pickups; nothing below applies to it
            if (PracticeController.Active) {
                PracticeController.GiveAt(Key);
                if (Type == LocationType.Map) {
                    RandomizerTrackedDataManager.SetMapstone(SpecialIndex);
                } else {
                    Randomizer.OnCoord(Key);
                }

                return;
            }

            switch (Type) {
                case LocationType.Map:
                    RandomizerTrackedDataManager.SetMapstone(SpecialIndex);
                    break;
                case LocationType.Skill:
                    RandomizerTrackedDataManager.SetTree(SpecialIndex);
                    break;
            }

            if (Type == LocationType.Map) {
                ProgressiveMapLocations[RandomizerBonus.MapStoneProgression()].Give();
                return;
            }

            if (Randomizer.ColorShift) {
                Randomizer.changeColor();
            }

            if (Type == LocationType.ProgressiveMap) {
                RandomizerBonus.CollectMapstone();
                RandomizerStatsManager.FoundMapstone();
            } else {
                RandomizerStatsManager.IncPickup(Key);
            }

            BingoController.OnLoc(Key);

            RandomizerSwitch.GivePickup(Pickup, Key);
            UpdateReachable();

            if (Randomizer.HotColdItems.ContainsKey(Key)) {
                Randomizer.Inventory.SetRandomizerItem(Randomizer.HotColdItems[Key].Id, 1);
                RandomizerColorManager.UpdateHotColdTarget();
            } else if (Randomizer.HotColdFrags.ContainsKey(Key)) {
                Randomizer.Inventory.SetRandomizerItem(Randomizer.HotColdFrags[Key].Id, 1);
                RandomizerColorManager.UpdateHotColdTarget();
            }

            if (Type == LocationType.Skill) {
                Randomizer.showProgress();
            }
        }

        public int Key => (int)(Mathf.Floor((int)Position.x / 4f) * 4f) * 10000 + (int)(Mathf.Floor((int)Position.y / 4f) * 4f);

        public bool Collected => Repeatable ? false : Type == LocationType.Map ? RandomizerTrackedDataManager.GetMapstone(SpecialIndex) : Randomizer.HaveCoord(Key);

        // nothing left to give; a granted self-AP slot stays spent even after a death rolls the coord bit back
        public bool Spent => Collected || Repeatable && Randomizer.HaveCoord(Key)
            || RandomizerMW.SelfItemCollected(Key) || RandomizerMW.ReleasedAway(Pickup);

        // collected at some point, a death since or not: only a marker for the map (mapstones aren't coords)
        public bool Touched => Spent || Type != LocationType.Map && Randomizer.SeenCoord(Key);

        public MoonGuid MoonGuid;

        public string Name;

        public string FriendlyName;

        public Vector2 Position;

        public LocationType Type;

        public int Difficulty;

        public string Zone;

        public MoonGuid WorldMapGuid;

        public RandomizerAction Pickup;

        public bool Repeatable;

        public int SpecialIndex;

        public bool Reachable;

        public enum LocationType {
            ExpSmall,
            ExpMedium,
            ExpLarge,
            HealthCell,
            EnergyCell,
            AbilityCell,
            Keystone,
            Mapstone,
            Skill,
            Plant,
            Map,
            Event,
            Cutscene,
            ProgressiveMap
        }
    }

    public class KeystoneDoor {
        public KeystoneDoor(int index, string doorData) {
            var parts = doorData.Split();
            Index = index;
            Source = parts[0];
            Destination = parts[1];
            MoonGuid = new MoonGuid(int.Parse(parts[2]), int.Parse(parts[3]), int.Parse(parts[4]), int.Parse(parts[5]));
            MapGuid = new MoonGuid(int.Parse(parts[6]), int.Parse(parts[7]), int.Parse(parts[8]), int.Parse(parts[9]));
        }

        public int Index;

        public string Source;

        public string Destination;

        public MoonGuid MoonGuid;

        public MoonGuid MapGuid;
    }
}

// Entrance-shuffle doors in the plando builder's DOORS order (generator.py doors_inner, doors_outer, then R1);
// bit i of TouchedId is door i, and the server reads the bits in this order.
public static class RandomizerEntrances {
    // kept on death: a door seen through stays known after a rollback
    public const int TouchedId = 4093;

    public static readonly EntranceDoor[] Doors = {
        new EntranceDoor("GinsoInnerDoor", 522, 1),
        new EntranceDoor("ForlornInnerDoor", -717, -408),
        new EntranceDoor("HoruInnerDoor", 68, 169),
        new EntranceDoor("L1InnerDoor", -24, 369),
        new EntranceDoor("L2InnerDoor", -13, 301),
        new EntranceDoor("L3InnerDoor", -28, 244),
        new EntranceDoor("L4InnerDoor", -12, 188),
        new EntranceDoor("R2InnerDoor", 163, 266),
        new EntranceDoor("R3InnerDoor", 171, 218),
        new EntranceDoor("R4InnerDoor", 144, 151),
        new EntranceDoor("HoruEscapeInnerDoor", -242, 489),
        new EntranceDoor("GinsoOuterDoor", 527, -43),
        new EntranceDoor("ForlornOuterDoor", -668, -246),
        new EntranceDoor("HoruOuterDoor", -78, 2),
        new EntranceDoor("L1OuterDoor", 20, 371),
        new EntranceDoor("L2OuterDoor", 13, 293),
        new EntranceDoor("L3OuterDoor", 18, 248),
        new EntranceDoor("L4OuterDoor", 14, 191),
        new EntranceDoor("R2OuterDoor", 128, 288),
        new EntranceDoor("R3OuterDoor", 126, 245),
        new EntranceDoor("R4OuterDoor", 126, 196),
        new EntranceDoor("HoruEscapeOuterDoor", 18, 100),
        new EntranceDoor("R1OuterDoor", 125, 382),
        new EntranceDoor("R1InnerDoor", 153, 413),
    };

    public static readonly string[] Names = Array.ConvertAll(Doors, door => door.Name);

    // every seed sends R1 Outer to R1 Inner, so it counts as touched and its bit stays clear
    private const int R1Outer = 22;

    // door nodes the last logic sweep reached, bit i = door i
    public static volatile int ReachableMask;

    private static readonly Dictionary<MoonGuid, int> IconDoors = IconGuids();

    // Door.get_key() in generator.py: the grid EnterDoor matches positions on
    public static int GridKey(int x, int y) => (int)(Math.Floor(x / 4.0) * 4.0) * 10000 + (int)(Math.Floor(y / 4.0) * 4.0);

    private static int Touched => Randomizer.Inventory.GetRandomizerItem(TouchedId);

    private static bool IsTouched(int door, int touched) => door == R1Outer || (touched & (1 << door)) != 0;

    private static int Mark(int touched, int door) => door == R1Outer ? touched : touched | (1 << door);

    private static bool HasLine(int door) => Randomizer.DoorTable != null && Randomizer.DoorTable.ContainsKey(Doors[door].Key);

    // a door's EN target as a table door: -1 for no line, or for a target off every door's exact coords
    private static int TargetOf(int door) {
        if (!HasLine(door)) {
            return -1;
        }

        var at = (Vector3)Randomizer.DoorTable[Doors[door].Key];
        return Array.FindIndex(Doors, d => d.X == at.x && d.Y == at.y);
    }

    // EnterDoor resolved key to a door: its far side is known too when that door's own line leads back
    public static void Used(int key) {
        RandomizerCustomNames.DoorMessage(key);
        var door = Array.FindIndex(Doors, d => d.Key == key);
        if (door < 0) {
            return;
        }

        var before = Touched;
        var after = Mark(before, door);
        var far = TargetOf(door);
        if (far >= 0 && TargetOf(far) == door) {
            after = Mark(after, far);
        }

        if (after != before) {
            Randomizer.Inventory.SetRandomizerItem(TouchedId, after);
            RandomizerLocationManager.UpdateReachable();
        }
    }

    // the door at this spot leads into the Horu escape's start room
    public static bool LeadsToHoruEscape(Vector3 at) {
        var inner = Array.Find(Doors, d => d.Name == "HoruEscapeInnerDoor");
        return Randomizer.Entrance && Randomizer.DoorKeyAt(at, out var key) && (Vector3)Randomizer.DoorTable[key] == new Vector3(inner.X, inner.Y);
    }

    // outside entrance seeds: the table door Ori entered, found the way Randomizer.EnterDoor finds a line
    public static void UsedVanilla(Vector3 at) {
        var num = GridKey((int)at.x, (int)at.y);
        var near = new List<int> { num };
        for (var i = -1; i <= 1; i++) {
            for (var j = -1; j <= 1; j++) {
                near.Add(num + 4 * (10000 * i + j));
            }
        }

        for (var k = -2; k <= 2; k += 4) {
            for (var l = -1; l <= 1; l++) {
                near.Add(num + 4 * (10000 * k + l));
            }
        }

        foreach (var key in near) {
            if (Array.Exists(Doors, d => d.Key == key)) {
                RandomizerCustomNames.DoorMessage(key);
                return;
            }
        }
    }

    // a touched door's edge, when its line names a table door; Reachable throws on a primed target off the graph
    public static void PrimeKnownDoors(Dictionary<string, HashSet<string>> primedPaths, AreaGraph graph) {
        var touched = Touched;
        for (var door = 0; door < Doors.Length; door++) {
            var far = IsTouched(door, touched) ? TargetOf(door) : -1;
            if (far < 0 || !graph.OutgoingConnections.ContainsKey(Doors[door].Name) || !graph.OutgoingConnections.ContainsKey(Doors[far].Name)) {
                continue;
            }

            if (!primedPaths.ContainsKey(Doors[door].Name)) {
                primedPaths[Doors[door].Name] = new HashSet<string>();
            }

            primedPaths[Doors[door].Name].Add(Doors[far].Name);
        }
    }

    public static int MaskOf(HashSet<string> reachable) {
        var mask = 0;
        for (var door = 0; door < Doors.Length; door++) {
            if (reachable.Contains(Doors[door].Name)) {
                mask |= 1 << door;
            }
        }

        return mask;
    }

    // on guids no location has, so door icons never reach pickup counts, stats or bingo
    public static IEnumerable<RandomizerWorldMapIconManager.RandomizerWorldMapIcon> MapIcons() {
        for (var door = 0; door < Doors.Length; door++) {
            yield return new RandomizerWorldMapIconManager.RandomizerWorldMapIcon(RandomizerWorldMapIconType.EntranceDoor,
                new Vector3(Doors[door].X, Doors[door].Y), IconGuid(door)) { Slot = WorldMapIconType.EnergyGateOpen };
        }
    }

    private static MoonGuid IconGuid(int door) => new MoonGuid(0x456E7472, door, 0, 0);

    private static Dictionary<MoonGuid, int> IconGuids() {
        var guids = new Dictionary<MoonGuid, int>();
        for (var door = 0; door < Doors.Length; door++) {
            guids[IconGuid(door)] = door;
        }

        return guids;
    }

    // an untouched door with a line shows; the In Logic filter also wants its node reachable
    public static bool IconShown(MoonGuid guid) {
        if (!Randomizer.Entrance || !IconDoors.TryGetValue(guid, out var door) || IsTouched(door, Touched) || !HasLine(door)) {
            return false;
        }

        return RandomizerSettings.CurrentFilter != RandomizerSettings.MapFilterMode.InLogic || (ReachableMask & (1 << door)) != 0;
    }

    public class EntranceDoor {
        public EntranceDoor(string name, int x, int y) {
            Name = name;
            X = x;
            Y = y;
            Key = GridKey(x, y);
        }

        public readonly string Name;

        public readonly int X;

        public readonly int Y;

        public readonly int Key;
    }
}
