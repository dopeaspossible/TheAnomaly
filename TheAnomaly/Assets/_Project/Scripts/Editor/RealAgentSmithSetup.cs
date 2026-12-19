using System.Collections.Generic;
using System.IO;
using TheAnomaly.Core;
using TheAnomaly.Simulation;
using Unity.Scripting.LifecycleManagement;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace TheAnomaly.Editor
{
    /// <summary>
    /// Installs the full Character Creator Agent Smith model (agent_smith_01.fbx) with built-in
    /// Hugo Weaving likeness, classic side-part hair (alpha-cutout packed from Opacity PNG),
    /// tailored suit, white shirt, black necktie, pants, leather shoes, and Matrix Reloaded sunglasses.
    /// Configures a Unity Humanoid Avatar mapped to its UE4/CC4 skeleton so all Quaternius
    /// animations, pursuit AI, and GTA IV ragdoll work seamlessly.
    /// </summary>
    [NoAutoStaticsCleanup]
    public static class RealAgentSmithSetup
    {
        private const string SmithFbxPath = "Assets/_Project/Art/Meshes/Characters/AgentSmith/agent_smith_01.fbx";
        private const string SmithTexFolder = "Assets/_Project/Art/Textures/AgentSmith";
        private const string SmithMatsFolder = "Assets/_Project/Art/Materials/AgentSmith";
        private const string ControllerPath = "Assets/_Project/Art/Animations/Universal/AC_AnomalyHumanoid.controller";
        private const string AgentsRootName = "Matrix_Agents";

        private static readonly (string humanName, string boneName)[] Ue4HumanoidMap =
        {
            ("Hips", "pelvis"),
            ("Spine", "spine_01"),
            ("Chest", "spine_02"),
            ("UpperChest", "spine_03"),
            ("Neck", "neck_01"),
            ("Head", "head"),
            ("LeftShoulder", "clavicle_l"),
            ("LeftUpperArm", "upperarm_l"),
            ("LeftLowerArm", "lowerarm_l"),
            ("LeftHand", "hand_l"),
            ("RightShoulder", "clavicle_r"),
            ("RightUpperArm", "upperarm_r"),
            ("RightLowerArm", "lowerarm_r"),
            ("RightHand", "hand_r"),
            ("LeftUpperLeg", "thigh_l"),
            ("LeftLowerLeg", "calf_l"),
            ("LeftFoot", "foot_l"),
            ("LeftToes", "ball_l"),
            ("RightUpperLeg", "thigh_r"),
            ("RightLowerLeg", "calf_r"),
            ("RightFoot", "foot_r"),
            ("RightToes", "ball_r")
        };

        [MenuItem("The Anomaly/Wire Agent Smith Morph on Pedestrians", priority = 23)]
        public static void WireAgentMorphOnPedestrians()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                Debug.LogWarning("[RealAgentSmithSetup] Stop Play Mode first, then wire Agent Smith morph.");
                return;
            }

            if (!File.Exists(SmithFbxPath))
            {
                Debug.LogError($"[RealAgentSmithSetup] '{SmithFbxPath}' not found.");
                return;
            }

            EnsureFolder(SmithMatsFolder);
            EnsureFolder(SmithTexFolder);

            ConfigureTextures();
            Texture2D hairRgba = LoadTex("Hair_Transparency_RGBA.png");
            if (hairRgba == null) hairRgba = PackAlphaTexture("Hair_Transparency_Diffuse.png", "Hair_Transparency_Opacity.png", "Hair_Transparency_RGBA.png");
            Texture2D scalpRgba = LoadTex("Scalp_Transparency_RGBA.png");
            if (scalpRgba == null) scalpRgba = PackAlphaTexture("Scalp_Transparency_Diffuse.png", "Scalp_Transparency_Opacity.png", "Scalp_Transparency_RGBA.png");

            ConfigureHumanoidImporter();

            GameObject smithPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(SmithFbxPath);
            if (smithPrefab == null)
            {
                Debug.LogError("[RealAgentSmithSetup] Failed to load agent_smith_01.fbx prefab.");
                return;
            }

            AnimatorController controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath);

            // 1. Remove any standalone idle patrolling Matrix_Agents (only activated/possessed pedestrians become Agent Smith!)
            GameObject oldAgents = GameObject.Find(AgentsRootName);
            if (oldAgents != null) UnityEngine.Object.DestroyImmediate(oldAgents);

            // 2. For every regular pedestrian NPC, keep their original Mixamo model active, remove loose shades,
            //    and attach an INACTIVE pre-configured CC4 AgentSmith_Visual that morphs in only when possessed!
            NPCStateMachine[] npcs = UnityEngine.Object.FindObjectsByType<NPCStateMachine>();
            int wired = 0;
            foreach (NPCStateMachine npc in npcs)
            {
                if (npc == null) continue;
                Transform root = npc.transform;

                Transform pedVis = root.Find("Visual");
                if (pedVis == null) continue;
                pedVis.gameObject.SetActive(true);

                // Clean any old procedural Agent_Accessories from the regular pedestrian's head
                foreach (Transform t in pedVis.GetComponentsInChildren<Transform>(true))
                {
                    if (t != null && t.name == "Agent_Accessories")
                    {
                        UnityEngine.Object.DestroyImmediate(t.gameObject);
                        break;
                    }
                }

                // Remove any previous AgentSmith_Visual
                Transform oldSmith = root.Find("AgentSmith_Visual");
                if (oldSmith != null) UnityEngine.Object.DestroyImmediate(oldSmith.gameObject);

                GameObject smithVis = (GameObject)PrefabUtility.InstantiatePrefab(smithPrefab, root);
                smithVis.name = "AgentSmith_Visual";
                smithVis.transform.localPosition = Vector3.zero;
                smithVis.transform.localRotation = Quaternion.identity;
                smithVis.transform.localScale = Vector3.one;

                foreach (Renderer r in smithVis.GetComponentsInChildren<Renderer>(true))
                {
                    string rn = r.name.ToLowerInvariant();
                    if (rn.Contains("eyeocclusion") || rn.Contains("tearline"))
                    {
                        r.enabled = false;
                    }
                }

                NormalizeAndGround(smithVis, 1.82f);
                BindSmithMaterials(smithVis, hairRgba, scalpRgba);

                Animator sAnim = smithVis.GetComponent<Animator>();
                if (sAnim == null) sAnim = smithVis.AddComponent<Animator>();
                if (controller != null) sAnim.runtimeAnimatorController = controller;
                sAnim.applyRootMotion = false;
                sAnim.cullingMode = AnimatorCullingMode.CullUpdateTransforms;

                // Keep inactive until this pedestrian is possessed/activated!
                smithVis.SetActive(false);

                SerializedObject so = new SerializedObject(npc);
                SerializedProperty pedProp = so.FindProperty("pedestrianVisualRoot");
                if (pedProp != null) pedProp.objectReferenceValue = pedVis.gameObject;
                SerializedProperty agProp = so.FindProperty("agentVisualRoot");
                if (agProp != null) agProp.objectReferenceValue = smithVis;
                SerializedProperty accProp = so.FindProperty("agentAccessoriesRoot");
                if (accProp != null) accProp.objectReferenceValue = null;
                SerializedProperty alwaysProp = so.FindProperty("alwaysAgent");
                if (alwaysProp != null) alwaysProp.boolValue = false;
                so.ApplyModifiedPropertiesWithoutUndo();

                EditorUtility.SetDirty(npc);
                wired++;
            }

            EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            Debug.Log($"[RealAgentSmithSetup] Removed standalone Matrix_Agents. Wired {wired} regular pedestrians to morph into CC4 Agent Smith ONLY when possessed/activated!");
        }

        [MenuItem("The Anomaly/Archive (Legacy)/Setup/Apply Realistic CC4 Agent Smith Model")]
        public static void ApplyRealAgentSmith()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                Debug.LogWarning("[RealAgentSmithSetup] Stop Play Mode first, then apply Agent Smith.");
                return;
            }

            if (!File.Exists(SmithFbxPath))
            {
                Debug.LogError($"[RealAgentSmithSetup] '{SmithFbxPath}' not found.");
                return;
            }

            EnsureFolder(SmithMatsFolder);
            EnsureFolder(SmithTexFolder);

            // 1. Configure Agent Smith textures (cap to 1024px for fast WebGL, mark *_Normal as NormalMap)
            ConfigureTextures();

            // 2. Pack Hair & Scalp alpha cutout textures (Diffuse RGB + Opacity R)
            Texture2D hairRgba = PackAlphaTexture("Hair_Transparency_Diffuse.png", "Hair_Transparency_Opacity.png", "Hair_Transparency_RGBA.png");
            Texture2D scalpRgba = PackAlphaTexture("Scalp_Transparency_Diffuse.png", "Scalp_Transparency_Opacity.png", "Scalp_Transparency_RGBA.png");

            // 3. Configure FBX as Humanoid with explicit UE4/CC4 bone mapping
            ConfigureHumanoidImporter();

            GameObject smithPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(SmithFbxPath);
            if (smithPrefab == null)
            {
                Debug.LogError("[RealAgentSmithSetup] Failed to load agent_smith_01.fbx prefab.");
                return;
            }

            AnimatorController controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath);

            // 4. Replace Matrix_Agents (Agent_Smith_01 & Agent_Jones_02) with the real CC4 Agent Smith model
            GameObject oldAgents = GameObject.Find(AgentsRootName);
            if (oldAgents != null) UnityEngine.Object.DestroyImmediate(oldAgents);

            GameObject agentsRoot = new GameObject(AgentsRootName);

            var configs = new (string name, Vector3[] loop)[]
            {
                (
                    "Agent_Smith_01",
                    new[]
                    {
                        new Vector3(-11.0f, 0.16f, -24.0f),
                        new Vector3(-11.0f, 0.16f, -10.5f),
                        new Vector3( 11.0f, 0.16f, -10.5f),
                        new Vector3( 11.0f, 0.16f, -34.0f),
                        new Vector3(-11.0f, 0.16f, -34.0f)
                    }
                ),
                (
                    "Agent_Jones_02",
                    new[]
                    {
                        new Vector3( 11.0f, 0.16f,  16.0f),
                        new Vector3(-11.0f, 0.16f,  16.0f),
                        new Vector3(-11.0f, 0.16f,  38.0f),
                        new Vector3( 11.0f, 0.16f,  38.0f)
                    }
                )
            };

            bool anyHuman = false;
            foreach (var cfg in configs)
            {
                anyHuman |= SpawnAgent(agentsRoot.transform, cfg.name, cfg.loop, smithPrefab, controller, hairRgba, scalpRgba);
            }

            EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            Debug.Log($"[RealAgentSmithSetup] Installed realistic CC4 Agent Smith on Agent_Smith_01 & Agent_Jones_02 (isHuman={anyHuman})!");
        }

        private static void ConfigureHumanoidImporter()
        {
            ModelImporter importer = AssetImporter.GetAtPath(SmithFbxPath) as ModelImporter;
            if (importer == null) return;

            importer.animationType = ModelImporterAnimationType.Human;
            importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            importer.importAnimation = false;
            importer.meshCompression = ModelImporterMeshCompression.Medium;
            importer.SaveAndReimport();

            // Check if Unity auto-mapped; if not valid, apply explicit UE4/CC4 bone map
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(SmithFbxPath);
            Animator checkAnim = prefab != null ? prefab.GetComponentInChildren<Animator>() : null;
            if (checkAnim != null && checkAnim.isHuman && checkAnim.avatar != null && checkAnim.avatar.isValid)
            {
                return;
            }

            HumanDescription hd = importer.humanDescription;
            var mapped = new List<HumanBone>();
            var existingBones = new HashSet<string>();
            if (hd.skeleton != null)
            {
                foreach (var sb in hd.skeleton) existingBones.Add(sb.name);
            }

            foreach (var (humanName, boneName) in Ue4HumanoidMap)
            {
                if (existingBones.Count == 0 || existingBones.Contains(boneName))
                {
                    HumanBone hb = new HumanBone
                    {
                        humanName = humanName,
                        boneName = boneName,
                        limit = new HumanLimit { useDefaultValues = true }
                    };
                    mapped.Add(hb);
                }
            }

            if (mapped.Count >= 15)
            {
                hd.human = mapped.ToArray();
                importer.humanDescription = hd;
                importer.SaveAndReimport();
            }
        }

        private static bool SpawnAgent(
            Transform parent,
            string agentName,
            Vector3[] waypoints,
            GameObject smithPrefab,
            AnimatorController controller,
            Texture2D hairRgba,
            Texture2D scalpRgba)
        {
            GameObject go = new GameObject(agentName);
            go.transform.SetParent(parent, false);
            go.transform.position = waypoints[0];

            NavMeshAgent nav = go.AddComponent<NavMeshAgent>();
            nav.radius = 0.38f;
            nav.height = 1.84f;
            nav.speed = 2.4f;
            nav.angularSpeed = 360f;
            nav.acceleration = 10f;
            nav.baseOffset = -0.02f;

            CapsuleCollider col = go.AddComponent<CapsuleCollider>();
            col.radius = 0.38f;
            col.height = 1.84f;
            col.center = new Vector3(0f, 0.92f, 0f);

            NPCStateMachine npc = go.AddComponent<NPCStateMachine>();
            go.AddComponent<AgentDaemonAI>();
            go.AddComponent<HumanoidRagdollController>();

            GameObject visual = (GameObject)PrefabUtility.InstantiatePrefab(smithPrefab, go.transform);
            visual.name = "Visual";
            visual.transform.localPosition = Vector3.zero;
            visual.transform.localRotation = Quaternion.identity;
            visual.transform.localScale = Vector3.one;

            // Hide CC4 eye-occlusion & tearline helper shells (they render opaque white without Reallusion shaders)
            foreach (Renderer r in visual.GetComponentsInChildren<Renderer>(true))
            {
                string rn = r.name.ToLowerInvariant();
                if (rn.Contains("eyeocclusion") || rn.Contains("tearline"))
                {
                    r.enabled = false;
                }
            }

            NormalizeAndGround(visual, 1.82f);
            BindSmithMaterials(visual, hairRgba, scalpRgba);

            Animator anim = visual.GetComponent<Animator>();
            if (anim == null) anim = visual.AddComponent<Animator>();
            if (controller != null) anim.runtimeAnimatorController = controller;
            anim.applyRootMotion = false;
            anim.cullingMode = AnimatorCullingMode.CullUpdateTransforms;

            MixamoBipedDriver driver = go.AddComponent<MixamoBipedDriver>();
            driver.SetAnimator(anim);

            SerializedObject dSo = new SerializedObject(driver);
            SerializedProperty flipProp = dSo.FindProperty("flipVisual180");
            if (flipProp != null) flipProp.boolValue = true;
            dSo.ApplyModifiedPropertiesWithoutUndo();

            // Leave coatRenderers empty so AgentPossession NEVER overwrites the multi-material CC4 Agent Smith!
            SerializedObject so = new SerializedObject(npc);
            SerializedProperty alwaysProp = so.FindProperty("alwaysAgent");
            if (alwaysProp != null) alwaysProp.boolValue = true;
            SerializedProperty wpProp = so.FindProperty("waypoints");
            if (wpProp != null)
            {
                wpProp.arraySize = waypoints.Length;
                for (int i = 0; i < waypoints.Length; i++)
                {
                    wpProp.GetArrayElementAtIndex(i).vector3Value = waypoints[i];
                }
            }
            so.ApplyModifiedPropertiesWithoutUndo();

            EditorUtility.SetDirty(go);
            return anim.isHuman;
        }

        private static void BindSmithMaterials(GameObject root, Texture2D hairRgba, Texture2D scalpRgba)
        {
            Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
            if (urpLit == null) return;

            foreach (Renderer r in root.GetComponentsInChildren<Renderer>(true))
            {
                if (!r.enabled) continue;
                Material[] mats = r.sharedMaterials;
                for (int i = 0; i < mats.Length; i++)
                {
                    string rawName = mats[i] != null ? mats[i].name : $"{r.name}_{i}";
                    int dot = rawName.IndexOf('.');
                    string cleanName = dot > 0 ? rawName.Substring(0, dot) : rawName;
                    string safeName = string.Join("_", cleanName.Split(Path.GetInvalidFileNameChars()));
                    string lower = safeName.ToLowerInvariant();
                    string matPath = $"{SmithMatsFolder}/MAT_Smith_{safeName}.mat";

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

                    urp.SetColor("_BaseColor", Color.white);
                    urp.SetFloat("_Smoothness", 0.22f);
                    urp.SetFloat("_Metallic", 0f);
                    urp.SetFloat("_AlphaClip", 0f);
                    urp.DisableKeyword("_ALPHATEST_ON");
                    urp.SetFloat("_Cull", 2f);

                    if (lower.Contains("lenses"))
                    {
                        urp.SetColor("_BaseColor", new Color(0.02f, 0.03f, 0.03f, 1f));
                        urp.SetFloat("_Smoothness", 0.96f);
                        urp.SetFloat("_Metallic", 0.35f);
                    }
                    else if (lower.Contains("metal"))
                    {
                        urp.SetColor("_BaseColor", new Color(0.72f, 0.76f, 0.75f, 1f));
                        urp.SetFloat("_Smoothness", 0.88f);
                        urp.SetFloat("_Metallic", 0.92f);
                    }
                    else if (lower.Contains("temple_pad"))
                    {
                        urp.SetColor("_BaseColor", new Color(0.06f, 0.07f, 0.07f, 1f));
                        urp.SetFloat("_Smoothness", 0.45f);
                    }
                    else if (lower.Contains("nosepad"))
                    {
                        urp.SetColor("_BaseColor", new Color(0.76f, 0.80f, 0.78f, 1f));
                        urp.SetFloat("_Smoothness", 0.65f);
                    }
                    else if (lower.Contains("hair_transparency") && hairRgba != null)
                    {
                        urp.SetTexture("_BaseMap", hairRgba);
                        urp.SetFloat("_AlphaClip", 1f);
                        urp.SetFloat("_Cutoff", 0.35f);
                        urp.EnableKeyword("_ALPHATEST_ON");
                        urp.SetFloat("_Cull", 0f);
                        urp.SetFloat("_Smoothness", 0.24f);
                    }
                    else if (lower.Contains("scalp_transparency") && scalpRgba != null)
                    {
                        urp.SetTexture("_BaseMap", scalpRgba);
                        urp.SetFloat("_AlphaClip", 1f);
                        urp.SetFloat("_Cutoff", 0.35f);
                        urp.EnableKeyword("_ALPHATEST_ON");
                        urp.SetFloat("_Cull", 0f);
                    }
                    else if (lower.Contains("eyelash"))
                    {
                        Texture2D d = LoadTex("Std_Eyelash_Diffuse.png");
                        if (d != null) urp.SetTexture("_BaseMap", d);
                        urp.SetColor("_BaseColor", new Color(0.10f, 0.09f, 0.08f, 1f));
                    }
                    else
                    {
                        // Match Diffuse & Normal textures by exact CC4 material prefix
                        Texture2D diff = LoadTex($"{safeName}_Diffuse.png");
                        if (diff == null && lower.Contains("cornea_l")) diff = LoadTex("Std_Eye_L_Diffuse.png");
                        if (diff == null && lower.Contains("cornea_r")) diff = LoadTex("Std_Eye_R_Diffuse.png");
                        Texture2D norm = LoadTex($"{safeName}_Normal.png");

                        if (diff != null) urp.SetTexture("_BaseMap", diff);
                        if (norm != null)
                        {
                            urp.SetTexture("_BumpMap", norm);
                            urp.SetFloat("_BumpScale", 0.85f);
                            urp.EnableKeyword("_NORMALMAP");
                        }

                        if (lower.Contains("shoes")) { urp.SetFloat("_Smoothness", 0.62f); urp.SetFloat("_Metallic", 0.1f); }
                        else if (lower.Contains("suit") || lower.Contains("pant")) { urp.SetFloat("_Smoothness", 0.18f); }
                        else if (lower.Contains("necktie")) { urp.SetFloat("_Smoothness", 0.36f); }
                        else if (lower.Contains("skin")) { urp.SetFloat("_Smoothness", 0.24f); }
                        else if (lower.Contains("eye") || lower.Contains("cornea")) { urp.SetFloat("_Smoothness", 0.90f); }
                    }

                    EditorUtility.SetDirty(urp);
                    mats[i] = urp;
                }
                r.sharedMaterials = mats;
            }
        }

        private static Texture2D PackAlphaTexture(string diffFile, string opacFile, string outFile)
        {
            string outPath = $"{SmithTexFolder}/{outFile}";
            string diffPath = $"{SmithTexFolder}/{diffFile}";
            string opacPath = $"{SmithTexFolder}/{opacFile}";
            if (!File.Exists(diffPath)) return null;

            Texture2D d = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            d.LoadImage(File.ReadAllBytes(diffPath));

            Texture2D o = null;
            if (File.Exists(opacPath))
            {
                o = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                o.LoadImage(File.ReadAllBytes(opacPath));
            }

            const int size = 512;
            Color32[] dp = d.GetPixels32();
            Color32[] op = o != null ? o.GetPixels32() : null;
            Color32[] res = new Color32[size * size];

            for (int y = 0; y < size; y++)
            {
                float v = y / (float)(size - 1);
                int dy = Mathf.Clamp(Mathf.RoundToInt(v * (d.height - 1)), 0, d.height - 1);
                int oy = o != null ? Mathf.Clamp(Mathf.RoundToInt(v * (o.height - 1)), 0, o.height - 1) : 0;
                for (int x = 0; x < size; x++)
                {
                    float u = x / (float)(size - 1);
                    int dx = Mathf.Clamp(Mathf.RoundToInt(u * (d.width - 1)), 0, d.width - 1);
                    Color32 c = dp[dy * d.width + dx];
                    if (op != null)
                    {
                        int ox = Mathf.Clamp(Mathf.RoundToInt(u * (o.width - 1)), 0, o.width - 1);
                        c.a = op[oy * o.width + ox].r;
                    }
                    else
                    {
                        c.a = 255;
                    }
                    res[y * size + x] = c;
                }
            }

            Texture2D packed = new Texture2D(size, size, TextureFormat.RGBA32, true);
            packed.SetPixels32(res);
            packed.Apply();
            File.WriteAllBytes(outPath, packed.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(d);
            if (o != null) UnityEngine.Object.DestroyImmediate(o);
            UnityEngine.Object.DestroyImmediate(packed);

            AssetDatabase.ImportAsset(outPath, ImportAssetOptions.ForceSynchronousImport);
            TextureImporter ti = AssetImporter.GetAtPath(outPath) as TextureImporter;
            if (ti != null)
            {
                ti.alphaIsTransparency = true;
                ti.maxTextureSize = 512;
                ti.textureCompression = TextureImporterCompression.Compressed;
                ti.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(outPath);
        }

        private static void ConfigureTextures()
        {
            if (!Directory.Exists(SmithTexFolder)) return;
            foreach (string f in Directory.GetFiles(SmithTexFolder, "*.png"))
            {
                string path = f.Replace("\\", "/");
                TextureImporter ti = AssetImporter.GetAtPath(path) as TextureImporter;
                if (ti == null) continue;
                bool isNorm = path.ToLowerInvariant().Contains("_normal");
                bool changed = false;
                TextureImporterType wantType = isNorm ? TextureImporterType.NormalMap : TextureImporterType.Default;
                if (ti.textureType != wantType) { ti.textureType = wantType; changed = true; }
                int wantSize = path.ToLowerInvariant().Contains("skin_head") || path.ToLowerInvariant().Contains("suit") ? 1024 : 512;
                if (ti.maxTextureSize != wantSize) { ti.maxTextureSize = wantSize; changed = true; }
                if (ti.textureCompression != TextureImporterCompression.Compressed) { ti.textureCompression = TextureImporterCompression.Compressed; changed = true; }
                if (changed) ti.SaveAndReimport();
            }
        }

        private static Texture2D LoadTex(string fileName)
        {
            return AssetDatabase.LoadAssetAtPath<Texture2D>($"{SmithTexFolder}/{fileName}");
        }

        private static void NormalizeAndGround(GameObject visual, float targetHeight)
        {
            Renderer[] renderers = visual.GetComponentsInChildren<Renderer>(true);
            bool has = false;
            Bounds b = new Bounds();
            foreach (Renderer r in renderers)
            {
                if (!r.enabled) continue;
                if (!has) { b = r.bounds; has = true; }
                else b.Encapsulate(r.bounds);
            }
            if (!has) return;

            if (b.size.y > 0.05f)
            {
                visual.transform.localScale = Vector3.one * (targetHeight / b.size.y);
            }

            has = false;
            foreach (Renderer r in renderers)
            {
                if (!r.enabled) continue;
                if (!has) { b = r.bounds; has = true; }
                else b.Encapsulate(r.bounds);
            }
            float parentY = visual.transform.parent != null ? visual.transform.parent.position.y : 0f;
            visual.transform.position += Vector3.up * (parentY - b.min.y);
        }

        [MenuItem("The Anomaly/Apply 6 Varied Pedestrian Skins", priority = 24)]
        public static void ApplyPedestrianPackToNPCs()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                Debug.LogWarning("[RealAgentSmithSetup] Stop Play Mode first.");
                return;
            }

            const string pedMeshDir = "Assets/_Project/Art/Meshes/Characters/Pedestrians";
            const string pedTexDir = "Assets/_Project/Art/Textures/Pedestrians";
            const string pedMatDir = "Assets/_Project/Art/Materials/Pedestrians";
            EnsureFolder(pedMatDir);
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);

            Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
            AnimatorController controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath);

            GameObject[] pedPrefabs = new GameObject[6];
            Material[] pedMats = new Material[6];

            for (int i = 0; i < 6; i++)
            {
                int n = i + 1;
                string fbxPath = $"{pedMeshDir}/pedestrian_0{n}.fbx";
                string texPath = $"{pedTexDir}/pedestrian_0{n}.png";
                string matPath = $"{pedMatDir}/MAT_Pedestrian_0{n}.mat";

                ModelImporter mi = AssetImporter.GetAtPath(fbxPath) as ModelImporter;
                if (mi != null)
                {
                    bool changed = false;
                    if (mi.animationType != ModelImporterAnimationType.Human) { mi.animationType = ModelImporterAnimationType.Human; changed = true; }
                    if (mi.avatarSetup != ModelImporterAvatarSetup.CreateFromThisModel) { mi.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel; changed = true; }
                    if (!mi.autoGenerateAvatarMappingIfUnspecified) { mi.autoGenerateAvatarMappingIfUnspecified = true; changed = true; }
                    if (mi.importAnimation) { mi.importAnimation = false; changed = true; }
                    if (changed) mi.SaveAndReimport();
                }

                TextureImporter ti = AssetImporter.GetAtPath(texPath) as TextureImporter;
                if (ti != null && (ti.maxTextureSize > 1024 || ti.textureCompression != TextureImporterCompression.Compressed))
                {
                    ti.maxTextureSize = 1024;
                    ti.textureCompression = TextureImporterCompression.Compressed;
                    ti.SaveAndReimport();
                }

                pedPrefabs[i] = AssetDatabase.LoadAssetAtPath<GameObject>(fbxPath);
                Texture2D tex = AssetDatabase.LoadAssetAtPath<Texture2D>(texPath);

                Material mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
                if (mat == null && urpLit != null)
                {
                    mat = new Material(urpLit);
                    AssetDatabase.CreateAsset(mat, matPath);
                }
                if (mat != null)
                {
                    if (urpLit != null && mat.shader != urpLit) mat.shader = urpLit;
                    if (tex != null)
                    {
                        mat.SetTexture("_BaseMap", tex);
                        mat.mainTexture = tex;
                    }
                    mat.SetColor("_BaseColor", Color.white);
                    mat.SetFloat("_Metallic", 0f);
                    mat.SetFloat("_Smoothness", 0.22f);
                    EditorUtility.SetDirty(mat);
                }
                pedMats[i] = mat;
            }

            NPCStateMachine[] npcs = UnityEngine.Object.FindObjectsByType<NPCStateMachine>(FindObjectsInactive.Include);
            int updated = 0;

            for (int i = 0; i < npcs.Length; i++)
            {
                NPCStateMachine npc = npcs[i];
                if (npc == null) continue;

                int variant = i % 6;
                GameObject prefab = pedPrefabs[variant];
                Material mat = pedMats[variant];
                if (prefab == null) continue;

                Transform root = npc.transform;
                Transform oldVis = root.Find("Visual");
                if (oldVis != null) UnityEngine.Object.DestroyImmediate(oldVis.gameObject);

                GameObject vis = (GameObject)PrefabUtility.InstantiatePrefab(prefab, root);
                vis.name = "Visual";
                vis.transform.localPosition = Vector3.zero;
                vis.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
                vis.transform.localScale = Vector3.one;

                NormalizeAndGround(vis, 1.74f);

                SkinnedMeshRenderer mainSmr = null;
                foreach (SkinnedMeshRenderer smr in vis.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                {
                    if (mat != null) smr.sharedMaterial = mat;
                    smr.updateWhenOffscreen = true;
                    if (mainSmr == null) mainSmr = smr;
                }

                // Also ensure AgentSmith_Visual never frustum-culls when ragdolled
                Transform agentVis = root.Find("AgentSmith_Visual");
                if (agentVis != null)
                {
                    foreach (SkinnedMeshRenderer smr in agentVis.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                    {
                        smr.updateWhenOffscreen = true;
                    }
                }

                Animator anim = vis.GetComponent<Animator>();
                if (anim == null) anim = vis.AddComponent<Animator>();
                if (controller != null) anim.runtimeAnimatorController = controller;
                anim.applyRootMotion = false;
                anim.cullingMode = AnimatorCullingMode.CullUpdateTransforms;

                MixamoBipedDriver driver = npc.GetComponent<MixamoBipedDriver>();
                if (driver != null)
                {
                    driver.SetAnimator(anim);
                    SerializedObject dSo = new SerializedObject(driver);
                    SerializedProperty animP = dSo.FindProperty("animator");
                    if (animP != null) animP.objectReferenceValue = anim;
                    SerializedProperty flipP = dSo.FindProperty("flipVisual180");
                    if (flipP != null) flipP.boolValue = true;
                    dSo.ApplyModifiedPropertiesWithoutUndo();
                }

                SerializedObject so = new SerializedObject(npc);
                SerializedProperty pedRootP = so.FindProperty("pedestrianVisualRoot");
                if (pedRootP != null) pedRootP.objectReferenceValue = vis;
                SerializedProperty bodyRenP = so.FindProperty("bodyRenderer");
                if (bodyRenP != null) bodyRenP.objectReferenceValue = mainSmr;
                SerializedProperty coatArrP = so.FindProperty("coatRenderers");
                if (coatArrP != null)
                {
                    coatArrP.arraySize = mainSmr != null ? 1 : 0;
                    if (mainSmr != null) coatArrP.GetArrayElementAtIndex(0).objectReferenceValue = mainSmr;
                }
                SerializedProperty pedMatP = so.FindProperty("pedestrianBodyMat");
                if (pedMatP != null && mat != null) pedMatP.objectReferenceValue = mat;
                SerializedProperty alwaysP = so.FindProperty("alwaysAgent");
                if (alwaysP != null) alwaysP.boolValue = false;
                so.ApplyModifiedPropertiesWithoutUndo();

                EditorUtility.SetDirty(npc.gameObject);
                updated++;
            }

            AssetDatabase.SaveAssets();
            EditorSceneManager.SaveOpenScenes();
            Debug.Log($"[RealAgentSmithSetup] Applied 6 varied Carmageddon pedestrian models/skins across {updated} scene NPCs.");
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
