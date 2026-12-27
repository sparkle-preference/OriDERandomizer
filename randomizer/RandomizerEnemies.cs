using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using Game;
using UnityEngine;
using Object = UnityEngine.Object;

// Enemy randomizer: a placeholder spawns the variant the seed rolled for it instead of its own enemy.
// The server rolls (seedbuilder/enemyroll.py); the //EnemyRolls= line indexes RandomizerEnemyData.Placements.
public static class RandomizerEnemies {
    public static bool Active;

    // the seed's //Enemies= line (seedbuilder/enemyopts.py); absent keys mean these
    public static string HpMode = "zone";        // zone, vanilla, or "lo-hi"
    public static string DmgMode = "zone";
    public static bool Floors;                   // floors=on: rolled enemies' settings are raised to RandomizerEnemyData.Floors
    public static string RespawnMode = "vanilla"; // vanilla, or "lo-hi" times each spot's own timer

    // a sped-up respawn never comes sooner than this, unless the spot's own timer already did
    public static float RespawnFloor = 10f;

    public static void ResetOptions() {
        HpMode = DmgMode = "zone";
        Floors = false;
        RespawnMode = "vanilla";
        s_table = null;
        s_mults = null;
    }

    public static void ParseOptions(string line) {
        foreach (var part in line.Trim().Split(';')) {
            var pair = part.Split(new[] { '=' }, 2);
            if (pair.Length != 2) {
                continue;
            }

            var key = pair[0].Trim().ToLower();
            var value = pair[1].Trim().ToLower();
            switch (key) {
                case "hp": HpMode = value; break;
                case "dmg": DmgMode = value; break;
                case "respawn": RespawnMode = value; break;
                case "floors":
                    // case-sensitive, as enemyopts.parse_meta reads it: another spelling is another key
                    if (pair[0].Trim() == "floors") {
                        Floors = pair[1].Trim() == "on";
                    }
                    break;
            }
        }
    }

    // "version:12,,7,..." one variant per placement, empty for vanilla; a table from other data plays vanilla
    public static void SetRolls(string line) {
        Load();
        s_table = null;
        var colon = line.IndexOf(':');
        var rolls = colon < 0 ? new string[0] : line.Substring(colon + 1).Trim().Split(',');
        if (colon < 0 || line.Substring(0, colon).Trim() != RandomizerEnemyData.Version || rolls.Length != s_index.Count) {
            Randomizer.LogError("enemies: the seed's rolls don't match this build's enemy table, playing vanilla enemies");
            return;
        }

        var table = new int[rolls.Length];
        for (var i = 0; i < rolls.Length; i++) {
            // "b<N>" reads bonus N when the placeholder spawns; stored as -(N + 2), -1 is vanilla
            table[i] = rolls[i] == "" ? -1 : rolls[i].StartsWith("b") ? -2 - int.Parse(rolls[i].Substring(1), CultureInfo.InvariantCulture) : int.Parse(rolls[i], CultureInfo.InvariantCulture);
            if (table[i] >= s_variants.Count) {
                Randomizer.LogError("enemies: roll " + i + " names a variant this build doesn't have, playing vanilla enemies");
                return;
            }
        }

        s_table = table;
    }

    // "version:2/,,/0.5,..." hp/dmg per placement (seedbuilder/enemymults.py); a set side replaces zone and mode scaling
    public static void SetMults(string line) {
        Load();
        s_mults = null;
        var colon = line.IndexOf(':');
        var entries = colon < 0 ? new string[0] : line.Substring(colon + 1).Trim().Split(',');
        if (colon < 0 || line.Substring(0, colon).Trim() != RandomizerEnemyData.Version || entries.Length != s_index.Count) {
            Randomizer.LogError("enemies: the seed's multipliers don't match this build's enemy table, ignoring them");
            return;
        }

        var mults = new float?[entries.Length][];
        for (var i = 0; i < entries.Length; i++) {
            if (entries[i] == "") {
                continue;
            }

            var pair = entries[i].Split('/');
            mults[i] = pair.Length == 2 ? new[] { Mult(pair[0]), Mult(pair[1]) } : null;
            if (mults[i] == null || mults[i][0] == -1f || mults[i][1] == -1f) {
                Randomizer.LogError("enemies: multiplier " + i + " isn't hp/dmg with positive numbers, ignoring them");
                return;
            }
        }

        s_mults = mults;
    }

    public static void ClearMults() {
        s_mults = null;
    }

