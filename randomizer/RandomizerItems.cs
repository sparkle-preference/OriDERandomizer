using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

// Naming items and reading cross-world lines; must stay free of game types.
public static class RandomizerItems {
    public static readonly Dictionary<string, string> SkillNames = new Dictionary<string, string> {
        { "0", "Bash" }, { "2", "Charge Flame" }, { "3", "Wall Jump" }, { "4", "Stomp" }, { "5", "Double Jump" },
        { "8", "Charge Jump" }, { "12", "Climb" }, { "14", "Glide" }, { "50", "Dash" }, { "51", "Grenade" }, { "15", "Spirit Flame" }
    };

    public static readonly Dictionary<string, string> EventNames = new Dictionary<string, string> {
        { "0", "Water Vein" }, { "1", "Clean Water" }, { "2", "Gumon Seal" }, { "3", "Wind Restored" }, { "4", "Sunstone" }, { "5", "Warmth Returned" },
        { "6", "Darkness Lifted" }, { "7", "Forlorn Energy Restored" }
    };

    // RB names; the ids and what they mean live in RandomizerItemIDs.txt.
    private static readonly Dictionary<string, string> UpgradeNames = new Dictionary<string, string> {
        { "17", "Water Vein Shard" }, { "19", "Gumon Seal Shard" }, { "21", "Sunstone Shard" },
        { "28", "Warmth Fragment" }, { "1108", "Autoplayer" }, { "1109", "Pickup Drop" },
        { "0", "Mega Health" }, { "1", "Mega Energy" }, { "2", "Go Home" },
        { "3", "Kill Ori" }, { "4", "Air Refresh" }, { "5", "Save Game" },
        { "6", "Attack Upgrade" }, { "8", "Explosion Power Upgrade" }, { "9", "Spirit Light Efficiency" },
        { "10", "Extra Air Dash" }, { "11", "Charge Dash Efficiency" }, { "12", "Extra Double Jump" },
        { "13", "Health Regeneration" }, { "15", "Energy Regeneration" }, { "30", "Bleeding" },
        { "31", "Health Leech" }, { "32", "Energy Leech" }, { "33", "Skill Velocity Upgrade" },
        { "34", "Disable Warping" }, { "35", "Enable Warping" }, { "36", "Underwater Skill Usage" },
        { "37", "Jump Upgrade" }, { "38", "Mini Health" }, { "39", "Mini Energy" },
        { "40", "Remove Wall Jump" }, { "41", "Remove Charge Flame" }, { "42", "Remove Double Jump" },
        { "43", "Remove Bash" }, { "44", "Remove Stomp" }, { "45", "Remove Glide" },
        { "46", "Remove Climb" }, { "47", "Remove Charge Jump" }, { "48", "Remove Dash" },
        { "49", "Remove Grenade" }, { "81", "Stomp/Grenade Hint" }, { "200", "Quick Flame" },
        { "201", "Spark Flame" }, { "202", "Charge Flame Burn" }, { "203", "Split Flame" },
        { "204", "Ultra Light Burst" }, { "205", "Cinder Flame" }, { "206", "Ultra Stomp" },
        { "207", "Rapid Flame" }, { "208", "Charge Flame Blast" }, { "209", "Ultra Split Flame" },
        { "210", "Spirit Magnet" }, { "211", "Drop Efficiency" }, { "212", "Health Efficiency" },
        { "213", "Ultra Spirit Magnet" }, { "214", "Energy Efficiency" }, { "215", "Spirit Efficiency" },
        { "216", "Spirit Potency" }, { "217", "Health Regen (Ability)" }, { "218", "Energy Regen (Ability)" },
        { "219", "Sense" }, { "220", "Rekindle" }, { "221", "Regroup" },
        { "222", "Charge Flame Efficiency" }, { "223", "Air Dash" }, { "224", "Ultra Soul Link" },
        { "225", "Charge Dash" }, { "226", "Water Breath" }, { "227", "Soul Link Efficiency" },
        { "228", "Triple Jump" }, { "229", "Ultra Defense" }, { "230", "Remove Quick Flame" },
        { "231", "Remove Spark Flame" }, { "232", "Remove Charge Flame Burn" }, { "233", "Remove Split Flame" },
        { "234", "Remove Ultra Light Burst" }, { "235", "Remove Cinder Flame" }, { "236", "Remove Ultra Stomp" },
        { "237", "Remove Rapid Flame" }, { "238", "Remove Charge Flame Blast" }, { "239", "Remove Ultra Split Flame" },
        { "240", "Remove Spirit Magnet" }, { "241", "Remove Drop Efficiency" }, { "242", "Remove Health Efficiency" },
        { "243", "Remove Ultra Spirit Magnet" }, { "244", "Remove Energy Efficiency" }, { "245", "Remove Spirit Efficiency" },
        { "246", "Remove Spirit Potency" }, { "247", "Remove Health Regen (Ability)" }, { "248", "Remove Energy Regen (Ability)" },
        { "249", "Remove Sense" }, { "250", "Remove Rekindle" }, { "251", "Remove Regroup" },
        { "252", "Remove Charge Flame Efficiency" }, { "253", "Remove Air Dash" }, { "254", "Remove Ultra Soul Link" },
        { "255", "Remove Charge Dash" }, { "256", "Remove Water Breath" }, { "257", "Remove Soul Link Efficiency" },
        { "258", "Remove Triple Jump" }, { "259", "Remove Ultra Defense" }, { "260", "Remove Water Vein" },
        { "261", "Remove Clean Water" }, { "262", "Remove Gumon Seal" }, { "263", "Remove Wind Restored" },
        { "264", "Remove Sunstone" }, { "265", "Remove Warmth Returned" }, { "266", "Remove Darkness Lifted" },
        { "267", "Remove Forlorn Energy Restored" }, { "300", "Glades Pool Keystone" },
        { "301", "Lower Spirit Caverns Keystone" }, { "302", "Grotto Keystone" }, { "303", "Swamp Keystone" },
        { "304", "Upper Spirit Caverns Keystone" }, { "305", "Lower Ginso Keystone" }, { "306", "Upper Ginso Keystone" },
        { "307", "Misty Keystone" }, { "308", "Forlorn Keystone" }, { "309", "Lower Sorrow Keystone" },
        { "310", "Mid Sorrow Keystone" }, { "311", "Upper Sorrow Keystone" }, { "313", "Glades Pool Door Hint" },
        { "314", "Lower Spirit Caverns Door Hint" }, { "315", "Grotto Door Hint" }, { "316", "Swamp Door Hint" },
        { "317", "Upper Spirit Caverns Door Hint" }, { "318", "Lower Ginso Door Hint" }, { "319", "Upper Ginso Door Hint" },
        { "320", "Misty Door Hint" }, { "321", "Forlorn Door Hint" }, { "322", "Lower Sorrow Door Hint" },
        { "323", "Mid Sorrow Door Hint" }, { "324", "Upper Sorrow Door Hint" }, { "410", "Enhanced Spirit Flame" },
        { "411", "Enhanced Wall Jump" }, { "412", "Enhanced Charge Flame" }, { "413", "Enhanced Double Jump" },
        { "414", "Enhanced Bash" }, { "415", "Enhanced Stomp" }, { "416", "Enhanced Glide" },
        { "417", "Enhanced Climb" }, { "418", "Enhanced Charge Jump" }, { "419", "Enhanced Dash" },
        { "420", "Enhanced Grenade" }, { "422", "Enhanced Clean Water" }, { "900", "Wall Jump Tree" },
        { "901", "Charge Flame Tree" }, { "902", "Double Jump Tree" }, { "903", "Bash Tree" },
        { "904", "Stomp Tree" }, { "905", "Glide Tree" }, { "906", "Climb Tree" },
        { "907", "Charge Jump Tree" }, { "908", "Grenade Tree" }, { "909", "Dash Tree" },
        { "911", "Glades Relic" }, { "912", "Grove Relic" }, { "913", "Grotto Relic" },
        { "914", "Blackroot Relic" }, { "915", "Swamp Relic" }, { "916", "Ginso Relic" },
        { "917", "Valley Relic" }, { "918", "Misty Relic" }, { "919", "Forlorn Relic" },
        { "920", "Sorrow Relic" }, { "921", "Horu Relic" }, { "1100", "Enable Frag-Sense variant" },
        { "1111", "Spawn Pokeball Enemy" }
    };

