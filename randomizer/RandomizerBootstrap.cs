using System;
using System.Collections.Generic;
using Core;
using Game;
using UnityEngine;
using Object = UnityEngine.Object;

public class RandomizerBootstrap {
    public static void Initialize() {
        Events.Scheduler.OnSceneLoaded.Add(BootstrapSceneLoaded);
        Events.Scheduler.OnSceneRootEnabledAfterSerialize.Add(BootstrapSceneAfterSerialize);
        Events.Scheduler.OnGameStartLate.Add(PreloadScenes);
        // on enable, not load: the scene manager registers roots it then drops unseen
        Events.Scheduler.OnSceneRootPreEnabled.Add(RandomizerDirtyWater.OnScene);
    }

    public static void FixedUpdate() {
        Forget(s_bootstrappedScenesAfterSerialize);
    }

    // a scene that left memory is patched again when it loads
    private static void Forget(List<string> bootstrapped) {
        for (var i = 0; i < bootstrapped.Count;) {
            if (Scenes.Manager.GetSceneManagerScene(bootstrapped[i]) != null) {
                i++;
            } else {
                bootstrapped.RemoveAt(i);
            }
        }
    }

    private static void PreloadScenes() {
        foreach (var scene in Scenes.Manager.AllScenes) {
            if (scene.Scene == "sunkenGladesIntroSplitB") {
                // Load glades scene to steal TA animation
                Scenes.Manager.AdditivelyLoadScene(scene, true);
            }
        }
    }

    private static void BootstrapSceneLoaded(SceneRoot sceneRoot) {
        if (s_bootstrapLoaded.ContainsKey(sceneRoot.name)) {
            s_bootstrapLoaded[sceneRoot.name].Invoke(sceneRoot);
        }

        if (RandomizerEnhancedMode.TextBootstrapScenes.ContainsKey(sceneRoot.name) && (Randomizer.EnhancedMode || Randomizer.EnhancedSeinInSeed)) {
            RandomizerEnhancedMode.TextBootstrapScenes[sceneRoot.name].Invoke(sceneRoot);
        }

        if (RandomizerEnhancedMode.WaterBootstrapScenes.ContainsKey(sceneRoot.name)) {
            RandomizerEnhancedMode.BootstrapSceneWater(sceneRoot);
        }

        if (sceneRoot.name == Randomizer.SpawnScene) {
            BootstrapRandomSpawnTeleportLocation(sceneRoot);
        }

        if (RandomizerBootstrapEscapes.BootstrapScenes.ContainsKey(sceneRoot.name)) {
            RandomizerBootstrapEscapes.BootstrapScenes[sceneRoot.name].Invoke(sceneRoot);
        }

    }

    private static void BootstrapSceneAfterSerialize(SceneRoot sceneRoot) {
        var again = s_bootstrappedScenesAfterSerialize.Contains(sceneRoot.name);
        if (again && !s_afterSerializeOnEveryEnable.Contains(sceneRoot.name)) {
            return;
        }

        if (s_bootstrapAfterSerialize.ContainsKey(sceneRoot.name)) {
            if (!again) {
                s_bootstrappedScenesAfterSerialize.Add(sceneRoot.name);
            }

            s_bootstrapAfterSerialize[sceneRoot.name].Invoke(sceneRoot);
            // We also need to process these functions after serialisation not caused by
            // scene loading, e.g. after death. So connect those hooks.
            sceneRoot.SaveSceneManager.sceneRoot = sceneRoot;
            sceneRoot.SaveSceneManager.bootstrapHook = s_bootstrapAfterSerialize[sceneRoot.name];
        }
    }

    private static void TwiddleGuidAndSave(SceneRoot sceneRoot, GuidOwner owner) {
        // this is a horrendous hack but it works well enough to place new, serializable objects without maintaining a giant GUID store
        // MoonGuid is a v4 UUID, which is a 16-byte identifier with two special bit sequences:
        //		* in the 16-bit identifier spanning bytes 6-7, the four most significant bits must be 0100 (4), indicating a v4 UUID
        //		* in byte 8, the two most significant bits must be 10, a special sequence indicating UUID "variant 2"
        // we can ensure "unique" "UUIDs" by just abusing the four version bits, incrementing the "version" by 1 for each clone
        // this results in an invalid UUID but fortunately this literally only matters for differentiating saved object data
        var originalGuid = owner.MoonGuid;
        owner.MoonGuid = new MoonGuid(originalGuid.A, originalGuid.B + 268435456, originalGuid.C, originalGuid.D);

        if (owner is SaveSerialize) {
            (owner as SaveSerialize).RegisterToSaveSceneManager(sceneRoot.SaveSceneManager);
        }
    }

    private static void SetGuidAndSave(SceneRoot sceneRoot, GuidOwner owner, MoonGuid guid) {
        owner.MoonGuid = guid;

        if (owner is SaveSerialize) {
            (owner as SaveSerialize).RegisterToSaveSceneManager(sceneRoot.SaveSceneManager);
        }
    }

    public static Transform CloneObject(SceneRoot sceneRoot, Transform obj, string name = null, bool sibling = true) {
        // temporarily fiddle with the original object's active status to prevent the clone from instantly awaking if it shouldn't
        var originalActive = obj.gameObject.activeSelf;
        if (!obj.gameObject.activeInHierarchy) {
            obj.gameObject.SetActive(false);
        }

        var clone = Object.Instantiate(obj);
        if (name != null) {
            clone.gameObject.name = name;
        }

        if (sibling) {
            clone.parent = obj.parent;
        }

        // reinstate active status after the clone is part of the hierarchy
        obj.gameObject.SetActive(originalActive);
        clone.gameObject.SetActive(originalActive);

        foreach (GuidOwner owner in clone.gameObject.FindComponentsInChildren<GuidOwner>()) {
            TwiddleGuidAndSave(sceneRoot, owner);
        }

        return clone;
    }

    private static void BootstrapTitleScreen(SceneRoot sceneRoot) {
        RandomizerTitleScreen.Bootstrap(sceneRoot.transform.FindChild("ui"));

        SaveSlotsItemsUI itemsUI = sceneRoot.transform.FindChild("ui").GetComponent<TitleScreenManager>().SaveSlotsScreen.ItemsUI;
        foreach (SaveSlotUI saveSlotUI in new Object[2] { itemsUI.SaveSlotUI, itemsUI.SaveSlotCompletedUI }) {
            saveSlotUI.EasyTextMessageProvider = RandomizerText.DifficultyOverrides.Easy.NameOverride;
            saveSlotUI.NormalTextMessageProvider = RandomizerText.DifficultyOverrides.Normal.NameOverride;
            saveSlotUI.HardTextMessageProvider = RandomizerText.DifficultyOverrides.Hard.NameOverride;
            saveSlotUI.OneLifeTestMessageProvider = RandomizerText.DifficultyOverrides.OneLife.NameOverride;
        }

        var difficultyManager = itemsUI.SaveSlotUI.DifficultyScreen.GetComponent<CleverMenuItemSelectionManager>();
        difficultyManager.MenuItems[0].GetComponentInChildren<MessageBox>(true).SetMessageProvider(RandomizerText.DifficultyOverrides.Easy.NameOverride);
        difficultyManager.MenuItems[0].GetComponentInChildren<CleverMenuItemTooltip>(true).Tooltip = RandomizerText.DifficultyOverrides.Easy.DescriptionOverride;
        difficultyManager.MenuItems[1].GetComponentInChildren<MessageBox>(true).SetMessageProvider(RandomizerText.DifficultyOverrides.Normal.NameOverride);
        difficultyManager.MenuItems[1].GetComponentInChildren<CleverMenuItemTooltip>(true).Tooltip = RandomizerText.DifficultyOverrides.Normal.DescriptionOverride;
        difficultyManager.MenuItems[2].GetComponentInChildren<MessageBox>(true).SetMessageProvider(RandomizerText.DifficultyOverrides.Hard.NameOverride);
        difficultyManager.MenuItems[2].GetComponentInChildren<CleverMenuItemTooltip>(true).Tooltip = RandomizerText.DifficultyOverrides.Hard.DescriptionOverride;
        difficultyManager.MenuItems[3].GetComponentInChildren<MessageBox>(true).SetMessageProvider(RandomizerText.DifficultyOverrides.OneLife.NameOverride);
        difficultyManager.MenuItems[3].GetComponentInChildren<CleverMenuItemTooltip>(true).Tooltip = RandomizerText.DifficultyOverrides.OneLife.DescriptionOverride;
        difficultyManager.Index = 0;

        switch (RandomizerSettings.Game.DefaultDifficulty.Value) {
            case RandomizerSettings.Difficulty.Relaxing:
                difficultyManager.Index = 0;
                break;
            case RandomizerSettings.Difficulty.Challenging:
                difficultyManager.Index = 1;
                break;
            case RandomizerSettings.Difficulty.Punishing:
                difficultyManager.Index = 2;
                break;
            case RandomizerSettings.Difficulty.OneLife:
                difficultyManager.Index = 3;
                break;
            default:
                Randomizer.log($"unknown default difficulty {RandomizerSettings.Game.DefaultDifficulty.Value}");
                difficultyManager.Index = 0;
                break;
        }
    }