    // blank is null, anything but a positive number is -1
    private static float? Mult(string text) {
        if (text == "") {
            return null;
        }

        return float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var value) && value > 0f && !float.IsInfinity(value) ? value : -1f;
    }

    private static float?[] MultsFor(RespawningPlaceholder target) {
        return s_mults != null && s_index.TryGetValue(target.MoonGuid.ToString(), out var i) ? s_mults[i] : null;
    }

    // zone, vanilla (the variant's own numbers), or zone times a seeded draw from lo-hi
    private static float ModeFactor(string mode, float zone, string salt) {
        if (mode == "vanilla") {
            return 1f;
        }

        var dash = mode.IndexOf('-');
        float lo, hi;
        if (dash > 0 && float.TryParse(mode.Substring(0, dash), NumberStyles.Float, CultureInfo.InvariantCulture, out lo)
                     && float.TryParse(mode.Substring(dash + 1), NumberStyles.Float, CultureInfo.InvariantCulture, out hi)) {
            var random = new System.Random(Hash(SeedKey() + "|" + salt));
            return zone * (lo + (float)random.NextDouble() * (hi - lo));
        }

        return zone;
    }

    public static float RespawnDelay(RespawningPlaceholder target) {
        return RespawnDelay(target.RespawnTime, target.MoonGuid.ToString());
    }

    // the spot's own timer times its seeded draw, capped at that timer and floored at RespawnFloor
    public static float RespawnDelay(float own, string guid) {
        if (!Active || RespawnMode == "vanilla") {
            return own;
        }

        var sped = own * ModeFactor(RespawnMode, 1f, guid + "|respawn");
        return Mathf.Max(Mathf.Min(sped, own), Mathf.Min(RespawnFloor, own));
    }

    private class Kind {
        public string Name;
        public string Spots;
        public bool Clings;
    }

    private class Variant {
        public int Index;
        public string Prefab;
        public string Class;
        public string Settings;
        public float[] Home;
        public Kind Kind;
    }

    private static readonly string[] DamageFields = { "DamageOnTouch", "ProjectileDamage", "ExplosionDamage", "LaserDamage", "GroundStompDamage" };
    private static readonly string[] ExpFields = { "NumberOfExpOrbsToDrop", "TotalExpOrbsToDrop" };

    private static Dictionary<string, Kind> s_kindOf;
    private static List<Variant> s_variants;
    private static Dictionary<string, string> s_donors;
    private static HashSet<string> s_arena;
    private static Dictionary<string, float[]> s_zones;
    private static Dictionary<string, string> s_placements;
    private static Dictionary<string, string> s_floors;
    private static Dictionary<string, int> s_index;   // placeholder guid -> its row in the seed's table

    private static int[] s_table;                      // the seed's variant per placement, -1 for vanilla
    private static float?[][] s_mults;                 // the seed's hp and dmg multiplier per placement, null for the zone's
    private static string s_force;

    private static readonly Dictionary<string, RespawningPlaceholder> s_templates = new Dictionary<string, RespawningPlaceholder>();
    private static readonly HashSet<string> s_wanted = new HashSet<string>();

    // prefabs an on-screen placeholder is waiting for: their donors load first
    private static readonly List<string> s_urgent = new List<string>();
    private static readonly List<string> s_pins = new List<string>();
    private static float s_nextScan;
    private static float s_askedAt = -100f;
    private static bool s_warmed;

    // RB|1111's enemies still waiting for their template: variant and spot
    private static readonly List<KeyValuePair<int, Vector2>> s_due = new List<KeyValuePair<int, Vector2>>();

    // how far off its surface a turned walker spawns, so its capsule starts clear of the level
    public static float WalkerLift = 1.5f;

    // an elemental standing in for a spider is a small, slow one
    public static float StandInScale = 0.6f;
    public static float StandInPace = 4f / 3f;
    private static readonly string[] PacedFields = { "ChargeDuration", "ShootingDuration" };

    // how close Ori must be before a flying fish gives chase
    public static float FlyingFishReach = 14f;

    // enemies placed underwater move and fire this much slower
    public static float WetSpeed = 0.6f;

    private static readonly string[] WetSlowed = { "Speed", "MoveBackSpeed", "ProjectileSpeed", "LaserChaseSpeed", "Acceleration", "DashDistance" };
    private static readonly string[] WetDelayed = { "ChargeDuration", "ChargingDuration", "DashAlertDelay", "JumpDelay" };

    // how far a clinger looks for the surface its spot faces
    public static float SettleReach = 20f;

    // a slime's sweep starts this far back off its spot: a sweep passes through whatever it starts inside
    public static float SettleBack = 1f;

    // a worm rests this far off its surface, as vanilla's do; lower, its aim test starts underground and it never emerges
    public static float WormLift = 1.9f;

    // a slime admitted to a water spot faces the surface within this reach that admitted it
    public static float WaterReach = 8f;

    // any other enemy at a shark's spot starts this far above it (the spot sits in the lava, the pool or the floor)
    public static float SharkLift = 6f;

    // a drop slime away from a roof hangs this far under the ceiling above its spot, as vanilla's do
    public static float DropHang = 1.4f;
    public static float HangReach = 20f;

    // the kinds the Pokeball (bonus skill 112) catches, by the names it shows
    private static readonly Dictionary<string, string> Catchable = new Dictionary<string, string> {
        { "Fronkeys", "Fronkey" },
        { "Frogs", "Frog" },
        { "Banelings", "Baneling" },
        { "Birds", "Bird" },
        { "Fish", "Fish" },
    };

    // where the Pokeball lets its enemy go when its catch spot won't do, and how far a walker's floor may lie below
    public static float ReleaseReach = 4f;
    public static float ReleaseDrop = 20f;

    // the upgrade that puts the Pokeball's enemy where slots 91 and 92 say
    public const int SpawnHeldId = 1111;

    // testing: every rolled placeholder takes this kind or prefab; null undoes it
    public static void SetForce(string kindOrPrefab) {
        s_force = kindOrPrefab;
    }

    public static Entity Instantiate(RespawningPlaceholder target) {
        if (!Active) {
            return null;
        }

        var variant = VariantFor(target);
        var own = OwnPrefab(target);
        var mults = MultsFor(target);
        if (variant == null || own == null) {
            return mults == null ? null : Scaled(target, mults);
        }

        s_kindOf.TryGetValue(own.name, out var ownKind);
        var guidKey = target.MoonGuid.ToString();
        var spot = Spot(target, ownKind, out var gravity);
        var source = variant.Prefab == own.name ? target : Template(variant.Prefab);
        var maker = variant.Class == target.GetType().Name ? target : Template(variant.Prefab);
        if (source == null || maker == null) {
            return null;
        }

        var prefabField = PrefabField(maker.GetType());
        var settingsField = maker.GetType().GetField("Settings");
        var savedPrefab = prefabField.GetValue(maker);
        var savedSettings = settingsField.GetValue(maker);
        var settings = Copy(savedSettings, true);
        var factors = Factors(target, variant);
        factors[0] = mults?[0] ?? ModeFactor(HpMode, factors[0], guidKey + "|hp");
        factors[1] = mults?[1] ?? ModeFactor(DmgMode, factors[1], guidKey + "|dmg");
        Fill(settings, variant, factors);
        if (maker == target) {
            KeepStomp(settings, savedSettings);
        }

        var spotSettings = target.GetType().GetField("Settings")?.GetValue(target);
        KeepSpot(settings, spotSettings, "CanTurnAround", true);
        KeepSpot(settings, spotSettings, "Perched", false);

        var t = maker.transform;
        var pose = new[] { t.position, t.eulerAngles, t.localScale };
        if (maker != target) {
            t.position = target.transform.position + (spot == "shark" && variant.Kind.Name != "Sharks" ? Vector3.up * SharkLift : Vector3.zero);
            t.rotation = !variant.Kind.Clings ? Quaternion.identity : ownKind.Clings ? Upright(target.transform) : Quaternion.Euler(0f, 0f, gravity);
            Vector3 toward;
            if (spot == "water" && variant.Kind.Clings && SurfaceNear(target.transform.position, WaterReach, out toward)) {
                t.rotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(toward.y, toward.x) * Mathf.Rad2Deg + 90f);
            }
            t.localScale = new Vector3(target.transform.lossyScale.x < 0f ? -1f : 1f, 1f, 1f);
            if (variant.Kind.Name == "DropSlugs" && spot != "roof") {
                Hang(t, settings, target.transform.position);
            }
        }

        Entity entity;
        try {
            prefabField.SetValue(maker, PrefabField(source.GetType()).GetValue(source));
            settingsField.SetValue(maker, settings);
            entity = maker is ShootingSpiderPlaceholder && maker != target ? Spider((ShootingSpiderPlaceholder)maker) : maker.Instantiate();
        } finally {
            prefabField.SetValue(maker, savedPrefab);
            settingsField.SetValue(maker, savedSettings);
            if (maker != target) {
                t.position = pose[0];
                t.eulerAngles = pose[1];
                t.localScale = pose[2];
            }
        }

        if (maker != target) {
            entity.transform.parent = target.transform.parent;
            // a broken armour hands the bare rhino to the placeholder that built it, which must be the target
            if (entity is ArmouredRammingEnemy armoured) {
                armoured.OnReplacedAction = target.Adopt;
            }
        }

        RaiseSight(entity, variant.Prefab);
        if (variant.Kind.Name == "Elementals" && ownKind != null && ownKind.Name == "Spiders") {
            entity.transform.localScale *= StandInScale;
            Pace(entity, StandInPace);
            // a beam draws its length in local units but hits in world units, so only its width shrinks
            var rock = entity as FloatingRockLaserEnemy;
            if (rock != null) {
                rock.Laser.transform.localScale /= StandInScale;
                var beam = rock.Laser.LaserBeam.BeamLenghtScaleTransform;
                beam.localScale = Vector3.Scale(beam.localScale, new Vector3(StandInScale, 1f, 1f));
            }
        }

        // the root turns too: enemies find the player through it (PositionToPlayerPosition), and it carries the hitbox
        var walker = entity as GroundEnemy;
        if (walker != null && spot != "floor" && gravity != 0f) {
            walker.PlatformMovement.GravityAngle = gravity;
            walker.transform.rotation = Quaternion.Euler(0f, 0f, gravity);
            walker.transform.position -= walker.PlatformMovement.GravityDirection * WalkerLift;
            walker.gameObject.AddComponent<RandomizerEnemyGrip>().Walker = walker;
        }

        if (variant.Kind.Clings && maker != target) {
            Settle(entity);
        }

        var fish = entity as FishEnemy;
        if (fish != null && spot != "water") {
            Fly(fish, target.transform.parent);
        } else if (fish == null && (spot == "water" || WaterZone.PositionInWater(entity.transform.position))) {
            Soak(entity);
            entity.gameObject.AddComponent<RandomizerWaterBorn>();
        }

        // a borrowed spot has only the enemy stoppers its own kind needed
        if (walker != null && variant.Kind != ownKind) {
            RandomizerLedges.Watch(walker, target.transform.position, guidKey);
        }

        // a shark away from its zone has nothing to call it up: a lure stands in for the zone
        var shark = entity as JumpShootShark;
        if (shark != null && spot != "shark") {
            var lure = entity.gameObject.AddComponent<RandomizerSharkLure>();
            lure.Shark = shark;
            lure.Spot = target.transform.position;
            lure.Floor = RandomizerLedges.Scan(target.transform.position);
        }

        // Wilhelm's scream zones go with whatever stands on his cliff; a frog reads them itself
        if (maker != target) {
            RandomizerScream.Watch(entity, spotSettings);
        }

        ScaleBlast(entity, factors[1]);
        if (s_arena.Contains(guidKey) && mults?[0] == null) {
            var health = Enemy.ScaleHealth(VanillaHealth(target));
            entity.DamageReciever.SetHealth(health);
            entity.DamageReciever.SetMaxHealth(health);
        }

        return entity;
    }

    // a vanilla spot with a multiplier: its own enemy from its own settings, scaled
    private static Entity Scaled(RespawningPlaceholder target, float?[] mults) {
        var field = target.GetType().GetField("Settings");
        var saved = field?.GetValue(target);
        if (saved == null) {
            return null;
        }

        var factors = new[] { mults[0] ?? 1f, mults[1] ?? 1f };
        var settings = Copy(saved, true);
        Scale(settings, factors);
        Entity entity;
        try {
            field.SetValue(target, settings);
            entity = target.Instantiate();
        } finally {
            field.SetValue(target, saved);
        }

        ScaleBlast(entity, factors[1]);
        return entity;
    }

    // a baneling's blast is on its prefab, not the placeholder's settings
    private static void ScaleBlast(Entity entity, float factor) {
        var kamikaze = entity as KamikazeSootEnemy;
        if (kamikaze != null) {
            kamikaze.Settings.ExplosionDamage = Mathf.Max(1, Mathf.RoundToInt(kamikaze.Settings.ExplosionDamage * factor));
            kamikaze.DamageDealer.Damage = kamikaze.Settings.ExplosionDamage;
        }
    }

    // true while this placeholder's variant waits on a template; it spawns on a later frame
    public static bool Waiting(RespawningPlaceholder target) {
        if (!Active) {
            return false;
        }

        var variant = VariantFor(target);
        var own = OwnPrefab(target);
        if (variant == null || own == null || Template(variant.Prefab) != null) {
            return false;
        }

        if (variant.Prefab == own.name && variant.Class == target.GetType().Name) {
            return false;
        }

        s_wanted.Add(variant.Prefab);
        if (!s_urgent.Contains(variant.Prefab)) {
            s_urgent.Add(variant.Prefab);
        }

        return true;
    }

    // any placeholder can give its prefab and settings; its scene references stay behind
    public static void Offer(RespawningPlaceholder donor) {
        if ((!Active && s_wanted.Count == 0) || donor == null || donor.name.StartsWith("enemyTemplate ")) {
            return;
        }

        // without rolls, only the prefabs the Pokeball wants
        var prefab = OwnPrefab(donor);
        if (prefab == null || Template(prefab.name) != null || (!Active && !s_wanted.Contains(prefab.name))) {
            return;
        }

        var go = new GameObject("enemyTemplate " + prefab.name);
        go.SetActive(false);
        Object.DontDestroyOnLoad(go);
        var template = (RespawningPlaceholder)go.AddComponent(donor.GetType());
        for (var type = donor.GetType(); type != typeof(RespawningPlaceholder); type = type.BaseType) {
            foreach (var field in type.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly)) {
                field.SetValue(template, Copy(field.GetValue(donor), false));
            }
        }

        s_templates[prefab.name] = template;
        s_wanted.Remove(prefab.name);
        Randomizer.log("enemies: template " + prefab.name + " from " + donor.transform.root.name);
    }

    // templates outlive scenes, so every prefab is captured once per process, a donor scene at a time
    public static void Tick() {
        if (!Characters.Sein || Time.realtimeSinceStartup < s_nextScan) {
            return;
        }

        s_nextScan = Time.realtimeSinceStartup + 0.5f;
        // an RI can fill the ball too, so its template is fetched for whatever it holds
        if (RandomizerBonusSkill.Pokeball > 0) {
            Want(RandomizerBonusSkill.Pokeball - 1);
        }

        SpawnDue();
        if (Active && s_table == null) {
            Active = false;  // no rolls to play: vanilla enemies, and donor scenes only for the Pokeball
        }

        if (Active && !s_warmed) {
            s_warmed = true;
            Load();
            foreach (var prefab in s_kindOf.Keys) {
                if (Template(prefab) == null) {
                    s_wanted.Add(prefab);
                }
            }
        }

        if (s_wanted.Count == 0 && s_pins.Count == 0) {
            return;
        }

        foreach (var found in Resources.FindObjectsOfTypeAll(typeof(RespawningPlaceholder))) {
            Offer(found as RespawningPlaceholder);
        }

        ReleaseDonors();
        s_urgent.RemoveAll(prefab => !s_wanted.Contains(prefab));
        if (s_urgent.Count > 0) {
            AskForDonor(s_urgent[0]);
            return;
        }

        foreach (var prefab in s_wanted) {
            AskForDonor(prefab);
            break;
        }
    }

    public static void Reset() {
        Active = false;
        s_due.Clear();
        s_wanted.Clear();
        s_urgent.Clear();
        Unpin();
        s_warmed = false;
        s_askedAt = -100f;
    }

    // one line per live placeholder: what it was, what it rolled, and where that enemy is now
    public static string Report() {
        var lines = new List<string>();
        foreach (var target in RespawningPlaceholder.All) {
            var own = OwnPrefab(target);
            var variant = VariantFor(target);
            var pos = target.transform.position;
            var entity = target.CurrentEntity;
            var now = entity == null ? (target.EntityIsDead ? "dead" : "unspawned")
                : string.Format("{0} at ({1:0.0},{2:0.0}) hp {3}/{4}", entity.name, entity.transform.position.x, entity.transform.position.y,
                    entity.DamageReciever.Health, entity.DamageReciever.MaxHealth);
            var respawn = RespawnMode == "vanilla" || !target.RespawnOnTimeout || target.RespawnTime == 0f ? ""
                : string.Format(" respawn {0:0.0}/{1:0}s", RespawnDelay(target), target.RespawnTime);
            lines.Add(string.Format("{0} ({1:0.0},{2:0.0}) r{3:0} -> {4}{5} | {6}", own == null ? "?" : own.name, pos.x, pos.y, target.transform.eulerAngles.z,
                variant == null ? "vanilla" : variant.Prefab + " #" + variant.Index + " x" + string.Join("/", Array.ConvertAll(Factors(target, variant), f => f.ToString("0.00"))) +
                (Template(variant.Prefab) == null ? " (waiting)" : ""), respawn, now));
        }

        return string.Join("\n", lines.ToArray());
    }

    // one tab-separated row per live placeholder, for the probe scripts
    public static string Probe() {
        var lines = new List<string>();
        foreach (var target in RespawningPlaceholder.All) {
            var own = OwnPrefab(target);
            var entity = target.CurrentEntity;
            var spot = "-";
            var gravity = 0f;
            if (own != null && s_kindOf != null && s_kindOf.TryGetValue(own.name, out var ownKind)) {
                spot = Spot(target, ownKind, out gravity);
            }

            var row = new List<string> {
                target.GetInstanceID().ToString(), own == null ? "?" : own.name, spot, gravity.ToString("0"), target.EntityIsDead ? "dead" : "alive",
                target.transform.position.x.ToString("0.0"), target.transform.position.y.ToString("0.0")
            };
            if (entity != null) {
                var walker = entity as GroundEnemy;
                var sprite = entity as SpriteEntity;
                row.AddRange(new[] {
                    entity.name, entity.GetInstanceID().ToString(), entity.transform.position.x.ToString("0.00"), entity.transform.position.y.ToString("0.00"),
                    entity.transform.eulerAngles.z.ToString("0"), walker == null ? "-" : walker.PlatformMovement.IsOnGround.ToString(),
                    sprite == null ? "-" : sprite.FaceLeft.ToString(), entity.PositionToPlayerPosition.x.ToString("0.0"), entity.IsInWater.ToString(),
                    entity.DamageReciever.Health.ToString("0")
                });
            }

            lines.Add(string.Join("\t", row.ToArray()));
        }

        return string.Join("\n", lines.ToArray());
    }

    // live projectiles with their owner, for checking which way turned enemies shoot
    public static string Shots() {
        var lines = new List<string>();
        foreach (var found in Object.FindObjectsOfType(typeof(Projectile))) {
            var shot = (Projectile)found;
            var owner = shot.Owner == null ? "-" : shot.Owner.transform.root == shot.Owner.transform ? shot.Owner.name : shot.Owner.transform.parent.name;
            lines.Add(string.Format("{0}\t{1:0.0}\t{2:0.0}\t{3:0.00}\t{4:0.00}", owner, shot.transform.position.x, shot.transform.position.y, shot.Direction.x, shot.Direction.y));
        }

        return string.Join("\n", lines.ToArray());
    }

    // every live placeholder drops its enemy and spawns afresh, dead ones included
    public static void RespawnAll() {
        foreach (var target in RespawningPlaceholder.All.ToArray()) {
            target.DestroyCurrentInstance();
            target.PerformRespawn();
        }
    }

    // a variant at a spot, outside any placeholder, for looking at
    public static Entity SpawnVariant(int index, float x, float y, float rotation, bool faceLeft) {
        Load();
        var variant = s_variants[index];
        var maker = Template(variant.Prefab);
        if (maker == null) {
            s_wanted.Add(variant.Prefab);
            return null;
        }

        var settingsField = maker.GetType().GetField("Settings");
        var saved = settingsField.GetValue(maker);
        var settings = Copy(saved, true);
        Apply(settings, variant.Settings);
        ApplyFloors(settings, variant.Prefab);
        maker.transform.position = new Vector3(x, y, 0f);
        maker.transform.eulerAngles = new Vector3(0f, 0f, rotation);
        maker.transform.localScale = new Vector3(faceLeft ? -1f : 1f, 1f, 1f);
        try {
            settingsField.SetValue(maker, settings);
            var entity = maker is ShootingSpiderPlaceholder ? Spider((ShootingSpiderPlaceholder)maker) : maker.Instantiate();
            RaiseSight(entity, variant.Prefab);
            return entity;
        } finally {
            settingsField.SetValue(maker, saved);
        }
    }

    // the Pokeball's name for a variant it holds, or null for one it couldn't have caught
    public static string CatchName(int index) {
        Load();
        string name;
        return index >= 0 && index < s_variants.Count && s_variants[index].Kind != null && Catchable.TryGetValue(s_variants[index].Kind.Name, out name) ? name : null;
    }

    // the Pokeball takes the nearest enemy it can: its variant, or -1; arena enemies stay put.
    // offset is where it stood from Ori: x along his facing, y up
    public static int Catch(out bool arena, out Vector2 offset) {
        arena = false;
        offset = Vector2.zero;
        Load();
        var targetting = Characters.Sein.Abilities.SpiritFlameTargetting;
        if (!targetting) {
            return -1;
        }

        targetting.UpdateClosestAttackables();
        foreach (var attackable in targetting.ClosestAttackables) {
            var target = attackable as EntityTargetting;
            var entity = target == null ? null : target.Entity;
            if (entity == null) {
                continue;
            }

            var released = entity.GetComponent<RandomizerReleased>();
            if (released != null) {
                offset = Offset(entity);
                RandomizerPokeballWarp.Begin(entity, true, true);
                return released.Variant;
            }

            var owner = RespawningPlaceholder.All.Find(p => p.CurrentEntity == entity);
            if (owner == null) {
                continue;
            }

            var variant = (Active ? VariantFor(owner) : null) ?? Surveyed(owner);
            if (variant == null || CatchName(variant.Index) == null) {
                continue;
            }

            if (s_arena.Contains(owner.MoonGuid.ToString())) {
                arena = true;
                continue;
            }

            var own = OwnPrefab(owner);
            if (Template(variant.Prefab) == null && own != null && own.name == variant.Prefab) {
                s_wanted.Add(variant.Prefab);
                Offer(owner);
            }

            if (Template(variant.Prefab) == null) {
                continue;
            }

            // not a kill: its placeholder keeps holding it, so nothing respawns until Ori leaves the scene or reloads
            entity.gameObject.AddComponent<RandomizerPocketed>();
            CameraFrustumOptimizer.Unregister(entity);  // it would wake the enemy on coming back into view
            offset = Offset(entity);
            RandomizerPokeballWarp.Begin(entity, true, false);
            return variant.Index;
        }

        return -1;
    }

    private static Vector2 Offset(Entity entity) {
        var sein = Characters.Sein;
        var offset = entity.transform.position - sein.Position;
        return new Vector2(sein.FaceLeft ? -offset.x : offset.x, offset.y);
    }

    // the Pokeball's enemy, let go where it stood from Ori when caught (mirrored to his facing); null while its template loads
    public static Entity Release(int index, Vector2 offset) {
        var sein = Characters.Sein;
        var variant = s_variants[index];
        var at = Landing(sein.Position, sein.Position + new Vector3(sein.FaceLeft ? -offset.x : offset.x, offset.y), variant.Kind != null && Takes(variant.Kind, "air"));
        var manager = Core.Scenes.Manager;
        var scene = manager.CurrentScene == null ? null : manager.GetSceneManagerScene(manager.CurrentScene.Scene);
        var entity = Place(index, at, scene == null ? null : scene.SceneRoot);
        if (entity != null) {
            RandomizerPokeballWarp.Begin(entity, false, false);
        }

        return entity;
    }

    // RB|1111: what the ball holds, at the spot slots 91 and 92 name; the ball keeps it
    public static void SpawnHeld() {
        var index = RandomizerBonusSkill.Pokeball - 1;
        if (CatchName(index) == null) {
            Randomizer.log("enemies: nothing in slot 88 for RB|" + SpawnHeldId + " to spawn");
            return;
        }

        s_due.Add(new KeyValuePair<int, Vector2>(index, RandomizerBonusSkill.PokeballSpot));
        SpawnDue();
    }

    // one whose template isn't there yet waits for it; one whose room isn't up is dropped, as a room going down drops its enemies
    private static void SpawnDue() {
        // a pause only stops what was there when it began
        if (s_due.Count == 0 || Characters.Sein.IsSuspended || GameController.Instance.GameplaySuspended) {
            return;
        }

        var manager = Core.Scenes.Manager;
        var waiting = s_due.ToArray();
        s_due.Clear();
        foreach (var due in waiting) {
            if (!manager.SceneVisibleAtPosition(due.Value)) {
                Randomizer.log("enemies: no room up at " + due.Value + " for RB|" + SpawnHeldId);
                continue;
            }

            var entity = Place(due.Key, due.Value, manager.FindLoadedSceneRootFromPosition(due.Value));
            if (entity == null) {
                s_due.Add(due);
                continue;
            }

            // a death undoes whatever asked for it, so the enemy goes too
            entity.gameObject.AddComponent<DestroyOnRestoreCheckpoint>();
        }
    }

    // a load or a death forgets the spawns still waiting
    public static void OnGameSerializeLoad() {
        s_due.Clear();
    }

    // outside any placeholder: the enemy lives and unloads with root's scene, and the ball can take it back; null while its template loads
    private static Entity Place(int index, Vector3 at, SceneRoot root) {
        var entity = SpawnVariant(index, at.x, at.y, 0f, at.x > Characters.Sein.Position.x);
        if (entity == null) {
            return null;
        }

        if (root != null) {
            entity.transform.parent = root.transform;
            entity.SetSceneRoot(root.MetaData.SceneMoonGuid);
        }

        var fish = entity as FishEnemy;
        if (fish != null && !WaterZone.PositionInWater(at)) {
            Fly(fish, entity.transform.parent);
        } else if (fish == null && WaterZone.PositionInWater(at)) {
            Soak(entity);
            entity.gameObject.AddComponent<RandomizerWaterBorn>();
        }

        var walker = entity as GroundEnemy;
        if (walker != null) {
            RandomizerLedges.Watch(walker, at, null);
        }

        entity.gameObject.AddComponent<RandomizerReleased>().Variant = index;
        return entity;
    }

    // short of any wall between Ori and the spot, inside a loaded scene, and over a floor unless it flies; else just ahead of Ori
    private static Vector3 Landing(Vector3 from, Vector3 to, bool flies) {
        var toward = to - from;
        RaycastHit hit;
        if (toward.magnitude > 0.01f && LevelHit(from, toward.normalized, toward.magnitude, out hit)) {
            to = from + toward.normalized * Mathf.Max(0f, hit.distance - 1f);
        }

        if (Core.Scenes.Manager.SceneVisibleAtPosition(to) && (flies || LevelHit(to, Vector3.down, ReleaseDrop, out hit))) {
            return to;
        }

        var ahead = Characters.Sein.FaceLeft ? Vector3.left : Vector3.right;
        return from + ahead * (LevelHit(from, ahead, ReleaseReach, out hit) ? Mathf.Max(0f, hit.distance - 1f) : ReleaseReach);
    }

    // the held enemy's template is gone after a restart: fetch it ahead of the release
    public static void Want(int index) {
        if (CatchName(index) != null && Template(s_variants[index].Prefab) == null) {
            s_wanted.Add(s_variants[index].Prefab);
        }
    }

    public static string Variants() {
        Load();
        var lines = new List<string>();
        foreach (var variant in s_variants) {
            lines.Add(variant.Index + " " + variant.Prefab + " " + variant.Settings);
        }

        return string.Join("\n", lines.ToArray());
    }

    private static Variant VariantFor(RespawningPlaceholder target) {
        Load();
        int index;
        if (!s_index.TryGetValue(target.MoonGuid.ToString(), out index)) {
            return null;
        }

        var roll = s_table == null ? -2 : s_table[index];
        if (s_force != null && roll != -1) {
            var forced = s_variants.FindAll(v => v.Kind != null && (v.Kind.Name == s_force || v.Prefab == s_force));
            return forced.Count == 0 ? null : forced[new System.Random(Hash(SeedKey() + "|" + target.MoonGuid)).Next(forced.Count)];
        }

        if (roll <= -2 && s_table != null) {
            // bonus value v takes variant v - 1; unset or out of range stays vanilla
            var value = Characters.Sein == null ? 0 : Characters.Sein.Inventory.GetRandomizerItem(-2 - roll);
            return value >= 1 && value <= s_variants.Count ? s_variants[value - 1] : null;
        }

        return roll < 0 ? null : s_variants[roll];
    }

    // a vanilla enemy's variant: the survey row for its prefab whose settings differ least from its own
    private static Variant Surveyed(RespawningPlaceholder placeholder) {
        var own = OwnPrefab(placeholder);
        var field = placeholder.GetType().GetField("Settings");
        var settings = field == null ? null : field.GetValue(placeholder);
        Variant nearest = null;
        var fewest = int.MaxValue;
        foreach (var variant in s_variants) {
            if (own == null || settings == null || variant.Prefab != own.name || variant.Class != placeholder.GetType().Name) {
                continue;
            }

            var misses = Misses(settings, variant.Settings);
            if (misses < fewest) {
                nearest = variant;
                fewest = misses;
            }
        }

        return nearest;
    }

    private static bool Takes(Kind kind, string spot) {
        return Array.IndexOf(kind.Spots.Split(' '), spot) >= 0;
    }

    // what surface a placeholder's enemy stands on, and the gravity a walker needs there
    private static string Spot(RespawningPlaceholder target, Kind own, out float gravity) {
        gravity = 0f;
        if (own.Name == "DropSlugs") {
            gravity = 180f;
            return "roof";
        }

        if (!own.Clings) {
            return own.Name == "Fish" ? "water" : own.Name == "Sharks" ? "shark" : own.Name == "Rhinos" ? "rhino" : Takes(own, "air") ? "air" : "floor";
        }

        var angle = Mathf.DeltaAngle(0f, Upright(target.transform).eulerAngles.z);
        if (Mathf.Abs(angle) <= 30f) {
            return "floor";
        }

        gravity = angle;
        return Mathf.Abs(angle) >= 150f ? "roof" : "wall";
    }

    // a negative y scale turns the surface 180; facing still reads x scale alone, as vanilla's FaceLeft does
    private static Quaternion Upright(Transform t) {
        return t.lossyScale.y < 0f ? t.rotation * Quaternion.Euler(0f, 0f, 180f) : t.rotation;
    }

    private static void Load() {
        if (s_variants != null) {
            return;
        }

        s_kindOf = new Dictionary<string, Kind>();
        foreach (var line in RandomizerEnemyData.Kinds) {
            var row = line.Split('|');
            var kind = new Kind { Name = row[0], Spots = row[1], Clings = Array.IndexOf(row[2].Split(' '), "clings") >= 0 };
            for (var i = 3; i < row.Length; i++) {
                s_kindOf[row[i]] = kind;
            }
        }

        s_variants = new List<Variant>();
        foreach (var line in RandomizerEnemyData.Variants) {
            var parts = line.Split(new[] { '|' }, 5);
            var variant = new Variant { Index = s_variants.Count, Prefab = parts[0], Class = parts[1], Home = Floats(parts[3]), Settings = parts[4] };
            s_variants.Add(variant);
            s_kindOf.TryGetValue(variant.Prefab, out variant.Kind);
        }

        s_donors = Pairs(RandomizerEnemyData.Donors);
        s_arena = new HashSet<string>(RandomizerEnemyData.Arena);
        s_placements = Pairs(RandomizerEnemyData.Placements);
        s_floors = Pairs(RandomizerEnemyData.Floors);
        s_index = new Dictionary<string, int>();
        foreach (var row in RandomizerEnemyData.Placements) {
            s_index[row.Split('|')[0]] = s_index.Count;
        }
        s_zones = new Dictionary<string, float[]>();
        foreach (var pair in Pairs(RandomizerEnemyData.Zones)) {
            s_zones[pair.Key] = Floats(pair.Value);
        }
    }

    private static float[] Floats(string text) {
        var parts = text.Split(',');
        var values = new float[parts.Length];
        for (var i = 0; i < parts.Length; i++) {
            values[i] = float.Parse(parts[i], CultureInfo.InvariantCulture);
        }

        return values;
    }

    // hp and damage multipliers moving a variant from its home zones to the target's zone
    private static float[] Factors(RespawningPlaceholder target, Variant variant) {
        var factors = new[] { 1f, 1f };
        if (!s_placements.TryGetValue(target.MoonGuid.ToString(), out var zone) || !s_zones.TryGetValue(zone, out var strength)) {
            return factors;
        }

        for (var i = 0; i < factors.Length; i++) {
            factors[i] = Mathf.Clamp(strength[i] / variant.Home[i], 0.25f, 4f);
        }

        return factors;
    }

    // a fronkey where a fronkey stood lands at least as hard as the old one
    private static void KeepStomp(object settings, object vanilla) {
        var field = settings.GetType().GetField("GroundStompDamage");
        if (field == null) {
            return;
        }

        if (field.FieldType == typeof(int)) {
            field.SetValue(settings, Mathf.Max((int)field.GetValue(settings), (int)field.GetValue(vanilla)));
        } else if (field.FieldType == typeof(float)) {
            field.SetValue(settings, Mathf.Max((float)field.GetValue(settings), (float)field.GetValue(vanilla)));
        }
    }

    // a worm's turning and a bird's perch belong to the spot; a spot that never held one gets the fallback
    private static void KeepSpot(object settings, object spot, string name, bool fallback) {
        var field = settings.GetType().GetField(name);
        if (field == null) {
            return;
        }

        var spotField = spot == null ? null : spot.GetType().GetField(name);
        field.SetValue(settings, spotField == null ? fallback : (bool)spotField.GetValue(spot));
    }

    // a variant's row, scaled, then raised to the floors: a scaled-down field still meets its floor
    private static void Fill(object settings, Variant variant, float[] factors) {
        Apply(settings, variant.Settings);
        Scale(settings, factors);
        ApplyFloors(settings, variant.Prefab);
    }

    // raises a rolled enemy's settings to its prefab's floors; nothing after this may lower a floored field
    private static void ApplyFloors(object settings, string prefab) {
        if (!Floors || !s_floors.TryGetValue(prefab, out var floors)) {
            return;
        }

        foreach (var pair in Fields(floors)) {
            var eq = pair.IndexOf('=');
            var field = settings.GetType().GetField(pair.Substring(0, eq));
            if (field != null && field.FieldType == typeof(float)) {
                field.SetValue(settings, Mathf.Max((float)field.GetValue(settings), float.Parse(pair.Substring(eq + 1), CultureInfo.InvariantCulture)));
            } else if (field != null && field.FieldType == typeof(int)) {
                field.SetValue(settings, Mathf.Max((int)field.GetValue(settings), int.Parse(pair.Substring(eq + 1), CultureInfo.InvariantCulture)));
            }
        }
    }

    // a spitter acts only while its SeeSeinTrigger engages, so the trigger reaches at least the sight minimum
    private static void RaiseSight(Entity entity, string prefab) {
        var trigger = entity == null ? null : entity.GetComponent<SeeSeinTrigger>();
        if (trigger != null) {
            trigger.TriggerDistance = Mathf.Max(trigger.TriggerDistance, SightFloor(prefab));
        }
    }

    // a rolled prefab's minimum sight, or 0 without one
    public static float SightFloor(string prefab) {
        Load();
        if (!Floors || !s_floors.TryGetValue(prefab, out var floors)) {
            return 0f;
        }

        foreach (var pair in Fields(floors)) {
            if (pair.StartsWith("SeePlayerDistance=")) {
                return float.Parse(pair.Substring(pair.IndexOf('=') + 1), CultureInfo.InvariantCulture);
            }
        }

        return 0f;
    }

    // exp is the spot's own enemy's, give or take a fifth
    public static void VaryExp(RespawningPlaceholder target, Entity entity) {
        var field = Active && entity != null ? target.GetType().GetField("Settings") : null;
        var settings = field == null ? null : field.GetValue(target);
        var spawner = settings == null ? null : entity.GetComponentInChildren<OrbSpawner>();
        if (spawner == null) {
            return;
        }

        foreach (var name in ExpFields) {
            var exp = settings.GetType().GetField(name);
            if (exp == null || exp.FieldType != typeof(int) || (int)exp.GetValue(settings) <= 0) {
                continue;
            }

            var random = new System.Random(Hash(SeedKey() + "|" + target.MoonGuid + "|exp"));
            spawner.SetNumberOfExpOrbs(Mathf.Max(1, Mathf.RoundToInt((int)exp.GetValue(settings) * (0.8f + (float)random.NextDouble() * 0.4f))));
            return;
        }
    }

    private static void Scale(object settings, float[] factors) {
        foreach (var field in settings.GetType().GetFields(BindingFlags.Instance | BindingFlags.Public)) {
            var factor = field.Name == "Health" ? factors[0] : Array.IndexOf(DamageFields, field.Name) >= 0 ? factors[1] : 0f;
            if (factor == 0f) {
                continue;
            }

            if (field.FieldType == typeof(float)) {
                var value = (float)field.GetValue(settings);
                field.SetValue(settings, value > 0f ? Mathf.Max(1f, Mathf.Round(value * factor)) : value);
            } else if (field.FieldType == typeof(int)) {
                var value = (int)field.GetValue(settings);
                field.SetValue(settings, value > 0 ? Mathf.Max(1, Mathf.RoundToInt(value * factor)) : value);
            }
        }
    }

    private static Dictionary<string, string> Pairs(string[] rows) {
        var pairs = new Dictionary<string, string>();
        foreach (var row in rows) {
            var parts = row.Split(new[] { '|' }, 2);
            pairs[parts[0]] = parts[1];
        }

        return pairs;
    }

    // the seed's name, less the world number a co-op header ends in: clones share draws, multiworld worlds don't
    private static string SeedKey() {
        var meta = Randomizer.SeedMeta ?? "";
        var key = meta.Substring(meta.LastIndexOf('|') + 1);
        var slash = key.LastIndexOf('/');
        int world;
        if (Randomizer.SyncMode != 5 && slash >= 0 && int.TryParse(key.Substring(slash + 1), out world)) {
            key = key.Substring(0, slash);
        }

        return key;
    }

    private static int Hash(string text) {
        var hash = 2166136261u;
        foreach (var c in text) {
            hash = (hash ^ c) * 16777619u;
        }

        return (int)(hash & 0x7fffffff);
    }

    private static RespawningPlaceholder Template(string prefab) {
        return s_templates.TryGetValue(prefab, out var template) && template != null ? template : null;
    }

    private static FieldInfo PrefabField(Type type) {
        foreach (var field in type.GetFields(BindingFlags.Instance | BindingFlags.Public)) {
            if (field.FieldType == typeof(GameObject)) {
                return field;
            }
        }

        return null;
    }

    private static GameObject OwnPrefab(RespawningPlaceholder placeholder) {
        var field = PrefabField(placeholder.GetType());
        return field == null ? null : field.GetValue(placeholder) as GameObject;
    }

    private static float VanillaHealth(RespawningPlaceholder target) {
        var settings = target.GetType().GetField("Settings").GetValue(target);
        return (float)settings.GetType().GetField("Health").GetValue(settings);
    }

    // a fish in the air: water everywhere, a longer reach (it can't wait for Ori to swim by), and a buoy to wander after
    private static void Fly(FishEnemy fish, Transform parent) {
        fish.AirSwimmer = true;
        fish.Settings.EnterSwimRange = Mathf.Max(fish.Settings.EnterSwimRange, FlyingFishReach);
        fish.Settings.MaxSwimDistance = Mathf.Max(fish.Settings.MaxSwimDistance, FlyingFishReach + 10f);
        var buoy = new GameObject("flyingFishWander");
        buoy.transform.parent = parent;
        buoy.transform.position = fish.transform.position;
        var wander = buoy.AddComponent<RandomizerFishWander>();
        wander.Fish = fish;
        wander.Center = fish.transform.position;
        fish.WanderTarget = buoy.transform;
    }

    private static void Soak(Entity entity) {
        var field = entity.GetType().GetField("Settings");
        var settings = field == null ? null : field.GetValue(entity);
        if (settings == null) {
            return;
        }

        foreach (var setting in settings.GetType().GetFields(BindingFlags.Instance | BindingFlags.Public)) {
            if (setting.FieldType != typeof(float)) {
                continue;
            }

            var value = (float)setting.GetValue(settings);
            if (Array.IndexOf(WetSlowed, setting.Name) >= 0) {
                setting.SetValue(settings, value * WetSpeed);
            } else if (Array.IndexOf(WetDelayed, setting.Name) >= 0) {
                setting.SetValue(settings, value / WetSpeed);
            }
        }
    }

    // spawned under water: its drown check is off
    public static bool WaterBorn(Entity entity) {
        return entity != null && entity.GetComponent<RandomizerWaterBorn>() != null;
    }

    public static bool WaterBornShot(GameObject owner) {
        return owner != null && owner.GetComponentInParent<RandomizerWaterBorn>() != null;
    }

    // its enemy is in the Pokeball, so Soul Link has nothing there to fear
    public static bool Pocketed(RespawningPlaceholder placeholder) {
        var entity = placeholder.CurrentEntity;
        return entity != null && entity.GetComponent<RandomizerPocketed>() != null;
    }

    // the level only: enemies, shots and Ori don't count as ground
    public static bool LevelHit(Vector3 origin, Vector3 direction, float reach, out RaycastHit hit) {
        hit = default(RaycastHit);
        var best = float.MaxValue;
        foreach (var candidate in Physics.RaycastAll(origin, direction, reach, ~0, QueryTriggerInteraction.Ignore)) {
            if (!IsLevel(candidate.collider)) {
                continue;
            }

            if (candidate.distance < best) {
                best = candidate.distance;
                hit = candidate;
            }
        }

        return best < float.MaxValue;
    }

    public static bool IsLevel(Collider collider) {
        var go = collider.gameObject;
        return go.GetComponentInParent<Entity>() == null && go.GetComponentInParent<Projectile>() == null && go.GetComponentInParent<SeinCharacter>() == null;
    }

    private static bool SurfaceNear(Vector3 position, float reach, out Vector3 toward) {
        toward = Vector3.down;
        var best = float.MaxValue;
        RaycastHit hit;
        for (var i = 0; i < 8; i++) {
            var angle = i * Mathf.PI / 4f;
            var direction = new Vector3(Mathf.Cos(angle), Mathf.Sin(angle), 0f);
            if (LevelHit(position, direction, reach, out hit) && hit.distance < best) {
                best = hit.distance;
                toward = direction;
            }
        }

        return best < float.MaxValue;
    }

    private static void Pace(Entity entity, float factor) {
        var field = entity.GetType().GetField("Settings");
        var settings = field == null ? null : field.GetValue(entity);
        if (settings == null) {
            return;
        }

        foreach (var setting in settings.GetType().GetFields(BindingFlags.Instance | BindingFlags.Public)) {
            if (setting.FieldType == typeof(float) && Array.IndexOf(PacedFields, setting.Name) >= 0) {
                setting.SetValue(settings, (float)setting.GetValue(settings) * factor);
            }
        }
    }

    // the slime must see Ori standing on the floor below its spot before it can drop
    private static void Hang(Transform t, object settings, Vector3 spot) {
        RaycastHit ceiling, floor;
        if (!LevelHit(spot, Vector3.up, HangReach, out ceiling)) {
            return;
        }

        t.position = ceiling.point + Vector3.down * DropHang;
        var below = LevelHit(spot, Vector3.down, HangReach, out floor) ? floor.distance : 0f;
        var drop = settings.GetType().GetField("DropDistance");
        if (drop != null) {
            drop.SetValue(settings, Mathf.Max((float)drop.GetValue(settings), ceiling.distance + below - DropHang + 2f));
        }
    }

    // clingers have no gravity (slimes drift up off a missing surface), so they start on the surface they face
    private static void Settle(Entity entity) {
        var slug = entity as SlugEnemy;
        if (Land(entity, -entity.transform.up) && slug != null) {
            slug.Movement.gameObject.AddComponent<RandomizerSlugGrip>().Slug = slug;
        }
    }

    // a slime's sweep stops at any collider, breakable walls included; a worm's ray sees only the level
    public static bool Land(Entity entity, Vector3 down) {
        var slug = entity as SlugEnemy;
        var body = slug != null ? slug.Movement.GetComponent<Rigidbody>() : null;
        RaycastHit hit;
        var back = body != null ? SettleBack : 0f;
        entity.transform.position -= down * back;
        var found = body != null ? body.SweepTest(down, out hit, SettleReach + back) : LevelHit(entity.transform.position, down, SettleReach, out hit);
        if (!found) {
            entity.transform.position += down * back;
            return false;
        }

        entity.transform.position += down * (hit.distance - (entity is MortarWormEnemy ? WormLift : 0f));
        if (slug != null) {
            RandomizerSlugGrip.FloorNormal.SetValue(slug.Movement, hit.normal);
            entity.transform.eulerAngles = new Vector3(0f, 0f, MoonMath.Angle.AngleFromVector(Vector3.Cross(Vector3.back, hit.normal)));
        }

        return true;
    }

    // ShootingSpiderPlaceholder.Instantiate without a rope: it hovers instead of hanging
    private static Entity Spider(ShootingSpiderPlaceholder maker) {
        var settings = maker.Settings;
        var go = (GameObject)InstantiateUtility.Instantiate(maker.ShootingSpider, maker.transform.position, maker.transform.rotation);
        go.GetComponent<Rigidbody>().isKinematic = true;
        var spider = go.GetComponent<ShootingSpider>();
        spider.FaceLeft = maker.transform.localScale.x < 0f;
        var health = Enemy.ScaleHealth(settings.Health);
        spider.DamageReciever.SetHealth(health);
        spider.DamageReciever.SetMaxHealth(health);
        spider.DamageDealer.Damage = settings.DamageOnTouch;
        spider.Settings.ProjectileDamage = settings.ProjectileDamage;
        spider.Settings.ProjectileSpeed = settings.ProjectileSpeed;
        spider.Settings.SpreadShot = settings.SpreadShot;
        var orbs = spider.GetComponentInChildren<OrbSpawner>();
        orbs.NumberOfExpOrbs = settings.NumberOfExpOrbsToDrop;
        orbs.LootSettings = settings.LootSettings;
        go.name = maker.ShootingSpider.name;
        return spider;
    }

    // a fresh copy of a settings value; scene objects are dropped unless keepScene
    private static object Copy(object value, bool keepScene) {
        if (value == null) {
            return null;
        }

        var obj = value as Object;
        if (value is Object) {
            return obj != null && (keepScene || !InScene(obj)) ? value : null;
        }

        var type = value.GetType();
        if (type.IsArray) {
            var items = new List<object>();
            foreach (var item in (Array)value) {
                var copy = Copy(item, keepScene);
                if (copy != null || item == null) {
                    items.Add(copy);
                }
            }

            var array = Array.CreateInstance(type.GetElementType(), items.Count);
            for (var i = 0; i < items.Count; i++) {
                array.SetValue(items[i], i);
            }

            return array;
        }

        if (type.IsPrimitive || type.IsEnum || type.IsValueType || value is string || !type.IsSerializable) {
            return value;
        }

        var fresh = Activator.CreateInstance(type);
        foreach (var field in type.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)) {
            field.SetValue(fresh, Copy(field.GetValue(value), keepScene));
        }

        return fresh;
    }

    private static bool InScene(Object obj) {
        var component = obj as Component;
        var go = component != null ? component.gameObject : obj as GameObject;
        return go != null && go.transform.root.GetComponent<SceneRoot>() != null;
    }

    // the survey's k=v;k={k=v} settings, split at the top level
    private static List<string> Fields(string settings) {
        var fields = new List<string>();
        var depth = 0;
        var start = 0;
        for (var i = 0; i <= settings.Length; i++) {
            var c = i < settings.Length ? settings[i] : ';';
            if (c == '{') {
                depth++;
            } else if (c == '}') {
                depth--;
            } else if (c == ';' && depth == 0) {
                if (i > start) {
                    fields.Add(settings.Substring(start, i - start));
                }

                start = i + 1;
            }
        }

        return fields;
    }

    // the survey's settings onto a copy
    private static void Apply(object target, string settings) {
        foreach (var pair in Fields(settings)) {
            Set(target, pair);
        }
    }

    // how many of the survey's settings a live settings object disagrees with
    private static int Misses(object target, string settings) {
        var misses = 0;
        foreach (var pair in Fields(settings)) {
            var eq = pair.IndexOf('=');
            var field = target.GetType().GetField(pair.Substring(0, eq));
            var value = field == null ? null : field.GetValue(target);
            var text = pair.Substring(eq + 1);
            if (value == null) {
                misses++;
            } else if (text.StartsWith("{")) {
                misses += Misses(value, text.Substring(1, text.Length - 2));
            } else if (Convert.ToString(value, CultureInfo.InvariantCulture) != text) {
                misses++;
            }
        }

        return misses;
    }

    private static void Set(object target, string pair) {
        var eq = pair.IndexOf('=');
        var field = target.GetType().GetField(pair.Substring(0, eq));
        var text = pair.Substring(eq + 1);
        if (field == null) {
            return;
        }

        if (text.StartsWith("{")) {
            var nested = field.GetValue(target) ?? Activator.CreateInstance(field.FieldType);
            Apply(nested, text.Substring(1, text.Length - 2));
            field.SetValue(target, nested);
        } else if (field.FieldType == typeof(float)) {
            field.SetValue(target, float.Parse(text, CultureInfo.InvariantCulture));
        } else if (field.FieldType == typeof(int)) {
            field.SetValue(target, int.Parse(text, CultureInfo.InvariantCulture));
        } else if (field.FieldType == typeof(bool)) {
            field.SetValue(target, text == "True");
        } else if (field.FieldType.IsEnum) {
            field.SetValue(target, Enum.Parse(field.FieldType, text));
        }
    }

    private static void AskForDonor(string prefab) {
        if (s_pins.Count > 0 || Time.realtimeSinceStartup - s_askedAt < 1f || !s_donors.TryGetValue(prefab, out var scene)) {
            return;
        }

        var manager = Core.Scenes.Manager;
        if (manager == null || manager.GetSceneManagerScene(scene) != null) {
            return;
        }

        var meta = manager.GetSceneInformation(scene);
        if (meta == null) {
            Randomizer.LogError("enemies: no scene called " + scene);
            s_wanted.Remove(prefab);
            return;
        }

        s_askedAt = Time.realtimeSinceStartup;
        var before = new List<SceneManagerScene>(manager.ActiveScenes);
        manager.PreloadScene(meta);
        foreach (var loaded in manager.ActiveScenes) {
            if (!before.Contains(loaded) && loaded.PreventUnloading) {
                s_pins.Add(loaded.MetaData.Scene);
            }
        }

        Randomizer.log("enemies: preloading " + scene + " for " + prefab);
    }

    // a donor scene goes once none of the prefabs still wanted come from it
    private static void ReleaseDonors() {
        var manager = Core.Scenes.Manager;
        if (manager == null || s_pins.Count == 0) {
            return;
        }

        // one dropped on its way in, by a quit to the title, is asked for again
        for (var i = s_pins.Count - 1; i >= 0; i--) {
            if (manager.GetSceneManagerScene(s_pins[i]) == null) {
                s_pins.RemoveAt(i);
            }
        }

        foreach (var prefab in s_wanted) {
            if (s_donors.TryGetValue(prefab, out var scene) && s_pins.Contains(scene)) {
                return;
            }
        }

        Unpin();
    }

    // a room loading only for its enemies, which nothing waiting on Ori's own rooms needs
    public static bool Fetching(SceneManagerScene scene) {
        return s_pins.Contains(scene.MetaData.Scene);
    }

    private static void Unpin() {
        var manager = Core.Scenes.Manager;
        if (manager != null) {
            foreach (var name in s_pins) {
                var scene = manager.GetSceneManagerScene(name);
                if (scene != null) {
                    scene.PreventUnloading = false;
                }
            }
        }

        s_pins.Clear();
    }
}

