using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using Game;
using Sein.World;
using UnityEngine;
using Events = Sein.World.Events;

public static class RandomizerSyncManager {
    public static void Initialize() {
        tslu = 0;
        Answered = Time.realtimeSinceStartup;
        Refused = false;
        Warned = false;
        if (CurrentSignals == null) {
            CurrentSignals = new HashSet<String>();
        }

        if (PickupQueue == null) {
            PickupQueue = new Queue<Pickup>();
        }

        SeedSent = false;
        SkillInfos = new List<SkillInfoLine>();
        EventInfos = new List<EventInfoLine>();
        TeleportInfos = new List<TeleportInfoLine>();
        TeleportInfos.Add(new TeleportInfoLine("Grove", 0));
        TeleportInfos.Add(new TeleportInfoLine("Swamp", 1));
        TeleportInfos.Add(new TeleportInfoLine("Grotto", 2));
        TeleportInfos.Add(new TeleportInfoLine("Valley", 3));
        TeleportInfos.Add(new TeleportInfoLine("Forlorn", 4));
        TeleportInfos.Add(new TeleportInfoLine("Sorrow", 5));
        TeleportInfos.Add(new TeleportInfoLine("Ginso", 6));
        TeleportInfos.Add(new TeleportInfoLine("Horu", 7));
        TeleportInfos.Add(new TeleportInfoLine("Blackroot", 8));
        TeleportInfos.Add(new TeleportInfoLine("Glades", 9));
        SkillInfos.Add(new SkillInfoLine(0, 0, AbilityType.Bash));
        SkillInfos.Add(new SkillInfoLine(2, 1, AbilityType.ChargeFlame));
        SkillInfos.Add(new SkillInfoLine(3, 2, AbilityType.WallJump));
        SkillInfos.Add(new SkillInfoLine(4, 3, AbilityType.Stomp));
        SkillInfos.Add(new SkillInfoLine(5, 4, AbilityType.DoubleJump));
        SkillInfos.Add(new SkillInfoLine(8, 5, AbilityType.ChargeJump));
        SkillInfos.Add(new SkillInfoLine(12, 6, AbilityType.Climb));
        SkillInfos.Add(new SkillInfoLine(14, 7, AbilityType.Glide));
        SkillInfos.Add(new SkillInfoLine(50, 8, AbilityType.Dash));
        SkillInfos.Add(new SkillInfoLine(51, 9, AbilityType.Grenade));
        EventInfos.Add(new EventInfoLine(0, 0, () => Keys.GinsoTree));
        EventInfos.Add(new EventInfoLine(1, 1, () => Events.WaterPurified));
        EventInfos.Add(new EventInfoLine(2, 2, () => Keys.ForlornRuins));
        EventInfos.Add(new EventInfoLine(3, 3, () => Events.WindRestored));
        EventInfos.Add(new EventInfoLine(4, 4, () => Keys.MountHoru));
        if (Randomizer.SyncId != "") {
            var parts = Randomizer.SyncId.Split('.');
            RootUrl = $"{WebBase()}/netcode/game/{parts[0]}/player/{parts[1]}";
            var url = $"{WsBase()}/netcode/game/{parts[0]}/player/{parts[1]}/ws";
            DropSidecarHandles();
            if (url != wsUrl) {
                // another game's finds, signals and credits must not reach this one
                PickupQueue.Clear();
                CurrentSignals.Clear();
                completePending = false;
            }

            wsUrl = url;
            // clears the give-up latches; the socket restarts only for a new url or after a write-off
            wsDead = false;
            wsLoadAttempts = 0;
            wsFoundUnsupported = false;
            wsNoHttp = false; // the server re-sends nohttp on connect
            wsWasOpen = false;
            StartWebsocket(url);
        }
    }

    // Restarts the socket only for a new url; within a game the native side reconnects.
    // Load failures retry from Update: a fresh extract can lose a race with the AV scanner.
    public static void StartWebsocket(string url) {
        try {
            wsNextTry = Time.realtimeSinceStartup + 3f;
            if (wsStartedUrl == url) {
                return;
            }

            if (!NativeWebSocket.Load()) {
                wsLoadAttempts++;
                if (wsLoadAttempts >= 3) {
                    wsDead = true;
                    Randomizer.log("ws diag: native load failed 3 times; no netcode this session (no sidecar, no http either)");
                }

                return;
            }

            wsLoadAttempts = 0;
            if (wsStartedUrl != null) {
                NativeWebSocket.Stop();
            }

            wsDead = false;
            if (NativeWebSocket.CaPath != null) {
                NativeWebSocket.SetCaFile(NativeWebSocket.CaPath);
            }

            NativeWebSocket.SetUrl(url);
            NativeWebSocket.SetPingInterval(30);
            NativeWebSocket.SetAutoReconnect(true);
            wsOpensBefore = NativeWebSocket.GetOpenCount();
            wsErrorsBefore = NativeWebSocket.GetErrorCount();
            NativeWebSocket.Start();
            wsStartedUrl = url;
            WsGeneration++;
            Randomizer.log($"ws diag: socket started for {url} (ca: {NativeWebSocket.CaPath ?? "none"})");
        } catch (Exception e) {
            // file-only: this runs during line-0 seed parse, before LogError can render
            Randomizer.log($"StartWebsocket: {e}");
            wsDead = true;
        }
    }

    public static bool WsOpen => !wsDead && NativeWebSocket.Loaded && wsStartedUrl != null && NativeWebSocket.GetState() == NativeWebSocket.SocketState.Open;

    // bumped on every socket we start; anything registered against a socket has to say so again
    public static int WsGeneration { get; private set; }