    private static void BootstrapBlackrootLanternRoom(SceneRoot sceneRoot) {
        var darkPlatforms = sceneRoot.transform.FindChild("*lightDarkPlatforms/darkPlatforms");
        var physicsManager = darkPlatforms.FindChild("physicsManager");

        // add difficulty condition to the platform container; use this to toggle all the platforms
        var condition = darkPlatforms.gameObject.AddComponent<DifficultyCondition>();
        condition.Easy = true;
        condition.Normal = false;
        condition.Hard = false;
        condition.OneLife = false;

        // make a clone of the physics system and set it as a sibling of the original
        var alternateManager = CloneObject(sceneRoot, physicsManager, "physicsManagerRelaxed");

        // activate the clone if the condition is met, else activate the original
        var activation = darkPlatforms.gameObject.AddComponent<ActivationBasedOnCondition>();
        activation.Condition = condition;
        activation.TargetTrue = alternateManager.gameObject;
        activation.TargetFalse = physicsManager.gameObject;

        // force the scene to re-validate since we've added things
        sceneRoot.OnValidate();

        // modify platforms in the clone
        foreach (Transform child in alternateManager) {
            if (child.position.x < 125f) {
                child.rotation *= Quaternion.Euler(0f, 0f, 60f);

                // "unrotate" the swaying movement of the platforms back to Y-axis alignment
                var componentInChildren = child.GetComponentInChildren<SinMovement>();
                var affectorY = componentInChildren.Affectors[0];

                var rotatedRange = MoonMath.Angle.Unrotate(new Vector2(0f, affectorY.Range / 2f), 60f);
                var rotatedRangeRandom = MoonMath.Angle.Unrotate(new Vector2(0f, affectorY.Range / 2f), 60f);

                affectorY.Range = rotatedRange.y;
                affectorY.RangeRandom = rotatedRangeRandom.y;

                var affectorX = new SinMovement.Affect();
                affectorX.Type = SinMovement.Affect.AffectType.X;
                affectorX.Offset = affectorY.Offset;
                affectorX.OffsetRandom = affectorY.OffsetRandom;
                affectorX.Period = affectorY.Period;
                affectorX.PeriodRandom = affectorY.PeriodRandom;
                affectorX.Range = rotatedRange.x;
                affectorX.RangeRandom = rotatedRangeRandom.x;
                componentInChildren.Affectors.Add(affectorX);
            } else if (child.position.x < 135f) {
                child.GetComponentInChildren<SinMovement>().Affectors[0].Range /= 2f;
            } else {
                child.position -= new Vector3(0f, 0.2f, 0f);
                child.GetComponentInChildren<SinMovement>().Affectors[0].Range /= 2f;
            }
        }
    }

    private static void BootstrapBlackrootBoulderArea(SceneRoot sceneRoot) {
        foreach (Transform child in sceneRoot.transform.FindChild("*gateSetup")) {
            if (child.name == "lever") {
                var leverSystem = child.GetComponent<ActionLeverSystem>();
                leverSystem.LeverLeftAction = null;
                leverSystem.LeverMiddleAction = null;
                leverSystem.LeverRightAction = null;

                // the lever above the gate; the other one is to its right
                var above = leverSystem.Lever.MoonGuid == new MoonGuid(1108763030, 1147829718, 119937957, 492548545);
                var message = ScriptableObject.CreateInstance<RandomizerMessageProvider>();
                message.SetMessage("Pulling this lever doesn't do anything!\n(The door " + (above ? "below" : "to the left") + " is already open)");
                leverSystem.Lever.gameObject.AddComponent<RandomizerLeverHint>().Message = message;
            } else if (child.name == "gate") {
                var doorAnimator = child.GetComponent<LegacyTranslateAnimator>();
                doorAnimator.TimeOffset = doorAnimator.TimeOfLastCurvePoint;
            }
        }
    }

    private static void BootstrapSpiritTree(SceneRoot sceneRoot) {
        // Unlike most other pickups, which are permanent placeholders that spawn an object with a DestroyOnRestoreCheckpoint component,
        // this one is *just* an object with a DestroyOnRestoreCheckpoint component. Disable that to prevent its untimely demise.
        sceneRoot.transform.FindChild("mediumExpOrb").GetComponent<DestroyOnRestoreCheckpoint>().enabled = false;
        // This checks if it is a grove tp spawn. TODO replace this with something tidier later.
        if (Randomizer.SpawnWith.Contains("-159,-114,force")) {
            var transform = sceneRoot.transform.FindChild("*spiritTreeStorySetup");
            var sequence = transform.FindChild("container/actionSequences/01. reachSpiritTreeActionSequence").GetComponent<ActionSequence>();
            sequence.Actions.Clear();
            var sequence2 = transform.FindChild("container/actionSequences/04. returnCameraToPlayerActionSequence").GetComponent<ActionSequence>();
            var action = sequence2.Actions[12];
            sequence.Actions.Add(action);
            var action2 = sceneRoot.transform.FindChild("*spiritTreeStorySetup/container/actionSequences/04. returnCameraToPlayerActionSequence/10. Deactivate *seinAbilityRestrictZones").GetComponent<ActionMethod>();
            sequence.Actions.Add(action2);
        }
    }

    private static void BootstrapValleyEntry(SceneRoot sceneRoot) {
        // Apply open world patches
        if (Randomizer.Inventory.GetRandomizerItem(800) > 0) {
            // Disconnect the stomp post from the door; force it to be already stomped and deactivate the highlight
            var stompPost = sceneRoot.transform.FindChild("*simpleStompPostPuzzle/simpleStompPost").GetComponent<StompPost>();
            stompPost.AllTheWayInAction = null;
            stompPost.ForceActivate();
            stompPost.transform.FindChild("sunkenGladesStompTreeHighlight").gameObject.active = false;

            // Force the door open
            var doorAnimator = sceneRoot.transform.FindChild("*simpleStompPostPuzzle/sunkenGladesStompTree").GetComponent<LegacyTranslateAnimator>();
            doorAnimator.TimeOffset = doorAnimator.TimeOfLastCurvePoint;
        }
    }

    private static void BootstrapValleyThreeBirdArea(SceneRoot sceneRoot) {
        // Apply open world patches
        if (Randomizer.Inventory.GetRandomizerItem(800) > 0) {
            var leverSetup = sceneRoot.transform.FindChild("*leverSetup");

            // Just disconnect the lever from the door; leave the lever itself interact for Ori to play with if they want
            var leverSystem = leverSetup.GetComponentInChildren<ActionLeverSystem>();
            leverSystem.LeverLeftAction = null;
            leverSystem.LeverRightAction = null;

            // Force the door open
            var doorAnimator = leverSetup.FindChild("platformBranchSetup/sunkenGladesStompTree").GetComponent<LegacyTranslateAnimator>();
            doorAnimator.TimeOffset = doorAnimator.TimeOfLastCurvePoint;
        }
    }

    private static void BootstrapThornfeltSwampMain(SceneRoot sceneRoot) {
        // force the music to start up, dang it
        var musicSequence = sceneRoot.transform.FindChild("musicZones/musicActivation").GetComponent<ActionSequence>();
        var runAction = musicSequence.gameObject.AddComponent<OnSceneStartRunAction>();
        runAction.ActionToRun = musicSequence;
        runAction.TriggerOnce = true;
        SetGuidAndSave(sceneRoot, runAction, new MoonGuid(560691571, 1097907217, -1524861543, 276788056));

        // patch the post-Ginso cutscene to fix softlock when Sein's dialogue is auto-skipped
        var seinAnimationSequence = sceneRoot.transform.FindChild("*objectiveSetup/objectiveSetupTrigger/seinSpriteAction").GetComponent<ActionSequence>();
        var waitAction = seinAnimationSequence.Actions[1] as WaitAction;
        waitAction.Duration = 5.0f;
    }

    private static void BootstrapMoonGrottoBridge(SceneRoot sceneRoot) {
        // add an ActionSequenceSerializer to the bridge so that the sequence continues and activates the final colliders even after glitching it,
        // but delay that activation so the skip acts more like the vanilla skip.
        var bridgeSequenceGameObject = sceneRoot.transform.FindChild("*gumoBridgeSetup/group/action").gameObject;
        var serializer = bridgeSequenceGameObject.AddComponent<ActionSequenceSerializer>();
        var bridgeSequence = sceneRoot.transform.FindChild("*gumoBridgeSetup/group/action").GetComponent<ActionSequence>();
        var waitAction = bridgeSequence.gameObject.AddComponent<WaitAction>();
        waitAction.Duration = 10f;
        bridgeSequence.Actions.Insert(16, waitAction);
        SetGuidAndSave(sceneRoot, waitAction, new MoonGuid(705566895, 1206307123, -626862952, 223115723));
        serializer.OnValidate();
        SetGuidAndSave(sceneRoot, serializer, new MoonGuid(1360931587, 1176121670, -1051255642, 855352030));
    }