    public static Dictionary<int, string> BonusSkillNames = new Dictionary<int, string> {
        { 101, "Polarity Shift" },
        { 102, "Gravity Swap" },
        { 103, "Extreme Speed" },
        { 104, "Teleport to Last AltR" },
        { 105, "Teleport to Soul Link" },
        { 106, "Respec" },
        { 107, "Level Explosion" },
        { 108, "Toggle Movement Bonuses" },
        { 109, "Timewarp" },
        { 110, "Invincibility" },
        { 111, "Wither" },
        { 112, "Pokeball" },
        { 113, "Toggle Bash/Stomp Damage" },
        { 114, "Summon Mom" },
        { 115, "Toggle Enhanced Effects" },
        { 116, "Mark" },
        { 117, "Warp to Grenade" },
        { 1587, "Warp to Credits" },
        { 4087, "Warp to Credits" },
    };

    // RB 40-49 take a skill away and 260-267 an event. A log wants Name's "Remove Bash";
    // the player wants the red "@Bash Lost!!@" for the same id.
    private static readonly HashSet<string> SkillLossIds = new HashSet<string> {
        "40", "41", "42", "43", "44", "45", "46", "47", "48", "49", "260", "261", "262", "263", "264", "265", "266", "267"
    };

    // the codes whose grant takes one away on a negative id; the server's REMOVES_ON_NEGATIVE
    private static readonly HashSet<string> RemovesOnNegative = new HashSet<string> { "HC", "EC", "AC", "KS", "MS", "RB", "EX" };

