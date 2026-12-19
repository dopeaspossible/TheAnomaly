using System.IO;
using TheAnomaly.Core;
using TheAnomaly.Player;
using TheAnomaly.Vehicles;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace TheAnomaly.Editor
{
    /// <summary>
    /// One-click Mixamo character importer and PlayerRig wirer.
    /// - Configures character.fbx as Humanoid and converts embedded/extracted materials to URP Lit
    /// - Replaces PlayerRig's Visual child, disables ProceduralBipedAnimator, grounds feet at y=0
    /// - Automatically builds a locomotion AnimatorController if Idle/Walk/Run/Jump clips exist
    ///   inside Assets/_Project/Art/Meshes/Characters/ (or embedded in character.fbx)
    /// </summary>
    public static class MixamoCharacterSetup
    {
        private const string CharactersFolder = "Assets/_Project/Art/Meshes/Characters";
        private const string CharacterFbxPath = "Assets/_Project/Art/Meshes/Characters/character.fbx";
        private const string ExtractedMatsFolder = "Assets/_Project/Art/Materials/Mixamo";
        private const string ExtractedTexFolder = "Assets/_Project/Art/Textures/Mixamo";
        private const string ControllerPath = "Assets/_Project/Art/Meshes/Characters/AC_MixamoPlayer.controller";

        [MenuItem("The Anomaly/Archive (Legacy)/Setup/Apply Mixamo Character to Player")]
        public static void ApplyToPlayer()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                Debug.LogWarning("[MixamoCharacterSetup] Stop Play Mode first, then run Apply Mixamo Character to Player.");
                return;
            }

            if (!File.Exists(CharacterFbxPath))
            {
                Debug.LogError($"[MixamoCharacterSetup] Not found: {CharacterFbxPath}. Make sure character.fbx is inside Assets/_Project/Art/Meshes/Characters/.");
                return;
            }

            // 1. Configure FBX import as Humanoid + readable meshes
            ModelImporter importer = AssetImporter.GetAtPath(CharacterFbxPath) as ModelImporter;
            if (importer != null)
            {
                bool changed = false;
                if (importer.animationType != ModelImporterAnimationType.Human)
                {
                    importer.animationType = ModelImporterAnimationType.Human;
                    importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
                    changed = true;
                }
                if (!importer.isReadable)
                {
                    importer.isReadable = true;
                    changed = true;
                }
                if (importer.materialImportMode != ModelImporterMaterialImportMode.ImportStandard)
                {
                    importer.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
                    changed = true;
                }
                if (changed)
                {
                    importer.SaveAndReimport();
                }

                // Extract textures & convert materials to URP so it never renders pink
                EnsureFolder(ExtractedTexFolder);
                EnsureFolder(ExtractedMatsFolder);
                importer.ExtractTextures(ExtractedTexFolder);
                AssetDatabase.Refresh();
                ClampExtractedTexturesForWebGL(ExtractedTexFolder, 512);
            }

            GameObject fbxPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(CharacterFbxPath);
            if (fbxPrefab == null)
            {
                Debug.LogError("[MixamoCharacterSetup] Failed to load character.fbx as a GameObject.");
                return;
            }

            PlayerMotor motor = Object.FindAnyObjectByType<PlayerMotor>();
            if (motor == null)
            {
                Debug.LogError("[MixamoCharacterSetup] PlayerRig (PlayerMotor) not found in open scene. Open Sector04_VerticalSlice.unity first.");
                return;
            }

            Transform playerRoot = motor.transform;

            // Remove previous procedural Visual
            Transform oldVisual = playerRoot.Find("Visual");
            if (oldVisual != null) Undo.DestroyObjectImmediate(oldVisual.gameObject);

            // Disable procedural block animator if present
            ProceduralBipedAnimator procAnim = playerRoot.GetComponent<ProceduralBipedAnimator>();
            if (procAnim != null)
            {
                Undo.RecordObject(procAnim, "Disable ProceduralBipedAnimator");
                procAnim.enabled = false;
            }

            // Instantiate Mixamo prefab under PlayerRig/Visual
            GameObject instance = (GameObject)PrefabUtility.InstantiatePrefab(fbxPrefab, playerRoot);
            instance.name = "Visual";
            instance.transform.localPosition = Vector3.zero;
            instance.transform.localRotation = Quaternion.identity;
            Undo.RegisterCreatedObjectUndo(instance, "Attach Mixamo Visual");

            // Normalize height to ~1.78m and ground feet cleanly at y=0
            NormalizeAndGround(instance, targetHeight: 1.78f);

            // Upgrade any non-URP materials on the instance to URP/Lit
            ConvertRenderersToURP(instance);

            // Wire Animator + optional locomotion controller (auto-discovers Idle/Walk/Run/Jump)
            Animator animator = instance.GetComponent<Animator>() ?? instance.AddComponent<Animator>();
            animator.applyRootMotion = false;

            RuntimeAnimatorController controller = BuildOrFindController(animator.avatar);
            if (controller != null)
            {
                animator.runtimeAnimatorController = controller;
            }

            MixamoBipedDriver driver = playerRoot.GetComponent<MixamoBipedDriver>() ?? Undo.AddComponent<MixamoBipedDriver>(playerRoot.gameObject);
            driver.SetAnimator(animator);

            // Attach 3D 1999 pistol prop to RightHand bone and wire DisruptorWeapon
            AttachPistolToPlayer(playerRoot, animator, driver);

            // Update VehicleInteraction.visualRoot so entering Sedan_1999 hides the Mixamo model
            VehicleInteraction vi = playerRoot.GetComponent<VehicleInteraction>();
            if (vi != null)
            {
                SerializedObject so = new SerializedObject(vi);
                so.FindProperty("visualRoot").objectReferenceValue = instance.transform;
                so.ApplyModifiedPropertiesWithoutUndo();
            }

            // Ensure Sedan_1999 is scaled realistically relative to the 1.78m human
            FixSedanProportions();

            EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Selection.activeGameObject = instance;

            string animNote = controller != null
                ? "Wired locomotion AnimatorController!"
                : "Procedural humanoid bone animation active (relaxed idle, walk/sprint knee & elbow bend, jump, and pistol aim).";
            Debug.Log($"[MixamoCharacterSetup] Applied character.fbx + 3D pistol + realistic Sedan_1999 scale. {animNote}");
        }

        [MenuItem("The Anomaly/Archive (Legacy)/Setup/Fix Car Proportions & Attach Pistol")]
        public static void FixCarAndPistolMenu()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                Debug.LogWarning("[MixamoCharacterSetup] Stop Play Mode first.");
                return;
            }

            PlayerMotor motor = Object.FindAnyObjectByType<PlayerMotor>();
            if (motor != null)
            {
                Animator anim = motor.GetComponentInChildren<Animator>();
                MixamoBipedDriver driver = motor.GetComponent<MixamoBipedDriver>() ?? Undo.AddComponent<MixamoBipedDriver>(motor.gameObject);
                if (anim != null) driver.SetAnimator(anim);
                AttachPistolToPlayer(motor.transform, anim, driver);
            }

            FixSedanProportions();
            EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
            AssetDatabase.SaveAssets();
            Debug.Log("[MixamoCharacterSetup] Updated Sedan_1999 to realistic 1990s full-size sedan scale (5.05m x 2.02m x 1.48m roof) and attached 3D pistol to RightHand. Press Ctrl+S!");
        }

        private static void AttachPistolToPlayer(Transform playerRoot, Animator animator, MixamoBipedDriver driver)
        {
            Transform handParent = (animator != null && animator.isHuman) ? animator.GetBoneTransform(HumanBodyBones.RightHand) : null;
            if (handParent == null) handParent = playerRoot;

            Transform oldPistol = handParent.Find("Pistol_9mm");
            if (oldPistol != null) Object.DestroyImmediate(oldPistol.gameObject);

            GameObject pistol = new GameObject("Pistol_9mm");
            pistol.transform.SetParent(handParent, false);
            // Offset in Mixamo RightHand bone local space so grip sits cleanly in palm
            pistol.transform.localPosition = new Vector3(0.02f, 0.08f, 0.02f);
            pistol.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            // Counter-scale if parent visual was scaled down
            Vector3 lossy = handParent.lossyScale;
            pistol.transform.localScale = new Vector3(
                lossy.x > 0.0001f ? 1f / lossy.x : 1f,
                lossy.y > 0.0001f ? 1f / lossy.y : 1f,
                lossy.z > 0.0001f ? 1f / lossy.z : 1f);

            Material matGun = AssetDatabase.LoadAssetAtPath<Material>("Assets/_Project/Art/Materials/MAT_SteelDark.mat")
                              ?? AssetDatabase.LoadAssetAtPath<Material>("Assets/_Project/Art/Materials/MAT_MatteBlack.mat");
            Material matSight = AssetDatabase.LoadAssetAtPath<Material>("Assets/_Project/Art/Materials/MAT_PhosphorGreen.mat");

            CreateGunPart("Slide", pistol.transform, new Vector3(0f, 0.08f, 0.07f), new Vector3(0.032f, 0.036f, 0.21f), matGun);
            CreateGunPart("Frame", pistol.transform, new Vector3(0f, 0.055f, 0.05f), new Vector3(0.028f, 0.024f, 0.16f), matGun);
            CreateGunPart("Grip", pistol.transform, new Vector3(0f, 0.01f, -0.01f), new Vector3(0.028f, 0.095f, 0.045f), matGun, Quaternion.Euler(-14f, 0f, 0f));
            CreateGunPart("BarrelTip", pistol.transform, new Vector3(0f, 0.08f, 0.18f), new Vector3(0.018f, 0.018f, 0.03f), matGun);
            CreateGunPart("FrontSight", pistol.transform, new Vector3(0f, 0.102f, 0.165f), new Vector3(0.01f, 0.01f, 0.01f), matSight ?? matGun);

            GameObject muzzle = new GameObject("MuzzlePoint");
            muzzle.transform.SetParent(pistol.transform, false);
            muzzle.transform.localPosition = new Vector3(0f, 0.08f, 0.22f);

            DisruptorWeapon weapon = playerRoot.GetComponent<DisruptorWeapon>();
            if (weapon != null)
            {
                weapon.AssignPistolRig(pistol, muzzle.transform);
                SerializedObject wSo = new SerializedObject(weapon);
                wSo.FindProperty("pistolModelRoot").objectReferenceValue = pistol;
                wSo.FindProperty("muzzleTransform").objectReferenceValue = muzzle.transform;
                wSo.FindProperty("bipedDriver").objectReferenceValue = driver;
                wSo.ApplyModifiedPropertiesWithoutUndo();
            }
        }

        private static void CreateGunPart(string name, Transform parent, Vector3 pos, Vector3 scale, Material mat, Quaternion? rot = null)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localRotation = rot ?? Quaternion.identity;
            go.transform.localScale = scale;
            Object.DestroyImmediate(go.GetComponent<Collider>());
            if (mat != null) go.GetComponent<Renderer>().sharedMaterial = mat;
        }

        private static void FixSedanProportions()
        {
            // Real-world 1990s full-size sedan vs 1.78m human:
            // Length ~5.05m (was 4.55m -> x1.11), Width ~2.02m (was 1.98m -> x1.02), Roof ~1.48m (was 1.28m -> x1.15)
            GameObject car = GameObject.Find("Sedan_1999");
            if (car == null) return;

            Transform vis = car.transform.Find("Sedan_Visual");
            if (vis != null)
            {
                Undo.RecordObject(vis, "Scale Sedan_Visual");
                vis.localScale = new Vector3(1.03f, 1.15f, 1.11f);
                vis.localPosition = new Vector3(0f, 0.04f, 0f);
            }

            Transform chassis = car.transform.Find("Chassis");
            if (chassis != null)
            {
                chassis.localPosition = new Vector3(0f, 0.52f, 0f);
                chassis.localScale = new Vector3(2.04f, 0.82f, 4.95f);
            }

            Transform cabin = car.transform.Find("Cabin");
            if (cabin != null)
            {
                cabin.localPosition = new Vector3(0f, 1.18f, -0.22f);
                cabin.localScale = new Vector3(1.78f, 0.68f, 2.45f);
            }

            Vector3[] newAnchors =
            {
                new Vector3(-0.96f, 0.38f, 1.54f),  // FL
                new Vector3(0.96f, 0.38f, 1.54f),   // FR
                new Vector3(-0.96f, 0.38f, -1.54f), // RL
                new Vector3(0.96f, 0.38f, -1.54f)   // RR
            };
            for (int i = 0; i < 4; i++)
            {
                Transform a = car.transform.Find($"WheelAnchor_{i}");
                if (a != null) a.localPosition = newAnchors[i];
                Transform wv = car.transform.Find($"WheelVisual_{i}");
                if (wv != null) wv.localScale = new Vector3(1.06f, 1.06f, 1.06f);
            }

            Transform exitPt = car.transform.Find("ExitPoint");
            if (exitPt != null) exitPt.localPosition = new Vector3(-2.35f, 0.45f, 0f);

            ArcadeCarController ctrl = car.GetComponent<ArcadeCarController>();
            if (ctrl != null)
            {
                SerializedObject so = new SerializedObject(ctrl);
                so.FindProperty("restLength").floatValue = 0.58f;
                so.ApplyModifiedPropertiesWithoutUndo();
            }
        }

        private static void NormalizeAndGround(GameObject visual, float targetHeight)
        {
            Renderer[] renderers = visual.GetComponentsInChildren<Renderer>(true);
            if (renderers.Length == 0) return;

            Bounds b = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; i++) b.Encapsulate(renderers[i].bounds);

            if (b.size.y > 0.05f)
            {
                float scale = targetHeight / b.size.y;
                visual.transform.localScale = Vector3.one * scale;
            }

            // Recompute after scaling and shift bottom to parent y=0
            b = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; i++) b.Encapsulate(renderers[i].bounds);
            float parentY = visual.transform.parent != null ? visual.transform.parent.position.y : 0f;
            float offset = parentY - b.min.y;
            visual.transform.position += Vector3.up * offset;
        }

        private static void ConvertRenderersToURP(GameObject root)
        {
            Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
            if (urpLit == null) return;

            EnsureFolder(ExtractedMatsFolder);

            // Load all extracted Mixamo textures and mark *_Normal textures as NormalMap
            string[] texGuids = AssetDatabase.FindAssets("t:Texture2D", new[] { ExtractedTexFolder });
            var diffuseList = new System.Collections.Generic.List<Texture2D>();
            var normalList = new System.Collections.Generic.List<Texture2D>();

            foreach (string guid in texGuids)
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                string lower = Path.GetFileNameWithoutExtension(path).ToLowerInvariant();
                if (lower.Contains("normal"))
                {
                    TextureImporter ti = AssetImporter.GetAtPath(path) as TextureImporter;
                    if (ti != null && ti.textureType != TextureImporterType.NormalMap)
                    {
                        ti.textureType = TextureImporterType.NormalMap;
                        ti.SaveAndReimport();
                    }
                    Texture2D nTex = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
                    if (nTex != null) normalList.Add(nTex);
                }
                else if (lower.Contains("diffuse") || lower.Contains("albedo") || lower.Contains("basecolor") || lower.Contains("color"))
                {
                    Texture2D dTex = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
                    if (dTex != null) diffuseList.Add(dTex);
                }
            }

            diffuseList.Sort((a, b) => string.CompareOrdinal(a.name, b.name));
            normalList.Sort((a, b) => string.CompareOrdinal(a.name, b.name));

            Renderer[] renderers = root.GetComponentsInChildren<Renderer>(true);
            foreach (Renderer r in renderers)
            {
                Material[] mats = r.sharedMaterials;
                bool modified = false;

                for (int i = 0; i < mats.Length; i++)
                {
                    Material src = mats[i];
                    string srcName = src != null ? src.name : $"{r.name}_{i}";
                    string safeName = string.Join("_", srcName.Split(Path.GetInvalidFileNameChars()));
                    string matPath = $"{ExtractedMatsFolder}/MAT_Mixamo_{safeName}.mat";

                    Material urpMat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
                    if (urpMat == null)
                    {
                        urpMat = new Material(urpLit);
                        AssetDatabase.CreateAsset(urpMat, matPath);
                    }
                    else
                    {
                        urpMat.shader = urpLit;
                    }

                    // Match texture by numeric suffix (e.g. 1001 vs 1002) or fallback to index/hair name
                    string lowerName = (srcName + " " + r.name).ToLowerInvariant();
                    bool isSecondary = lowerName.Contains("1002") || lowerName.Contains("hair") || lowerName.Contains("eyelash") || lowerName.Contains("lash");
                    Texture2D diff = FindMatchingTexture(diffuseList, isSecondary ? "1002" : "1001")
                                     ?? (diffuseList.Count > 0 ? diffuseList[Mathf.Min(isSecondary ? 1 : 0, diffuseList.Count - 1)] : null);
                    Texture2D norm = FindMatchingTexture(normalList, isSecondary ? "1002" : "1001")
                                     ?? (normalList.Count > 0 ? normalList[Mathf.Min(isSecondary ? 1 : 0, normalList.Count - 1)] : null);

                    urpMat.SetColor("_BaseColor", Color.white);
                    if (diff != null) urpMat.SetTexture("_BaseMap", diff);
                    if (norm != null)
                    {
                        urpMat.SetTexture("_BumpMap", norm);
                        urpMat.EnableKeyword("_NORMALMAP");
                    }

                    // Enable alpha clipping on secondary hair/eyelash sheet so edges stay crisp
                    if (isSecondary)
                    {
                        urpMat.SetFloat("_AlphaClip", 1f);
                        urpMat.SetFloat("_Cutoff", 0.35f);
                        urpMat.EnableKeyword("_ALPHATEST_ON");
                    }

                    urpMat.SetFloat("_Smoothness", 0.22f);
                    EditorUtility.SetDirty(urpMat);

                    mats[i] = urpMat;
                    modified = true;
                }

                if (modified)
                {
                    r.sharedMaterials = mats;
                }
            }
        }

        private static Texture2D FindMatchingTexture(System.Collections.Generic.List<Texture2D> list, string token)
        {
            foreach (Texture2D t in list)
            {
                if (t != null && t.name.ToLowerInvariant().Contains(token)) return t;
            }
            return null;
        }

        private static RuntimeAnimatorController BuildOrFindController(Avatar avatar)
        {
            AnimationClip idle = FindClip("idle");
            AnimationClip walk = FindClip("walk");
            AnimationClip run = FindClip("run");

            // Fallback: check if character.fbx itself contains an embedded animation clip
            if (idle == null) idle = FindEmbeddedClip(CharacterFbxPath);
            if (idle == null && walk == null && run == null) return null;

            AnimatorController controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath);
            if (controller != null) AssetDatabase.DeleteAsset(ControllerPath);

            controller = AnimatorController.CreateAnimatorControllerAtPath(ControllerPath);
            controller.AddParameter("Speed", AnimatorControllerParameterType.Float);
            controller.AddParameter("IsGrounded", AnimatorControllerParameterType.Bool);

            AnimatorStateMachine sm = controller.layers[0].stateMachine;
            AnimatorState idleState = sm.AddState("Idle");
            idleState.motion = idle ?? walk ?? run;
            sm.defaultState = idleState;

            if (walk != null)
            {
                AnimatorState walkState = sm.AddState("Walk");
                walkState.motion = walk;

                var toWalk = idleState.AddTransition(walkState);
                toWalk.hasExitTime = false;
                toWalk.duration = 0.12f;
                toWalk.AddCondition(AnimatorConditionMode.Greater, 0.25f, "Speed");

                var toIdle = walkState.AddTransition(idleState);
                toIdle.hasExitTime = false;
                toIdle.duration = 0.12f;
                toIdle.AddCondition(AnimatorConditionMode.Less, 0.2f, "Speed");

                if (run != null)
                {
                    AnimatorState runState = sm.AddState("Run");
                    runState.motion = run;

                    var toRun = walkState.AddTransition(runState);
                    toRun.hasExitTime = false;
                    toRun.duration = 0.12f;
                    toRun.AddCondition(AnimatorConditionMode.Greater, 6.2f, "Speed");

                    var toWalkBack = runState.AddTransition(walkState);
                    toWalkBack.hasExitTime = false;
                    toWalkBack.duration = 0.12f;
                    toWalkBack.AddCondition(AnimatorConditionMode.Less, 5.8f, "Speed");
                }
            }
            else if (run != null)
            {
                AnimatorState runState = sm.AddState("Run");
                runState.motion = run;

                var toRun = idleState.AddTransition(runState);
                toRun.hasExitTime = false;
                toRun.duration = 0.12f;
                toRun.AddCondition(AnimatorConditionMode.Greater, 0.25f, "Speed");

                var toIdle = runState.AddTransition(idleState);
                toIdle.hasExitTime = false;
                toIdle.duration = 0.12f;
                toIdle.AddCondition(AnimatorConditionMode.Less, 0.2f, "Speed");
            }

            EditorUtility.SetDirty(controller);
            return controller;
        }

        private static AnimationClip FindClip(string keyword)
        {
            string[] files = Directory.GetFiles(CharactersFolder, "*.fbx");
            foreach (string f in files)
            {
                string fileName = Path.GetFileNameWithoutExtension(f).ToLowerInvariant();
                if (fileName == "character") continue;
                if (!fileName.Contains(keyword)) continue;

                string assetPath = f.Replace("\\", "/");
                ConfigureAnimationClipLoop(assetPath);
                AnimationClip clip = FindEmbeddedClip(assetPath);
                if (clip != null) return clip;
            }
            return null;
        }

        private static AnimationClip FindEmbeddedClip(string assetPath)
        {
            Object[] assets = AssetDatabase.LoadAllAssetsAtPath(assetPath);
            foreach (Object obj in assets)
            {
                if (obj is AnimationClip clip && !clip.name.StartsWith("__preview__"))
                {
                    return clip;
                }
            }
            return null;
        }

        private static void ConfigureAnimationClipLoop(string assetPath)
        {
            ModelImporter importer = AssetImporter.GetAtPath(assetPath) as ModelImporter;
            if (importer == null) return;

            bool changed = false;
            if (importer.animationType != ModelImporterAnimationType.Human)
            {
                importer.animationType = ModelImporterAnimationType.Human;
                changed = true;
            }

            ModelImporterClipAnimation[] clips = importer.defaultClipAnimations;
            if (clips != null && clips.Length > 0)
            {
                for (int i = 0; i < clips.Length; i++)
                {
                    clips[i].loopTime = true;
                }
                importer.clipAnimations = clips;
                changed = true;
            }

            if (changed) importer.SaveAndReimport();
        }

        private static void ClampExtractedTexturesForWebGL(string folder, int maxSize)
        {
            string[] guids = AssetDatabase.FindAssets("t:Texture2D", new[] { folder });
            foreach (string guid in guids)
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                TextureImporter ti = AssetImporter.GetAtPath(path) as TextureImporter;
                if (ti == null) continue;
                if (ti.maxTextureSize > maxSize)
                {
                    ti.maxTextureSize = maxSize;
                    ti.textureCompression = TextureImporterCompression.Compressed;
                    ti.SaveAndReimport();
                }
            }
        }

        private static void EnsureFolder(string path)
        {
            if (!Directory.Exists(path)) Directory.CreateDirectory(path);
        }
    }
}
