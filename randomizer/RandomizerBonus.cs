using System;
using System.Collections.Generic;
using Game;
using Sein.World;
using UnityEngine;

public static class RandomizerBonus {
    // this instead of a default argument bc dnspy hates us and there is no light nor love
    public static void UpgradeID(int ID) => UpgradeID(ID, -1);

    public static void UpgradeID(int ID, int coords) {
        var flag = ID < 0;
        if (flag) {
            ID = -ID;
        }

        if (RandomizerItems.BonusSkillNames.ContainsKey(ID)) {
            if (flag) {
                RandomizerBonusSkill.LoseBonusSkill(ID);
            } else {
                RandomizerBonusSkill.FoundBonusSkill(ID);
            }

            return;
        }

        // keysanity
        if (ID >= 300 && ID < 312) {
            if (flag) {
                Characters.Sein.Inventory.IncRandomizerItem(ID, -1);
            } else {
                Characters.Sein.Inventory.IncRandomizerItem(ID, 1);
            }

            Randomizer.Keysanity.ShowPickupHint(ID, coords);
            return;
        }

        // keysanity door hints: 313-324 act like touching door 300-311
        // (unlock + show that door's zone hints). Not revocable.
        if (ID >= 313 && ID < 325) {
            if (flag) {
                return;
            }

            Characters.Sein.Inventory.IncRandomizerItem(ID, 1);
            Randomizer.Keysanity.UnlockDoorHint(ID - 13);
            return;
        }

        if (ID >= 200 && ID < 260) {
            var abilityId = (ID - 200) % 30;
            var ability = abilities[abilityId];
            if (ID < 230 && !flag) {
                ability.Found();
            } else {
                ability.Lost();
            }

            return;
        }

        // 260-267 take EV|(ID - 260) away
        if (ID >= 260 && ID <= 267) {
            if (!Characters.Sein || flag) {
                return;
            }

            RandomizerSwitch.PickupMessage(RandomizerItems.Message("RB", ID.ToString()), 240);
            RandomizerSwitch.LoseEvent(ID - 260);
            return;
        }

        switch (ID) {
            // A pickup that kills: straight to OnKill, since damage can be refused or scaled to nothing.
            case 3:
                if (Characters.Sein != null && Characters.Sein.Mortality != null) {
                    Characters.Sein.Mortality.DamageReciever.OnKill(
                        new Damage(9000f, Vector2.zero, Characters.Sein.Position,
                            DamageType.Lava, Characters.Sein.GameObject));
                }

                return;
            // Double jumps and air dashes back, as if Ori had landed; nothing is kept.
            case 4:
                if (Characters.Sein != null) {
                    if (Characters.Sein.Abilities.DoubleJump != null) {
                        Characters.Sein.Abilities.DoubleJump.ResetDoubleJump();
                    }

                    if (Characters.Sein.Abilities.Dash != null) {
                        Characters.Sein.Abilities.Dash.ResetDashLimit();
                    }

                    RandomizerSwitch.PickupMessage("Air Refresh");
                }

                return;
            // Save Game: once the pickup it came in has landed, so the save holds that location too
            case 5:
                if (!flag) {
                    Randomizer.SaveSoon = true;
                }

                return;
            case 0:
                if (!flag) {
                    // tops up to Max + 20, never below an overheal already there
                    var health = Characters.Sein.Mortality.Health;
                    health.SetAmount(Mathf.Max(health.Amount, health.MaxHealth + 20));
                    RandomizerSwitch.PickupMessage("Mega Health");
                }

                break;
            case 1:
                if (!flag) {
                    var energy = Characters.Sein.Energy;
                    energy.SetCurrent(Mathf.Max(energy.Current, energy.Max + 5f));
                    RandomizerSwitch.PickupMessage("Mega Energy");
                }

                break;
            case 2:
                Randomizer.returnToStart();
                RandomizerSwitch.PickupMessage("Go Home!");
                return;
            case 20:
                break;
            case 6:
                if (!flag) {
                    Characters.Sein.Inventory.IncRandomizerItem(ID, 1);
                    RandomizerSwitch.PickupMessage("Attack Upgrade (" + SpiritFlameLevel() + ")");
                    return;
                }

                if (SpiritFlameLevel() > 0) {
                    Characters.Sein.Inventory.IncRandomizerItem(ID, -1);
                    RandomizerSwitch.PickupMessage("Attack Upgrade (" + SpiritFlameLevel() + ")");
                }

                break;
            case 8:
                if (flag) {
                    LoseUpgrade(ID);
                    break;
                }

                RandomizerSwitch.PickupMessage("Explosion Power Upgrade");
                if (!ExplosionPower()) {
                    Characters.Sein.Inventory.IncRandomizerItem(ID, 1);
                }

                break;
            case 9:
                if (!flag) {
                    Characters.Sein.Inventory.IncRandomizerItem(ID, 1);
                } else if (Characters.Sein.Inventory.GetRandomizerItem(ID) > 0) {
                    Characters.Sein.Inventory.IncRandomizerItem(ID, -1);
                }

                if (Characters.Sein.Inventory.GetRandomizerItem(ID) == 1) {
                    RandomizerSwitch.PickupMessage("Spirit Light Efficiency");
                } else {
                    RandomizerSwitch.PickupMessage("Spirit Light Efficiency (" + Characters.Sein.Inventory.GetRandomizerItem(ID) + ")");
                }

                break;
            case 10:
                if (flag) {
                    LoseUpgrade(ID);
                    break;
                }

                RandomizerSwitch.PickupMessage("Extra Air Dash");
                if (!DoubleAirDash()) {
                    Characters.Sein.Inventory.SetRandomizerItem(ID, 1);
                }

                break;
            case 11:
                if (flag) {
                    LoseUpgrade(ID);
                    break;
                }

                RandomizerSwitch.PickupMessage("Charge Dash Efficiency");
                if (!ChargeDashEfficiency()) {
                    Characters.Sein.Inventory.SetRandomizerItem(ID, 1);
                }

                break;
            case 12:
                if (!flag) {
                    Characters.Sein.Inventory.IncRandomizerItem(ID, 1);
                    if (DoubleJumpUpgrades() == 1) {
                        RandomizerSwitch.PickupMessage("Extra Double Jump");
                        return;
                    }

                    RandomizerSwitch.PickupMessage("Extra Double Jump (" + DoubleJumpUpgrades() + ")");
                } else if (DoubleJumpUpgrades() > 0) {
                    Characters.Sein.Inventory.IncRandomizerItem(ID, -1);
                    if (DoubleJumpUpgrades() == 1) {
                        RandomizerSwitch.PickupMessage("Extra Double Jump");
                        return;
                    }

                    RandomizerSwitch.PickupMessage("Extra Double Jump (" + DoubleJumpUpgrades() + ")");
                }

                break;
            case 13:
                if (!flag) {
                    Characters.Sein.Inventory.IncRandomizerItem(ID, 1);
                    RandomizerSwitch.PickupMessage("Health Regeneration (" + HealthRegeneration() + ")");
                    return;
                }

                if (HealthRegeneration() > 0) {
                    Characters.Sein.Inventory.IncRandomizerItem(ID, -1);
                    RandomizerSwitch.PickupMessage("Health Regeneration (" + HealthRegeneration() + ")");
                }

                break;
            case 15:
                if (!flag) {
                    Characters.Sein.Inventory.IncRandomizerItem(ID, 1);
                    RandomizerSwitch.PickupMessage("Energy Regeneration (" + EnergyRegeneration() + ")");
                    return;
                }

                if (EnergyRegeneration() > 0) {
                    Characters.Sein.Inventory.IncRandomizerItem(ID, -1);
                    RandomizerSwitch.PickupMessage("Energy Regeneration (" + EnergyRegeneration() + ")");
                }

                break;
            case 17:
                if (flag) {
                    if (WaterVeinShards() > 0) {
                        Characters.Sein.Inventory.IncRandomizerItem(ID, -1);
                        RandomizerSwitch.PickupMessage(ShardMessage("*", "Water Vein", WaterVeinShards()));
                    }
                } else {
                    Characters.Sein.Inventory.IncRandomizerItem(ID, 1);
                    RandomizerSwitch.PickupMessage(ShardMessage("*", "Water Vein", WaterVeinShards()), 300);
                }

                Keys.GinsoTree = WaterVeinShards() >= 3;
                if (Keys.GinsoTree) {
                    RandomizerStatsManager.FoundEvent(0);
                }

                return;
            case 19:
                if (flag) {
                    if (GumonSealShards() > 0) {
                        Characters.Sein.Inventory.IncRandomizerItem(ID, -1);
                        RandomizerSwitch.PickupMessage(ShardMessage("#", "Gumon Seal", GumonSealShards()));
                    }
                } else {
                    Characters.Sein.Inventory.IncRandomizerItem(ID, 1);
                    RandomizerSwitch.PickupMessage(ShardMessage("#", "Gumon Seal", GumonSealShards()), 300);
                }

                Keys.ForlornRuins = GumonSealShards() >= 3;
                if (Keys.ForlornRuins) {
                    RandomizerStatsManager.FoundEvent(2);
                }

                return;
            case 21:
                if (flag) {
                    if (SunstoneShards() > 0) {
                        Characters.Sein.Inventory.IncRandomizerItem(ID, -1);
                        RandomizerSwitch.PickupMessage(ShardMessage("@", "Sunstone", SunstoneShards()));
                    }
                } else {
                    Characters.Sein.Inventory.IncRandomizerItem(ID, 1);
                    RandomizerSwitch.PickupMessage(ShardMessage("@", "Sunstone", SunstoneShards()), 300);
                }

                Keys.MountHoru = SunstoneShards() >= 3;
                if (Keys.MountHoru) {
                    RandomizerStatsManager.FoundEvent(4);
                }

                return;
            case 28:
                if (!flag) {
                    Characters.Sein.Inventory.IncRandomizerItem(ID, 1);
                } else if (WarmthFrags() > 0) {
                    Characters.Sein.Inventory.IncRandomizerItem(ID, -1);
                }

                if (Randomizer.fragKeyFinish < WarmthFrags()) {
                    RandomizerSwitch.PickupMessage("@Warmth Fragment (extra)@", 300);
                    return;
                }

                RandomizerStatsManager.FragmentFound();
                RandomizerSwitch.PickupMessage(string.Concat("@Warmth Fragment (", WarmthFrags().ToString(), "/", Randomizer.fragKeyFinish, ")@"), 300);
                break;
            case 29:
                return;
            case 30:
                if (!flag) {
                    Characters.Sein.Inventory.IncRandomizerItem(ID, 1);
                    RandomizerSwitch.PickupMessage("Bleeding x" + Bleeding());
                    return;
                }

                if (Bleeding() > 0) {
                    Characters.Sein.Inventory.IncRandomizerItem(ID, -1);
                    RandomizerSwitch.PickupMessage("Bleeding x" + Bleeding());
                }

                break;
            case 31:
                if (!flag) {
                    Characters.Sein.Inventory.IncRandomizerItem(ID, 1);
                } else if (Lifesteal() > 0) {
                    Characters.Sein.Inventory.IncRandomizerItem(ID, -1);
                }

                if (Lifesteal() == 1) {
                    RandomizerSwitch.PickupMessage("Health Leech");
                } else {
                    RandomizerSwitch.PickupMessage("Health Leech x" + Lifesteal());
                }

                break;
            case 32:
                if (!flag) {
                    Characters.Sein.Inventory.IncRandomizerItem(ID, 1);
                } else if (Manavamp() > 0) {
                    Characters.Sein.Inventory.IncRandomizerItem(ID, -1);
                }

                if (Manavamp() == 1) {
                    RandomizerSwitch.PickupMessage("Energy Leech");
                } else {
                    RandomizerSwitch.PickupMessage("Energy Leech x" + Manavamp());
                }

                break;
            case 33:
                int v;
                if (!flag) {
                    v = Characters.Sein.Inventory.IncRandomizerItem(ID, 1);
                    RandomizerSwitch.PickupMessage("Skill Velocity Upgrade x" + v);
                    if (Characters.Sein.Inventory.GetRandomizerItem(108) == 0) {
                        RandomizerBonusSkill.FoundBonusSkill(108);
                    }

                    return;
                }

                v = Characters.Sein.Inventory.IncRandomizerItem(ID, -1);
                RandomizerSwitch.PickupMessage("Skill Velocity Upgrade x" + v);

                break;
            case 34:
                Characters.Sein.Inventory.SetRandomizerItem(34, 1);
                RandomizerSwitch.PickupMessage("Warps Disabled!");
                break;
            case 35:
                Characters.Sein.Inventory.SetRandomizerItem(34, 0);
                RandomizerSwitch.PickupMessage("Warps Enabled!");
                break;
            case 36:
                if (flag) {
                    LoseUpgrade(ID);
                    break;
                }

                RandomizerSwitch.PickupMessage("Underwater Skill Usage");
                Characters.Sein.Inventory.SetRandomizerItem(36, 1);
                break;
            case 37:
                int j;
                if (!flag) {
                    j = Characters.Sein.Inventory.IncRandomizerItem(ID, 1);
                    RandomizerSwitch.PickupMessage("Jump Upgrade x" + j);
                    if (Characters.Sein.Inventory.GetRandomizerItem(108) == 0) {
                        RandomizerBonusSkill.FoundBonusSkill(108);
                    }

                    return;
                }

                j = Characters.Sein.Inventory.IncRandomizerItem(ID, -1);
                RandomizerSwitch.PickupMessage("Jump Upgrade x" + j);

                break;
            case 38:
                if (!flag) {
                    var hp = Characters.Sein.Mortality.Health;
                    hp.SetAmount(Mathf.Max(hp.Amount, hp.MaxHealth) + 4f);
                    RandomizerSwitch.PickupMessage("Mini Health");
                }

                break;
            case 39:
                if (!flag) {
                    var en = Characters.Sein.Energy;
                    en.SetCurrent(Mathf.Max(en.Current, en.Max) + 1f);
                    RandomizerSwitch.PickupMessage("Mini Energy");
                }

                break;
            case 40:
                if (!Characters.Sein || flag) {
                    return;
                }

                RandomizerSwitch.PickupMessage(RandomizerItems.Message("RB", "40"), 240);
                Characters.Sein.PlayerAbilities.WallJump.HasAbility = false;
                Characters.Sein.Prefabs.EnsureRightPrefabsAreThereForAbilities();
                return;
            case 41:
                if (!Characters.Sein || flag) {
                    return;
                }

                RandomizerSwitch.PickupMessage(RandomizerItems.Message("RB", "41"), 240);
                Characters.Sein.PlayerAbilities.ChargeFlame.HasAbility = false;
                Characters.Sein.Prefabs.EnsureRightPrefabsAreThereForAbilities();
                return;
            case 42:
                if (!Characters.Sein || flag) {
                    return;
                }

                RandomizerSwitch.PickupMessage(RandomizerItems.Message("RB", "42"), 240);
                Characters.Sein.PlayerAbilities.DoubleJump.HasAbility = false;
                Characters.Sein.Prefabs.EnsureRightPrefabsAreThereForAbilities();
                return;
            case 43:
                if (!Characters.Sein || flag) {
                    return;
                }

                RandomizerSwitch.PickupMessage(RandomizerItems.Message("RB", "43"), 240);
                Characters.Sein.PlayerAbilities.Bash.HasAbility = false;
                Characters.Sein.Prefabs.EnsureRightPrefabsAreThereForAbilities();
                return;
            case 44:
                if (!Characters.Sein || flag) {
                    return;
                }

                RandomizerSwitch.PickupMessage(RandomizerItems.Message("RB", "44"), 240);
                Characters.Sein.PlayerAbilities.Stomp.HasAbility = false;
                Characters.Sein.Prefabs.EnsureRightPrefabsAreThereForAbilities();
                return;
            case 45:
                if (!Characters.Sein || flag) {
                    return;
                }

                RandomizerSwitch.PickupMessage(RandomizerItems.Message("RB", "45"), 240);
                Characters.Sein.PlayerAbilities.Glide.HasAbility = false;
                Characters.Sein.Prefabs.EnsureRightPrefabsAreThereForAbilities();
                return;
            case 46:
                if (!Characters.Sein || flag) {
                    return;
                }

                RandomizerSwitch.PickupMessage(RandomizerItems.Message("RB", "46"), 240);
                Characters.Sein.PlayerAbilities.Climb.HasAbility = false;
                Characters.Sein.Prefabs.EnsureRightPrefabsAreThereForAbilities();
                return;
            case 47:
                if (!Characters.Sein || flag) {
                    return;
                }

                RandomizerSwitch.PickupMessage(RandomizerItems.Message("RB", "47"), 240);
                Characters.Sein.PlayerAbilities.ChargeJump.HasAbility = false;
                Characters.Sein.Prefabs.EnsureRightPrefabsAreThereForAbilities();
                return;
            case 48:
                if (!Characters.Sein || flag) {
                    return;
                }

                RandomizerSwitch.PickupMessage(RandomizerItems.Message("RB", "48"), 240);
                Characters.Sein.PlayerAbilities.Dash.HasAbility = false;
                Characters.Sein.Prefabs.EnsureRightPrefabsAreThereForAbilities();
                return;
            case 49:
                if (!Characters.Sein || flag) {
                    return;
                }

                RandomizerSwitch.PickupMessage(RandomizerItems.Message("RB", "49"), 240);
                Characters.Sein.PlayerAbilities.Grenade.HasAbility = false;
                Characters.Sein.Prefabs.EnsureRightPrefabsAreThereForAbilities();
                return;
            case 50:
                if (!Characters.Sein || flag) {
                    return;
                }

                RandomizerSwitch.PickupMessage("@Sein Lost!!@", 240);
                Characters.Sein.PlayerAbilities.SpiritFlame.HasAbility = false;
                Characters.Sein.Prefabs.EnsureRightPrefabsAreThereForAbilities();
                return;
            case 81:
                if (Characters.Sein.Inventory.GetRandomizerItem(ID) > 0) {
                    return;
                }

                Characters.Sein.Inventory.IncRandomizerItem(ID, 1);
                var s_color = "";
                var g_color = "";
                if (Characters.Sein.PlayerAbilities.HasAbility(AbilityType.Stomp)) {
                    s_color = "$";
                }

                if (Characters.Sein.PlayerAbilities.HasAbility(AbilityType.Grenade)) {
                    g_color = "$";
                }

                RandomizerSwitch.PickupMessage(s_color + "Stomp: " + Randomizer.StompHint() + s_color + g_color + "    Grenade: " + Randomizer.GrenadeHint() + g_color, 480);
                break;
            case 410:
                if (!flag) {
                    Characters.Sein.Inventory.SetRandomizerItem(ID, 1);
                    AnnounceEnhanced(ID, coords);
                }

                break;
            case 411:
                if (!flag) {
                    Characters.Sein.Inventory.SetRandomizerItem(ID, 1);
                    RandomizerBonusSkill.FoundBonusSkill(115);
                    AnnounceEnhanced(ID, coords);
                }

                break;
            case 412:
                if (!flag) {
                    Characters.Sein.Inventory.SetRandomizerItem(ID, 1);
                    RandomizerBonusSkill.FoundBonusSkill(115);
                    AnnounceEnhanced(ID, coords);
                }

                break;
            case 413:
                if (!flag) {
                    Characters.Sein.Inventory.SetRandomizerItem(ID, 1);
                    RandomizerBonusSkill.FoundBonusSkill(115);
                    AnnounceEnhanced(ID, coords);
                }

                break;
            case 414:
                if (!flag) {
                    Characters.Sein.Inventory.SetRandomizerItem(ID, 1);
                    RandomizerBonusSkill.FoundBonusSkill(115);
                    AnnounceEnhanced(ID, coords);
                }

                break;
            case 415:
                if (!flag) {
                    Characters.Sein.Inventory.SetRandomizerItem(ID, 1);
                    RandomizerBonusSkill.FoundBonusSkill(115);
                    AnnounceEnhanced(ID, coords);
                }

                break;
            case 416:
                if (!flag) {
                    Characters.Sein.Inventory.SetRandomizerItem(ID, 1);
                    RandomizerBonusSkill.FoundBonusSkill(115);
                    AnnounceEnhanced(ID, coords);
                }

                break;
            case 417:
                if (!flag) {
                    Characters.Sein.Inventory.SetRandomizerItem(ID, 1);
                    RandomizerBonusSkill.FoundBonusSkill(115);
                    AnnounceEnhanced(ID, coords);
                }

                break;
            case 418:
                if (!flag) {
                    Characters.Sein.Inventory.SetRandomizerItem(ID, 1);
                    RandomizerBonusSkill.FoundBonusSkill(115);
                    AnnounceEnhanced(ID, coords);
                }

                break;
            case 419:
                if (!flag) {
                    Characters.Sein.Inventory.SetRandomizerItem(ID, 1);
                    RandomizerBonusSkill.FoundBonusSkill(115);
                    AnnounceEnhanced(ID, coords);
                }

                break;
            case 420:
                if (!flag) {
                    Characters.Sein.Inventory.SetRandomizerItem(ID, 1);
                    RandomizerBonusSkill.FoundBonusSkill(115);
                    AnnounceEnhanced(ID, coords);
                }

                break;
            case 422:
                if (!flag) {
                    Characters.Sein.Inventory.SetRandomizerItem(ID, 1);
                    RandomizerBonusSkill.FoundBonusSkill(115);
                    AnnounceEnhanced(ID, coords);
                }

                break;
            case 1102:
                if (!flag) {
                    Characters.Sein.Inventory.SetRandomizerItem(ID, 1);
                }

                return;
                Characters.Sein.Inventory.SetRandomizerItem(ID, 0);
                return;
            case 1107:
                if (!flag) {
                    Characters.Sein.Inventory.SetRandomizerItem(ID, 1);
                    DebugMenuB.DebugControlsEnabled = true;
                    RandomizerSwitch.PickupMessage("Debug Movement Enabled");
                }

                return;
            case RandomizerAutoplayer.AutoplayId:
                if (!flag) {
                    Characters.Sein.Inventory.SetRandomizerItem(ID, 1);
                    RandomizerSwitch.PickupMessage("Autoplayer Enabled");
                }

                return;
            case RandomizerAutoplayer.DropFileId:
                if (!flag) {
                    Characters.Sein.Inventory.SetRandomizerItem(ID, 1);
                    RandomizerSwitch.PickupMessage("Pickup Drop Enabled");
                }

                return;
            case RandomizerEnemies.SpawnHeldId:
                if (!flag) {
                    RandomizerEnemies.SpawnHeld();
                }

                return;
            default:
                if (flag) {
                    Characters.Sein.Inventory.IncRandomizerItem(ID, -1);
                } else {
                    Characters.Sein.Inventory.IncRandomizerItem(ID, 1);
                }

                return;
        }
    }