    private static readonly HashSet<string> KeyEvents = new HashSet<string> { "Water Vein", "Gumon Seal", "Sunstone" };
    private static readonly HashSet<string> WorldEvents = new HashSet<string> { "Clean Water", "Wind Restored", "Warmth Returned" };

    private static readonly HashSet<string> blueStuff = new HashSet<string> { "Water Vein", "Ginso Teleporter", "Clean Water" };
    private static readonly HashSet<string> orangeStuff = new HashSet<string> { "Gumon Seal", "Forlorn Teleporter", "Wind Restored" };
    private static readonly HashSet<string> redStuff = new HashSet<string> { "Sunstone", "Horu Teleporter", "Warmth Returned" };

    /// <summary>The item in a cross-world line's comma field. An owner above the player count is an AP
    /// shadow, whose line has recipient and promised slot first; 0 players reads every line as plain.</summary>
    public static bool Inner(string value, int players, out string code, out string id) {
        code = null;
        id = null;
        if (string.IsNullOrEmpty(value)) {
            return false;
        }

        var owned = value.Split(',');
        if (owned.Length < 4 || !int.TryParse(owned[0], out var owner)) {
            return false;
        }

        var width = players > 0 && owner > players ? 6 : 4;
        var parts = value.Split(new[] { ',' }, width);
        if (parts.Length != width) {
            return false;
        }

        code = parts[width - 2];
        id = parts[width - 1];
        return true;
    }

    /// <summary>Multipickup value -> its parts. "//" is a literal slash, and an
    /// odd trailing piece is dropped, matching RandomizerAction.Decompose.</summary>
    private static List<string[]> MultiParts(string value) {
        var parts = new List<string[]>();
        string first = null;
        var cur = new StringBuilder();
        for (var i = 0; i < (value ?? "").Length; i++) {
            if (value[i] != '/') {
                cur.Append(value[i]);
            } else if (i < value.Length - 1 && value[i + 1] == '/') {
                cur.Append('/');
                i++;
            } else if (first == null) {
                first = cur.ToString();
                cur.Length = 0;
            } else {
                parts.Add(new[] { first, cur.ToString() });
                first = null;
                cur.Length = 0;
            }
        }

        if (first != null) {
            parts.Add(new[] { first, cur.ToString() });
        }

        return parts;
    }