    private static void BootstrapMountHoruHub(SceneRoot sceneRoot) {
        // add randomized pickup actions for each end of room cutscene
        var lavaDrainParent = sceneRoot.transform.FindChild("*doorSetups/lavaDrainSetups");

        // door1LavaDrain - (L3) mountHoruBreakyPathTop
        var doorSequence = lavaDrainParent.FindChild("*door1LavaDrains/*door1LavaDrain").GetComponent<ActionSequence>();
        var pickupAction = RandomizerLocationManager.AddPickupAction(doorSequence.gameObject, "HoruL3");
        pickupAction.RegisterToSaveSceneManager(sceneRoot.SaveSceneManager);
        doorSequence.Actions.Insert(3, pickupAction);
        ActionSequence.Rename(doorSequence.Actions);

        // door2LavaDrain - (R1) mountHoruStomperSystemsR
        doorSequence = lavaDrainParent.FindChild("*door2LavaDrains/*door2LavaDrain").GetComponent<ActionSequence>();
        pickupAction = RandomizerLocationManager.AddPickupAction(doorSequence.gameObject, "HoruR1");
        pickupAction.RegisterToSaveSceneManager(sceneRoot.SaveSceneManager);
        doorSequence.Actions.Insert(3, pickupAction);
        ActionSequence.Rename(doorSequence.Actions);

        // door3LavaDrain - (R2) mountHoruProjectileCorridor
        doorSequence = lavaDrainParent.FindChild("*door3LavaDrains/*door3LavaDrain").GetComponent<ActionSequence>();
        pickupAction = RandomizerLocationManager.AddPickupAction(doorSequence.gameObject, "HoruR2");
        pickupAction.RegisterToSaveSceneManager(sceneRoot.SaveSceneManager);
        doorSequence.Actions.Insert(3, pickupAction);
        ActionSequence.Rename(doorSequence.Actions);

        // door5LavaDrain - (R3) mountHoruMovingPlatform
        doorSequence = lavaDrainParent.FindChild("*door5LavaDrains/*door5LavaDrain").GetComponent<ActionSequence>();
        pickupAction = RandomizerLocationManager.AddPickupAction(doorSequence.gameObject, "HoruR3");
        pickupAction.RegisterToSaveSceneManager(sceneRoot.SaveSceneManager);
        doorSequence.Actions.Insert(3, pickupAction);
        ActionSequence.Rename(doorSequence.Actions);

        // door7LavaDrain - (L2) mountHoruBigPushBlock
        doorSequence = lavaDrainParent.FindChild("*door7LavaDrains/*door7LavaDrain").GetComponent<ActionSequence>();
        pickupAction = RandomizerLocationManager.AddPickupAction(doorSequence.gameObject, "HoruL2");
        pickupAction.RegisterToSaveSceneManager(sceneRoot.SaveSceneManager);
        doorSequence.Actions.Insert(3, pickupAction);
        ActionSequence.Rename(doorSequence.Actions);

        // door8LavaDrain - (L1) mountHoruBlockableLasers
        doorSequence = lavaDrainParent.FindChild("*door8LavaDrains/*door8LavaDrain").GetComponent<ActionSequence>();
        pickupAction = RandomizerLocationManager.AddPickupAction(doorSequence.gameObject, "HoruL1");
        pickupAction.RegisterToSaveSceneManager(sceneRoot.SaveSceneManager);
        doorSequence.Actions.Insert(3, pickupAction);
        ActionSequence.Rename(doorSequence.Actions);

        // special cases for L4/R4
        var leftPickupAction = RandomizerLocationManager.AddPickupAction(lavaDrainParent.gameObject, "HoruL4", "giveLeftPickup");
        leftPickupAction.RegisterToSaveSceneManager(sceneRoot.SaveSceneManager);

        var rightPickupAction = RandomizerLocationManager.AddPickupAction(lavaDrainParent.gameObject, "HoruR4", "giveRightPickup");
        rightPickupAction.RegisterToSaveSceneManager(sceneRoot.SaveSceneManager);

        // door4LavaDrain - L4/R4, whichever comes first
        doorSequence = lavaDrainParent.FindChild("*door4LavaDrains/*door4LavaDrain").GetComponent<ActionSequence>();
        var obj = new GameObject("pickupAction");
        obj.transform.parent = doorSequence.transform;

        var conditionPickupAction = obj.AddComponent<RunActionCondition>();
        SetGuidAndSave(sceneRoot, conditionPickupAction, new MoonGuid(-1261986975, 1336041250, 1663544246, -817715174));
        conditionPickupAction.Action = leftPickupAction;
        conditionPickupAction.ElseAction = rightPickupAction;
        conditionPickupAction.Condition = (doorSequence.Actions[2] as RunActionCondition).Condition;

        doorSequence.Actions.Insert(3, conditionPickupAction);
        ActionSequence.Rename(doorSequence.Actions);

        // door6LavaDrain - L4/R4, whichever comes second
        doorSequence = lavaDrainParent.FindChild("*door6LavaDrains/*door6LavaDrain").GetComponent<ActionSequence>();
        obj = new GameObject("pickupAction");
        obj.transform.parent = doorSequence.transform;

        conditionPickupAction = obj.AddComponent<RunActionCondition>();
        SetGuidAndSave(sceneRoot, conditionPickupAction, new MoonGuid(-300318401, 1327879929, 1536957364, -1500614911));
        conditionPickupAction.Action = rightPickupAction;
        conditionPickupAction.ElseAction = leftPickupAction;
        conditionPickupAction.Condition = (doorSequence.Actions[2] as RunActionCondition).Condition;

        doorSequence.Actions.Insert(3, conditionPickupAction);
        ActionSequence.Rename(doorSequence.Actions);

        // Apply lava patches unless closed dungeons flag is set
        if (Randomizer.Inventory.GetRandomizerItem(801) == 0) {
            var deactivateObjects = new List<string> {
                "lavaStreamA",
                "lavaStreamB",
                "lavaStreamC",
                "lavaStreamD",
                "lavaStreamE",
                "lavaStreamF",
                "LavaFGElements",
                "uberLavaBottom"
            };

            foreach (var deactivate in deactivateObjects) {
                sceneRoot.transform.FindChild(deactivate).gameObject.active = false;
            }
        }
    }

    private static void BootstrapSunkenGladesKeystoneDoor(SceneRoot sceneRoot) {
        // Apply open world patches
        if (Randomizer.Inventory.GetRandomizerItem(800) > 0) {
            // Open the keystone door and remove the "hey look it's a keystone door" cutscene
            var doorComponent = sceneRoot.transform.FindChild("doorWithTwoSlots/door").GetComponent<DoorWithSlots>();
            doorComponent.NumberOfOrbsUsed = 2;
            doorComponent.CurrentState = DoorWithSlots.State.Opened;

            var animator = doorComponent.transform.FindChild("doorPieces/doorLeft").GetComponent<LegacyTranslateAnimator>();
            animator.TimeOffset = animator.TimeOfLastCurvePoint;
            animator.SampleFirstFrameOnStart = true;
            animator = doorComponent.transform.FindChild("doorPieces/doorRight").GetComponent<LegacyTranslateAnimator>();
            animator.TimeOffset = animator.TimeOfLastCurvePoint;
            animator.SampleFirstFrameOnStart = true;

            var trigger = sceneRoot.transform.FindChild("*allEnemiesKilled/activated/*objectiveSetup/objectiveSetupTrigger").GetComponent<PlayerCollisionStayTrigger>();
            trigger.Active = false;
        }
    }

    private static void BootstrapSunkenGladesSpiritWell(SceneRoot sceneRoot) {
        // forcibly deactivate the collision trigger for the spirit well intro cutscene
        sceneRoot.transform.FindChild("*activatedBySpiritFlame/activated/*spiritWellHintSetup/objectiveSetupTrigger").GetComponent<PlayerCollisionTrigger>().Active = false;

        if (!TeleporterController.TeleportAnywhereEffect) {
            var teleporterEffect = Object.Instantiate(sceneRoot.transform.Find("savePedestal/teleporterEffect").GetComponent<TimelineSequence>());
            teleporterEffect.name = "teleportAnywhereEffect";
            var effectTf = teleporterEffect.transform;
            effectTf.Find("midFadeIn").localPosition -= new Vector3(0f, 2.1885f, 0f);
            effectTf.Find("midFadeIn/midTimeline").localScale *= 0.7f;
            DestroyChild(effectTf, "teleportStartEffect");
            DestroyChild(effectTf, "midFadeIn/midTimeline/teleportLoopEffect/sharedCircleGlowA", true);
            DestroyChild(effectTf, "midFadeIn/midTimeline/teleportLoopEffect/sharedCircleGlowA");
            DestroyChild(effectTf, "midFadeIn/midTimeline/teleportLoopEffect/sharedTeleporterBeamB", true);
            DestroyChild(effectTf, "midFadeIn/midTimeline/teleportLoopEffect/sharedTeleporterBeamB");
            DestroyChild(effectTf, "midFadeIn/midTimeline/teleportLoopEffect/sharedTeleporterWaveBs");

            // copy materials as the originals get unloaded with the scene
            var materialCopies = new Dictionary<Material, Material>();
            foreach (var renderer in teleporterEffect.GetComponentsInChildren<Renderer>()) {
                var mats = renderer.sharedMaterials;
                for (var i = 0; i < mats.Length; i++) {
                    var mat = mats[i];
                    if (!materialCopies.TryGetValue(mat, out var matCopy)) {
                        matCopy = materialCopies[mat] = Object.Instantiate(mat);
                    }

                    mats[i] = matCopy;
                }

                renderer.sharedMaterials = mats;
            }

            TeleporterController.TeleportAnywhereEffect = teleporterEffect;
        }
    }

    private static void DestroyChild(Transform tf, string childName, bool immediate = false) {
        var childTf = tf.Find(childName);
        if (childTf) {
            if (immediate) {
                Object.DestroyImmediate(childTf.gameObject);
            } else {
                Object.Destroy(childTf.gameObject);
            }
        }
    }

    private static void BootstrapMountHoruLaserPuzzle(SceneRoot sceneRoot) {
        var obj = new GameObject("deactivateSequence");
        obj.transform.parent = sceneRoot.transform.FindChild("laserPuzzle");

        var sequence = obj.AddComponent<ActionSequence>();
        SetGuidAndSave(sceneRoot, sequence, new MoonGuid(-217873041, 1228699831, -192933462, 1616173080));

        var trigger = obj.AddComponent<TriggerByString>();
        trigger.Data = new TriggerByString.StringTriggerData { String = "horuLaserPuzzleSolved", TriggerEvent = TriggerByString.TriggerEvent.Always };
        trigger.TriggerOnce = true;
        trigger.ActionToRun = sequence;
        SetGuidAndSave(sceneRoot, trigger, new MoonGuid(-1643625622, 1244944140, -1378018126, -449882576));

        foreach (Transform child in sceneRoot.transform.FindChild("laserPuzzle/enemyStoppers")) {
            if (child.name == "blockableLaser") {
                var newAction = new GameObject("action");
                newAction.transform.parent = obj.transform;

                var activate = newAction.AddComponent<ActivateAction>();
                activate.Activate = false;
                activate.Target = child.gameObject;
                sequence.Actions.Add(activate);

                if (child.position.x < 265f) {
                    SetGuidAndSave(sceneRoot, activate, new MoonGuid(296308939, 1211527480, -1445804128, 1888526783));
                } else {
                    SetGuidAndSave(sceneRoot, activate, new MoonGuid(83562839, 1305673046, 1379750071, 220123169));
                }
            }
        }

        ActionSequence.Rename(sequence.Actions);
    }