public class RandomizerWaterBorn : MonoBehaviour {
}

// an enemy the Pokeball let go: the ball takes it back as the variant it was
public class RandomizerReleased : MonoBehaviour {
    public int Variant;
}

// the hidden original of an enemy the Pokeball took, still its placeholder's
public class RandomizerPocketed : MonoBehaviour {
}

// The Pokeball's pull: an enemy shrinks into Sein, or grows out of it to where it was spawned, inert until it's done.
public class RandomizerPokeballWarp : MonoBehaviour {
    public static float Seconds = 1f;

    private Entity m_entity;
    private bool m_into;
    private bool m_destroy;
    private Vector3 m_spot;
    private Vector3 m_scale;
    private Rigidbody m_body;
    private bool m_kinematic;
    private float m_time;

    // into: shrink into Sein, then hide (or destroy); otherwise grow out of Sein to its spawn spot
    public static void Begin(Entity entity, bool into, bool destroy) {
        var warp = entity.gameObject.AddComponent<RandomizerPokeballWarp>();
        warp.m_entity = entity;
        warp.m_into = into;
        warp.m_destroy = destroy;
        warp.m_spot = entity.transform.position;
        warp.m_scale = entity.transform.localScale;
        warp.m_body = entity.GetComponent<Rigidbody>();
        warp.m_kinematic = warp.m_body != null && warp.m_body.isKinematic;
        // nested parts (the health bar) attach at world size, so ahead of the first shrink
        foreach (var nested in entity.GetComponentsInChildren<EntityNestedPrefab>()) {
            nested.enabled = false;
            nested.InstantiatePrefab();
        }

        warp.Hold(true);
        warp.Step(0f);
    }