    /// <summary>The one place a code and an id become something a player reads.</summary>
    public static string Name(string code, string id) {
        // a negative id removes one instead of granting it; "Remove X" is the
        // wording the server and the RB table already use
        int signed;
        if (RemovesOnNegative.Contains(code) && !string.IsNullOrEmpty(id) && id[0] == '-' && int.TryParse(id, out signed) && signed < 0) {
            return "Remove " + Name(code, (-signed).ToString());
        }

        switch (code) {
            case "MU":
            case "RP": {
                var names = MultiParts(id).Select(p => Name(p[0], p[1])).ToArray();
                var joined = string.Join(", ", names);
                return code == "RP" ? "Repeatable: " + joined : joined;
            }

            case "SH":
                return "Message: " + id;
            case "SK":
                return SkillNames.ContainsKey(id) ? SkillNames[id] : "Unknown Skill " + id;
            case "EV":
                return EventNames.ContainsKey(id) ? EventNames[id] : "Unknown Event " + id;
            case "TP":
                return id + " Teleporter";
            case "TW":
                return id.Split(',')[0];   // "<name>,<x>,<y>,<node>"
            case "AP":
                return id;                 // a foreign game's item: the id is the room's own name
            case "HC":
                return "Health Cell";
            case "EC":
                return "Energy Cell";
            case "AC":
                return "Ability Cell";
            case "KS":
                return "Keystone";
            case "MS":
                return "Mapstone";
            case "EX":
                return id + " Experience";
            case "RB":
                if (UpgradeNames.ContainsKey(id)) {
                    return UpgradeNames[id];
                }

                int bonus;
                return int.TryParse(id, out bonus) && BonusSkillNames.ContainsKey(bonus) ? BonusSkillNames[bonus] : "Bonus Item";
            default:
                return code + "|" + id;
        }
    }

    /// <summary>What a player sees on pickup: the colored name or the item's own phrasing.
    /// Game-state variants (shard-short or clue-locked teleporters) belong to the caller.</summary>
    public static string Message(string code, string id) {
        // "X Lost!" is what the player wants told to them as it happens; a log
        // or a map wants Name's third-person "Remove X" instead
        int signed;
        if (RemovesOnNegative.Contains(code) && !string.IsNullOrEmpty(id) && id[0] == '-' && int.TryParse(id, out signed) && signed < 0) {
            return Name(code, (-signed).ToString()) + " Lost!";
        }

        if (code == "RB" && SkillLossIds.Contains(id)) {
            var skill = Name(code, id);
            return "@" + (skill.StartsWith("Remove ") ? skill.Substring(7) : skill) + " Lost!!@";
        }

        if (code == "TP") {
            var color = ColorOf(Name(code, id));
            return color + id + " teleporter activated" + color;
        }

        return ColorWrap(Name(code, id));
    }

    public static string ColorWrap(string input) {
        return ColorWrapAs(input, input);
    }

    // the color belongs to the item; what is written may be shorter than its name
    public static string ColorWrapAs(string name, string shown) {
        var color = ColorOf(name);
        var cue = CueOf(name);
        return cue == null ? color + shown + color : Cue(color + shown + color, cue);
    }

    // what a color says, put into words ahead of the text, for players who turn on Text Cues
    public static string Cue(string text, string cue) {
        return RandomizerSettings.Accessibility.TextCues.Value ? "(" + cue + ") " + text : text;
    }

    // teleporters only borrow their dungeon's color, so they get no cue
    private static string CueOf(string name) {
        if (SkillNames.ContainsValue(name)) {
            return "Skill";
        }

        if (KeyEvents.Contains(name)) {
            return "Key";
        }

        return WorldEvents.Contains(name) ? "World" : null;
    }