    public static void Update() {
        try {
            // silence counts ticking time only: a menu or tab-out must not read as the server going quiet
            var now = Time.realtimeSinceStartup;
            if (now - lastTick > TickGap && Answered > 0f) {
                Answered = now;
            }

            lastTick = now;

            // pickups wait in the queue until a transport exists
            if (SendingPickup == null && PickupQueue.Count > 0 && !Refused
                && Time.realtimeSinceStartup >= foundRetryAt
                && ((WsOpen && !wsFoundUnsupported) || HttpLaneOpen)) {
                SendingPickup = PickupQueue.Dequeue();
                wsFoundAttempts = 0;
                if (WsOpen && !wsFoundUnsupported) {
                    SendFoundWs();
                } else {
                    wsFoundToken = 0;
                    SendFoundHttp();
                }
            }
            // an unacked ws pickup retries after 5s; the server dedups replays
            else if (SendingPickup != null && wsFoundToken != 0
                && Time.realtimeSinceStartup - wsFoundSentAt > 5f) {
                FoundFallback();
            } else if (Randomizer.SyncId != "" && !SeedSent) {
                UploadSeed();
            }

            ChaosTimeoutCounter--;
            if (ChaosTimeoutCounter < 0) {
                RandomizerChaosManager.ClearEffects();
                ChaosTimeoutCounter = 216000;
            }

            // retry a failed native load every few seconds (max 3 tries)
            if (!wsDead && wsUrl != null && wsStartedUrl == null && Time.realtimeSinceStartup >= wsNextTry) {
                StartWebsocket(wsUrl);
            }

            // unacked complete: keeps retrying (multiworld releases ride on it)
            if (completePending && Time.realtimeSinceStartup >= completeNextAt) {
                TrySendComplete();
            }

            // drained every frame so pushed signals land with frame latency
            CheckWebsocketHealth();
            if (WsOpen) {
                string frame;
                while ((frame = NativeWebSocket.GetPendingMessage()) != null) {
                    ProcessFrame(frame);
                }
            }

            if (WsOpen && !wsWasOpen && BingoController.Active) {
                NativeWebSocket.SendText("goals:");
            }

            // every frame, not on the open edge: a replaced socket may never read closed here
            RandomizerGhostSignal.Apply();
            wsWasOpen = WsOpen;
            Silent();
            PumpSidecar();

            // a refused game stops ticking until Alt+L; the server closes the socket on each refusal
            if (Refused) {
                return;
            }

            tslu += Time.deltaTime;
            if (tslu < PERIOD) {
                return;
            }

            if (WsOpen) {
                tslu = 0f;
                NativeWebSocket.SendText("tick:" + TickPayload());
            } else if (HttpLaneOpen && tickHandle == 0) {
                tslu = 0f;
                tickSentAt = Time.realtimeSinceStartup;
                tickHandle = NativeWebSocket.HttpBegin("POST", RootUrl + "/tick/", TickPayload(), FormType);
            }
        } catch (Exception e) {
            Randomizer.LogError("RSM.Update: " + e.Message);
        }
    }

    // the title screen sends the seed too, so the server hears this dll's version before a save loads
    public static void Announce() {
        if (!Characters.Sein && Randomizer.Sync && Randomizer.SyncId != "" && !SeedSent && SeedHead != null) {
            UploadSeed();
        }
    }

    // Update stops while Ori is suspended (a pause, the map, any menu); a ghost handshake cannot wait that long.
    public static void ReadSuspended() {
        if (!Randomizer.Sync || PracticeController.InPracticeSave || !Characters.Sein || !Characters.Sein.IsSuspended) {
            return;
        }

        try {
            RandomizerGhostSignal.Apply();
            string frame;
            while (WsOpen && (frame = NativeWebSocket.GetPendingMessage()) != null) {
                // a tick would grant into the menu; the next one carries the same state
                if (!frame.StartsWith("tick:")) {
                    ProcessFrame(frame);
                }
            }
        } catch (Exception e) {
            Randomizer.log("RSM.ReadSuspended: " + e.Message);
        }
    }

    // Nothing reads the socket before Ori exists, so a lobby waiting at the title drains it.
    public static void PumpTitle() {
        try {
            // Update's load retry needs Ori
            if (!wsDead && wsUrl != null && wsStartedUrl == null && Time.realtimeSinceStartup >= wsNextTry) {
                StartWebsocket(wsUrl);
            }

            string frame;
            while (WsOpen && (frame = NativeWebSocket.GetPendingMessage()) != null) {
                ProcessFrame(frame);
            }
        } catch (Exception e) {
            Randomizer.log("RSM.PumpTitle: " + e.Message);
        }
    }

    public static bool SendReady(bool ready) {
        if (!WsOpen) {
            return false;
        }

        NativeWebSocket.SendText(ready ? "ready:1" : "ready:0");
        return true;
    }

    public static int WsOpens => NativeWebSocket.Loaded ? NativeWebSocket.GetOpenCount() : 0;

    // the native side never loaded: no netcode this session
    public static bool Dead => wsDead;

    // Update's gate is shut: ghosts leave, a non-sync seed stops the socket, practice drops frames
    public static void Idle() {
        try {
            RandomizerGhostSignal.Apply();
            if (!Randomizer.Sync) {
                StopSocket();
            } else if (NativeWebSocket.Loaded && wsStartedUrl != null) {
                DropFrames();
            }
        } catch (Exception e) {
            Randomizer.log("RSM.Idle: " + e.Message);
        }
    }

    // wsUrl is kept, so the same game coming back keeps its queued finds
    private static void StopSocket() {
        if (wsStartedUrl == null || !NativeWebSocket.Loaded) {
            return;
        }

        NativeWebSocket.Stop();
        wsStartedUrl = null;
        DropFrames();
        Randomizer.log("ws diag: socket stopped, this seed does not sync");
    }

    private static void DropFrames() {
        while (NativeWebSocket.GetPendingMessage() != null) {
        }
    }

    // one host, two schemes; the sidecar speaks both, with or without TLS
    public static string WebBase() =>
        (RandomizerSettings.DevSettings.PlainHttp ? "http://" : "https://") + RandomizerSettings.DevSettings.NetcodeHost.Value;

    public static string WsBase() =>
        (RandomizerSettings.DevSettings.PlainHttp ? "ws://" : "wss://") + RandomizerSettings.DevSettings.NetcodeHost.Value;

    // every netcode http request rides the sidecar: no sidecar, no http lane
    public static bool SidecarHttp => NativeWebSocket.AsyncHttpAvailable;

    public static bool HttpLaneOpen => !wsNoHttp && SidecarHttp;
    public const string FormType = "application/x-www-form-urlencoded";

    private static int tickHandle;
    private static int foundHandle;
    private static readonly List<int> sidecarForget = new List<int>();