    private void Hold(bool inert) {
        m_entity.IsSuspended = inert;
        if (m_entity.DamageDealer) {
            m_entity.DamageDealer.Activated = !inert;
        }

        if (m_entity.Targetting) {
            m_entity.Targetting.Activated = !inert;
        }

        if (m_body) {
            m_body.isKinematic = inert || m_kinematic;
        }
    }

    private void Step(float t) {
        // the floating spirit (Sein to players, Ori in the code), else Ori himself
        var ori = Characters.Ori && Characters.Ori.gameObject.activeInHierarchy ? Characters.Ori.Position : Characters.Sein ? Characters.Sein.Position : m_spot;
        var eased = Mathf.SmoothStep(0f, 1f, t);
        transform.position = m_into ? Vector3.Lerp(m_spot, ori, eased) : Vector3.Lerp(ori, m_spot, eased);
        transform.localScale = m_scale * Mathf.Max(0.01f, m_into ? 1f - eased : eased);
    }

    public void Update() {
        if (m_entity == null) {
            Destroy(this);
            return;
        }

        m_time += Time.deltaTime;
        Step(Mathf.Clamp01(m_time / Seconds));
        if (m_time < Seconds) {
            return;
        }

        Destroy(this);
        if (m_into && m_destroy) {
            Destroy(gameObject);
            return;
        }

        transform.localScale = m_scale;
        if (m_into) {
            transform.position = m_spot;
            gameObject.SetActive(false);
            return;
        }

        Hold(false);
        m_entity.StartPosition = m_spot;
    }
}

