using System;
using System.Collections.Generic;
using Core;

public static class RandomizerCreditsManager {
    public static void Initialize() {
        CreditsDone = false;
        Credits = new List<KeyValuePair<string, int>>();
        Credits.Add(new KeyValuePair<string, int>(
            @"ANCHORTOPPARAMS_20_9_2_Ori DE Randomizer (" + Randomizer.VERSION + @")
Developed by:
Torin  *Eiko*  @Vulajin@
$d265f27$  #Kirefel#  <style color=4E79FE>:AsmPrgmC3</>" + (BingoController.Active ? "\n\nBingo by *Eiko*" : ""), 14));

        Credits.Add(new KeyValuePair<string, int>(
            @"ANCHORTOPPARAMS_20_7_2_Major contributions by:
DevilSquirrel
Xemsys
jeflefou
Melody


Community Contributions by:
GreeZ  Hydra  Jitaenow
Kiara_TV  LusTher  Skulblaka
Smashy  Terra  2Kil", 16));
        Credits.Add(
            new KeyValuePair<string, int>(
            @"ANCHORTOPPARAMS_20_12_2_Additional community contributions by:
Athos213  AvengedRuler  Cereberon  Cleanfel  CosmicAngel
CovertMuffin   DireKrow   Eph   Grimelios   iRobin
JHobz   jmal116   lifdoff   madinsane   Mattermonkey
Nari   RainbowPoogle   Roryrai   SeaAverage   Specht98
spinesheath   UncleRonny   Wingheart   xaviershay", 16));

        Credits.Add(new KeyValuePair<string, int>(
            @"ANCHORTOPPARAMS_20_10_2_Ori DE Randomizer inspired by:
Chicken_Supreme's Ori 'remix'
A Link to the Past Randomizer", 10));

        Credits.Add(new KeyValuePair<string, int>(
            @"ALIGNLEFTANCHORTOPPARAMS_24_12_2_        Ori Randomizer Tournament Champions

		2017
Singles:	Covert_Muffin
Doubles:	That Is Faster (Torin and IMRaziel)

		2018
Singles:	Torin
Doubles:	That Is Still Faster (Torin and IMRaziel)

		2021
Winner:	Cleanfel
Runner-ups: Tritonite, Xemsys, Dedew

		2023
Winners:	Team StoryTime (Dedew and Covert_Muffin)
2nd Place:	Bizarre Adventurers (lifdoff and Sirius)
3rd Place:	Ku's Bird Bath (Cleanfel and J Halcyon)
", 18));

        // i wish things could have been different. you deserved better.
        Credits.Add(new KeyValuePair<string, int>("In memory of Mari L.", 3));

        // Credits.Add(new KeyValuePair<string, int>("In memory of Grandma Irine", 5));

        try {
            // a goal mode's extra page shortens every page rather than lengthening the roll
            var pages = RandomizerStatsManager.PageCount;
            var each = pages > 3 ? 35 : 45;
            for (var page = 0; page < pages; page++) {
                Credits.Add(new KeyValuePair<string, int>(
                    RandomizerStatsManager.GetStatsPage(page), each));
            }
            Credits.Add(new KeyValuePair<string, int>(
                "ANCHORTOPPARAMS_20_12_2_Thanks for playing!\n" +
                $"Website: {RandomizerSettings.DevSettings.BuiltinHost.Value}\n" +
                "Join the Ori community: orirando.com/discord",
                pages > 3 ? 45 : 50));
        } catch (Exception e) {
            Randomizer.LogError("Init credits: " + e.Message);
        }

        NextCreditCountdown = 0;
    }

    public static void Tick() {
        var scene = Scenes.Manager.CurrentScene;
        if (scene == null) {
            return;
        }

        if (scene.Scene != "creditsScreen") {
            End();
            return;
        }

        // a pause freezes the page on screen, so it freezes the countdown too
        if (Game.UI.MainMenuVisible) {
            return;
        }

        NextCreditCountdown--;
        if (NextCreditCountdown <= 0) {
            if (Credits.Count == 0) {
                End();
                return;
            }

            var nextCredits = Credits[0];
            Credits.RemoveAt(0);
            NextCreditCountdown = nextCredits.Value;
            Randomizer.showCredits(nextCredits.Key, nextCredits.Value);
        }
    }

    public static void End() {
        Randomizer.CreditsActive = false;
        if (!CreditsDone) {
            CreditsDone = true;
            Credits.Clear();
        }
    }

    public static int NextCreditCountdown;
    public static bool CreditsDone;
    public static List<KeyValuePair<string, int>> Credits = new List<KeyValuePair<string, int>>();
}