    // alt+L: a stale reply must not land in the new game; the in-flight pickup goes back in line
    private static void DropSidecarHandles() {
        SidecarForget(tickHandle);
        SidecarForget(foundHandle);
        SidecarForget(completeHandle);
        tickHandle = 0;
        foundHandle = 0;
        completeHandle = 0;
        wsFoundToken = 0;
        RequeuePickup();
    }

    public static void SidecarForget(int handle) {
        if (handle != 0) {
            sidecarForget.Add(handle);
        }
    }

    // per-frame: retire fire-and-forget handles, land tick and found replies
    private static void PumpSidecar() {
        for (var i = sidecarForget.Count - 1; i >= 0; i--) {
            if (NativeWebSocket.HttpStatus(sidecarForget[i]) != NativeWebSocket.HttpPending) {
                NativeWebSocket.HttpRelease(sidecarForget[i]);
                sidecarForget.RemoveAt(i);
            }
        }

        if (tickHandle != 0) {
            var status = NativeWebSocket.HttpStatus(tickHandle);
            if (status != NativeWebSocket.HttpPending) {
                var body = status == 200 ? NativeWebSocket.HttpResponse(tickHandle) : null;
                NativeWebSocket.HttpRelease(tickHandle);
                tickHandle = 0;
                if (body != null && Characters.Sein) {
                    ProcessTickResponse(body);
                } else if (status == 412) {
                    Refuse();
                }
            } else if (Time.realtimeSinceStartup - tickSentAt > SidecarLimit) {
                // ticks only go out while this is clear, so a stuck one is the end of them
                SidecarForget(tickHandle);
                tickHandle = 0;
            }
        }

        if (foundHandle != 0) {
            var status = NativeWebSocket.HttpStatus(foundHandle);
            if (status != NativeWebSocket.HttpPending) {
                NativeWebSocket.HttpRelease(foundHandle);
                foundHandle = 0;
                FoundSidecarDone(status);
            } else if (Time.realtimeSinceStartup - foundSentAt > SidecarLimit) {
                // nothing else clears SendingPickup: a request that never finishes would wedge the queue
                SidecarForget(foundHandle);
                foundHandle = 0;
                RequeuePickup();
            }
        }

        if (completeHandle != 0) {
            var status = NativeWebSocket.HttpStatus(completeHandle);
            if (status != NativeWebSocket.HttpPending) {
                NativeWebSocket.HttpRelease(completeHandle);
                completeHandle = 0;
                OnCompleteStatus(status);
            } else if (Time.realtimeSinceStartup - completeSentAt > SidecarLimit) {
                SidecarForget(completeHandle);
                completeHandle = 0;
            }
        }
    }

    // 410 revokes RBs and drops; 406 and 2xx drop; 412 refuses the game; anything else requeues after a gap
    private static void FoundSidecarDone(int status) {
        if (SendingPickup == null) {
            return;
        }

        if (status == 410) {
            if (SendingPickup.type == "RB") {
                RandomizerBonus.UpgradeID(-int.Parse(SendingPickup.id));
            }

            SendingPickup = null;
        } else if (status == 406 || (status >= 200 && status < 300)) {
            SendingPickup = null;
        } else if (status == 412) {
            Refuse();
        } else {
            Randomizer.log($"found fallback: {(status > 0 ? "status" : "transport error")} {status}, requeued");
            foundRetryAt = Time.realtimeSinceStartup + RetryGap;
            RequeuePickup();
        }
    }

    // the one http door for pickups
    private static void SendFoundHttp() {
        if (!SidecarHttp) {
            RequeuePickup();
            return;
        }

        SidecarForget(foundHandle);
        foundSentAt = Time.realtimeSinceStartup;
        foundHandle = NativeWebSocket.HttpBegin("GET", SendingPickup.GetURL(), null, null);
        if (foundHandle == 0) {
            RequeuePickup();
        }
    }

    // the sidecar writes the url into its request line as given, so path text must arrive escaped
    public static string RequestUrl(string url) {
        return new Uri(url).AbsoluteUri;
    }

    // no transport for this one right now: back in line, never dropped
    private static void RequeuePickup() {
        if (SendingPickup != null) {
            PickupQueue.Enqueue(SendingPickup);
            SendingPickup = null;
        }
    }

    public static void UploadSeed() {
        try {
            // no transport yet: leave SeedSent false, Update retries until one appears
            if (!WsOpen && !HttpLaneOpen) {
                return;
            }

            var array = (string[])SeedHead.Clone();
            array[0] = array[0].Replace(',', '|');
            var seed = string.Join(",", array).Replace("#", "");
            if (WsOpen) {
                NativeWebSocket.SendText("seed:seed=" + EscapeLong(seed) + "&version=" + Randomizer.VERSION);
            } else {
                var handle = NativeWebSocket.HttpBegin("POST", RootUrl + "/setSeed",
                    "seed=" + EscapeLong(seed) + "&version=" + Randomizer.VERSION, FormType);
                if (handle == 0) {
                    return;  // leave SeedSent false; Update tries again
                }

                SidecarForget(handle);
            }

            SeedSent = true;
        } catch (Exception e) {
            Randomizer.LogError("UploadSeed: " + e.Message);
        }
    }

    // EscapeDataString throws past ~32k chars; chunking is safe unless a chunk splits a surrogate pair
    public static string EscapeLong(string s) {
        var sb = new StringBuilder();
        for (var i = 0; i < s.Length; i += 16000) {
            sb.Append(Uri.EscapeDataString(s.Substring(i, Math.Min(16000, s.Length - i))));
        }

        return sb.ToString();
    }

    public static bool getBit(int bf, int bit) {
        return 1 == (bf >> bit & 1);
    }

    public static int getTaste(int bf, int taste) {
        return bf >> 2 * taste & 3;
    }