// JumpShootSharkZone for a shark on dry land: it emerges under Ori on its own floor, no higher than the room allows.
public class RandomizerSharkLure : MonoBehaviour {
    public JumpShootShark Shark;
    public Vector3 Spot;
    public RandomizerLedges.Platform Floor;
    public static float Reach = 14.3f;
    public static float Probe = 4f;
    // how far the ground under Ori may sit from the shark's floor there
    public static float Level = 1f;
    // the shark's body above its pivot, and the least room it surfaces into
    public static float Top = 2.5f;
    public static float MinRoom = 5f;

    private float m_jump = -1f;

    public void FixedUpdate() {
        var sein = Characters.Sein;
        if (Shark == null) {
            Destroy(this);
            return;
        }

        if (m_jump < 0f) {
            m_jump = Shark.Settings.JumpHeight;
        }

        RaycastHit ground, ceiling;
        if (sein == null || !sein.IsOnGround || Floor == null || Mathf.Abs(sein.Position.x - Spot.x) > Reach || !Floor.Spans(sein.Position.x)
            || Shark.Controller.StateMachine.CurrentState != Shark.State.Hidden
            || !RandomizerEnemies.LevelHit(sein.Position + Vector3.up, Vector3.down, Probe, out ground) || Mathf.Abs(ground.point.y - Floor.FloorAt(sein.Position.x)) > Level) {
            return;
        }

        var room = RandomizerEnemies.LevelHit(sein.Position, Vector3.up, m_jump + Top, out ceiling) ? ceiling.distance : m_jump + Top;
        if (room < MinRoom) {
            return;
        }

        Shark.Settings.JumpHeight = Mathf.Min(m_jump, room - Top);
        Shark.SetEmergeLocation(sein.Position);
        // the emerge burst lies on the ground it comes out of
        var burst = Shark.EmergePrefab;
        if (burst != null) {
            burst.UseRotation = true;
            burst.transform.rotation = Quaternion.FromToRotation(Vector3.up, ground.normal);
        }
    }
}