    private static void BootstrapSunkenGladesRunaway(SceneRoot sceneRoot) {
        // This is the start of random spawn. This removes a bunch, but a bunch is recreated at the random spawn scene.
        if (Randomizer.SpawnScene == null) {
            return;
        }
        var actionSequence = sceneRoot.transform.FindChild("*objectiveSetup/objectiveSetupTrigger/objectiveSetupAction").GetComponent<ActionSequence>();
        List<ActionMethod> original_list = new List<ActionMethod>(actionSequence.Actions);
        // Remove everything after "09. Wait 4 seconds".
        actionSequence.Actions.RemoveRange(9, 8);
        // Make it load our desired target scene immediately.
        var loadAction = actionSequence.gameObject.AddComponent<RandomizerLoadSceneAtPositionAction>();
        loadAction.MoonGuid = new MoonGuid(312294723, 1208247507, -1126220927, 892221029);
        loadAction.Position = Randomizer.SpawnPosition;
        actionSequence.Actions.Insert(0, loadAction);
        // Make it swap scene faster. 4s to 1s, other 3s added to other scene.
        var waitAction = (WaitAction)actionSequence.Actions[9];
        waitAction.Duration = 1f;
        // Hide letterboxes
        actionSequence.Actions.Add(original_list[11]);
        // Set the trigger for our new spawn location.
        var stringTrigger = actionSequence.gameObject.AddComponent<RegisterStringTriggerAction>();
        stringTrigger.MoonGuid = new MoonGuid(-1155166006, 1231229756, -1377750093, -1595379638);
        stringTrigger.String = "RandomSpawnStart";
        actionSequence.Actions.Add(stringTrigger);
        // Warp
        var setPosition = actionSequence.gameObject.AddComponent<SetCharacterPosition>();
        setPosition.MoonGuid = new MoonGuid(2033807637, 1102752838, 351348109, 1564353675);
        setPosition.transform.position = Randomizer.SpawnPosition;
        setPosition.Position = setPosition.transform;
        actionSequence.Actions.Add(setPosition);
        // Remove the fade out.
        actionSequence.Actions.RemoveAt(4);
    }

    private static void BootstrapRandomSpawnTeleportLocation(SceneRoot sceneRoot) {
        // Most of this is recreating timings and actions that were originally in SunkenGladesRunaway.
        var sequenceObject = new GameObject("randomSpawnSequence");
        sequenceObject.transform.parent = sceneRoot.transform;
        // Create the sequence and make it triggered by the new spawn sequence.
        var sequence = sequenceObject.AddComponent<ActionSequence>();
        sequence.MoonGuid = new MoonGuid(-575420461, 1101990088, 178133408, 2022995693);
        var trigger = sequenceObject.AddComponent<TriggerByString>();
        trigger.MoonGuid = new MoonGuid(596688283, 1150590864, 217824902, 525971548);
        trigger.Data = new TriggerByString.StringTriggerData { String = "RandomSpawnStart", TriggerEvent = TriggerByString.TriggerEvent.Always };
        trigger.TriggerOnce = true;
        trigger.ActionToRun = sequence;
        // Move the camera to ori. This is done here and not in default spawn scene so that camera bounds are calculated correctly.
        var cameraAction = sequence.gameObject.AddComponent<RandomizerMoveCameraAction>();
        cameraAction.MoonGuid = new MoonGuid(364836396, 1208058425, -863601485, -145251505);
        cameraAction.Position = Randomizer.SpawnPosition;
        sequence.Actions.Add(cameraAction);
        // This is the point where in any great magician's act we pull back the curtain! (Hopefully no one peeked and saw glades.)
        var fadeOut = sequenceObject.AddComponent<FaderBFadeOutAction>();
        fadeOut.MoonGuid = new MoonGuid(60245356, 1204775850, 1483324304, -1342617812);
        fadeOut.Duration = 4;
        sequence.Actions.Add(fadeOut);
        // Wait 3 seconds of the 4 total.
        var waitAction = sequenceObject.AddComponent<WaitAction>();
        waitAction.MoonGuid = new MoonGuid(-1216854977, 1204243132, 2020710590, 1091515233);
        waitAction.Duration = 3f;
        sequence.Actions.Add(waitAction);
        // Unlock player input.
        var inputLockAction = sequenceObject.AddComponent<LockPlayerInputManualAction>();
        inputLockAction.MoonGuid = new MoonGuid(-803450664, 1167049334, 1107280285, 72641712);
        inputLockAction.ShouldLock = false;
        sequence.Actions.Add(inputLockAction);
        // Wait 3.3 seconds.
        var waitObject = new GameObject("WaitAction2");
        waitObject.transform.parent = sequenceObject.transform;
        var waitAction2 = waitObject.gameObject.AddComponent<WaitAction>();
        waitAction2.MoonGuid = new MoonGuid(-1491006181, 1224537196, 1919780772, 1173563805);
        waitAction2.Duration = 3.3f;
        sequence.Actions.Add(waitAction2);
        // Show UI.
        var showAction = sequenceObject.AddComponent<ShowSeinUIAction>();
        showAction.MoonGuid = new MoonGuid(1954200174, 1280244692, -1636812609, 1089206021);
        showAction.ShouldShow = true;
        sequence.Actions.Add(showAction);
        // Create Checkpoint.
        var checkpointAction = sequenceObject.AddComponent<CreateCheckpointAction>();
        checkpointAction.MoonGuid = new MoonGuid(-960421049, 1184624848, 1067937201, 1937397131);
        checkpointAction.RespawnPosition = new Vector2(0, 0);
        checkpointAction.SaveToDisk = true;
        sequence.Actions.Add(checkpointAction);
    }

    private static void BootstrapWallJumpTreeHint(SceneRoot sceneRoot) {
        // This adds a return-to-start hint to the tree animation.
        var treeSequence = sceneRoot.transform.FindChild("*abilityPedestalWallJump/pedestal/actionSequence").GetComponent<ActionSequence>();
        var hint = treeSequence.gameObject.AddComponent<ShowHintAction>();
        var message = ScriptableObject.CreateInstance<RandomizerMessageProvider>();
        var text = "Stuck? You can use Warp (" + RandomizerRebinding.ReturnToStart.FirstBindName() + ") to go somewhere else!";
        message.SetMessage(text);
        hint.HintMessage = message;
        hint.Duration = 5f;

        // The hint only shows when we don't have a casual skill set able to get out.
        var condition = treeSequence.gameObject.AddComponent<RandomizerWallJumpHintCondition>();
        var action = treeSequence.gameObject.AddComponent<RunActionCondition>();
        action.Action = hint;
        action.Condition = condition;
        treeSequence.Actions.Add(action);
    }

    private static void BootstrapSeinRoomHint(SceneRoot sceneRoot) {
        if (RandomizerSettings.Customization.HintLevel.Value == RandomizerSettings.HintLevels.Disabled) {
            return;
        }

        // This adds an alt-r hint into the getting-sein animation.
        var getSeinSequence = sceneRoot.transform.FindChild("*setups/*story/findingOri/seinInterestZone/trigger/activateSequence").GetComponent<ActionSequence>();

        var obj = new GameObject("hintAction");
        obj.transform.parent = getSeinSequence.transform;

        var hint = obj.AddComponent<ShowHintAction>();
        var message = ScriptableObject.CreateInstance<RandomizerMessageProvider>();
        var text = "Tip: You can Warp (" + RandomizerRebinding.ReturnToStart.FirstBindName() + ") away without fighting these Fronkeys";
        message.SetMessage(text);
        hint.HintMessage = message;
        hint.Duration = 10f;
        getSeinSequence.Actions.Insert(17, hint);

        ActionSequence.Rename(getSeinSequence.Actions);
    }

    private static void BootstrapMoonGrottoMiniboss(SceneRoot sceneRoot) {
        // This function makes it so you don't soft-lock if you alt-r out
        // of the moon grotto miniboss room.
        // Check disable alt-r soft-lock fixes.
        if (Characters.Sein.Inventory.GetRandomizerItem(1103) != 0) {
            return;
        }

        var firstDoorTrigger = sceneRoot.transform.FindChild("*gumoAnimationSummonEnemy/enemyPuzzles/doorASetup/triggerCollider").GetComponent<PlayerCollisionTrigger>();
        var firstDoorAnimator = sceneRoot.transform.FindChild("*gumoAnimationSummonEnemy/enemyPuzzles/doorASetup/moonGrottoBlockingDoorB").GetComponent<LegacyTranslateAnimator>();
        var secondDoorAnimator = sceneRoot.transform.FindChild("*gumoAnimationSummonEnemy/enemyPuzzles/enemyPuzzle/doorSetup/sidewaysDoor/puzzleDoorLeft").GetComponent<LegacyTranslateAnimator>();
        var cameraZone = sceneRoot.transform.FindChild("*gumoAnimationSummonEnemy/cameraWideScreenZone").GetComponent<CameraWideScreenZone>();

        var firstDoorShut = !firstDoorAnimator.AtStart;
        var secondDoorOpen = !secondDoorAnimator.AtStart;
        if (secondDoorOpen) {
            // Note: I don't believe this is required as the other logic should suffice
            // by itself, but it is here just in case.
            // Open the door and disable the trigger and camera zone.
            firstDoorAnimator.Stopped = true;
            firstDoorAnimator.Reversed = false;
            firstDoorAnimator.CurrentTime = 0f;
            firstDoorAnimator.Sample(firstDoorAnimator.CurrentTime);
            firstDoorTrigger.gameObject.active = false;
            firstDoorTrigger.Active = false;
            cameraZone.gameObject.active = false;
            return;
        }

        var minibossRoom = Rect.MinMaxRect(558f, -423f, 628f, -390f);
        var isInRoom = minibossRoom.Contains(Characters.Sein.Position);
        if (firstDoorShut && !isInRoom) {
            // Open the door and enable the trigger and camera zone.
            firstDoorAnimator.Stopped = true;
            firstDoorAnimator.Reversed = false;
            firstDoorAnimator.CurrentTime = 0f;
            firstDoorAnimator.Sample(firstDoorAnimator.CurrentTime);
            firstDoorTrigger.gameObject.active = true;
            firstDoorTrigger.Active = true;
            cameraZone.gameObject.active = true;
        }
    }

