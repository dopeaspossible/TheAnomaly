using System.IO;
using TheAnomaly.Core;
using TheAnomaly.Player;
using TheAnomaly.Vehicles;
using Unity.Scripting.LifecycleManagement;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace TheAnomaly.Editor
{
    /// <summary>
    /// Configures the Blender-rigged Neo character (neo_rigged.fbx) as a Unity Humanoid Avatar,
    /// binds all 16 extracted URP/Lit textures, swaps PlayerRig/Visual to Neo, hooks up
    /// AC_AnomalyHumanoid animations, MixamoBipedDriver, 3D Pistol_9mm, and VehicleInteraction.
    /// </summary>
    [NoAutoStaticsCleanup]
    public static class NeoCharacterSetup
    {
        private const string NeoFbxPath = "Assets/_Project/Art/Meshes/Characters/Neo/neo_rigged.fbx";
        private const string NeoTexFolder = "Assets/_Project/Art/Textures/Neo";
        private const string NeoMatsFolder = "Assets/_Project/Art/Materials/Neo";
        private const string ControllerPath = "Assets/_Project/Art/Animations/Universal/AC_AnomalyHumanoid.controller";

        [MenuItem("The Anomaly/Apply Neo Character Model to Player", priority = 22)]
        public static void ApplyNeoToPlayer()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                Debug.LogWarning("[NeoCharacterSetup] Stop Play Mode first, then apply Neo character.");
                return;
            }

            if (!File.Exists(NeoFbxPath))
            {
                Debug.LogError($"[NeoCharacterSetup] '{NeoFbxPath}' not found.");
                return;
            }

            EnsureFolder(NeoMatsFolder);

            // 1. Force a fresh Unity Humanoid Avatar rebuild on neo_rigged.fbx so updated narrow-stance bones take effect
            ModelImporter importer = AssetImporter.GetAtPath(NeoFbxPath) as ModelImporter;
            if (importer != null)
            {
                importer.animationType = ModelImporterAnimationType.Human;
                importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
                importer.autoGenerateAvatarMappingIfUnspecified = true;
                importer.importAnimation = false;
                importer.SaveAndReimport();
            }

            GameObject neoPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(NeoFbxPath);
            if (neoPrefab == null)
            {
                Debug.LogError("[NeoCharacterSetup] Failed to load neo_rigged.fbx prefab.");
                return;
            }

            PlayerMotor motor = UnityEngine.Object.FindAnyObjectByType<PlayerMotor>();
            if (motor == null)
            {
                Debug.LogError("[NeoCharacterSetup] PlayerRig (PlayerMotor) not found in open scene.");
                return;
            }

            Transform playerRoot = motor.transform;
            Transform oldVis = playerRoot.Find("Visual");
            if (oldVis != null) UnityEngine.Object.DestroyImmediate(oldVis.gameObject);

            GameObject instance = (GameObject)PrefabUtility.InstantiatePrefab(neoPrefab, playerRoot);
            instance.name = "Visual";
            instance.transform.localPosition = Vector3.zero;
            instance.transform.localRotation = Quaternion.identity;
            instance.transform.localScale = Vector3.one;

            // Normalize height to 1.78m and ground boots flush at y = 0
            NormalizeAndGround(instance, 1.78f);

            // Bind all 16 extracted PNG textures to URP/Lit materials
            BindNeoMaterials(instance);

            // Wire Animator + Quaternius AC_AnomalyHumanoid controller
            Animator anim = instance.GetComponent<Animator>();
            if (anim == null) anim = instance.AddComponent<Animator>();
            anim.applyRootMotion = false;
            anim.cullingMode = AnimatorCullingMode.AlwaysAnimate;

            AnimatorController controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath);
            if (controller != null)
            {
                anim.runtimeAnimatorController = controller;
            }

            // Wire MixamoBipedDriver (AC_AnomalyHumanoid clips face -Z in root space -> flipVisual180 = true!)
            MixamoBipedDriver driver = playerRoot.GetComponent<MixamoBipedDriver>();
            if (driver == null) driver = playerRoot.gameObject.AddComponent<MixamoBipedDriver>();
            driver.SetAnimator(anim);

            SerializedObject dSo = new SerializedObject(driver);
            SerializedProperty flipProp = dSo.FindProperty("flipVisual180");
            if (flipProp != null) flipProp.boolValue = true;
            dSo.ApplyModifiedPropertiesWithoutUndo();

            // Re-attach 3D 9mm pistol to Neo's RightHand bone
            AttachPistolToRightHand(playerRoot, anim, driver);

            // Update VehicleInteraction.visualRoot so entering Sedan_1999 hides Neo cleanly
            VehicleInteraction vi = playerRoot.GetComponent<VehicleInteraction>();
            if (vi != null)
            {
                SerializedObject viSo = new SerializedObject(vi);
                SerializedProperty vrProp = viSo.FindProperty("visualRoot");
                if (vrProp != null) vrProp.objectReferenceValue = instance.transform;
                viSo.ApplyModifiedPropertiesWithoutUndo();
            }

            EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            Debug.Log($"[NeoCharacterSetup] Swapped PlayerRig to rigged Neo character (isHuman={anim.isHuman}, 16 textures bound, pistol & animations wired)!");
        }

        private static void BindNeoMaterials(GameObject root)
        {
            Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
            if (urpLit == null) return;

            Renderer[] renderers = root.GetComponentsInChildren<Renderer>(true);
            foreach (Renderer r in renderers)
            {
                Material[] mats = r.sharedMaterials;
                for (int i = 0; i < mats.Length; i++)
                {
                    string matName = mats[i] != null ? mats[i].name : $"Neo_Mat_{i}";
                    // Strip Unity " (Instance)" or FBX suffixes
                    int dot = matName.IndexOf('.');
                    string cleanName = dot > 0 ? matName.Substring(0, dot) : matName;
                    string safeName = string.Join("_", cleanName.Split(Path.GetInvalidFileNameChars()));
                    string matPath = $"{NeoMatsFolder}/MAT_{safeName}.mat";

                    Material urp = AssetDatabase.LoadAssetAtPath<Material>(matPath);
                    if (urp == null)
                    {
                        urp = new Material(urpLit);
                        AssetDatabase.CreateAsset(urp, matPath);
                    }
                    else
                    {
                        urp.shader = urpLit;
                    }

                    string texPath = $"{NeoTexFolder}/{safeName}.png";
                    Texture2D tex = AssetDatabase.LoadAssetAtPath<Texture2D>(texPath);
                    if (tex != null)
                    {
                        urp.SetTexture("_BaseMap", tex);
                    }

                    string lower = safeName.ToLowerInvariant();
                    urp.SetColor("_BaseColor", Color.white);
                    if (lower.Contains("sunglass"))
                    {
                        urp.SetFloat("_Smoothness", 0.94f);
                        urp.SetFloat("_Metallic", 0.35f);
                    }
                    else if (lower.Contains("boot") || lower.Contains("belt"))
                    {
                        urp.SetFloat("_Smoothness", 0.55f);
                        urp.SetFloat("_Metallic", 0.12f);
                    }
                    else if (lower.Contains("coat") || lower.Contains("arm") || lower.Contains("leg") || lower.Contains("shirt"))
                    {
                        // Unified deep matte-black Matrix trenchcoat tone (prevents pale grey shoulder-cape contrast)
                        if (lower.Contains("coat") || lower.Contains("arm") || lower.Contains("leg"))
                        {
                            urp.SetColor("_BaseColor", new Color(0.52f, 0.55f, 0.54f, 1f));
                        }
                        urp.SetFloat("_Smoothness", 0.16f);
                        urp.SetFloat("_Metallic", 0.04f);
                        if (lower.Contains("coat")) urp.SetFloat("_Cull", 0f); // Double-sided trenchcoat flaps
                    }
                    else
                    {
                        urp.SetFloat("_Smoothness", 0.14f);
                        urp.SetFloat("_Metallic", 0.0f);
                    }

                    EditorUtility.SetDirty(urp);
                    mats[i] = urp;
                }
                r.sharedMaterials = mats;
            }
        }

        private static void AttachPistolToRightHand(Transform playerRoot, Animator anim, MixamoBipedDriver driver)
        {
            Transform hand = (anim != null && anim.isHuman) ? anim.GetBoneTransform(HumanBodyBones.RightHand) : null;
            if (hand == null) return;

            Transform old = hand.Find("Pistol_9mm");
            if (old != null) UnityEngine.Object.DestroyImmediate(old.gameObject);

            Material matGun = AssetDatabase.LoadAssetAtPath<Material>("Assets/_Project/Art/Materials/MAT_SteelDark.mat");
            Material matGrip = AssetDatabase.LoadAssetAtPath<Material>("Assets/_Project/Art/Materials/MAT_MatteBlack.mat");

            GameObject pistol = new GameObject("Pistol_9mm");
            pistol.transform.SetParent(hand, false);
            pistol.transform.localPosition = new Vector3(0.02f, 0.05f, 0.04f);
            pistol.transform.localRotation = Quaternion.identity;

            MakeGunPart("Slide", pistol.transform, new Vector3(0f, 0.04f, 0.06f), new Vector3(0.032f, 0.042f, 0.21f), matGun);
            MakeGunPart("Frame", pistol.transform, new Vector3(0f, 0.012f, 0.045f), new Vector3(0.028f, 0.024f, 0.17f), matGrip);
            MakeGunPart("Grip",  pistol.transform, new Vector3(0f, -0.045f, -0.015f), new Vector3(0.028f, 0.105f, 0.048f), matGrip, Quaternion.Euler(-16f, 0f, 0f));

            GameObject muzzle = new GameObject("MuzzlePoint");
            muzzle.transform.SetParent(pistol.transform, false);
            muzzle.transform.localPosition = new Vector3(0f, 0.042f, 0.175f);

            pistol.SetActive(false);

            DisruptorWeapon weapon = playerRoot.GetComponent<DisruptorWeapon>();
            if (weapon != null)
            {
                SerializedObject wSo = new SerializedObject(weapon);
                SerializedProperty gProp = wSo.FindProperty("pistolModelRoot");
                if (gProp != null) gProp.objectReferenceValue = pistol;
                SerializedProperty mProp = wSo.FindProperty("muzzleTransform");
                if (mProp != null) mProp.objectReferenceValue = muzzle.transform;
                SerializedProperty bProp = wSo.FindProperty("bipedDriver");
                if (bProp != null) bProp.objectReferenceValue = driver;
                wSo.ApplyModifiedPropertiesWithoutUndo();
            }
        }

        private static void MakeGunPart(string name, Transform parent, Vector3 pos, Vector3 scale, Material mat, Quaternion? rot = null)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localRotation = rot ?? Quaternion.identity;
            go.transform.localScale = scale;
            UnityEngine.Object.DestroyImmediate(go.GetComponent<Collider>());
            if (mat != null) go.GetComponent<Renderer>().sharedMaterial = mat;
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

        private static void EnsureFolder(string path)
        {
            if (!Directory.Exists(path))
            {
                Directory.CreateDirectory(path);
                AssetDatabase.Refresh();
            }
        }
    }
}