// The floor a walker stands on, followed both ways until it drops away, turns to spikes, lava or water, or meets a wall.
// Drop and hazard ends get enemy stoppers, a rolled rhino gets the floor as its zone, and a fronkey lands short of them.
public class RandomizerLedges : MonoBehaviour {
    public enum End { Wall, Drop, Hazard, Reach }

    public class Platform {
        public float Left, Right, Low, High;
        public End LeftEnd, RightEnd;
        public bool OnHazard;
        public readonly List<Vector2> Points = new List<Vector2>();

        public bool LeftEdge {
            get { return LeftEnd == End.Drop || LeftEnd == End.Hazard; }
        }

        public bool RightEdge {
            get { return RightEnd == End.Drop || RightEnd == End.Hazard; }
        }

        public bool Spans(float x) {
            return x >= Left && x <= Right;
        }

        public bool Holds(Vector3 position) {
            return position.x >= Left - 1f && position.x <= Right + 1f && position.y >= Low - 1.5f && position.y <= High + 5f;
        }

        // the floor's height at x, from the nearest point scanned
        public float FloorAt(float x) {
            var best = Points[0];
            foreach (var point in Points) {
                if (Mathf.Abs(point.x - x) < Mathf.Abs(best.x - x)) {
                    best = point;
                }
            }

            return best.y;
        }
    }