    private static void BootstrapSeinRoomWall(SceneRoot sceneRoot) {
        // This removes the invisible blocking wall in the sein room so that
        // after an alt-r we don't soft-lock on the FronkeyFight pickup.
        // We also remove the fronkeys when the wall is not there since they
        // shouldn't be able to leave the room normally.
        // Check disable alt-r soft-lock fixes.
        if (Characters.Sein.Inventory.GetRandomizerItem(1103) != 0) {
            return;
        }

        var blockingWall = sceneRoot.transform.FindChild("blocker");
        var fronkeys = sceneRoot.transform.FindChild("*setups/*story/allEnemiesKilled/group/jumpingSootEnemyPlaceholders");
        var getSeinSequence = sceneRoot.transform.FindChild("*setups/*story/findingOri/seinInterestZone/trigger/activateSequence").GetComponent<ActionSequence>();
        var doorIsClosed = blockingWall.gameObject.active;
        var canSpawnFronkeys = getSeinSequence.Index > 0;
        var seinRoom = Rect.MinMaxRect(-172f, -275f, -81f, -250f);
        var isInRoom = seinRoom.Contains(Characters.Sein.Position);
        if (doorIsClosed && !isInRoom) {
            blockingWall.gameObject.active = false;
            fronkeys.gameObject.active = false;
        } else if (!doorIsClosed && canSpawnFronkeys) {
            fronkeys.gameObject.active = false;
        }
    }

    private static void BootstrapRhinoBeforeSein(SceneRoot sceneRoot) {
        // This changes the rhino before sein to respawn if ori is on screen, and faster, to 
        // make it more intuitive when the rhino is killed.
        var rhino = sceneRoot.transform.FindChild("*crashIntoRocksSetups/rammingEnemySetup/rammingEnemyPlaceholder").GetComponent<RammingEnemyPlaceholder>();
        rhino.RespawnOnScreen = true;
        rhino.RespawnTime = 10f;
    }

    // With dungeons open the lower Ginso miniboss's right door stays open until Ori walks into the room, from
    // either side, and then shuts with the left one.
    private static void BootstrapGinsoLowerMinibossDoors(SceneRoot sceneRoot) {
        if (Randomizer.Inventory.GetRandomizerItem(801) != 0) {
            return;
        }

        var setup = sceneRoot.transform.FindChild("ginsoTreeMultiMortar");
        // the left door's trigger spans the room between the doors, so coming in on the right starts the fight too
        var trigger = setup.FindChild("doorASetup/triggerCollider");
        trigger.position = new Vector3(524.4f, 247.5f, trigger.position.z);
        trigger.localScale = new Vector3(37.2f, 9f, 1f);

        var sequence = setup.FindChild("doorASetup/action").GetComponent<ActionSequence>();
        // the fight's checkpoint keeps Ori where they stand rather than moving them to the left door
        foreach (var action in sequence.Actions) {
            if (action is CreateCheckpointAction) {
                ((CreateCheckpointAction)action).RespawnPosition = Vector2.zero;
            }
        }

        var door = setup.FindChild("mortarEnemySetup/doorSetup/sidewaysDoor");
        var keyrings = door.FindChild("keyrings");
        var halves = new LegacyAnimator[] {
            door.FindChild("puzzleDoorLeftGinso").GetComponent<LegacyTranslateAnimator>(),
            door.FindChild("puzzleDoorRightGinso").GetComponent<LegacyTranslateAnimator>()
        };
        var spins = keyrings.GetComponentsInChildren<LegacyRotateAnimator>(true);
        var fades = FadeIns(keyrings, RingFade);
        PinToSpins(setup.FindChild("mortarEnemySetup/doorSetup/*openDoorSequence").GetComponent<ActionSequence>(), keyrings);

        // the right door's own timeline runs alongside the left door's cutscene rather than holding it up
        var closing = new GameObject("closeRightDoor");
        closing.transform.parent = sequence.transform;
        var closeSequence = closing.AddComponent<ActionSequence>();
        Animate(Step<AnimatorAction>(closeSequence, "close"), door, halves, AnimatorAction.PlayMode.ContinueReversed);
        // just before the halves meet, the rings slowly fade in, already locked in place
        var closed = 0f;
        foreach (var half in halves) {
            closed = Mathf.Max(closed, half.TimeOfLastCurvePoint / half.Speed);
        }

        Step<WaitAction>(closeSequence, "wait").Duration = Mathf.Max(0f, closed - RingLead);
        var show = Step<ActivateAction>(closeSequence, "show");
        show.Target = keyrings.gameObject;
        show.Save = false;
        Animate(Step<AnimatorAction>(closeSequence, "lock"), keyrings, spins, AnimatorAction.PlayMode.StopAtStart);
        Animate(Step<AnimatorAction>(closeSequence, "fade"), keyrings, fades, AnimatorAction.PlayMode.Restart);
        ActionSequence.Rename(closeSequence.Actions);

        // right after the left door starts closing
        sequence.Actions.Insert(3, closeSequence);
        ActionSequence.Rename(sequence.Actions);
    }

    // how long before the right door shuts its rings start fading in, and how long they take
    private const float RingLead = 0.25f;

    private const float RingFade = 2f;

    private static T Step<T>(ActionSequence sequence, string name) where T : ActionMethod {
        var step = new GameObject(name);
        step.transform.parent = sequence.transform;
        var action = step.AddComponent<T>();
        sequence.Actions.Add(action);
        return action;
    }

    private static void Animate(AnimatorAction action, Transform target, LegacyAnimator[] animators, AnimatorAction.PlayMode command) {
        action.Target = target.gameObject;
        action.AnimatorsMode = AnimatorAction.FindAnimatorsMode.SpecifyAnimators;
        action.Animators = animators;
        action.Command = command;
    }

    // A fade in on every mesh under root; each keeps its own look until played.
    private static LegacyAnimator[] FadeIns(Transform root, float seconds) {
        var fades = new List<LegacyAnimator>();
        foreach (var mesh in root.GetComponentsInChildren<MeshRenderer>(true)) {
            var fade = mesh.gameObject.AddComponent<LegacyTransparancyAnimator>();
            var curve = AnimationCurve.Linear(0f, 0f, seconds, 1f);
            curve.preWrapMode = WrapMode.ClampForever;
            curve.postWrapMode = WrapMode.ClampForever;
            fade.SetAnimationCurve(curve);
            fade.SampleFirstFrameOnStart = false;
            fades.Add(fade);
        }

        return fades.ToArray();
    }

    // The opening's own spin actions find their animators by object, which would now take the fades along.
    private static void PinToSpins(ActionSequence opening, Transform keyrings) {
        foreach (var action in opening.Actions) {
            var animate = action as AnimatorAction;
            if (animate == null || animate.Target == null || animate.AnimatorsMode == AnimatorAction.FindAnimatorsMode.SpecifyAnimators
                    || !animate.Target.transform.IsChildOf(keyrings)) {
                continue;
            }

            animate.Animators = animate.AnimatorsMode == AnimatorAction.FindAnimatorsMode.GameObject
                ? animate.Target.GetComponents<LegacyRotateAnimator>()
                : animate.Target.GetComponentsInChildren<LegacyRotateAnimator>(true);
            animate.AnimatorsMode = AnimatorAction.FindAnimatorsMode.SpecifyAnimators;
        }
    }

    private static void BootstrapGinsoLowerMiniboss(SceneRoot sceneRoot) {
        var minibossRoom = Rect.MinMaxRect(504f, 235.5f, 545f, 255f);
        var isInRoom = minibossRoom.Contains(Characters.Sein.Position);
        if (Randomizer.Inventory.GetRandomizerItem(801) == 0) {
            var setup = sceneRoot.transform.FindChild("ginsoTreeMultiMortar");
            var door = setup.FindChild("mortarEnemySetup/doorSetup/sidewaysDoor");
            var left = door.FindChild("puzzleDoorLeftGinso").GetComponent<LegacyTranslateAnimator>();
            var right = door.FindChild("puzzleDoorRightGinso").GetComponent<LegacyTranslateAnimator>();
            var keyrings = door.FindChild("keyrings").gameObject;
            if (!isInRoom) {
                // with dungeons open the right door is open whenever Ori is outside the room, fought or not
                left.StopAndSampleAtEnd();
                right.StopAndSampleAtEnd();
                keyrings.active = false;
            } else if (left.Reversed || left.AtStart) {
                // the fight's checkpoint catches both doors mid-close; a respawn brings them back already shut
                setup.FindChild("doorASetup/ginsoTreeBlockingWallA").GetComponent<LegacyTranslateAnimator>().StopAndSampleAtEnd();
                left.StopAndSampleAtStart();
                right.StopAndSampleAtStart();
                keyrings.active = true;
                foreach (var fade in keyrings.GetComponentsInChildren<LegacyTransparancyAnimator>(true)) {
                    fade.StopAndSampleAtEnd();
                }
            }
        }

        // This makes it so you can't soft-lock if you alt-r out of the lower ginso miniboss 
        // before killing the boss.
        // Check disable alt-r soft-lock fixes.
        if (Characters.Sein.Inventory.GetRandomizerItem(1103) != 0) {
            return;
        }

        var firstDoorAnimator = sceneRoot.transform.FindChild("ginsoTreeMultiMortar/doorASetup/ginsoTreeBlockingWallA").GetComponent<LegacyTranslateAnimator>();
        var firstDoorTrigger = sceneRoot.transform.FindChild("ginsoTreeMultiMortar/doorASetup/triggerCollider").GetComponent<PlayerCollisionStayTrigger>();
        var firstDoorShut = !firstDoorAnimator.AtStart; // Or shutting.
        if (firstDoorShut && !isInRoom) {
            firstDoorAnimator.Stopped = true;
            firstDoorAnimator.Reversed = false;
            firstDoorAnimator.CurrentTime = 0f;
            firstDoorAnimator.Sample(firstDoorAnimator.CurrentTime);
            firstDoorTrigger.gameObject.active = true;
            firstDoorTrigger.Active = true;
        }
    }