    // One websocket frame: "tick:<body>" (same body as an http /tick/ reply, replied or pushed),
    // "foundack:<token>|<status>", "nohttp:", "err:<what>", ghost kinds; unknown kinds are dropped.
    public static void ProcessFrame(string frame) {
        try {
            var sep = frame.IndexOf(':');
            var kind = sep < 0 ? frame : frame.Substring(0, sep);
            if (kind == "tick" && sep >= 0) {
                if (!Characters.Sein) {
                    return;
                }

                ProcessTickResponse(frame.Substring(sep + 1));
            } else if (kind == "foundack" && sep >= 0) {
                // dropping the ack is safe: the 5s timeout resends
                if (!Characters.Sein) {
                    return;
                }

                OnFoundAck(frame.Substring(sep + 1));
            } else if (kind == "bingoack" && sep >= 0) {
                BingoController.OnBingoAck(frame.Substring(sep + 1));
            } else if (kind == "goals" && sep >= 0) {
                BingoController.LoadGoals(frame.Substring(sep + 1));
            } else if (kind == "wait" && sep >= 0) {
                RandomizerLobby.OnWait(frame.Substring(sep + 1));
            } else if (kind == "ghosts" && sep >= 0) {
                RandomizerGhostSignal.OnRoster(frame.Substring(sep + 1));
            } else if (kind == "ghost" && sep >= 0) {
                RandomizerGhostSignal.OnDescription(frame.Substring(sep + 1));
            } else if (kind == "ice" && sep >= 0) {
                RandomizerGhostSignal.OnIce(frame.Substring(sep + 1));
            } else if (kind == "completeack") {
                // no Sein guard: this arrives during credits
                int status;
                OnCompleteStatus(sep >= 0 && int.TryParse(frame.Substring(sep + 1), out status) ? status : 200);
            } else if (kind == "nohttp") {
                wsNoHttp = true;
                Randomizer.log("ws: server flagged http fallback unavailable; websocket-only mode");
            } else if (kind == "err" && sep >= 0) {
                // an err'd frame kind means an older server: that channel goes back to http
                var what = frame.Substring(sep + 1);
                if (what.StartsWith("found")) {
                    wsFoundUnsupported = true;
                    if (SendingPickup != null && wsFoundToken != 0 && !wsNoHttp) {
                        wsFoundToken = 0;
                        SendFoundHttp();
                    }
                } else if (what.StartsWith("goals")) {
                    BingoController.OnGoalsErr(what);
                } else if (what.StartsWith("bingo")) {
                    BingoController.OnBingoErr();
                } else if (what.StartsWith("ready")) {
                    RandomizerLobby.OnUnsupported();
                }

                if (what == "tick:412") {
                    Refuse();
                }

                Randomizer.log("ws: server err frame: " + what);
            } else {
                Randomizer.LogError("ProcessFrame: unknown frame kind: " + kind);
            }
        } catch (Exception e) {
            Randomizer.LogError("ProcessFrame threw error: " + e.Message);
        }
    }

    // Same statuses as the http door; transient failures retry up to 3 times on ws, then http.
    // A stale token means we already fell back, and the server dedups the replay.
    private static void OnFoundAck(string body) {
        var parts = body.Split('|');
        var token = int.Parse(parts[0]);
        var status = int.Parse(parts[1]);
        if (SendingPickup == null || token != wsFoundToken) {
            return;
        }

        wsFoundToken = 0;
        if (status == 410) {
            if (SendingPickup.type == "RB") {
                RandomizerBonus.UpgradeID(-int.Parse(SendingPickup.id));
            }

            SendingPickup = null;
        } else if (status < 300 || status == 406) {
            SendingPickup = null;
        } else if (status == 412) {
            Refuse();
        } else if (wsFoundAttempts < 3 && WsOpen) {
            SendFoundWs();
        } else {
            FoundFallback();
        }
    }

    // http if allowed, else resend on an open socket, else re-arm the 5s timeout and wait
    private static void FoundFallback() {
        if (HttpLaneOpen) {
            wsFoundToken = 0;
            SendFoundHttp();
        } else if (WsOpen) {
            SendFoundWs();
        } else {
            wsFoundSentAt = Time.realtimeSinceStartup;
        }
    }

    private static void SendFoundWs() {
        wsFoundToken = ++wsFoundCounter;
        wsFoundSentAt = Time.realtimeSinceStartup;
        wsFoundAttempts++;
        NativeWebSocket.SendText(SendingPickup.WsBody(wsFoundToken));
    }