    public static bool SenseFragsEnabled => Characters.Sein.Inventory.GetRandomizerItem(1100) > 0;

    // the soul flame button at an ally's ghost link saves there, own link untouched
    public static bool AllyLinkSaves => Randomizer.ShareSaves || Characters.Sein != null && Characters.Sein.Inventory != null &&
        Characters.Sein.Inventory.GetRandomizerItem(1110) > 0;

    public static bool SenseFragsActive {
        get => SenseFragsEnabled && Characters.Sein.Inventory.GetRandomizerItem(1101) > 0;
        set => Characters.Sein.Inventory.SetRandomizerItem(1101, value ? 1 : 0);
    }

    public static bool ForlornEscapeHint() {
        return Characters.Sein.Inventory.GetRandomizerItem(81) > 0;
    }

    // a one-of upgrade (held or not) taken back by its negative id
    private static void LoseUpgrade(int ID) {
        if (Characters.Sein.Inventory.GetRandomizerItem(ID) > 0) {
            Characters.Sein.Inventory.SetRandomizerItem(ID, 0);
            RandomizerSwitch.PickupMessage(RandomizerItems.Message("RB", (-ID).ToString()));
        }
    }

    public static bool DoubleAirDash() {
        return Characters.Sein.Inventory.GetRandomizerItem(10) > 0;
    }