    public GroundEnemy Walker;
    public Platform Floor;

    public static float Step = 0.5f;
    public static float Reach = 40f;
    public static float StepUp = 1.2f;
    public static float StepDown = 2.5f;
    // a stopper starts this far inside a walker's half width from the end it guards
    public static float Margin = 1f;
    // a rhino's zone stops this short of a drop or hazard, for the slide after it brakes, and reaches this high
    public static float RhinoBrake = 5f;
    public static float ZoneHeight = 6f;

    private static readonly Dictionary<string, Transform> s_zones = new Dictionary<string, Transform>();
    private static readonly List<DamageDealer> s_dealers = new List<DamageDealer>();

    private float m_half;
    private float m_retry;
    private string m_key;

    // guid: the placeholder whose rhino zone is reused across respawns, or null
    public static void Watch(GroundEnemy walker, Vector3 spot, string guid) {
        // water doesn't drown a walker born in it, and the scan would end its floor at its feet
        if (RandomizerEnemies.WaterBorn(walker)) {
            return;
        }

        var ledges = walker.gameObject.AddComponent<RandomizerLedges>();
        ledges.Walker = walker;
        ledges.m_key = guid;
        ledges.m_half = HalfWidth(walker);
        if (walker.PlatformMovement == null || walker.PlatformMovement.GravityAngle == 0f) {
            ledges.Take(Scan(spot));
        }

        // the bare rhino out of a broken shell keeps to the same floor
        var armoured = walker as ArmouredRammingEnemy;
        if (armoured != null) {
            armoured.OnReplacedAction += bare => {
                var rhino = bare as GroundEnemy;
                if (rhino != null) {
                    Watch(rhino, rhino.transform.position, guid);
                }
            };
        }
    }

    public static Platform Scan(Vector3 from) {
        RaycastHit hit;
        if (!RandomizerEnemies.LevelHit(from + Vector3.up * 0.5f, Vector3.down, StepUp + StepDown + 2f, out hit)) {
            return null;
        }

        var floor = new Platform { Low = hit.point.y, High = hit.point.y, OnHazard = Hazard(hit.point + Vector3.up * StepUp, Vector3.down, StepUp + 0.3f) };
        floor.Points.Add(hit.point);
        for (var dir = -1; dir <= 1; dir += 2) {
            var at = (Vector2)hit.point;
            var end = End.Reach;
            var side = new Vector3(dir, 0f, 0f);
            for (var gone = Step; gone <= Reach; gone += Step) {
                var body = new Vector3(at.x, at.y + 1f);
                RaycastHit wall, below;
                if (Hazard(body, side, Step)) {
                    end = End.Hazard;
                    break;
                }

                if (RandomizerEnemies.LevelHit(body, side, Step, out wall)) {
                    end = End.Wall;
                    break;
                }

                var top = new Vector3(at.x + dir * Step, at.y + StepUp);
                if (!RandomizerEnemies.LevelHit(top, Vector3.down, StepUp + StepDown, out below)) {
                    end = End.Drop;
                    break;
                }

                if (Hazard(top, Vector3.down, below.distance + 0.3f) || WaterZone.PositionInWater(below.point + Vector3.up * 0.5f)) {
                    end = End.Hazard;
                    break;
                }

                at = below.point;
                floor.Points.Add(at);
                floor.Low = Mathf.Min(floor.Low, at.y);
                floor.High = Mathf.Max(floor.High, at.y);
            }

            if (dir < 0) {
                floor.Left = at.x;
                floor.LeftEnd = end;
            } else {
                floor.Right = at.x;
                floor.RightEnd = end;
            }
        }

        return floor;
    }

    // harness: the floor Scan finds under a point, as one line
    public static string Survey(float x, float y) {
        var floor = Scan(new Vector3(x, y));
        return floor == null ? "none" : string.Format(CultureInfo.InvariantCulture, "{0:0.0} {1} {2:0.0} {3} {4:0.0} {5:0.0}{6}",
            floor.Left, floor.LeftEnd, floor.Right, floor.RightEnd, floor.Low, floor.High, floor.OnHazard ? " OnHazard" : "");
    }

    // a fronkey's jump at Ori lands short of a drop or hazard at either end of its floor
    public static float Landing(GroundEnemy walker, float speedX, float airtime) {
        var ledges = walker.GetComponent<RandomizerLedges>();
        var floor = ledges == null ? null : ledges.Floor;
        if (floor == null || airtime <= 0f || walker.PlatformMovement.GravityAngle != 0f || !floor.Holds(walker.Position)) {
            return speedX;
        }

        var x = walker.Position.x;
        var lo = floor.LeftEdge ? Mathf.Min(floor.Left + ledges.m_half, x) : float.MinValue;
        var hi = floor.RightEdge ? Mathf.Max(floor.Right - ledges.m_half, x) : float.MaxValue;
        return (Mathf.Clamp(x + speedX * airtime, lo, hi) - x) / airtime;
    }

    public void FixedUpdate() {
        if (Walker == null) {
            Destroy(this);
            return;
        }

        var move = Walker.PlatformMovement;
        if (move != null && move.GravityAngle != 0f) {
            return;
        }

        if (Floor != null && Floor.Holds(Walker.Position)) {
            Guard();
            return;
        }

        // landed somewhere new: thrown, knocked, or let go of a ceiling
        if (Time.time >= m_retry && Grounded()) {
            Take(Scan(Walker.Position));
            m_retry = Floor == null ? Time.time + 1f : 0f;
        }
    }

    // rhinos ignore stoppers, so a run stops short of a drop or hazard; a chasing baneling rolls off, as vanilla's do
    private void Guard() {
        var rhino = Walker as RammingEnemy;
        if (rhino == null) {
            return;
        }

        var state = rhino.Controller.StateMachine.CurrentState;
        if ((state == rhino.State.Running || state == rhino.State.Braking || state == rhino.State.Retreat || state == rhino.State.RetreatBraking)
            && AtEdge(rhino.PlatformMovement.LocalSpeedX)) {
            rhino.PlatformMovement.LocalSpeedX = 0f;
            rhino.Controller.StateMachine.ChangeState(rhino.State.Idle);
        }
    }

    // moving toward a drop or hazard end and nearly at it
    private bool AtEdge(float speed) {
        var x = Walker.Position.x;
        return (speed > 0f && Floor.RightEdge && x > Floor.Right - m_half - Margin) || (speed < 0f && Floor.LeftEdge && x < Floor.Left + m_half + Margin);
    }

    private bool Grounded() {
        var kamikaze = Walker as KamikazeSootEnemy;
        return kamikaze != null ? kamikaze.RollingMovement.IsOnGround : Walker.PlatformMovement != null && Walker.PlatformMovement.IsOnGround;
    }

    private void Take(Platform floor) {
        Floor = floor;
        if (floor == null) {
            return;
        }

        var parent = Walker.transform.parent;
        if (floor.LeftEdge) {
            Stop(floor.Left, floor.FloorAt(floor.Left), -1, parent);
        }

        if (floor.RightEdge) {
            Stop(floor.Right, floor.FloorAt(floor.Right), 1, parent);
        }

        var rhino = Walker as RammingEnemy;
        if (rhino != null) {
            rhino.Zones = new[] { Zone(floor, Walker.Position.x, parent) };
        }
    }

    // an enemy stopper over the last stretch before an end, unless one (vanilla's or an earlier one) is there already
    private void Stop(float x, float y, int dir, Transform parent) {
        var width = m_half + Margin + 1f;
        if (EnemyStopper.InsideEnemyStopper(new Vector3(x - dir * (m_half + Margin), y + 1f))) {
            return;
        }

        var go = new GameObject("randomizerEnemyStopper");
        go.transform.position = new Vector3(x + dir * (1f - width / 2f), y + 1.5f);
        go.transform.localScale = new Vector3(width, 5f, 1f);
        go.transform.SetParent(parent, true);
        go.AddComponent<EnemyStopper>();
    }

    private Transform Zone(Platform floor, float x, Transform parent) {
        var left = Mathf.Min(floor.LeftEdge ? floor.Left + RhinoBrake : floor.Left, x - 0.5f);
        var right = Mathf.Max(floor.RightEdge ? floor.Right - RhinoBrake : floor.Right, x + 0.5f);
        Transform zone;
        if (m_key == null || !s_zones.TryGetValue(m_key, out zone) || zone == null) {
            zone = new GameObject("randomizerRhinoZone").transform;
            if (m_key != null) {
                s_zones[m_key] = zone;
            }
        }

        zone.SetParent(null, true);
        zone.position = new Vector3((left + right) / 2f, (floor.Low - 1f + floor.High + ZoneHeight) / 2f);
        zone.localScale = new Vector3(right - left, floor.High + ZoneHeight - floor.Low + 1f, 1f);
        zone.SetParent(parent, true);
        return zone;
    }

    // spikes or lava along a ray, triggers included: what kills a walker that steps there
    private static bool Hazard(Vector3 origin, Vector3 direction, float reach) {
        foreach (var hit in Physics.RaycastAll(origin, direction, reach, ~0, QueryTriggerInteraction.Collide)) {
            if (Hurts(hit.collider, false)) {
                return true;
            }
        }

        return false;
    }

    // an active Spikes or Lava dealer that isn't player-only or an enemy's; a harmless dealer can come first on the same object.
    // Crush dealers ride moving things, so only a caller that tracks where they are or will be (crush) may count them.
    public static bool Hurts(Collider collider, bool crush) {
        var nearest = collider.GetComponentInParent<DamageDealer>();
        if (nearest == null || nearest.GetComponentInParent<Entity>() != null) {
            return false;
        }

        nearest.gameObject.GetComponents(s_dealers);
        foreach (var dealer in s_dealers) {
            // these deal nothing once Forlorn's gravity is restored
            if (dealer is DamageDealerUnlessCarryingNightberry && Sein.World.Events.GravityActivated) {
                continue;
            }

            var type = dealer.DamageType;
            if (dealer.Activated && !dealer.PlayerOnly && (type == DamageType.Spikes || type == DamageType.Lava || crush && type == DamageType.Crush)) {
                return true;
            }
        }

        return false;
    }

    private static float HalfWidth(GroundEnemy walker) {
        var half = 0.5f;
        foreach (var collider in walker.GetComponentsInChildren<Collider>()) {
            if (!collider.isTrigger) {
                half = Mathf.Max(half, collider.bounds.extents.x);
            }
        }

        return Mathf.Min(half, 3f);
    }
}

// Wilhelm's scream for whatever stands on his cliff in his place: falling into his zones screams once, as he does
public class RandomizerScream : MonoBehaviour {
    public Transform[] Zones;
    public ActionMethod Action;