    private static void BootstrapMistyPedestal(SceneRoot sceneRoot) {
        // So at the start of misty we get a useless press X to interact with sein that tells 
        // us literally nothing because we have silenced some dialog popups, so remove that.
        var initialHint = sceneRoot.transform.FindChild("*storySetup/hintStoryAreaB");
        initialHint.gameObject.active = false;

        // Make it clearer what resetting misty via the "Press X to interact with shrouded 
        // lantern" popup does for the player.
        var changeTrigger = sceneRoot.transform.FindChild("*toggleTorchSetup/toggleTorchSetup/oriInterestTrigger").GetComponent<OriInterestTriggerB>();
        var changeTriggerText = ScriptableObject.CreateInstance<RandomizerMessageProvider>();
        changeTriggerText.SetMessage("Press [StructureInteraction] to change the layout of *Misty Woods*!");
        changeTrigger.HintMessage = changeTriggerText;

        var changeToRevisitSequence = sceneRoot.transform.FindChild("*toggleTorchSetup/toggleTorchSetup/oriInterestTrigger/extinguishSequence").GetComponent<ActionSequence>();
        var revisitHint = changeToRevisitSequence.gameObject.AddComponent<ShowHintAction>();
        var revisitText = ScriptableObject.CreateInstance<RandomizerMessageProvider>();
        revisitText.SetMessage("*Misty Woods* is now in the #normal# layout.");
        revisitHint.HintMessage = revisitText;
        revisitHint.Duration = 3f;
        changeToRevisitSequence.Actions.Add(revisitHint);

        var changeToFinishedSequence = sceneRoot.transform.FindChild("*toggleTorchSetup/toggleTorchSetup/oriInterestTrigger/igniteSequence").GetComponent<ActionSequence>();
        var finishedHint = changeToFinishedSequence.gameObject.AddComponent<ShowHintAction>();
        var finishedText = ScriptableObject.CreateInstance<RandomizerMessageProvider>();
        finishedText.SetMessage("*Misty Woods* is now in the #finished# layout.");
        finishedHint.HintMessage = finishedText;
        finishedHint.Duration = 3f;
        changeToFinishedSequence.Actions.Add(finishedHint);

        // Put a hint on reentry of misty when misty is complete.
        var pedestalTorch = sceneRoot.transform.FindChild("pedestalTorch");
        var reentryHintTransform = CloneObject(sceneRoot, pedestalTorch, "reentryHint");
        // The location of the collision trigger.
        reentryHintTransform.position = new Vector3(-606, -26);
        reentryHintTransform.localScale = new Vector3(5, 20);

        var reentryText = ScriptableObject.CreateInstance<RandomizerMessageProvider>();
        reentryText.SetMessage("You can change the Misty layout at the orb pedestal");
        var reentryHint = reentryHintTransform.gameObject.AddComponent<ShowSpiritTreeTextAction>();
        reentryHint.Message = reentryText;
        // Location of the text.
        var reentryTextTarget = CloneObject(sceneRoot, pedestalTorch, "reentryTarget");
        reentryTextTarget.position = new Vector3(-619, -25);
        reentryHint.Target = reentryTextTarget;

        // Make it only show when misty is in the finished state and we are going left 
        // (entering misty again).
        var collisionTrigger = reentryHintTransform.gameObject.AddComponent<PlayerCollisionTrigger>();
        collisionTrigger.ActionToRun = reentryHint;
        var goingLeftCondition = reentryHintTransform.gameObject.AddComponent<RandomizerGoingDirectionCondition>();
        goingLeftCondition.left = true;
        var mistyCompleteCondition = sceneRoot.transform.FindChild("*toggleTorchSetup/toggleTorchSetup/oriInterestTrigger/activateAction").GetComponent<GetWorldEventCondition>();
        var compoundCondition = reentryHintTransform.gameObject.AddComponent<CompoundCondition>();
        var conditionInformation = new CompoundCondition.ConditionInformation();
        conditionInformation.Conditions.Add(mistyCompleteCondition);
        conditionInformation.Conditions.Add(goingLeftCondition);
        compoundCondition.Tests.Add(conditionInformation);
        collisionTrigger.Condition = compoundCondition;
    }

    private static void BootstrapGinsoUpperMiniboss(SceneRoot sceneRoot) {
        // Apply miniboss room patches unless closed dungeons flag is set
        if (Randomizer.Inventory.GetRandomizerItem(801) == 0) {
            // Prevent the entry door from closing when you enter the room
            var trigger = sceneRoot.transform.FindChild("*turretEnemyPuzzle/*doorASetup/triggerCollider").GetComponent<PlayerCollisionStayTrigger>();
            trigger.Active = false;

            // Start the moving platforms moving
            var timeline = sceneRoot.transform.FindChild("*turretEnemyPuzzle/*doorASetup/timelinePlatformsBefore").GetComponent<TimelineSequence>();
            timeline.AnimatorDriver.IsPlaying = true;

            // Force the exit door open and remove the stray ring graphics
            var exitDoor = sceneRoot.transform.FindChild("*turretEnemyPuzzle/*enemyPuzzle/doorSetup/sidewaysDoor");
            var animator = exitDoor.FindChild("puzzleDoorLeftGinso").GetComponent<LegacyTranslateAnimator>();
            animator.TimeOffset = animator.TimeOfLastCurvePoint;
            animator.SampleFirstFrameOnStart = true;
            animator = exitDoor.FindChild("puzzleDoorRightGinso").GetComponent<LegacyTranslateAnimator>();
            animator.TimeOffset = animator.TimeOfLastCurvePoint;
            animator.SampleFirstFrameOnStart = true;
            exitDoor.FindChild("keyrings").gameObject.active = false;

            // Prevent the exit door from reopening after defeating the miniboss
            var sequence = sceneRoot.transform.FindChild("*turretEnemyPuzzle/*enemyPuzzle/*enemyPuzzle/actionSequence").GetComponent<ActionSequence>();
            sequence.Actions.RemoveAt(13);
            ActionSequence.Rename(sequence.Actions);
        }
    }

    private static void BootstrapForlornRuinsBridge(SceneRoot sceneRoot) {
        // Apply bridge room patches unless closed dungeons flag is set
        if (Randomizer.Inventory.GetRandomizerItem(801) == 0) {
            var setupGravity = sceneRoot.transform.FindChild("*setupGravity");

            // Open the door to the laser room
            var doorAnimator = setupGravity.FindChild("solidWallSetup/bombableSolidWallSetup").GetComponent<TransformAnimator>();
            doorAnimator.AnimatorDriver.CurrentTime = doorAnimator.AnimatorDriver.Duration;
            doorAnimator.Initialize();
            doorAnimator.SampleValue(doorAnimator.AnimatorDriver.CurrentTime, true);

            // Deactivate one specific laser animation (not the others with the same name, for some reason)
            var action = setupGravity.FindChild("pedestalAction/*setups/actions/mainAction").GetComponent<ActionSequence>().Actions[15] as ActivateAction;
            action.Target.active = false;

            // Deactivate the cutscene where you give up the orb
            var trigger = setupGravity.FindChild("pedestalAction/*setups/triggers/cutsceneCollisionTrigger").GetComponent<PlayerCollisionStayTrigger>();
            trigger.Active = false;

            // Force the bridge timeline to the end and activate its colliders
            // Everything about TimelineSequence sucks and if I have to sledgehammer every goddamn animator to the end I will so help me god
            var sequence = setupGravity.FindChild("timelineSequence").GetComponent<TimelineSequence>();
            foreach (var sequenceEntry in sequence.Entries) {
                if (sequenceEntry.Animator.GetType() == typeof(TimelineSequence)) {
                    foreach (var subSequenceEntry in (sequenceEntry.Animator as TimelineSequence).Entries) {
                        subSequenceEntry.Animator.AnimatorDriver.IsPlaying = true;
                        subSequenceEntry.Animator.AnimatorDriver.CurrentTime = subSequenceEntry.Animator.AnimatorDriver.Duration;
                    }
                } else {
                    sequenceEntry.Animator.AnimatorDriver.IsPlaying = true;
                    sequenceEntry.Animator.AnimatorDriver.CurrentTime = sequenceEntry.Animator.AnimatorDriver.Duration;
                }
            }

            setupGravity.FindChild("timelineSequence/bridgeColliders").GetComponent<GameObjectActivator>().ActiveAtStart = true;
        }
    }

    private static void BootstrapHoruFieldsPushBlock(SceneRoot sceneRoot) {
        // This changes the push block cutscene so that it only plays when it will not softlock the game.
        var pushRockTrigger = sceneRoot.transform.FindChild("*storySetups/*pushRockTrigger");
        var collisionTrigger = pushRockTrigger.gameObject.GetComponent<GenericCollisionTrigger>();
        var storySetups = sceneRoot.transform.FindChild("*storySetups");

        var isInZoneCondition = pushRockTrigger.gameObject.AddComponent<SeinInsideZoneCondition>();
        collisionTrigger.Condition = isInZoneCondition;

        var softlockObject = new GameObject("softlock fix");
        softlockObject.transform.SetParent(storySetups.transform);
        // Bounds of where it is safe to play the cutscene.
        var left = 25f;
        var right = 180f;
        var top = 38f;
        var bottom = -54f;
        softlockObject.transform.localScale = new Vector3(right - left, top - bottom, 0);
        softlockObject.transform.position = new Vector3((right + left) / 2, (top + bottom) / 2, 0);
        isInZoneCondition.Zones = new Transform[1];
        isInZoneCondition.Zones[0] = softlockObject.transform;
    }