    public static bool ChargeDashEfficiency() {
        return Characters.Sein.Inventory.GetRandomizerItem(11) > 0;
    }

    public static bool DoubleJumpUpgrade() {
        return Characters.Sein.Inventory.GetRandomizerItem(12) > 0;
    }

    public static int HealthRegeneration() {
        return Characters.Sein.Inventory.GetRandomizerItem(13);
    }

    public static int EnergyRegeneration() {
        return Characters.Sein.Inventory.GetRandomizerItem(15);
    }

    public static int WaterVeinShards() {
        return Characters.Sein.Inventory.GetRandomizerItem(17);
    }

    public static int SunstoneShards() {
        return Characters.Sein.Inventory.GetRandomizerItem(21);
    }

    public static int GumonSealShards() {
        return Characters.Sein.Inventory.GetRandomizerItem(19);
    }

    private static string ShardMessage(string color, string key, int count) {
        return RandomizerItems.Cue(color + key + " Shard (" + count + "/3)" + color, "Shard");
    }

    public static int SpiritFlameLevel() {
        return Characters.Sein.Inventory.GetRandomizerItem(6);
    }

    public static int MapStoneProgression() {
        return Characters.Sein.Inventory.GetRandomizerItem(23);
    }

    public static int SkillTreeProgression() {
        return Characters.Sein.Inventory.GetRandomizerItem(27);
    }