    private bool m_screamed;

    public static void Watch(Entity entity, object spot) {
        var zones = spot == null ? null : spot.GetType().GetField("ActionZones")?.GetValue(spot) as Transform[];
        var action = spot == null ? null : spot.GetType().GetField("EnterZoneAction")?.GetValue(spot) as ActionMethod;
        if (zones == null || zones.Length == 0 || action == null) {
            return;
        }

        var scream = entity.gameObject.AddComponent<RandomizerScream>();
        scream.Zones = zones;
        scream.Action = action;
    }

    public void FixedUpdate() {
        if (m_screamed) {
            return;
        }

        foreach (var zone in Zones) {
            if (zone == null) {
                continue;
            }

            var rect = default(Rect);
            rect.width = zone.lossyScale.x;
            rect.height = zone.lossyScale.y;
            rect.center = zone.position;
            if (rect.Contains(transform.position)) {
                m_screamed = true;
                BingoController.OnScream();
                Action.Perform(null);
                return;
            }
        }
    }
}

// A walker on a turned surface lets go of it (gravity back to normal) if it walks off an edge or stays airborne too
// long: ceilings have no enemy stoppers, and nothing else would stop it falling "up" out of the level.
public class RandomizerEnemyGrip : MonoBehaviour {
    public GroundEnemy Walker;

    public static float JumpGrace = 2.5f;

    private bool m_landed;
    private bool m_jumped;
    private float m_air;
    private float m_age;

    public void FixedUpdate() {
        var move = Walker == null ? null : Walker.PlatformMovement;
        if (move == null || move.GravityAngle == 0f) {
            Destroy(this);
            return;
        }

        m_age += Time.fixedDeltaTime;
        if (move.IsOnGround) {
            m_landed = true;
            m_air = 0f;
            return;
        }

        if (m_air == 0f) {
            m_jumped = move.LocalSpeedY > 0f;
        }

        m_air += Time.fixedDeltaTime;
        if (m_landed ? (!m_jumped && m_air > 0.15f) || m_air > JumpGrace : m_age > JumpGrace) {
            move.GravityAngle = 0f;
            Walker.transform.rotation = Quaternion.identity;
            Destroy(this);
        }
    }
}

// A rolled slime's spot has no enemy stoppers: this turns it at a lost edge or a hazard, and lands it anew when its surface goes.
public class RandomizerSlugGrip : MonoBehaviour {
    public SlugEnemy Slug;
    public int Turns;

    public static float LostTime = 0.25f;
    public static readonly FieldInfo FloorNormal = typeof(TraceGroundMovement).GetField("m_floorNormal", BindingFlags.Instance | BindingFlags.NonPublic);
    private static readonly FieldInfo Origin = typeof(LegacyTwoPointTransformAnimator).GetField("m_originalLocalPosition", BindingFlags.Instance | BindingFlags.NonPublic);
    private static readonly FieldInfo Started = typeof(LegacyTwoPointTransformAnimator).GetField("m_transform", BindingFlags.Instance | BindingFlags.NonPublic);

    // how far past its hurtbox a rolled slime looks for a hazard
    public static float HazardLook = 0.5f;

    // how far and how often it looks for hazards riding two-point platforms
    public static float SweepReach = 12f;
    public static float SweepTime = 0.5f;

    private static readonly Collider[] s_near = new Collider[64];
    private static readonly Collider[] s_wide = new Collider[256];

    private readonly List<Bounds> m_sweeps = new List<Bounds>();
    private float m_nextSweep;
    private bool m_touching;
    private bool m_resting;
    private bool m_held;
    private bool m_putBack;
    private float m_lost;
    private Vector3 m_from;
    private Vector3 m_position;
    private Quaternion m_rotation;
    private Vector3 m_normal;
    private int m_hurtMask;

    public void Awake() {
        m_from = transform.position;
    }

    public void OnCollisionStay(Collision collision) {
        if (RandomizerEnemies.IsLevel(collision.collider)) {
            m_touching = true;
        } else {
            m_resting = true;
        }
    }

    public void OnCollisionEnter(Collision collision) {
        OnCollisionStay(collision);
    }

    // contacts belong to where the scripts leave it, but are reported once physics has moved it on
    public void FixedUpdate() {
        Hold();
        m_from = transform.position;
    }

    private void Hold() {
        if (Slug == null) {
            Destroy(this);
            return;
        }

        // a suspended slug stands still and may sleep, so lost contact then means nothing
        if (Slug.Movement.IsSuspended) {
            m_touching = false;
            m_resting = false;
            m_lost = 0f;
            return;
        }

        if (Time.time >= m_nextSweep) {
            m_nextSweep = Time.time + SweepTime;
            Sweep();
        }

        // a kickback carries it along Right by its sign, whichever way it faces
        var right = Slug.Movement.Right;
        var kick = Slug.Movement.Kickback.CurrentKickbackSpeed;
        if (HazardAhead(Slug.FaceLeft ? -right : right)) {
            Slug.FaceLeft = !Slug.FaceLeft;
            Slug.Movement.Kickback.Stop();
        } else if (kick != 0f && HazardAhead(right * Mathf.Sign(kick))) {
            Slug.Movement.Kickback.Stop();
        }

        var resting = m_resting;
        m_resting = false;
        if (m_touching) {
            m_touching = false;
            m_held = true;
            m_putBack = false;
            m_lost = 0f;
            m_position = m_from;
            m_rotation = transform.rotation;
            m_normal = Slug.Movement.Up;
            return;
        }

        // until it first touches level it keeps to what it settled on (a breakable wall, say), and lands anew once that's gone
        if (!m_held && resting) {
            m_lost = 0f;
            return;
        }

        m_lost += Time.fixedDeltaTime;
        if (m_lost < LostTime) {
            return;
        }

        m_lost = 0f;
        // put back and touching nothing since: the surface it last touched has moved away (a moving platform)
        if (m_putBack) {
            m_held = false;
            m_putBack = false;
        }

        if (!m_held) {
            Reland();
            return;
        }

        transform.position = m_position;
        transform.rotation = m_rotation;
        FloorNormal.SetValue(Slug.Movement, m_normal);
        Slug.Movement.Kickback.Stop();
        Slug.FaceLeft = !Slug.FaceLeft;
        m_putBack = true;
        Turns++;
    }

    // straight down, as its own up is still the lost surface's; a landing that puts its hurtbox on a hazard is undone
    private void Reland() {
        var t = Slug.transform;
        var position = t.position;
        var rotation = t.rotation;
        var normal = Slug.Movement.Up;
        Vector3 center;
        float radius;
        if (RandomizerEnemies.Land(Slug, Vector3.down) && Hurtbox(out center, out radius) && Hazard(center, radius)) {
            t.position = position;
            t.rotation = rotation;
            FloorNormal.SetValue(Slug.Movement, normal);
        }
    }

    // a sweep or hazard it would meet ahead but isn't in now, each tested apart: one it touches unhurt is no reason to turn
    private bool HazardAhead(Vector3 ahead) {
        Vector3 center;
        float radius;
        if (!Hurtbox(out center, out radius)) {
            return false;
        }

        var to = center + ahead * HazardLook;
        return (Swept(to, radius) && !Swept(center, radius)) || (Present(to, radius) && !Present(center, radius));
    }

    private bool Hurtbox(out Vector3 center, out float radius) {
        var hurt = Slug.DamageReciever == null ? null : Slug.DamageReciever.GetComponent<SphereCollider>();
        center = Vector3.zero;
        radius = 0f;
        if (hurt == null) {
            return false;
        }

        if (m_hurtMask == 0) {
            for (var layer = 0; layer < 32; layer++) {
                if (!Physics.GetIgnoreLayerCollision(hurt.gameObject.layer, layer)) {
                    m_hurtMask |= 1 << layer;
                }
            }
        }

        var scale = hurt.transform.lossyScale;
        radius = hurt.radius * Mathf.Max(Mathf.Abs(scale.x), Mathf.Abs(scale.y));
        center = hurt.transform.TransformPoint(hurt.center);
        return true;
    }

    private bool Hazard(Vector3 center, float radius) {
        return Swept(center, radius) || Present(center, radius);
    }

    private bool Swept(Vector3 center, float radius) {
        for (var i = 0; i < m_sweeps.Count; i++) {
            if (m_sweeps[i].SqrDistance(center) < radius * radius) {
                return true;
            }
        }

        return false;
    }

    private bool Present(Vector3 center, float radius) {
        var count = Physics.OverlapSphereNonAlloc(center, radius, s_near, m_hurtMask, QueryTriggerInteraction.Collide);
        for (var i = 0; i < count; i++) {
            if (RandomizerLedges.Hurts(s_near[i], true)) {
                return true;
            }
        }

        return false;
    }

    // hazards on two-point platforms nearby, each over its platform's whole travel: a look ahead misses one that comes from beside or behind
    private void Sweep() {
        m_sweeps.Clear();
        Vector3 center;
        float radius;
        if (!Hurtbox(out center, out radius)) {
            return;
        }

        var count = Physics.OverlapSphereNonAlloc(center, SweepReach, s_wide, m_hurtMask, QueryTriggerInteraction.Collide);
        for (var i = 0; i < count; i++) {
            var collider = s_wide[i];
            var mover = collider.GetComponentInParent<LegacyTwoPointTransformAnimator>();
            if (mover == null || mover.Target == null || !RandomizerLedges.Hurts(collider, true)) {
                continue;
            }

            // the animator's Start sets both; until then the platform still stands at its origin
            var origin = Started.GetValue(mover) != null ? (Vector3)Origin.GetValue(mover) : mover.transform.localPosition;

            var box = collider.bounds;
            var sweep = box;
            sweep.Encapsulate(Moved(box, mover.transform, origin));
            sweep.Encapsulate(Moved(box, mover.transform, mover.Target.transform.localPosition));
            m_sweeps.Add(sweep);
        }
    }

    // box as it would be with mover at local, which the animator reads in mover's parent space
    private static Bounds Moved(Bounds box, Transform mover, Vector3 local) {
        box.center += (mover.parent != null ? mover.parent.TransformPoint(local) : local) - mover.position;
        return box;
    }
}

// A slow figure eight around a flying fish's spot: vanilla fish follow a moving scene object the same way.
public class RandomizerFishWander : MonoBehaviour {
    public FishEnemy Fish;
    public Vector3 Center;

    public static float Radius = 4f;
    public static float Period = 7f;

    public void Update() {
        if (Fish == null) {
            Destroy(gameObject);
            return;
        }

        var t = Time.time * 2f * Mathf.PI / Period + Center.x;
        transform.position = Center + new Vector3(Mathf.Cos(t) * Radius, Mathf.Sin(2f * t) * Radius * 0.5f, 0f);
    }
}