    private static void BootstrapL4(SceneRoot sceneRoot) {
        // This disables the rocks that block off access to HoruL4ChaseExp to prevent softlocks.
        var rocks = sceneRoot.transform.FindChild("*waveSetup/timeline/blockingRock");
        var lavaSequence = sceneRoot.transform.FindChild("*waveSetup/simpleStompPost/baseAction").GetComponent<ActionSequence>();
        var deactivateExample = lavaSequence.transform.FindChild("24. Deactivate waveGroup");
        var deactivateRocks = CloneObject(sceneRoot, deactivateExample, "25. Deactivate Rocks");
        var deactivateRocksAction = deactivateRocks.GetComponent<ActivateAction>();
        deactivateRocksAction.Target = rocks.gameObject;

        var softlockFixCondition = deactivateRocks.gameObject.AddComponent<RandomizerCheckInventoryCondition>();
        softlockFixCondition.comparison = RandomizerCheckInventoryCondition.Comparison.Equal;
        softlockFixCondition.inventorySlot = 1103;
        softlockFixCondition.value = 0;
        softlockFixCondition.defaultResult = true;

        var conditionalAction = deactivateRocks.gameObject.AddComponent<RunActionCondition>();
        conditionalAction.Action = deactivateRocksAction;
        conditionalAction.Condition = softlockFixCondition;
        conditionalAction.MoonGuid = new MoonGuid(-676058480, 1220973407, -919927166, -400007427);
        lavaSequence.Actions.Add(conditionalAction);
    }

    // a RespawnTime of 0 is how vanilla spells "never"; the usual enemy gets a minute off screen
    private static void GiveRespawnTime<T>(Transform root, float seconds) where T : RespawningPlaceholder {
        foreach (var placeholder in root.GetComponentsInChildren<T>(true)) {
            placeholder.RespawnTime = seconds;
        }
    }

    private static void BootstrapForlornApproach(SceneRoot sceneRoot) {
        var enemies = sceneRoot.transform.FindChild("enemies");
        GiveRespawnTime<AcidSlugEnemyPlaceholder>(enemies, 60f);
        GiveRespawnTime<ShootingSpiderPlaceholder>(enemies, 60f);
    }

    private static void BootstrapValleyBashCave(SceneRoot sceneRoot) {
        GiveRespawnTime<AcidSlugEnemyPlaceholder>(sceneRoot.transform.FindChild("enemies"), 60f);
    }

    private static void BootstrapBlackrootTeleporterFronkey(SceneRoot sceneRoot) {
        var enemies = sceneRoot.transform.FindChild("enemies/enemiesByDifficulty");
        // the gate leaves him out of Relaxed, and logic that counts on him has to hold there too
        enemies.GetComponent<DifficultyCondition>().Easy = true;
        enemies.FindChild("target/jumperEnemyPlaceholder").GetComponent<JumperEnemyPlaceholder>().RespawnOnTimeout = true;

        // his paths break the rolled boulder, so it has to come back for them
        var timeline = sceneRoot.transform.FindChild("*boulderSetup/boulderTimeline");
        var respawn = new GameObject("boulderRespawn");
        respawn.transform.SetParent(sceneRoot.transform, false);
        var boulder = respawn.AddComponent<RandomizerBoulderRespawn>();
        boulder.Boulder = timeline.FindChild("boulder/boulderRotation/boulderStompableAfterChase").GetComponent<EntityDamageReciever>();
        boulder.WallCollider = timeline.FindChild("wallCollider").gameObject;
        boulder.Chaser = timeline.FindChild("boulder/boulderRotation/boulderDuringChase").gameObject;
    }

    private static void BootstrapBlackrootBoulderAfterSerialize(SceneRoot sceneRoot) {
        var respawn = sceneRoot.GetComponentInChildren<RandomizerBoulderRespawn>();
        if (respawn != null) {
            respawn.CheckNow = true;
        }
    }

    public const string DashTreeScene = "northMangroveFallsGetDash";

    // the light-lift sequence opens the floor by the Dash tree, not the flag, so Darkness Lifted from a pickup opens it here
    public static void OpenDashTreeFloor(SceneRoot sceneRoot, bool slide) {
        var floor = sceneRoot.transform.FindChild("puzzleDoor/mangroveDoorB").GetComponent<LegacyTranslateAnimator>();
        if (!Sein.World.Events.DarknessLifted || !floor.AtStart) {
            return;
        }

        if (slide) {
            sceneRoot.transform.FindChild("puzzleDoor/puzzleDoorAction").GetComponent<ActionSequence>().Perform(null);
        } else {
            floor.StopAndSampleAtEnd();
        }
    }

    private static void BootstrapDashTreeFloor(SceneRoot sceneRoot) {
        OpenDashTreeFloor(sceneRoot, false);
    }

    // Vanilla switches this fronkey off for good once the floor breaks; now he only slows down.
    private static void BootstrapSpiritTreeFronkey(SceneRoot sceneRoot) {
        var floor = sceneRoot.transform.FindChild("stompableFloorSunkenGlades/stompableFloorA").GetComponent<StompableFloor>();
        var deathSequence = floor.transform.FindChild("*deathSequence").GetComponent<ActionSequence>();
        deathSequence.Actions.Remove(deathSequence.transform.FindChild("03. Deactivate jumpingSootEnemyPlaceholder").GetComponent<ActionMethod>());
        floor.DamageReciever.OnDeathEvent.Add(delegate { SetSpiritTreeFronkeyRespawn(sceneRoot, true); });
    }

    // a checkpoint can put the floor back, so this runs after every serialize
    private static void BootstrapSpiritTreeFronkeyAfterSerialize(SceneRoot sceneRoot) {
        var floor = sceneRoot.transform.FindChild("stompableFloorSunkenGlades/stompableFloorA").GetComponent<StompableFloor>();
        SetSpiritTreeFronkeyRespawn(sceneRoot, floor.DamageReciever.NoHealthLeft);
    }

    // quick and on screen while the floor puzzle wants him, the usual off-screen minute after
    private static void SetSpiritTreeFronkeyRespawn(SceneRoot sceneRoot, bool floorBroken) {
        var fronkey = sceneRoot.transform.FindChild("enemies/jumperEnemyPlaceholder").GetComponent<JumperEnemyPlaceholder>();
        fronkey.RespawnOnScreen = !floorBroken;
        fronkey.RespawnTime = floorBroken ? 60f : 7f;
    }

    private static void BootstrapMistyKS1(SceneRoot sceneRoot) {
        var revisitGo = sceneRoot.transform.Find("*revisitTrigger").gameObject;

        var trigger = revisitGo.GetComponent<PlayerCollisionTrigger>();
        var worldEventCondition = trigger.Condition;
        var compoundCondition = revisitGo.AddComponent<CompoundCondition>();
        compoundCondition.Tests.Add(new() { Conditions = [worldEventCondition] });

        var stateCondition = revisitGo.AddComponent<GetWorldEventCondition>();
        stateCondition.WorldEvents = Randomizer.MistySim;
        stateCondition.States = [1];
        var coordsCondition = revisitGo.AddComponent<RandomizerHasCoordsCondition>();
        coordsCondition.coordsKey = -10759968;
        compoundCondition.Tests.Add(new() { Conditions = [stateCondition, coordsCondition] });
        trigger.Condition = compoundCondition;

        var revisitAction = CreateAction<RandomizerMistySelectStateAction>(sceneRoot, revisitGo.transform, new MoonGuid(260470117, 1866813260, -1226459743, 1638716956));
        revisitAction.Cases = [new(10, null, 15), new(null, -10440008, 2), new(null, null, 0)];
        var sequenceActions = revisitGo.GetComponent<ActionSequence>().Actions;
        Object.Destroy(sequenceActions[0].gameObject);
        sequenceActions[0] = revisitAction;
        ActionSequence.Rename(sequenceActions);

        if (Randomizer.MistyState.Value == 1) {
            // Always supposed to be off during state 1.
            // Gets reactivated by the vfx when needed.
            sceneRoot.transform.Find("*forestChangeSetup/*forestChangeTimeline/cameraSettingsZone").gameObject.SetActive(false);
        }
    }