    public static bool ExplosionPower() {
        return Characters.Sein.Inventory.GetRandomizerItem(8) > 0;
    }

    public static int ExpWithBonuses(int baseExp, bool doTrack) {
        var mult = 1.0f + Characters.Sein.Inventory.GetRandomizerItem(9);
        if (Characters.Sein.PlayerAbilities.AbilityMarkers.HasAbility) {
            mult += .5f;
        }

        if (Characters.Sein.PlayerAbilities.SoulEfficiency.HasAbility) {
            mult += .5f;
        }

        var total = (int)(baseExp * mult);
        if (doTrack) {
            RandomizerStatsManager.OnExp(baseExp, total - baseExp);
            BingoController.OnExp(total);
        }

        return total;
    }

    public static int GetPickupCount() {
        return Characters.Sein.Inventory.GetRandomizerItem(0);
    }

    public static int DoubleJumpUpgrades() {
        return Characters.Sein.Inventory.GetRandomizerItem(12);
    }

    public static int UpgradeCount(int ID) {
        if (ID >= 200 && ID <= 230) {
            var abilityId = (ID - 200) % 30;
            var ability = abilities[abilityId];
            return ability.Has() ? 1 : 0;
        }

        if (ID == 17 || ID == 19 || ID == 21) {
            return Math.Min(Characters.Sein.Inventory.GetRandomizerItem(ID), 3);
        }

        return Characters.Sein.Inventory.GetRandomizerItem(ID);
    }