    public static void ProcessTickResponse(string data) {
        Answered = Time.realtimeSinceStartup;
        try {
            if (Randomizer.CreditsActive) {
                RandomizerSwitch.SilentMode = true;
            }

            var mustRefreshLogic = false;
            var array = data.Split(',');
            var bf = int.Parse(array[0]);
            foreach (var skillInfoLine in SkillInfos) {
                if (getBit(bf, skillInfoLine.bit) && !Characters.Sein.PlayerAbilities.HasAbility(skillInfoLine.skill)) {
                    RandomizerSwitch.GivePickup(new RandomizerAction("SK", $"{skillInfoLine.id}"), 0, false);
                    mustRefreshLogic = true;
                }
            }

            var bf2 = int.Parse(array[1]);
            foreach (var eventInfoLine in EventInfos) {
                if (getBit(bf2, eventInfoLine.bit) && !eventInfoLine.checker()) {
                    RandomizerSwitch.GivePickup(new RandomizerAction("EV", $"{eventInfoLine.id}"), 0, false);
                    mustRefreshLogic = true;
                }
            }

            var bf4 = int.Parse(array[2]);
            foreach (var teleportInfoLine in TeleportInfos) {
                if (getBit(bf4, teleportInfoLine.bit) && !isTeleporterActivated(teleportInfoLine.id)) {
                    RandomizerSwitch.GivePickup(new RandomizerAction("TP", $"{teleportInfoLine.id}"), 0, false);
                    mustRefreshLogic = true;
                }
            }

            if (array[3] != "") {
                var upgrades = array[3].Split(';');
                foreach (var rawUpgrade in upgrades) {
                    var splitpair = rawUpgrade.Split('x');
                    if (splitpair[0].Contains("_")) {
                        if (WarpDatas.ContainsKey(splitpair[0])) {
                            WarpDatas[splitpair[0]].GrantFromNetwork();
                            continue;
                        }

                        Randomizer.LogError($"Unknown ?Warp? {rawUpgrade}");
                        continue;
                    }

                    // a token this dll cannot read costs only itself, not the rest of the tick
                    int id, cnt;
                    if (splitpair.Length < 2 || !int.TryParse(splitpair[0], out id) || !int.TryParse(splitpair[1], out cnt)) {
                        continue;
                    }

                    // 900-909: tree progress
                    if (id >= 900 && id < 910) {
                        var tree = id - 899;
                        var treeName = RandomizerTrackedDataManager.Trees[tree];
                        // a teammate's tree or relic is stamped offworld, like their upgrades
                        RandomizerStatsManager.PickupZone = "offworld";
                        try {
                            if (RandomizerTrackedDataManager.SetTree(tree)) {
                                Randomizer.showHint(RandomizerUI.Message.PickupMessage(treeName + " tree (activated by teammate)"));
                            }
                        } finally {
                            RandomizerStatsManager.PickupZone = null;
                        }
                        // 911-921: relic progress
                    } else if (id >= 911 && id < 922) {
                        var relicZone = RandomizerTrackedDataManager.Zones[id - 911];
                        RandomizerStatsManager.PickupZone = "offworld";
                        try {
                            if (RandomizerTrackedDataManager.SetRelic(relicZone)) {
                                Randomizer.showHint(RandomizerUI.Message.PickupMessage("#" + relicZone + " relic# (found by teammate)", 5f));
                            }
                        } finally {
                            RandomizerStatsManager.PickupZone = null;
                        }
                        // 100-129: bonus skills
                    } else if (id >= 100 && id < 130) {
                        if (cnt > 0 && RandomizerBonus.UpgradeCount(id) == 0) {
                            GrantUpgrade(id);
                        }
                        // everything else!
                    } else if (RandomizerBonus.UpgradeCount(id) < cnt) {
                        GrantUpgrade(id);
                        mustRefreshLogic = true;
                    } else if (!UnsentUpgrade(splitpair[0]) && RandomizerBonus.UpgradeCount(id) > cnt) {
                        RandomizerBonus.UpgradeID(-id);
                        mustRefreshLogic = true;
                    }
                }
            }

            // field 5, signals: multiworld always sends it (maybe empty) so slots sit at 6
            if (array.Length > 5 && array[5] != "") {
                // a seen signal still riding the tick lost its confirm: say it again now and then
                var reconf = ++signalTicks % ReconfTicks == 0;
                foreach (var text in array[5].Split('|')) {
                    if (text == "") {
                        continue;
                    }

                    if (CurrentSignals.Contains(text)) {
                        if (reconf) {
                            Conf(text);
                        }

                        continue;
                    }

                    if (text == "stop") {
                        RandomizerChaosManager.ClearEffects();
                    } else if (text.StartsWith("msg:")) {
                        if (!RandomizerSwitch.SilentMode) {
                            Randomizer.printInfo(text.Substring(4), 360);
                        }
                    } else if (text.StartsWith("win:")) {
                        if (BingoController.Active && Characters.Sein) {
                            BingoController.Won = true;
                        }

                        if (!RandomizerBonusSkill.UnlockCreditWarp(text.Substring(4))) {
                            if (!RandomizerSwitch.SilentMode) {
                                Randomizer.QueueWinMessage(text.Substring(4));
                            }

                            RandomizerStatsManager.WriteStatsFile();
                        }
                    } else if (text.StartsWith("dl:")) {
                        // archipelago death link: "<token>;<source>"
                        RandomizerDeathLink.OnSignal(text.Substring(3));
                    } else if (text.StartsWith("apfrom:")) {
                        // who found the slots this tick grants; must precede the slot field below
                        RandomizerMW.OnApFromSignal(text.Substring(7));
                    } else if (text == "spawnChaos") {
                        Randomizer.ChaosVerbose = true;
                        RandomizerChaosManager.SpawnEffect();
                        ChaosTimeoutCounter = 3600;
                    }

                    Conf(text);
                    CurrentSignals.Add(text);
                }
            } else {
                CurrentSignals.Clear();
            }

            if (Randomizer.SyncMode == 5 && array.Length > 7) {
                // names before slots, so this tick's grant messages can use them
                RandomizerMW.OnNamesField(array[7]);
            }

            if (Randomizer.SyncMode == 5 && array.Length > 6) {
                // multiworld: our slot bitfields (what others found for us)
                if (RandomizerMW.OnSlotsField(array[6])) {
                    mustRefreshLogic = true;
                }
            }

            // trailing and optional: a server that does not send it leaves Released alone
            if (array.Length > 9) {
                RandomizerMW.OnReleasedField(array[9]);
            }

            if (Randomizer.SyncMode == 5 && array.Length > 10 && RandomizerMW.OnExtraItemsField(array[10])) {
                mustRefreshLogic = true;
            }

            if (Randomizer.SyncMode == 5 && array.Length > 8 && array[8] != "") {
                // AP hints for the slots we asked about; absent until one is bought
                RandomizerMW.OnApHintsField(array[8]);
            }

            if (mustRefreshLogic) {
                RandomizerLocationManager.UpdateReachable();
            }
        } finally {
            RandomizerSwitch.SilentMode = false;
        }
    }

    // the server confirms exact matches only, so saying it twice is harmless
    private static void Conf(string text) {
        if (WsOpen) {
            NativeWebSocket.SendText("conf:" + text);
        } else if (HttpLaneOpen) {
            // escaped, or a "?" in the text would end the path and the server would confirm a different string
            SidecarForget(NativeWebSocket.HttpBegin("GET", RequestUrl(RootUrl + "/callback/" + Uri.EscapeDataString(text)), null, null));
        }
    }

    // queued or in flight: the server's count cannot include it yet
    private static bool UnsentUpgrade(string id) {
        return (SendingPickup != null && SendingPickup.type == "RB" && SendingPickup.id == id)
            || PickupQueue.Any(p => p.type == "RB" && p.id == id);
    }

    // a teammate's upgrade has no location and never passes through GivePickup
    private static void GrantUpgrade(int id) {
        RandomizerStatsManager.PickupZone = "offworld";
        try {
            RandomizerBonus.UpgradeID(id);
        } finally {
            RandomizerStatsManager.PickupZone = null;
        }
    }

    public static void FoundPickup(RandomizerAction action, int coords) {
        try {
            var pickup = new Pickup(action, coords);
            PickupQueue.Enqueue(pickup);
        } catch (Exception e) {
            Randomizer.LogError($"FoundPickup: {action.Action}: {e.Message}\n{e.StackTrace}");
        }
    }

    // Credits ping: the server's game end, which in multiworld releases our leftovers to their owners.
    // Retries with a growing gap until either lane answers 2xx, or 412 (the server has no such game).
    public static void SendGameComplete() {
        if (!Randomizer.Sync || Randomizer.SyncId == "") {
            return;
        }

        completePending = true;
        completeGap = FirstCompleteGap;
        TrySendComplete();
    }