    private static void BootstrapMistyBridge(SceneRoot sceneRoot) {
        var changeTimeline = sceneRoot.transform.Find("*forestChangeSetup/*forestChangeTimeline");
        var trigger = changeTimeline.Find("trigger").GetComponent<PlayerCollisionTrigger>();
        trigger.TriggerOnce = false;

        var actionTf = changeTimeline.Find("action");
        var sequence = actionTf.GetComponent<ActionSequence>();

        var disableTriggerAction = CreateAction<ActivateAction>(sceneRoot, actionTf, new MoonGuid(995522416, -680310442, -1191568504, -767387724));
        disableTriggerAction.Target = trigger.gameObject;
        disableTriggerAction.Activate = false;
        disableTriggerAction.Save = false;
        sequence.Actions.Insert(0, disableTriggerAction);

        var animatorFixAction = CreateAction<RandomizerMistyAnimationFixAction>(sceneRoot, actionTf, new MoonGuid(588332445, 1378765767, -1259952258, 2068770370));
        animatorFixAction.Animator = changeTimeline.Find("timelineShakes/shakes/postAnimator").GetComponent<CameraSettingsZoneAnimator>();
        sequence.Actions.Insert(1, animatorFixAction);

        var toggleStateAction = CreateAction<RandomizerMistySelectStateAction>(sceneRoot, actionTf, new MoonGuid(1196825710, 855396032, -1699969059, 1722915114));
        toggleStateAction.Cases = [new(3, null, 15), new(15, null, 2), new(2, null, 15)];
        sequence.Actions.Insert(2, toggleStateAction);

        ActionSequence.Rename(sequence.Actions);

        var revisitObj = new GameObject("*revisitTrigger");
        var revisitTf = revisitObj.transform;
        revisitTf.SetParent(changeTimeline, false);
        revisitTf.position = new Vector3(-917.845f, 4.54f);
        revisitTf.localScale = new Vector3(17.29f, 16.6f);

        var cutsceneCondition = revisitObj.AddComponent<RandomizerIsTriggerActiveCondition>();
        cutsceneCondition.Target = sceneRoot.transform.Find("*storySetups/storyTextWithTrigger/triggerCollider").GetComponent<PlayerCollisionTrigger>();
        cutsceneCondition.Active = false;

        var triggerCondition = revisitObj.AddComponent<IsActiveCondition>();
        triggerCondition.Target = trigger.gameObject;
        triggerCondition.Active = false;

        var mistyStateCondition = revisitObj.AddComponent<GetWorldEventCondition>();
        mistyStateCondition.WorldEvents = Randomizer.MistySim;
        mistyStateCondition.States = [2, 3, 15];

        var compoundCondition = revisitObj.AddComponent<CompoundCondition>();
        compoundCondition.Tests = [new() { Conditions = [cutsceneCondition, triggerCondition, mistyStateCondition] }];

        var enableTriggerAction = revisitObj.AddComponent<ActivateAction>();
        SetGuidAndSave(sceneRoot, enableTriggerAction, new MoonGuid(2006654161, 2069841723, -1304120424, 471054335));
        enableTriggerAction.Target = trigger.gameObject;
        enableTriggerAction.Save = false;

        var activateCutsceneTrigger = revisitObj.AddComponent<PlayerCollisionTrigger>();
        SetGuidAndSave(sceneRoot, activateCutsceneTrigger, new MoonGuid(-2113055654, -1822210313, -1755943464, -1777873911));
        activateCutsceneTrigger.Condition = compoundCondition;
        activateCutsceneTrigger.ActionToRun = enableTriggerAction;
    }

    private static void BootstrapMistyTree(SceneRoot sceneRoot) {
        var revisitTrigger = sceneRoot.transform.Find("*forestChangeSetup/*forestChangeTimeline/*revisitTrigger").GetComponent<PlayerCollisionTrigger>();

        var stateCondition = revisitTrigger.GetComponent<GetWorldEventCondition>();
        var pickupCondition = revisitTrigger.gameObject.AddComponent<RandomizerHasCoordsCondition>();
        pickupCondition.coordsKey = -11880100;
        var compoundCondition = revisitTrigger.gameObject.AddComponent<CompoundCondition>();
        compoundCondition.Tests = [new() { Conditions = [stateCondition, pickupCondition] }];
        revisitTrigger.Condition = compoundCondition;

        var revisitSequence = revisitTrigger.GetComponent<ActionSequence>();
        var revisitActions = revisitSequence.Actions;
        var stateAction = CreateAction<RandomizerMistySelectStateAction>(sceneRoot, revisitSequence.transform, new MoonGuid(1284237799, -420134354, -1844507112, -267335023));
        stateAction.Cases = [new(null, -9120036, 11), new(null, null, 4)];
        Object.Destroy(revisitActions[0].gameObject);
        revisitActions[0] = stateAction;
        ActionSequence.Rename(revisitActions);
    }

    private static void BootstrapMistySpikeMazeB(SceneRoot sceneRoot) {
        for (var i = 0; i < sceneRoot.transform.childCount; ++i) {
            var child = sceneRoot.transform.GetChild(i);
            var sweAction = child.GetComponent<SetWorldEventAction>();
            if (sweAction != null && sweAction.State == 12) {
                Object.Destroy(child.GetComponent<SetWorldEventAction>());
                var caseAction = child.gameObject.AddComponent<RandomizerMistySelectStateAction>();
                SetGuidAndSave(sceneRoot, caseAction, new MoonGuid(-656584922, 1977237624, -1108466084, 1406314579));
                caseAction.Cases = [new(null, -7680144, 12), new(null, null, 5)];
                child.GetComponent<PlayerCollisionTrigger>().ActionToRun = caseAction;
                break;
            }
        }
    }

    private static T CreateAction<T>(SceneRoot sceneRoot, Transform parent, MoonGuid guid) where T : SaveSerialize {
        var go = new GameObject();
        go.transform.SetParent(parent, false);
        var action = go.AddComponent<T>();
        SetGuidAndSave(sceneRoot, action, guid);
        return action;
    }

    // the VanillaRespawns seed flag leaves these enemies as shipped
    private static Action<SceneRoot> UnlessVanillaRespawns(Action<SceneRoot> bootstrap) {
        return sceneRoot => {
            if (!Randomizer.VanillaRespawns) {
                bootstrap(sceneRoot);
            }
        };
    }

    private static Dictionary<string, Action<SceneRoot>> s_bootstrapLoaded = new Dictionary<string, Action<SceneRoot>> {
        { "moonGrottoRopeBridge", BootstrapMoonGrottoBridge },
        { "mountHoruHubMid", BootstrapMountHoruHub },
        { "mountHoruLaserPuzzle", BootstrapMountHoruLaserPuzzle },
        { "northMangroveFallsLanternIntro", BootstrapBlackrootLanternRoom },
        { "mangroveFallsDashIntro", BootstrapBlackrootBoulderArea },
        { "spiritTreeRefined", BootstrapSpiritTree },
        { "sunkenGladesIntroSplitA", BootstrapSunkenGladesKeystoneDoor },
        { "sunkenGladesIntroSplitB", BootstrapSunkenGladesSpiritWell },
        { "thornfeltSwampActTwoStart", BootstrapThornfeltSwampMain },
        { "titleScreenSwallowsNest", BootstrapTitleScreen },
        { "westGladesMistyWoodsCaveTransition", BootstrapValleyEntry },
        { "westGladesFireflyAreaA", BootstrapValleyThreeBirdArea },
        { "sunkenGladesRunaway", BootstrapSunkenGladesRunaway },
        { "sunkenGladesSpiritCavernWalljumpB", BootstrapWallJumpTreeHint },
        { "sunkenGladesOriRoom", BootstrapSeinRoomHint },
        { "sunkenGladesEnemyIntroductionC", BootstrapRhinoBeforeSein },
        { "sorrowPassForestB", BootstrapMistyPedestal },
        { "ginsoTreeResurrection", BootstrapGinsoUpperMiniboss },
        { "ginsoTreePuzzles", BootstrapGinsoLowerMinibossDoors },
        { "forlornRuinsC", BootstrapForlornRuinsBridge },
        { "horuFieldsB", BootstrapHoruFieldsPushBlock },
        { "mountHoruMovingLaser", BootstrapL4 },
        { "forlornRuinsKuroHideStreamlined", UnlessVanillaRespawns(BootstrapForlornApproach) },
        { "westGladesBashCave", UnlessVanillaRespawns(BootstrapValleyBashCave) },
        { "mangroveFallsDashEscalation", UnlessVanillaRespawns(BootstrapBlackrootTeleporterFronkey) },
        { "upperGladesSwarmIntroduction", UnlessVanillaRespawns(BootstrapSpiritTreeFronkey) },
        { "mistyWoodsGetTorch", BootstrapMistyKS1 },
        { "mistyWoodsRopeBridge", BootstrapMistyBridge },
        { "mistyWoodsGetClimb", BootstrapMistyTree },
        { "mistyWoodsGlideMazeB", BootstrapMistySpikeMazeB },
    };

    // Generally prefer Loaded over AfterSerialize. These functions are run after *every*
    // serialisation of the scene, so after every death and not just the initial load. So don't
    // e.g. unconditionally add things to the scene in these functions, as they will repeat. 
    // But if you need to do things that alter or depend on serialised parts of the scene, 
    // this is the place. Things altered here may be serialised (saved) by the scene. If you 
    // want to make new serialised scene elements you'll need to use Loaded.
    private static Dictionary<string, Action<SceneRoot>> s_bootstrapAfterSerialize = new Dictionary<string, Action<SceneRoot>> {
        { "moonGrottoEnemyPuzzle", BootstrapMoonGrottoMiniboss },
        { "sunkenGladesOriRoom", BootstrapSeinRoomWall },
        { "ginsoTreePuzzles", BootstrapGinsoLowerMiniboss },
        { "upperGladesSwarmIntroduction", UnlessVanillaRespawns(BootstrapSpiritTreeFronkeyAfterSerialize) },
        { "mangroveFallsDashEscalation", BootstrapBlackrootBoulderAfterSerialize },
        { DashTreeScene, BootstrapDashTreeFloor },
        { "forlornRuinsWindShaftMockupB", RandomizerBootstrapEscapes.GenericResetScene },
        { "forlornRuinsWindShaftMockupC", RandomizerBootstrapEscapes.GenericResetScene },
        { "forlornRuinsNestC", RandomizerBootstrapEscapes.GenericResetScene },
        { "forlornRuinsBackgroundC", RandomizerBootstrapEscapes.GenericResetScene },
    };

    private static List<string> s_bootstrappedScenesAfterSerialize = new List<string>();

    // A scene kept in memory for a checkpoint comes back without a reload, as after an Alt+R out of a fight;
    // these scenes' AfterSerialize patches run again each time it does.
    private static readonly HashSet<string> s_afterSerializeOnEveryEnable = new HashSet<string> { "ginsoTreePuzzles", "moonGrottoEnemyPuzzle", DashTreeScene };
}