    public static void CollectMapstone() {
        Characters.Sein.Inventory.IncRandomizerItem(23, 1);
    }

    public static void Update() {
        var healthRegenLevel = HealthRegeneration() + (Characters.Sein.PlayerAbilities.HealthMarkers.HasAbility ? 2 : 0) - Bleeding();
        var energyRegenLevel = EnergyRegeneration() + (Characters.Sein.PlayerAbilities.EnergyMarkers.HasAbility ? 2 : 0);

        if (healthRegenLevel > 0) {
            Characters.Sein.Mortality.Health.GainHealth(healthRegenLevel * HealthRegenAmount * Time.deltaTime / HealthRegenTimeSeconds);
        } else if (healthRegenLevel < 0) {
            Characters.Sein.Mortality.Health.LoseHealth(-healthRegenLevel * HealthRegenAmount * Time.deltaTime / HealthRegenTimeSeconds);
        }

        if (Bleeding() > 0 && Characters.Sein.Mortality.Health.Amount <= 0f) {
            Characters.Sein.Mortality.DamageReciever.OnRecieveDamage(new Damage(1f, default(Vector2), default(Vector3), DamageType.Water, null));
        }

        Characters.Sein.Energy.Gain(energyRegenLevel * EnergyRegenAmount * Time.deltaTime / EnergyRegenTimeSeconds);
        RandomizerBonusSkill.Update();
    }