    private static void TrySendComplete() {
        var now = Time.realtimeSinceStartup;
        try {
            if (WsOpen) {
                NativeWebSocket.SendText("complete:");
            } else if (HttpLaneOpen && completeHandle == 0) {
                completeSentAt = now;
                completeHandle = NativeWebSocket.HttpBegin("GET", RootUrl + "/complete", null, null);
            } else {
                // nothing went out, so the gap does not grow
                completeNextAt = now + FirstCompleteGap;
                return;
            }

            completeNextAt = now + completeGap;
            completeGap = Math.Min(completeGap * 2f, MaxCompleteGap);
        } catch (Exception e) {
            Randomizer.log("SendGameComplete: " + e.Message);
            completeNextAt = now + completeGap;
        }
    }

    private static void OnCompleteStatus(int status) {
        if ((status >= 200 && status < 300) || status == 412) {
            completePending = false;
        }
    }

    // warns once when a sync seed's server never answers; long enough to outlast a slow start
    private const float SilenceLimit = 30f;

    private static void Silent() {
        if (Warned || !Randomizer.Sync || Answered <= 0f ||
                Time.realtimeSinceStartup - Answered < SilenceLimit) {
            return;
        }

        Warned = true;
        if (!NativeWebSocket.Loaded) {
            var path = NativeWebSocket.DllPath ?? NativeWebSocket.DllResource;
            // the message parser reads "\n" as a line break, even inside a path
            if (path.Contains("\\n")) {
                path = path.Replace('\\', '/');
            }

            Randomizer.printInfo("netcode dll not found (check your antivirus for actions against " + path +
                " and make an exception if necessary)", 480);
            return;
        }

        Randomizer.printInfo(RandomizerText.Error("Not syncing") + ": no reply from the server. Check your Netcode URLs.", 480);
    }

    // 412: the server does not know this game. Nothing goes out until Alt+L; pickups stay queued.
    private static void Refuse() {
        if (Refused) {
            return;
        }

        Refused = true;
        Warned = true;
        wsFoundToken = 0;
        RequeuePickup();
        Randomizer.printInfo(RandomizerText.Error("Not syncing") + ": the server does not know this game. Reload the seed (Alt+L) to retry.", 480);
    }

    public static void FoundTP(string identifier) {
        if (!Randomizer.Sync) {
            return;
        }

        try {
            // the caller decides whether this is a new one: by here it is already activated
            if (TPIds.ContainsKey(identifier)) {
                FoundPickup(TPIds[identifier], 1); // this used to be -1 but multiworlds need that
            }
        } catch (Exception e) {
            Randomizer.LogError("FoundTP: " + e.Message);
        }
    }

    public static bool isTeleporterActivated(string identifier) {
        return isTeleporterActivated(identifier, true);
    }

    public static bool isTeleporterActivated(string identifier, bool translate) {
        if (translate) {
            identifier = Randomizer.TeleportTable[identifier].ToString();
        }

        try {
            if (Characters.Sein && Characters.Sein.Inventory) {
                if (identifier == "ginsoTree" && Characters.Sein.Inventory.GetRandomizerItem(1024) == 1) {
                    return true;
                }

                if (identifier == "forlorn" && Characters.Sein.Inventory.GetRandomizerItem(1025) == 1) {
                    return true;
                }

                if (identifier == "mountHoru" && Characters.Sein.Inventory.GetRandomizerItem(1026) == 1) {
                    return true;
                }
            }

            foreach (var gameMapTeleporter in TeleporterController.Instance.Teleporters) {
                if (gameMapTeleporter.Identifier == identifier) {
                    return gameMapTeleporter.Activated;
                }
            }
        } catch (Exception e) {
            Randomizer.LogError("IsTPActive: " + identifier + " " + e.Message + ". Not criticial unless repeating.");
        }

        return false;
    }

    private static float tslu;

    public static Pickup SendingPickup;

    public static string RootUrl;

    public static int PERIOD = 1;

    public static List<SkillInfoLine> SkillInfos;

    public static List<EventInfoLine> EventInfos;

    public static List<TeleportInfoLine> TeleportInfos;

    public static int ChaosTimeoutCounter;

    public static Queue<Pickup> PickupQueue;

    public static bool SeedSent;

    // the lines of the seed the server is sent, cached at parse: line 1 (the server reads its Sync id)
    public static string[] SeedHead;

    public static HashSet<string> CurrentSignals;

    // ticks with signals between re-sent confirms
    private const int ReconfTicks = 10;

    private static int signalTicks;

    public static bool NetworkFree => Randomizer.SyncId == "" || (PickupQueue.Count == 0 && SendingPickup == null);

    // form-encoded; the ws tick and the http /tick/ POST carry the same body
    private static string TickPayload() {
        var pos = Characters.Sein.Position;
        var sb = new StringBuilder();
        sb.Append("x=").Append(pos.x.ToString(CultureInfo.InvariantCulture));
        sb.Append("&y=").Append(pos.y.ToString(CultureInfo.InvariantCulture));
        sb.Append("&version=").Append(Uri.EscapeDataString(Randomizer.VERSION));
        for (var i = 0; i < 8; i++) {
            sb.Append("&seen_").Append(i).Append('=').Append(fixInt(Characters.Sein.Inventory.GetRandomizerItem(SeenBase + i)));
            sb.Append("&have_").Append(i).Append('=').Append(fixInt(Characters.Sein.Inventory.GetRandomizerItem(930 + i)));
        }

        // AP: manifest slots our own reveals want hinted; absent on other seeds
        var apHints = RandomizerMW.HintRequestField();
        if (apHints != null) {
            sb.Append("&aph=").Append(apHints);
        }

        // AP DeathLink counters, which the server diffs; absent without the option
        var deaths = RandomizerDeathLink.Field();
        if (deaths != null) {
            sb.Append("&dl=").Append(deaths);
        }

        // entrance doors used, bit i = RandomizerEntrances door i; absent on other seeds
        if (Randomizer.Entrance) {
            sb.Append("&ent=").Append(Characters.Sein.Inventory.GetRandomizerItem(RandomizerEntrances.TouchedId));
        }

        return sb.ToString();
    }