    // the cue a pickup's usual message carries, for a renamed one to keep
    public static string CueFor(string code, string id) {
        switch (code) {
            case "SK":
                return "Skill";
            case "EV":
                return id == "0" || id == "2" || id == "4" ? "Key" : id == "1" || id == "3" || id == "5" ? "World" : null;
            case "RB":
                return id == "17" || id == "19" || id == "21" ? "Shard" : null;
            case "WT":
                return "Relic";
            default:
                return null;
        }
    }

    private static string ColorOf(string name) {
        if (SkillNames.ContainsValue(name)) {
            return "$"; // skill names are green
        }

        if (blueStuff.Contains(name)) {
            return "*"; // blue stuff is blue
        }

        if (orangeStuff.Contains(name)) {
            return "#"; // orange stuff is orange
        }

        if (redStuff.Contains(name)) {
            return "@"; // red stuff is red
        }

        return ""; // this could have been a poem
    }

    private static readonly string[] Teleporters = { "Glades", "Grove", "Swamp", "Grotto", "Ginso", "Valley", "Forlorn", "Sorrow", "Horu", "Blackroot" };

    private static readonly string[] RelicZones = { "Glades", "Grove", "Grotto", "Blackroot", "Swamp", "Ginso", "Valley", "Misty", "Forlorn", "Sorrow", "Horu" };

    /// <summary>PickupNames.txt's list of codes and ids, as comment lines.</summary>
    public static string IdReference() {
        var lines = new List<string> {
            "// Pickup codes and ids (a key is CODE|ID, like SK|0 for Bash):",
            "//   HC|1 Health Cell, EC|1 Energy Cell, AC|1 Ability Cell, KS|1 Keystone, MS|1 Mapstone",
            "//   EX|<amount> Experience",
        };
        Wrap(lines, "SK", SkillNames.Select(p => new KeyValuePair<int, string>(int.Parse(p.Key), p.Value)));
        // 6 and 7 are plando-only
        Wrap(lines, "EV", EventNames.Select(p => new KeyValuePair<int, string>(int.Parse(p.Key), p.Value)).Where(p => p.Key < 6));
        lines.Add("//   TP|<name> Teleporter: " + string.Join(", ", Teleporters));
        lines.Add("//   RB|<id> Bonus items, listed in RandomizerItemIDs.txt:");
        lines.Add("//     https://github.com/sparkle-preference/OriDERandomizer/blob/master/RandomizerItemIDs.txt");
        lines.Add("//   WT|<zone> World Tour relic: " + string.Join(", ", RelicZones));
        lines.Add("//   SH (messages), TW (warps) and AP (Archipelago items) have text ids: use CODE|*");
        return string.Join("\n", lines.ToArray());
    }

    private static void Wrap(List<string> lines, string code, IEnumerable<KeyValuePair<int, string>> items) {
        var line = "//   " + code + ":";
        foreach (var item in items.OrderBy(p => p.Key)) {
            var entry = " " + item.Key + " " + item.Value + ",";
            if (line.Length + entry.Length > 110) {
                lines.Add(line);
                line = "//     ";
            }

            line += entry;
        }

        lines.Add(line.TrimEnd(','));
    }
}

/// <summary>PickupNames.txt rules ("KEY, KEY: name | name"): the most specific id wins, then a count, then the later rule.</summary>
public class PickupNameRules {
    private class Key {
        public string Code;
        public string Id;
        public int Lo;
        public int Hi;
        public bool Any;
        public bool HasCount;
        public int CountLo;
        public int CountHi;
        public string[] Names;

        // lower is more specific: an exact id 0, a range its width, * last
        public long Width => Id != null ? 0 : Any ? long.MaxValue : (long)Hi - Lo + 1;

        // the tiebreak between equally specific ids: a count beats none, a narrower count a wider one
        public long CountWidth => HasCount ? (long)CountHi - CountLo : long.MaxValue;
    }