    public static void DamageDealt(float damage) {
        if (Characters.Sein) {
            if (damage > 20f) {
                damage = 20f;
            }

            Characters.Sein.Mortality.Health.GainHealth(Lifesteal() * 0.2f * damage);
            Characters.Sein.Energy.Gain(Manavamp() * 0.05f * damage);
        }
    }

    public static int Bleeding() {
        return Characters.Sein.Inventory.GetRandomizerItem(30);
    }

    public static bool ExpEfficiency() {
        return false;
    }

    public static int Lifesteal() {
        return Characters.Sein.Inventory.GetRandomizerItem(31);
    }

    public static int Manavamp() {
        return Characters.Sein.Inventory.GetRandomizerItem(32);
    }

    public static int Velocity() {
        try {
            if (RandomizerBonusSkill.IsActive(108)) {
                return 0;
            }

            return Characters.Sein.Inventory.GetRandomizerItem(33);
        } catch (Exception) {
            return 0;
        }
    }

    public static int Jumpgrades() {
        try {
            if (RandomizerBonusSkill.IsActive(108)) {
                return 0;
            }

            return Characters.Sein.Inventory.GetRandomizerItem(37);
        } catch (Exception) {
            return 0;
        }
    }

    public static float Jumpscale => 1f + .25f * Jumpgrades();

    public static float DoubleJumpscale => 1f + .10f * Jumpgrades();

    public static float Veloscale => 1f + .20f * Velocity();

    public static bool GravitySuit() {
        return Characters.Sein.Inventory.GetRandomizerItem(36) > 0;
    }

    public static bool Swimming() {
        return Characters.Sein.Controller.IsSwimming && !GravitySuit();
    }

    public static void SpentAP(int numSpent) {
        Characters.Sein.Inventory.IncRandomizerItem(80, numSpent);
    }

    public static int ResetAP() {
        var refund = Characters.Sein.Inventory.GetRandomizerItem(80);
        Characters.Sein.Inventory.SetRandomizerItem(80, 0);
        BingoController.OnResetAP();
        return refund;
    }

    public static void ListBonuses() {
        var bonuses = new List<string>();
        foreach (var kv in BonusNames) {
            var amnt = Characters.Sein.Inventory.GetRandomizerItem(kv.Key);
            if (amnt == 0) {
                continue;
            }

            if (amnt == 1) {
                bonuses.Add(kv.Value);
            } else {
                bonuses.Add($"{kv.Value} ({amnt})");
            }
        }

        if (bonuses.Count > 0) {
            var msg = $"ALIGNRIGHTANCHORTOPPARAMS_12_14_1_{string.Join("\n", bonuses.ToArray())}";
            Randomizer.printInfo(msg);
        } else {
            Randomizer.printInfo("No bonus passives");
        }
    }