    // Write-off at 8 errors and no open since this socket started; one that opened reconnects forever.
    // The native counters run for the whole process, hence the baselines.
    private static void CheckWebsocketHealth() {
        if (wsDead || wsStartedUrl == null || !NativeWebSocket.Loaded) {
            return;
        }

        var errors = NativeWebSocket.GetErrorCount() - wsErrorsBefore;
        if (NativeWebSocket.GetOpenCount() == wsOpensBefore && errors >= 8) {
            wsDead = true;
            NativeWebSocket.Stop();
            wsStartedUrl = null; // so alt+L starts it again
            Randomizer.log($"websocket: giving up after {errors} failures ({NativeWebSocket.GetLastError()}); using http");
        }
    }

    // set when a sync seed loads, so the silence is measured from the game rather than boot
    public static float Answered;

    private static float lastTick;

    private const float TickGap = 2f;

    public static bool Refused { get; private set; }

    private static bool Warned;

    // eight seen-coords bitfields; the wire names them seen_i, so the ids are free to move
    public const int SeenBase = 4060;

    private static string wsStartedUrl;

    private static string wsUrl;

    private static bool wsDead;

    private static int wsLoadAttempts;

    private static float wsNextTry;

    private static int wsOpensBefore;

    private static int wsErrorsBefore;

    private static int wsFoundCounter;

    private static int wsFoundToken;

    private static float wsFoundSentAt;

    private static int wsFoundAttempts;

    private static bool wsFoundUnsupported;

    private static float foundSentAt;

    private static float tickSentAt;

    // a sidecar request that has not landed by now is never going to
    private const float SidecarLimit = 15f;

    // how long a lane that failed at the transport gets left alone
    private const float RetryGap = 5f;

    private static float foundRetryAt;

    private static bool wsWasOpen;

    private static bool wsNoHttp;

    private static bool completePending;

    private const float FirstCompleteGap = 3f;

    private const float MaxCompleteGap = 60f;

    private static float completeGap = FirstCompleteGap;

    private static float completeNextAt;

    private static int completeHandle;

    private static float completeSentAt;

    public static bool WsNoHttp => wsNoHttp;

    public static string fixInt(int stupidFuckingSignedInt) {
        return ((uint)stupidFuckingSignedInt).ToString();
    }

    public static Dictionary<string, RandomizerAction> TPIds = new Dictionary<string, RandomizerAction> {
        { "swamp", new RandomizerAction("TP", "Swamp") },
        { "sorrowPass", new RandomizerAction("TP", "Valley") },
        { "moonGrotto", new RandomizerAction("TP", "Grotto") },
        { "valleyOfTheWind", new RandomizerAction("TP", "Sorrow") },
        { "spiritTree", new RandomizerAction("TP", "Grove") },
        { "ginsoTree", new RandomizerAction("TP", "Ginso") },
        { "forlorn", new RandomizerAction("TP", "Forlorn") },
        { "mountHoru", new RandomizerAction("TP", "Horu") },
        { "mangroveFalls", new RandomizerAction("TP", "Blackroot") },
        { "sunkenGlades", new RandomizerAction("TP", "Glades") },
    };

    public class Pickup {
        public override bool Equals(object obj) {
            if (obj == null || GetType() != obj.GetType()) {
                return false;
            }

            var pickup = (Pickup)obj;
            return type == pickup.type && id == pickup.id && coords == pickup.coords;
        }

        public override int GetHashCode() {
            return (type + id).GetHashCode() ^ coords.GetHashCode();
        }

        public Pickup(string _type, string _id, int _coords) {
            type = _type;
            id = _id;
            coords = _coords;
            // read here: a queued report can go out from another zone
            zone = RandomizerStatsManager.CurrentZone();
        }

        public Pickup(RandomizerAction action, int _coords) : this(action.Action, action.ValAsStr(), _coords) {
        }

        public string CleanedId {
            get {
                var cleaned_id = id.Replace("#", "");
                if (cleaned_id.Contains("\\")) {
                    cleaned_id = cleaned_id.Split('\\')[0];
                }

                return cleaned_id;
            }
        }

        public string GetURL() {
            var url = RootUrl + "/found/" + coords + "/" + type + "/" + Uri.EscapeDataString(CleanedId);
            url += "?zone=" + Uri.EscapeDataString(zone);

            return RequestUrl(url);
        }

        // found:<token>|<qs>|<coords>|<kind>|<id>; id last, the server splits at most four times
        public string WsBody(int token) {
            return "found:" + token + "|zone=" + Uri.EscapeDataString(zone) + "|" + coords + "|" + type + "|" + CleanedId;
        }

        public string id;

        public string type;

        public int coords;

        public string zone;
        private string urlGarbage;
    }

    public class SkillInfoLine {
        public SkillInfoLine(int _id, int _bit, AbilityType _skill) {
            bit = _bit;
            id = _id;
            skill = _skill;
        }

        public override bool Equals(object obj) {
            if (obj == null || GetType() != obj.GetType()) {
                return false;
            }

            var skillInfoLine = (SkillInfoLine)obj;
            return bit == skillInfoLine.bit && id == skillInfoLine.id && skill == skillInfoLine.skill;
        }

        public override int GetHashCode() {
            return skill.GetHashCode() ^ id.GetHashCode() ^ bit.GetHashCode();
        }

        public int id;
        public int bit;
        public AbilityType skill;
    }

    public delegate int UpgradeCounter();

    public class UpgradeInfoLine {
        public UpgradeInfoLine(int _id, int _bit, bool _stacks, UpgradeCounter _counter) {
            bit = _bit;
            id = _id;
            stacks = _stacks;
            counter = _counter;
        }

        public override bool Equals(object obj) {
            if (obj == null || GetType() != obj.GetType()) {
                return false;
            }

            var upgradeInfoLine = (UpgradeInfoLine)obj;
            return bit == upgradeInfoLine.bit && id == upgradeInfoLine.id;
        }

        public override int GetHashCode() {
            return bit.GetHashCode() ^ id.GetHashCode();
        }

        public int id;

        public int bit;

        public bool stacks;

        public UpgradeCounter counter;
    }

    public delegate bool EventChecker();

    public class EventInfoLine {
        public EventInfoLine(int _id, int _bit, EventChecker _checker) {
            bit = _bit;
            id = _id;
            checker = _checker;
        }