    // codes whose pickups have a {count}; only their keys read a trailing =N as one, since other ids may hold an =
    public static readonly HashSet<string> Counted = new HashSet<string> { "RB", "KS", "MS", "HC", "EC" };

    // warp tip keys are bare words, so no typed CODE|ID reaches this code
    public const string WarpTip = "WarpTip";

    // the tips both levels show, named by WarpTip alone
    public const string SharedTips = "";

    public static readonly string[] TipGroups = { SharedTips, "NewPlayer", "Experienced", "Encouraging" };

    private readonly List<Key> keys = new List<Key>();

    public int Count => keys.Count;

    public const string Divider = "// ===== Your rules go above this line. The instructions below it update with the game. =====";

    private const string Intro = "// Write your pickup name rules here, above the line. How to write them is explained below it.";

    // instruction lines older versions wrote; one that's changed or dropped goes here, or it passes for the player's
    private static readonly string[] Retired = {
        "// and {name} with the original pickup's name. Use \\| to write a | inside a name.",
        "//   WT (World Tour relics), SH (messages), TW (warps) and AP (Archipelago items) have text ids: use CODE|*",
    };

    /// <summary>PickupNames.txt with these instructions below the divider, and every line of the player's kept, in order, above it.</summary>
    public static string Refresh(string text, string instructions) {
        var lines = text.Replace("\r\n", "\n").Split('\n');
        var ours = new HashSet<string>(instructions.Split('\n').Concat(Retired).Where(l => l.Length > 0));
        var divider = Array.IndexOf(lines, Divider);
        // a player who took the instructions out doesn't get them back
        if (!lines.Any(ours.Contains)) {
            return text;
        }

        var kept = divider < 0 ? new List<string> { Intro, "" } : lines.Take(divider).ToList();
        bool theirs = false, gap = false;
        foreach (var line in lines.Skip(divider + 1)) {
            if (line.Trim().Length == 0) {
                gap = theirs;
                continue;
            }

            theirs = !ours.Contains(line.TrimEnd());
            if (theirs) {
                if (gap) {
                    kept.Add("");
                }

                kept.Add(line);
            }

            gap = false;
        }

        while (kept.Count > 0 && kept[kept.Count - 1].Trim().Length == 0) {
            kept.RemoveAt(kept.Count - 1);
        }

        var fresh = string.Join("\n", kept.ToArray()) + "\n\n" + Divider + "\n\n" + instructions;
        return text.Contains("\r\n") ? fresh.Replace("\n", "\r\n") : fresh;
    }

    public static PickupNameRules Parse(IEnumerable<string> lines, List<string> problems) {
        var rules = new PickupNameRules();
        var number = 0;
        foreach (var raw in lines) {
            number++;
            var line = raw.Trim();
            if (line.Length == 0 || line.StartsWith("//")) {
                continue;
            }

            var colon = line.IndexOf(':');
            if (colon < 0) {
                problems.Add("line " + number + " has no ':' between its keys and names");
                continue;
            }

            var names = Names(line.Substring(colon + 1));
            if (names.Length == 0) {
                problems.Add("line " + number + " has no names after its ':'");
                continue;
            }

            foreach (var text in KeyTexts(line.Substring(0, colon))) {
                var key = ParseKey(text.Trim(), names);
                if (key == null) {
                    problems.Add("line " + number + ": '" + text.Trim() + "' is not a key (instructions in the file list the kinds)");
                } else {
                    rules.keys.Add(key);
                }
            }
        }

        return rules;
    }

    // keys split on commas, except that a bare number continues the EN key before it (EN|527,-43)
    private static List<string> KeyTexts(string text) {
        var keys = new List<string>();
        foreach (var piece in text.Split(',')) {
            var last = keys.Count - 1;
            if (last >= 0 && keys[last].Trim().StartsWith("EN|", StringComparison.OrdinalIgnoreCase) && int.TryParse(piece.Trim(), out _)) {
                keys[last] += "," + piece;
            } else {
                keys.Add(piece);
            }
        }

        return keys;
    }