    // Each Enhanced's line, said once it and its skill are both held; the name comes from RandomizerItems.
    private static readonly Dictionary<int, string> EnhancedLines = new Dictionary<int, string> {
        { 410, "Sein's voice has been restored!" },
        { 411, "Now comes with bonus Climb! ...yeah, sorry, that's it for this one." },
        { 412, "Powerful enough to capture nearby projectiles in its gravity!" },
        { 413, "Look, we were running out of ideas, so just...have infinite jumps, I guess." },
        { 414, "Much more balanced now that it doesn't require a target." },
        { 415, "Why should we be limited to only stomping downwards?" },
        { 416, "You are the wind beneath your wings. Er...feather." },
        { 417, "Now comes with protective gear for hazardous surfaces!" },
        { 418, "Your very aura is now enough to protect from enemies. Or kill them." },
        { 419, "Be freed from the limitations of the horizontal axis!" },
        { 420, "I guess it can break floors and walls now? For some reason?" },
        { 422, "It isn't just clean - it's been cleaned out!" },
    };

    // SK id -> its Enhanced, then each Enhanced -> the ability it needs. Clean Water (422) is an
    // event and goes through the *Water methods instead.
    private static readonly Dictionary<int, int> EnhancedForSkill = new Dictionary<int, int> {
        { 0, 414 }, { 2, 412 }, { 3, 411 }, { 4, 415 }, { 5, 413 },
        { 8, 418 }, { 12, 417 }, { 14, 416 }, { 15, 410 }, { 50, 419 }, { 51, 420 },
    };

    private static readonly Dictionary<int, AbilityType> EnhancedNeeds = new Dictionary<int, AbilityType> {
        { 410, AbilityType.SpiritFlame }, { 411, AbilityType.WallJump }, { 412, AbilityType.ChargeFlame },
        { 413, AbilityType.DoubleJump }, { 414, AbilityType.Bash }, { 415, AbilityType.Stomp },
        { 416, AbilityType.Glide }, { 417, AbilityType.Climb }, { 418, AbilityType.ChargeJump },
        { 419, AbilityType.Dash }, { 420, AbilityType.Grenade },
    };

    // Its line once the skill it upgrades is in hand, else just its name; a grant with no
    // location behind it (spawn is 2, none is -1) says nothing, the skill's pickup speaks for both.
    public static void AnnounceEnhanced(int id, int coords) {
        if (!Waiting(id)) {
            Announce(id);
        } else if (coords != 2 && coords != -1) {
            RandomizerSwitch.PickupMessage(RandomizerItems.Name("RB", id.ToString()));
        }
    }

    // true while the thing this Enhanced upgrades is still missing
    private static bool Waiting(int id) {
        AbilityType needs;
        if (EnhancedNeeds.TryGetValue(id, out needs)) {
            return !Characters.Sein.PlayerAbilities.HasAbility(needs);
        }

        return id == 422 && !Sein.World.Events.WaterPurified;
    }

    // True when this skill's pickup will say its Enhanced line in place of the plain one.
    // Never for Spirit Flame (15): Sein's own dialogue introduces her.
    public static bool HoldsEnhancedFor(int skill) {
        int id;
        return skill != 15 && EnhancedForSkill.TryGetValue(skill, out id)
            && Randomizer.Inventory.GetRandomizerItem(id) > 0;
    }

    public static bool HoldsEnhancedWater() {
        return Randomizer.Inventory.GetRandomizerItem(422) > 0;
    }

    // On finding the skill, if its Enhanced came first; a shuffled Spirit Flame in Enhanced Mode always.
    public static void AnnounceEnhancedSkill(int skill) {
        if (HoldsEnhancedFor(skill) || (skill == 15 && Randomizer.EnhancedMode)) {
            Announce(EnhancedForSkill[skill]);
        }
    }

    public static void AnnounceEnhancedWater() {
        if (HoldsEnhancedWater()) {
            Announce(422);
        }
    }

    private static void Announce(int id) {
        string line;
        if (EnhancedLines.TryGetValue(id, out line)) {
            RandomizerSwitch.PickupMessage(
                RandomizerText.RainbowifyByChar(RandomizerItems.Name("RB", id.ToString())) + "\n" + line, 300);
        }
    }

    public static bool EnhancedSpiritFlame => Randomizer.Inventory.GetRandomizerItem(410) > 0;

    public static bool EnhancedWallJump => Randomizer.Inventory.GetRandomizerItem(411) > 0 && !RandomizerBonusSkill.IsActive(115);

    public static bool EnhancedChargeFlame => Randomizer.Inventory.GetRandomizerItem(412) > 0 && !RandomizerBonusSkill.IsActive(115);

    public static bool EnhancedDoubleJump => Randomizer.Inventory.GetRandomizerItem(413) > 0 && !RandomizerBonusSkill.IsActive(115);

    public static bool EnhancedBash => Randomizer.Inventory.GetRandomizerItem(414) > 0 && !RandomizerBonusSkill.IsActive(115);

    public static bool EnhancedStomp => Randomizer.Inventory.GetRandomizerItem(415) > 0 && !RandomizerBonusSkill.IsActive(115);