        public override bool Equals(object obj) {
            if (obj == null || GetType() != obj.GetType()) {
                return false;
            }

            var eventInfoLine = (EventInfoLine)obj;
            return bit == eventInfoLine.bit && id == eventInfoLine.id;
        }

        public override int GetHashCode() {
            return bit.GetHashCode() ^ id.GetHashCode();
        }

        public int id;

        public EventChecker checker;

        public int bit;
    }

    public class TeleportInfoLine {
        public TeleportInfoLine(string _id, int _bit) {
            bit = _bit;
            id = _id;
        }

        public override bool Equals(object obj) {
            if (obj == null || GetType() != obj.GetType()) {
                return false;
            }

            var teleportInfoLine = (TeleportInfoLine)obj;
            return bit == teleportInfoLine.bit && id == teleportInfoLine.id;
        }

        public override int GetHashCode() {
            return bit.GetHashCode() ^ id.GetHashCode();
        }

        public string id;

        public int bit;
    }

    public class WarpData {
        public WarpData(string _name, string _area, int _x, int _y) {
            x = _x;
            y = _y;
            name = $"Warp to {_name}";
            area = _area;
        }

        public int x;
        public int y;
        public string name;
        public string area;

        public override int GetHashCode() {
            return name.GetHashCode();
        }

        public void GrantFromNetwork() {
            if (TeleporterController.HasCustomWarp(name)) {
                return;
            }

            if (!Randomizer.WarpLogicLocations.ContainsKey(name)) {
                Randomizer.WarpLogicLocations.Add(name, area);
            }

            RandomizerSwitch.GivePickup(new RandomizerAction("TW", $"{name},{x},{y}"), 0, false);
        }
    }


    public static Dictionary<string, WarpData> WarpDatas = new Dictionary<string, WarpData> {
        { "917_-70", new WarpData("Stomp Tree Roof", "StompAreaRoofExpWarp", 917, -70) },
        { "790_-195", new WarpData("Swamp Swim", "SwampWaterWarp", 790, -195) },
        { "720_-95", new WarpData("Inner Swamp EC", "InnerSwampSkyArea", 720, -95) },
        { "580_-345", new WarpData("Above Grotto Crushers", "AboveGrottoCrushersWarp", 580, -345) },
        { "513_-440", new WarpData("Grotto Energy Vault", "GrottoEnergyVaultWarp", 513, -440) },
        { "506_-246", new WarpData("Water Vein", "WaterVeinArea", 506, -246) },
        { "310_-230", new WarpData("Dash Plant", "DashPlantAccess", 310, -230) },
        { "258_-382", new WarpData("Right of Grenade Area", "GrenadeAreaAccess", 258, -382) },
        { "499_-505", new WarpData("Lost Grove Laser Lever", "LostGroveLaserLeverWarp", 499, -505) },
        { "-13_-96", new WarpData("Above Cflame Tree EX", "AboveChargeFlameTreeExpWarp", -13, -96) },
        { "70_-110", new WarpData("Spidersack Energy Door", "SpiderSacEnergyDoorWarp", 70, -110) },
        { "328_-176", new WarpData("Death Gauntlet Roof", "DeathGauntletRoof", 328, -176) },
        { "77_11", new WarpData("Horu Fields Push Block", "HoruFieldsPushBlock", 77, 11) },
        { "330_-63", new WarpData("Kuro CS AC", "HollowGroveTreeAbilityCellWarp", 330, -63) },
        { "380_-143", new WarpData("Butter Cell Floor", "GroveWaterStompAbilityCellWarp", 380, -143) },
        { "585_-68", new WarpData("Outer Swamp HC", "OuterSwampHealthCellWarp", 585, -68) },
        { "505_-108", new WarpData("Outer Swamp AC", "OuterSwampMortarAbilityCellLedge", 505, -108) },
        { "646_-127", new WarpData("Triforce AC", "SwampDrainlessArea", 646, -127) },
        { "-224_-85", new WarpData("Valley entry (upper)", "ValleyEntryTree", -224, -85) },
        { "-605_-255", new WarpData("Forlorn entrance", "OutsideForlorn", -605, -255) },
        { "-354_-98", new WarpData("Three Bird AC", "VallleyThreeBirdACWarp", -354, -98) },
        { "-570_156", new WarpData("Wilhelm EX", "WilhelmExpWarp", -570, 156) },
        { "-358_65", new WarpData("Stompless AC", "ValleyRightFastStomplessCellWarp", -358, 65) },
        { "-578_-25", new WarpData("Misty Entrance", "MistyEntrance", -578, -25) },
        { "-500_587", new WarpData("Sunstone Plant", "SunstoneArea", -500, 587) },
        { "-432_322", new WarpData("Sorrow Mapstone", "SorrowMapstoneWarp", -432, 322) },
        { "-595_385", new WarpData("Tumbleweed Keystone Door", "LeftSorrowTumbleweedDoorWarp", -595, 385) },
        { "510_910", new WarpData("Ginso Escape", "GinsoEscape", 510, 910) },
        { "539_434", new WarpData("Upper Ginso EC", "UpperGinsoEnergyCellWarp", 539, 434) },
        { "520_274", new WarpData("Lower Ginso Keystones", "GinsoMiniBossDoor", 520, 274) },
        { "69_96", new WarpData("Horu Escape Access", "HoruBasement", 69, 96) },
        { "155_362", new WarpData("Horu R1 Mapstone", "HoruR1MapstoneSecret", 155, 362) },
        { "254_188", new WarpData("Horu R4 Cutscene Rock", "HoruR4CutsceneTrigger", 254, 188) },
        { "-610_-312", new WarpData("Forlorn HC", "RightForlorn", -610, -312) },
        { "-747_-407", new WarpData("Forlorn Orb", "ForlornOrbPossession", -747, -407) },
        { "-820_-265", new WarpData("Forlorn Plant", "ForlornOrbPossession", -820, -265) },
        { "-219_-176", new WarpData("Spirit Cavern AC", "SpiritCavernsACWarp", -219, -176) },
        { "-162_-175", new WarpData("Above Gladeser", "GladesLaserArea", -162, -175) },
        { "-241_-211", new WarpData("Glades Loop Keystone", "UpperLeftGlades", -241, -211) },
    };
}