    // names split on |, with \| a literal one
    private static string[] Names(string text) {
        var names = new List<string>();
        var current = new StringBuilder();
        for (var i = 0; i < text.Length; i++) {
            if (text[i] == '\\' && i + 1 < text.Length && text[i + 1] == '|') {
                current.Append('|');
                i++;
            } else if (text[i] == '|') {
                names.Add(current.ToString().Trim());
                current.Length = 0;
            } else {
                current.Append(text[i]);
            }
        }

        names.Add(current.ToString().Trim());
        return names.Where(n => n.Length > 0).ToArray();
    }

    private static Key ParseKey(string text, string[] names) {
        var bar = text.IndexOf('|');
        if (bar < 0) {
            return TipKey(text, names);
        }

        if (bar == 0 || bar == text.Length - 1) {
            return null;
        }

        var key = new Key { Code = text.Substring(0, bar).Trim().ToUpperInvariant(), Names = names };
        var id = text.Substring(bar + 1).Trim();
        var equals = id.LastIndexOf('=');
        if (equals >= 0 && Counted.Contains(key.Code)) {
            if (!Range(id.Substring(equals + 1).Trim(), out key.CountLo, out key.CountHi)) {
                return null;
            }

            key.HasCount = true;
            id = id.Substring(0, equals).Trim();
        }

        if (id == "*") {
            key.Any = true;
            return key;
        }

        // a door is its own x,y, kept as the grid key entering it resolves to
        if (key.Code == "EN" && id.Contains(",")) {
            var xy = id.Split(',');
            if (xy.Length != 2 || !int.TryParse(xy[0].Trim(), out var x) || !int.TryParse(xy[1].Trim(), out var y)) {
                return null;
            }

            key.Id = DoorKey(x, y).ToString();
            return key;
        }

        if (id.Length == 0) {
            return null;
        }

        // a leading - is a negative id, so a range's dash comes later
        if (id.IndexOf('-', 1) > 0) {
            return Range(id, out key.Lo, out key.Hi) ? key : null;
        }

        key.Id = id;
        return key;
    }

    // RandomizerEntrances.GridKey, which this file's test builds can't reach
    public static int DoorKey(int x, int y) => (int)(Math.Floor(x / 4.0) * 4.0) * 10000 + (int)(Math.Floor(y / 4.0) * 4.0);

    // WarpTip<group>, one of TipGroups
    private static Key TipKey(string text, string[] names) {
        var word = text.ToUpperInvariant();
        var group = TipGroups.FirstOrDefault(g => word == (WarpTip + g).ToUpperInvariant());
        return group == null ? null : new Key { Code = WarpTip, Id = group, Names = names };
    }

    // N or LO-HI, where N may be negative
    private static bool Range(string text, out int lo, out int hi) {
        lo = hi = 0;
        var dash = text.Length > 1 ? text.IndexOf('-', 1) : -1;
        if (dash < 0) {
            return int.TryParse(text, out lo) && int.TryParse(text, out hi);
        }

        return int.TryParse(text.Substring(0, dash), out lo) && int.TryParse(text.Substring(dash + 1), out hi) && lo <= hi;
    }

    /// <summary>The names the most specific matching key offers, or null when none matches.
    /// count is the pickup's {count}, null for a code without one.</summary>
    public string[] For(string code, string id, int? count = null) {
        Key best = null;
        int number;
        var numeric = int.TryParse(id, out number);
        foreach (var key in keys) {
            if (key.Code != code) {
                continue;
            }

            var matches = key.Any || (key.Id != null ? key.Id == id : numeric && number >= key.Lo && number <= key.Hi);
            if (key.HasCount) {
                matches &= count.HasValue && count.Value >= key.CountLo && count.Value <= key.CountHi;
            }

            if (matches && (best == null || key.Width < best.Width || key.Width == best.Width && key.CountWidth <= best.CountWidth)) {
                best = key;
            }
        }

        return best?.Names;
    }
}