    public static bool EnhancedGlide => Randomizer.Inventory.GetRandomizerItem(416) > 0 && !RandomizerBonusSkill.IsActive(115);

    public static bool EnhancedClimb => Randomizer.Inventory.GetRandomizerItem(417) > 0 && !RandomizerBonusSkill.IsActive(115);

    public static bool EnhancedChargeJump => Randomizer.Inventory.GetRandomizerItem(418) > 0 && !RandomizerBonusSkill.IsActive(115);

    public static bool EnhancedDash => Randomizer.Inventory.GetRandomizerItem(419) > 0 && !RandomizerBonusSkill.IsActive(115);

    public static bool EnhancedGrenade => Randomizer.Inventory.GetRandomizerItem(420) > 0 && !RandomizerBonusSkill.IsActive(115);

    // the one Enhanced that acts without its base, so it waits for Clean Water itself
    public static bool EnhancedCleanWater => Randomizer.Inventory.GetRandomizerItem(422) > 0 && Sein.World.Events.WaterPurified && !RandomizerBonusSkill.IsActive(115);

    private static Dictionary<int, String> BonusNames = new Dictionary<int, String> {
        { 6, "Attack Upgrade" },
        { 13, "Health Regeneration" },
        { 15, "Energy Regeneration" },
        { 12, "Extra Double Jump" },
        { 33, "Skill Velocity Upgrade" },
        { 37, "Jump Upgrade" },
        { 31, "Health Leech" },
        { 32, "Energy Leech" },
        { 36, "Underwater Skill Usage" },
        { 10, "Extra Air Dash" },
        { 11, "Charge Dash Efficiency" },
        { 9, "Spirit Light Efficiency" },
    };

    public static int WarmthFrags() {
        return Characters.Sein.Inventory.GetRandomizerItem(28);
    }

    public static bool AltRDisabled() {
        return Characters.Sein.Inventory.GetRandomizerItem(34) == 1;
    }

    public static bool DoubleAirDashUsed;

    private static Ability[] abilities = {
        new Ability("Quick Flame", p => p.QuickFlame),
        new Ability("Spark Flame", p => p.SparkFlame),
        new Ability("Charge Flame Burn", p => p.ChargeFlameBurn),
        new Ability("Split Flame", p => p.SplitFlameUpgrade),
        new Ability("Ultra Light Burst", p => p.GrenadeUpgrade),
        new Ability("Cinder Flame", p => p.CinderFlame),
        new Ability("Ultra Stomp", p => p.StompUpgrade),
        new Ability("Rapid Flame", p => p.RapidFire),
        new Ability("Charge Flame Blast", p => p.ChargeFlameBlast),
        new Ability("Ultra Split Flame", p => p.UltraSplitFlame),
        new Ability("Spirit Magnet", p => p.Magnet),
        new Ability("Drop Efficiency", p => p.MapMarkers),
        new Ability("Health Efficiency", p => p.HealthEfficiency),
        new Ability("Ultra Spirit Magnet", p => p.UltraMagnet),
        new Ability("Energy Efficiency", p => p.EnergyEfficiency),
        new Ability("Spirit Efficiency", p => p.AbilityMarkers),
        new Ability("Spirit Potency", p => p.SoulEfficiency),
        new Ability("Health Regen (Ability)", p => p.HealthMarkers),
        new Ability("Energy Regen (Ability)", p => p.EnergyMarkers),
        new Ability("Sense", p => p.Sense),
        new Ability("Rekindle", p => p.Rekindle),
        new Ability("Regroup", p => p.Regroup),
        new Ability("Charge Flame Efficiency", p => p.ChargeFlameEfficiency),
        new Ability("Air Dash", p => p.AirDash),
        new Ability("Ultra Soul Link", p => p.UltraSoulFlame),
        new Ability("Charge Dash", p => p.ChargeDash),
        new Ability("Water Breath", p => p.WaterBreath),
        new Ability("Soul Link Efficiency", p => p.SoulFlameEfficiency),
        new Ability("Triple Jump", p => p.DoubleJumpUpgrade),
        new Ability("Ultra Defense", p => p.UltraDefense)
    };

    public static float HealthRegenAmount = 4f;

    public static float HealthRegenTimeSeconds = 60f;

    public static float EnergyRegenAmount = 1f;

    public static float EnergyRegenTimeSeconds = 60f;

    public static bool SuppressEnhancedSpiritFlame = false;

    private class Ability {
        public Ability(string name, Func<PlayerAbilities, CharacterAbility> selector) {
            this.name = name;
            this.selector = selector;
        }

        public void Found() {
            if (!Characters.Sein) {
                return;
            }

            RandomizerSwitch.PickupMessage("$" + name + "$", 240);
            selector(Characters.Sein.PlayerAbilities).HasAbility = true;
        }

        public void Lost() {
            if (!Characters.Sein) {
                return;
            }

            RandomizerSwitch.PickupMessage("@" + name + " Lost!!@", 240);
            selector(Characters.Sein.PlayerAbilities).HasAbility = false;
        }

        public bool Has() => Characters.Sein && selector(Characters.Sein.PlayerAbilities).HasAbility;
        private string name;
        private Func<PlayerAbilities, CharacterAbility> selector;
    }
}
