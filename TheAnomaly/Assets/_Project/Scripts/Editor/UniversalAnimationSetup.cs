using System.Collections.Generic;
using System.IO;
using TheAnomaly.Core;
using TheAnomaly.Player;
using TheAnomaly.Simulation;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace TheAnomaly.Editor
{
    /// <summary>
    /// One-click setup for Quaternius Universal Animation Library (UAL1_Standard.fbx, CC0).
    /// - Imports UAL1_Standard.fbx as Humanoid with clean in-place looping locomotion clips
    /// - Builds AC_AnomalyHumanoid.controller (Idle, Walk, Run/Sprint, Jump)
    /// - Wires it onto PlayerRig's Mixamo Animator (retargeted automatically via Unity Humanoid)
    /// - Optionally swaps all 8 NPCs to Humanoid Mixamo characters with the same tuned animations
    /// </summary>
    public static class UniversalAnimationSetup
    {
        private const string AnimFbxPath = "Assets/_Project/Art/Animations/Universal/UAL1_Standard.fbx";
        private const string ControllerPath = "Assets/_Project/Art/Animations/Universal/AC_AnomalyHumanoid.controller";
        private const string CharacterFbxPath = "Assets/_Project/Art/Meshes/Characters/character.fbx";
        private const string MaterialsFolder = "Assets/_Project/Art/Materials";

        [MenuItem("The Anomaly/Archive (Legacy)/Setup/Wire Tuned Animations (Player & All NPCs)")]
        public static void WireAll()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                Debug.LogWarning("[UniversalAnimationSetup] Stop Play Mode first, then run Wire Tuned Animations.");
                return;
            }

            if (!File.Exists(AnimFbxPath))
            {
                Debug.LogError($"[UniversalAnimationSetup] Not found: {AnimFbxPath}");
                return;
            }

            ConfigureAnimationLibraryImport();
            AnimatorController controller = BuildHumanoidController();
            if (controller == null)
            {
                Debug.LogError("[UniversalAnimationSetup] Could not find any animation clips inside UAL1_Standard.fbx.");
                return;
            }

            WirePlayer(controller);
            WireNPCsWithHumanoid(controller);

            EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[UniversalAnimationSetup] Done! Player and all NPCs now use tuned Humanoid animations from UAL1_Standard.fbx. Press Ctrl+S and hit Play!");
        }

        [MenuItem("The Anomaly/Archive (Legacy)/Setup/Wire Tuned Animations (Player Only)")]
        public static void WirePlayerOnly()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                Debug.LogWarning("[UniversalAnimationSetup] Stop Play Mode first.");
                return;
            }

            if (!File.Exists(AnimFbxPath))
            {
                Debug.LogError($"[UniversalAnimationSetup] Not found: {AnimFbxPath}");
                return;
            }

            ConfigureAnimationLibraryImport();
            AnimatorController controller = BuildHumanoidController();
            if (controller == null) return;

            WirePlayer(controller);
            EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
            AssetDatabase.SaveAssets();
            Debug.Log("[UniversalAnimationSetup] Wired tuned Humanoid animations onto PlayerRig. Press Ctrl+S!");
        }

        private static void ConfigureAnimationLibraryImport()
        {
            ModelImporter importer = AssetImporter.GetAtPath(AnimFbxPath) as ModelImporter;
            if (importer == null) return;

            bool needsReimport = false;
            if (importer.animationType != ModelImporterAnimationType.Human)
            {
                importer.animationType = ModelImporterAnimationType.Human;
                importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
                needsReimport = true;
            }

            ModelImporterClipAnimation[] clips = importer.defaultClipAnimations;
            if (clips != null && clips.Length > 0)
            {
                for (int i = 0; i < clips.Length; i++)
                {
                    string lower = clips[i].name.ToLowerInvariant();
                    bool shouldLoop = lower.Contains("loop") || lower.Contains("idle") ||
                                      lower.Contains("walk") || lower.Contains("run") ||
                                      lower.Contains("sprint") || lower.Contains("jog");
                    clips[i].loopTime = shouldLoop;
                    clips[i].lockRootRotation = true;
                    clips[i].lockRootHeightY = true;
                    clips[i].lockRootPositionXZ = true;
                    clips[i].keepOriginalOrientation = true;
                    clips[i].keepOriginalPositionY = true;
                    clips[i].keepOriginalPositionXZ = true;
                }
                importer.clipAnimations = clips;
                needsReimport = true;
            }

            if (needsReimport)
            {
                importer.SaveAndReimport();
            }
        }

        private static AnimatorController BuildHumanoidController()
        {
            List<AnimationClip> allClips = new List<AnimationClip>();
            Object[] assets = AssetDatabase.LoadAllAssetsAtPath(AnimFbxPath);
            foreach (Object obj in assets)
            {
                if (obj is AnimationClip clip && !clip.name.StartsWith("__preview__"))
                {
                    allClips.Add(clip);
                }
            }

            if (allClips.Count == 0) return null;

            AnimationClip idle = PickClip(allClips, "idle_loop", "idle_no_weapon", "idle");
            AnimationClip walk = PickClip(allClips, "walk_loop", "walk_fwd_loop", "walk_forward", "walk");
            AnimationClip run = PickClip(allClips, "sprint_loop", "jog_fwd_loop", "run_loop", "sprint", "run", "jog");
            AnimationClip jump = PickClip(allClips, "jump_loop", "jump_start", "jump");

            Debug.Log($"[UniversalAnimationSetup] Loaded {allClips.Count} clips. Selected -> Idle: {idle?.name ?? "NONE"}, Walk: {walk?.name ?? "NONE"}, Run: {run?.name ?? "NONE"}, Jump: {jump?.name ?? "NONE"}");

            if (AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath) != null)
            {
                AssetDatabase.DeleteAsset(ControllerPath);
            }

            AnimatorController controller = AnimatorController.CreateAnimatorControllerAtPath(ControllerPath);
            controller.AddParameter("Speed", AnimatorControllerParameterType.Float);
            controller.AddParameter("IsGrounded", AnimatorControllerParameterType.Bool);

            AnimatorStateMachine sm = controller.layers[0].stateMachine;

            // Smooth 1D BlendTree for Idle (0) -> Walk (2.2) -> Run/Sprint (7.5)
            BlendTree locoTree = new BlendTree
            {
                name = "Locomotion",
                blendType = BlendTreeType.Simple1D,
                blendParameter = "Speed",
                useAutomaticThresholds = false
            };
            AssetDatabase.AddObjectToAsset(locoTree, controller);

            if (idle != null) locoTree.AddChild(idle, 0f);
            if (walk != null) locoTree.AddChild(walk, 2.2f);
            if (run != null) locoTree.AddChild(run, 7.2f);

            AnimatorState locoState = sm.AddState("Locomotion");
            locoState.motion = locoTree;
            sm.defaultState = locoState;

            if (jump != null)
            {
                AnimatorState jumpState = sm.AddState("Jump");
                jumpState.motion = jump;

                var toJump = locoState.AddTransition(jumpState);
                toJump.hasExitTime = false;
                toJump.duration = 0.08f;
                toJump.AddCondition(AnimatorConditionMode.IfNot, 0f, "IsGrounded");

                var toLand = jumpState.AddTransition(locoState);
                toLand.hasExitTime = false;
                toLand.duration = 0.12f;
                toLand.AddCondition(AnimatorConditionMode.If, 0f, "IsGrounded");
            }

            EditorUtility.SetDirty(controller);
            return controller;
        }

        private static void WirePlayer(AnimatorController controller)
        {
            PlayerMotor motor = Object.FindAnyObjectByType<PlayerMotor>();
            if (motor == null) return;

            Animator anim = motor.GetComponentInChildren<Animator>();
            if (anim == null)
            {
                Debug.LogWarning("[UniversalAnimationSetup] PlayerRig has no Animator. Run Apply Mixamo Character to Player first.");
                return;
            }

            anim.runtimeAnimatorController = controller;
            anim.applyRootMotion = false;
            EditorUtility.SetDirty(anim);

            MixamoBipedDriver driver = motor.GetComponent<MixamoBipedDriver>() ?? Undo.AddComponent<MixamoBipedDriver>(motor.gameObject);
            driver.SetAnimator(anim);
            EditorUtility.SetDirty(driver);
        }

        private static void WireNPCsWithHumanoid(AnimatorController controller)
        {
            GameObject charPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(CharacterFbxPath);
            if (charPrefab == null)
            {
                Debug.LogWarning("[UniversalAnimationSetup] character.fbx not found; skipping NPC Humanoid swap (Player was still wired!).");
                return;
            }

            Material[] pedTints =
            {
                GetOrCreateLit("MAT_PedCoat_01", "#2B3531", 0.12f),
                GetOrCreateLit("MAT_PedCoat_02", "#3B4340", 0.12f),
                GetOrCreateLit("MAT_PedCoat_03", "#222A27", 0.14f)
            };

            NPCStateMachine[] npcs = Object.FindObjectsByType<NPCStateMachine>(FindObjectsSortMode.None);
            for (int i = 0; i < npcs.Length; i++)
            {
                NPCStateMachine npc = npcs[i];
                Transform root = npc.transform;

                Transform oldVis = root.Find("Visual");
                if (oldVis != null) Object.DestroyImmediate(oldVis.gameObject);
                Transform oldBody = root.Find("Body");
                if (oldBody != null) Object.DestroyImmediate(oldBody.gameObject);

                ProceduralBipedAnimator oldProc = root.GetComponent<ProceduralBipedAnimator>();
                if (oldProc != null) oldProc.enabled = false;

                GameObject instance = (GameObject)PrefabUtility.InstantiatePrefab(charPrefab, root);
                instance.name = "Visual";
                instance.transform.localPosition = Vector3.zero;
                instance.transform.localRotation = Quaternion.identity;

                NormalizeAndGround(instance, 1.76f);

                // Apply muted 1999 pedestrian tint material to all SkinnedMeshRenderers
                Material pedMat = pedTints[i % pedTints.Length];
                Renderer[] renderers = instance.GetComponentsInChildren<Renderer>(true);
                foreach (Renderer r in renderers)
                {
                    Material[] mats = new Material[r.sharedMaterials.Length];
                    for (int m = 0; m < mats.Length; m++) mats[m] = pedMat;
                    r.sharedMaterials = mats;
                }

                Animator anim = instance.GetComponent<Animator>() ?? instance.AddComponent<Animator>();
                anim.runtimeAnimatorController = controller;
                anim.applyRootMotion = false;
                anim.cullingMode = AnimatorCullingMode.CullUpdateTransforms;

                MixamoBipedDriver driver = root.GetComponent<MixamoBipedDriver>() ?? Undo.AddComponent<MixamoBipedDriver>(root.gameObject);
                driver.SetAnimator(anim);

                // Wire NPCStateMachine coatRenderers so AgentPossession turns the whole NPC matte black
                SerializedObject so = new SerializedObject(npc);
                so.FindProperty("pedestrianBodyMat").objectReferenceValue = pedMat;
                so.FindProperty("bodyRenderer").objectReferenceValue = renderers.Length > 0 ? renderers[0] : null;
                SerializedProperty arr = so.FindProperty("coatRenderers");
                arr.arraySize = renderers.Length;
                for (int r = 0; r < renderers.Length; r++)
                {
                    arr.GetArrayElementAtIndex(r).objectReferenceValue = renderers[r];
                }
                so.ApplyModifiedPropertiesWithoutUndo();
            }
        }

        private static AnimationClip PickClip(List<AnimationClip> clips, params string[] preferredTokens)
        {
            // Pass 1: exact match after stripping Blender/FBX "Armature|" prefix
            foreach (string token in preferredTokens)
            {
                foreach (AnimationClip c in clips)
                {
                    string clean = StripPrefix(c.name).ToLowerInvariant();
                    if (clean == token) return c;
                }
            }

            // Pass 2: substring match excluding combat/spell/crouch/swim/backward variants
            foreach (string token in preferredTokens)
            {
                foreach (AnimationClip c in clips)
                {
                    string clean = StripPrefix(c.name).ToLowerInvariant();
                    if (clean.Contains("spell") || clean.Contains("sword") || clean.Contains("crouch") ||
                        clean.Contains("swim") || clean.Contains("bwd") || clean.Contains("back"))
                    {
                        continue;
                    }
                    if (clean.Contains(token)) return c;
                }
            }

            return clips.Count > 0 ? clips[0] : null;
        }

        private static string StripPrefix(string clipName)
        {
            int bar = clipName.LastIndexOf('|');
            return bar >= 0 && bar + 1 < clipName.Length ? clipName.Substring(bar + 1) : clipName;
        }

        private static void NormalizeAndGround(GameObject visual, float targetHeight)
        {
            Renderer[] renderers = visual.GetComponentsInChildren<Renderer>(true);
            if (renderers.Length == 0) return;

            Bounds b = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; i++) b.Encapsulate(renderers[i].bounds);

            if (b.size.y > 0.05f)
            {
                visual.transform.localScale = Vector3.one * (targetHeight / b.size.y);
            }

            b = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; i++) b.Encapsulate(renderers[i].bounds);
            float parentY = visual.transform.parent != null ? visual.transform.parent.position.y : 0f;
            visual.transform.position += Vector3.up * (parentY - b.min.y);
        }

        private static Material GetOrCreateLit(string name, string hex, float smoothness)
        {
            string path = $"{MaterialsFolder}/{name}.mat";
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                AssetDatabase.CreateAsset(mat, path);
            }
            ColorUtility.TryParseHtmlString(hex, out Color c);
            mat.SetColor("_BaseColor", c);
            mat.SetFloat("_Smoothness", smoothness);
            EditorUtility.SetDirty(mat);
            return mat;
        }
    }
}
