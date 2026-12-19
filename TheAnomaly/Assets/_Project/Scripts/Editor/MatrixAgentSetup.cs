using System;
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
    /// Upgrades NPC pedestrians & Matrix Agents to wear the same Mixamo character.fbx tailored suit
    /// with full realistic PBR textures:
    /// - Generates Agent Smith's iconic dark charcoal-emerald suit, crisp white shirt, black tie with
    ///   metallic silver tie bar, and black dress shoes (preserving realistic face & hands)
    /// - Attaches 3D Matrix sunglasses (glossy smoked lenses + gunmetal bridge & temples) and a
    ///   Secret-Service coiled earpiece directly onto the Head bone
    /// - Upgrades all 8 pedestrians to textured suits (auto-morphing into full Matrix Agents on possession)
    /// - Spawns 2 dedicated patrolling Matrix Agents (Agent_Smith_01 & Agent_Jones_02) on the avenues
    /// </summary>
    [NoAutoStaticsCleanup]
    public static class MatrixAgentSetup
    {
        private const string CharacterFbxPath = "Assets/_Project/Art/Meshes/Characters/character.fbx";
        private const string GlassesFbxPath = "Assets/_Project/Art/Meshes/Characters/agent_smith_glasses.fbx";
        private const string MixamoTexFolder = "Assets/_Project/Art/Textures/Mixamo";
        private const string MixamoMatsFolder = "Assets/_Project/Art/Materials/Mixamo";
        private const string ControllerPath = "Assets/_Project/Art/Animations/Universal/AC_AnomalyHumanoid.controller";
        private const string AgentsRootName = "Matrix_Agents";

        [MenuItem("The Anomaly/Rebuild Matrix Agents (Agent Smith Suit & Shades)", priority = 21)]
        public static void BuildMatrixAgents()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                Debug.LogWarning("[MatrixAgentSetup] Stop Play Mode first, then run Rebuild Matrix Agents.");
                return;
            }

            GameObject charPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(CharacterFbxPath);
            if (charPrefab == null)
            {
                Debug.LogError($"[MatrixAgentSetup] Could not find '{CharacterFbxPath}'.");
                return;
            }

            EnsureFolder(MixamoMatsFolder);
            EnsureFolder(MixamoTexFolder);

            Material matPlayerBody = AssetDatabase.LoadAssetAtPath<Material>($"{MixamoMatsFolder}/MAT_Mixamo_Ch33_body.mat");
            Material matPlayerHair = AssetDatabase.LoadAssetAtPath<Material>($"{MixamoMatsFolder}/MAT_Mixamo_Ch33_hair.mat");

            // 1. Generate Agent Smith diffuse texture & materials (dark suit, crisp white shirt, black tie + silver clip, black shoes)
            Material matAgentBody = BuildAgentSmithBodyMaterial(matPlayerBody);
            Material matAgentHair = BuildAgentSmithHairMaterial(matPlayerHair);
            Material matShadesLens = CreateOrUpdateLit("MAT_Agent_ShadesLens", new Color(0.02f, 0.03f, 0.03f), 0.96f, 0.35f);
            Material matChrome = CreateOrUpdateLit("MAT_Agent_Chrome", new Color(0.72f, 0.76f, 0.75f), 0.85f, 0.92f);
            Material matEarpiece = CreateOrUpdateLit("MAT_Agent_Earpiece", new Color(0.84f, 0.87f, 0.84f), 0.45f, 0.05f);

            // Subtle textured pedestrian suit variations (so citizens look textured too, distinct from Agents)
            Material[] pedBodyMats = BuildTexturedPedestrianMaterials(matPlayerBody);

            // 2. Wire AgentPossession to use the real textured Agent Smith material on possession
            AgentPossession possession = UnityEngine.Object.FindAnyObjectByType<AgentPossession>();
            if (possession != null)
            {
                SerializedObject pSo = new SerializedObject(possession);
                SerializedProperty bodyProp = pSo.FindProperty("agentBodyMaterial");
                if (bodyProp != null) bodyProp.objectReferenceValue = matAgentBody;
                pSo.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(possession);
            }

            // 3. Upgrade all existing pedestrian NPCs with textured suits + hidden Agent shades/earpiece ready for possession
            AnimatorController controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath);
            NPCStateMachine[] existingNpcs = UnityEngine.Object.FindObjectsByType<NPCStateMachine>();
            Array.Sort(existingNpcs, (a, b) => string.CompareOrdinal(a.name, b.name));

            int pedIdx = 0;
            foreach (NPCStateMachine npc in existingNpcs)
            {
                if (npc == null || npc.name.StartsWith("Agent_")) continue;
                Material pedMat = pedBodyMats[pedIdx % pedBodyMats.Length];
                DressCharacterAsSuitHumanoid(
                    npc.gameObject, npc, charPrefab, controller,
                    bodyMat: pedMat, hairMat: matPlayerHair,
                    matShadesLens: matShadesLens, matChrome: matChrome, matEarpiece: matEarpiece,
                    startAsAgent: false);
                pedIdx++;
            }

            // 4. Spawn 2 dedicated patrolling Matrix Agents (Agent_Smith_01 & Agent_Jones_02)
            GameObject oldAgents = GameObject.Find(AgentsRootName);
            if (oldAgents != null) UnityEngine.Object.DestroyImmediate(oldAgents);

            GameObject agentsRoot = new GameObject(AgentsRootName);

            var agentConfigs = new (string name, Vector3[] loop)[]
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

            foreach (var cfg in agentConfigs)
            {
                SpawnMatrixAgent(
                    agentsRoot.transform, cfg.name, cfg.loop, charPrefab, controller,
                    matAgentBody, matAgentHair, matShadesLens, matChrome, matEarpiece);
            }

            EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            Debug.Log($"[MatrixAgentSetup] Upgraded {pedIdx} pedestrians to textured suits (morphing into Matrix Agents on possession) and spawned 2 dedicated Matrix Agents (Agent_Smith_01 & Agent_Jones_02) with dark suit, black tie + silver clip, sunglasses, and coiled earpiece!");
        }

        private static void SpawnMatrixAgent(
            Transform parent,
            string agentName,
            Vector3[] waypoints,
            GameObject charPrefab,
            AnimatorController controller,
            Material agentBodyMat,
            Material agentHairMat,
            Material matShadesLens,
            Material matChrome,
            Material matEarpiece)
        {
            GameObject go = new GameObject(agentName);
            go.transform.SetParent(parent, false);
            go.transform.position = waypoints[0];

            NavMeshAgent nav = go.AddComponent<NavMeshAgent>();
            nav.radius = 0.38f;
            nav.height = 1.82f;
            nav.speed = 2.4f;
            nav.angularSpeed = 360f;
            nav.acceleration = 10f;
            nav.baseOffset = -0.02f;

            CapsuleCollider col = go.AddComponent<CapsuleCollider>();
            col.radius = 0.38f;
            col.height = 1.82f;
            col.center = new Vector3(0f, 0.91f, 0f);

            NPCStateMachine npc = go.AddComponent<NPCStateMachine>();
            go.AddComponent<AgentDaemonAI>();
            go.AddComponent<HumanoidRagdollController>();

            DressCharacterAsSuitHumanoid(
                go, npc, charPrefab, controller,
                bodyMat: agentBodyMat, hairMat: agentHairMat,
                matShadesLens: matShadesLens, matChrome: matChrome, matEarpiece: matEarpiece,
                startAsAgent: true);

            SerializedObject so = new SerializedObject(npc);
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
        }

        private static void DressCharacterAsSuitHumanoid(
            GameObject root,
            NPCStateMachine npc,
            GameObject charPrefab,
            AnimatorController controller,
            Material bodyMat,
            Material hairMat,
            Material matShadesLens,
            Material matChrome,
            Material matEarpiece,
            bool startAsAgent)
        {
            // Ensure Visual exists and uses character.fbx
            Transform visT = root.transform.Find("Visual");
            GameObject visual;
            if (visT == null || visT.GetComponent<Animator>() == null)
            {
                if (visT != null) UnityEngine.Object.DestroyImmediate(visT.gameObject);
                Transform oldBody = root.transform.Find("Body");
                if (oldBody != null) UnityEngine.Object.DestroyImmediate(oldBody.gameObject);

                visual = (GameObject)PrefabUtility.InstantiatePrefab(charPrefab, root.transform);
                visual.name = "Visual";
                visual.transform.localPosition = Vector3.zero;
                visual.transform.localRotation = Quaternion.identity;
                NormalizeAndGround(visual, startAsAgent ? 1.80f : 1.76f);
            }
            else
            {
                visual = visT.gameObject;
                // Keep exact upright edit-mode orientation while attaching accessories
                visual.transform.localRotation = Quaternion.identity;
            }

            // Assign body vs hair materials cleanly (NEVER overwrite hair with body suit material!)
            List<Renderer> bodyRenderers = new List<Renderer>();
            Renderer[] allRenderers = visual.GetComponentsInChildren<Renderer>(true);
            foreach (Renderer r in allRenderers)
            {
                string rName = r.name.ToLowerInvariant();
                if (rName.Contains("sunglass") || rName.Contains("earpiece") || rName.Contains("lens") ||
                    rName.Contains("bridge") || rName.Contains("temple") || rName.Contains("coil") || rName.Contains("bud"))
                {
                    continue;
                }

                bool isHair = rName.Contains("hair");
                Material targetMat = isHair ? (hairMat != null ? hairMat : bodyMat) : bodyMat;
                if (targetMat != null)
                {
                    Material[] mats = new Material[r.sharedMaterials.Length];
                    for (int m = 0; m < mats.Length; m++) mats[m] = targetMat;
                    r.sharedMaterials = mats;
                }

                if (!isHair)
                {
                    bodyRenderers.Add(r);
                }
            }

            Animator anim = visual.GetComponent<Animator>();
            if (anim == null) anim = visual.AddComponent<Animator>();
            if (controller != null) anim.runtimeAnimatorController = controller;
            anim.applyRootMotion = false;
            anim.cullingMode = AnimatorCullingMode.CullUpdateTransforms;

            MixamoBipedDriver driver = root.GetComponent<MixamoBipedDriver>();
            if (driver == null) driver = root.AddComponent<MixamoBipedDriver>();
            driver.SetAnimator(anim);

            // Attach 3D Matrix Agent Sunglasses + Coiled Earpiece directly onto the Head bone
            GameObject accessories = AttachAgentHeadAccessories(visual.transform, anim, matShadesLens, matChrome, matEarpiece);
            if (accessories != null)
            {
                accessories.SetActive(startAsAgent);
            }

            // Wire NPCStateMachine serialized fields
            SerializedObject so = new SerializedObject(npc);
            so.FindProperty("pedestrianBodyMat").objectReferenceValue = bodyMat;
            so.FindProperty("bodyRenderer").objectReferenceValue = bodyRenderers.Count > 0 ? bodyRenderers[0] : null;
            SerializedProperty arr = so.FindProperty("coatRenderers");
            arr.arraySize = bodyRenderers.Count;
            for (int i = 0; i < bodyRenderers.Count; i++)
            {
                arr.GetArrayElementAtIndex(i).objectReferenceValue = bodyRenderers[i];
            }
            SerializedProperty accProp = so.FindProperty("agentAccessoriesRoot");
            if (accProp != null) accProp.objectReferenceValue = accessories;
            SerializedProperty alwaysProp = so.FindProperty("alwaysAgent");
            if (alwaysProp != null) alwaysProp.boolValue = startAsAgent;
            so.ApplyModifiedPropertiesWithoutUndo();

            EditorUtility.SetDirty(root);
        }

        private static GameObject AttachAgentHeadAccessories(
            Transform visual,
            Animator anim,
            Material lensMat,
            Material chromeMat,
            Material earpieceMat)
        {
            if (anim == null || !anim.isHuman) return null;
            Transform head = anim.GetBoneTransform(HumanBodyBones.Head);
            if (head == null) return null;

            Transform existing = head.Find("Agent_Accessories");
            if (existing != null) UnityEngine.Object.DestroyImmediate(existing.gameObject);

            // Determine exact world-space face basis on the Mixamo rig in Edit Mode
            Transform leftEye = anim.GetBoneTransform(HumanBodyBones.LeftEye);
            Transform rightEye = anim.GetBoneTransform(HumanBodyBones.RightEye);

            Vector3 faceUpW = visual.up;
            Vector3 faceRightW;
            Vector3 faceFwdW;
            Vector3 eyeMidW;
            float eyeSpan = 0.064f;

            if (leftEye != null && rightEye != null)
            {
                eyeMidW = (leftEye.position + rightEye.position) * 0.5f;
                Vector3 rawRight = rightEye.position - leftEye.position;
                eyeSpan = Mathf.Clamp(rawRight.magnitude, 0.052f, 0.085f);
                faceRightW = rawRight.normalized;
                faceFwdW = Vector3.Cross(faceRightW, faceUpW).normalized;
                // Eyes always sit in front of the Head bone pivot
                if (Vector3.Dot(faceFwdW, eyeMidW - head.position) < 0f)
                {
                    faceFwdW = -faceFwdW;
                }
            }
            else
            {
                // Standard Mixamo Ch33 faces +visual.forward in Edit Mode (before MixamoBipedDriver's runtime 180 flip)
                faceFwdW = visual.forward;
                faceRightW = visual.right;
                eyeMidW = head.position + faceUpW * 0.105f + faceFwdW * 0.095f;
            }

            // Re-orthogonalize basis cleanly
            faceRightW = Vector3.Cross(faceUpW, faceFwdW).normalized;
            faceUpW = Vector3.Cross(faceFwdW, faceRightW).normalized;
            Quaternion faceWorldRot = Quaternion.LookRotation(faceFwdW, faceUpW);

            // Create Agent_Accessories rooted right at the front of the eyes in world space, then parent to Head
            GameObject accRoot = new GameObject("Agent_Accessories");
            accRoot.transform.position = eyeMidW + faceFwdW * 0.015f;
            accRoot.transform.rotation = faceWorldRot;
            accRoot.transform.SetParent(head, true);

            // --- 1. REAL 3D AGENT SMITH GLASSES (from smithGlasses.blend -> agent_smith_glasses.fbx) ---
            GameObject glassesPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(GlassesFbxPath);
            float halfSep = Mathf.Max(0.033f, eyeSpan * 0.52f);
            float templeX = halfSep + 0.029f;

            if (glassesPrefab != null)
            {
                GameObject shades = (GameObject)PrefabUtility.InstantiatePrefab(glassesPrefab, accRoot.transform);
                shades.name = "Agent_Sunglasses";
                shades.transform.localPosition = Vector3.zero;
                shades.transform.localRotation = Quaternion.identity;
                shades.transform.localScale = Vector3.one;

                Renderer[] gRends = shades.GetComponentsInChildren<Renderer>(true);
                if (gRends.Length > 0)
                {
                    // Auto-correct Blender FBX -90 X rotation if temples stick straight up (size.y > size.z)
                    Bounds lb = ComputeLocalBounds(accRoot.transform, gRends);
                    if (lb.size.y > lb.size.z * 1.15f)
                    {
                        shades.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
                        lb = ComputeLocalBounds(accRoot.transform, gRends);
                    }

                    // Ensure temples extend BACKWARD (-Z toward ears), not forward (+Z)
                    if (lb.center.z > 0.015f)
                    {
                        shades.transform.localRotation = Quaternion.Euler(0f, 180f, 0f) * shades.transform.localRotation;
                        lb = ComputeLocalBounds(accRoot.transform, gRends);
                    }

                    // Snap the front lens surface (max.z) cleanly right onto the nose bridge (z = +0.012)
                    shades.transform.localPosition += new Vector3(-lb.center.x, -lb.center.y, 0.012f - lb.max.z);
                }

                Material frameBlack = CreateOrUpdateLit("MAT_Agent_FrameBlack", new Color(0.05f, 0.06f, 0.06f), 0.55f, 0.25f);
                Material nosePad = CreateOrUpdateLit("MAT_Agent_NosePad", new Color(0.70f, 0.74f, 0.72f), 0.65f, 0.05f);

                foreach (Renderer r in gRends)
                {
                    r.shadowCastingMode = ShadowCastingMode.Off;
                    Material[] mats = r.sharedMaterials;
                    for (int m = 0; m < mats.Length; m++)
                    {
                        string mn = mats[m] != null ? mats[m].name.ToLowerInvariant() : string.Empty;
                        if (mn.Contains("glass")) mats[m] = lensMat;
                        else if (mn.Contains("chrom")) mats[m] = chromeMat;
                        else if (mn.Contains("black")) mats[m] = frameBlack;
                        else mats[m] = nosePad;
                    }
                    r.sharedMaterials = mats;
                }
            }
            else
            {
                // Fallback procedural shades if FBX not yet imported
                GameObject shades = new GameObject("Agent_Sunglasses");
                shades.transform.SetParent(accRoot.transform, false);
                MakePart("Lens_L", shades.transform, new Vector3(-halfSep, 0f, 0f), Quaternion.Euler(0f, -8f, 0f), new Vector3(0.054f, 0.029f, 0.008f), lensMat);
                MakePart("Lens_R", shades.transform, new Vector3( halfSep, 0f, 0f), Quaternion.Euler(0f,  8f, 0f), new Vector3(0.054f, 0.029f, 0.008f), lensMat);
                MakePart("Bridge", shades.transform, new Vector3(0f, 0.006f, 0.001f), Quaternion.identity, new Vector3(halfSep * 1.15f, 0.006f, 0.007f), chromeMat);
                MakePart("Temple_L", shades.transform, new Vector3(-templeX, 0.006f, -0.062f), Quaternion.identity, new Vector3(0.005f, 0.005f, 0.125f), chromeMat);
                MakePart("Temple_R", shades.transform, new Vector3( templeX, 0.006f, -0.062f), Quaternion.identity, new Vector3(0.005f, 0.005f, 0.125f), chromeMat);
            }

            // --- 2. SECRET-SERVICE COILED EARPIECE (right ear -> collar) ---
            GameObject ear = new GameObject("Agent_Earpiece");
            ear.transform.SetParent(accRoot.transform, false);
            float earX = templeX + 0.006f;
            MakePart("EarBud",     ear.transform, new Vector3(earX, -0.012f, -0.105f), Quaternion.identity, new Vector3(0.014f, 0.018f, 0.014f), earpieceMat);
            MakePart("Coil_Upper", ear.transform, new Vector3(earX - 0.006f, -0.055f, -0.118f), Quaternion.Euler(14f, 0f, -12f), new Vector3(0.009f, 0.075f, 0.009f), earpieceMat);
            MakePart("Coil_Lower", ear.transform, new Vector3(earX - 0.022f, -0.125f, -0.126f), Quaternion.Euler(18f, 0f, -16f), new Vector3(0.009f, 0.075f, 0.009f), earpieceMat);

            return accRoot;
        }

        private static Material BuildAgentSmithBodyMaterial(Material templateBodyMat)
        {
            string srcPath = $"{MixamoTexFolder}/Ch33_1001_Diffuse.png";
            string dstPath = $"{MixamoTexFolder}/TEX_AgentSmith_Diffuse.png";
            Texture2D normalTex = AssetDatabase.LoadAssetAtPath<Texture2D>($"{MixamoTexFolder}/Ch33_1001_Normal.png");

            if (File.Exists(srcPath))
            {
                byte[] bytes = File.ReadAllBytes(srcPath);
                Texture2D srcTex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                srcTex.LoadImage(bytes);

                // Downsample to crisp 1024x1024 while transforming suit, tie, shoes & silver tie bar
                const int outSize = 1024;
                int sw = srcTex.width;
                int sh = srcTex.height;
                Color32[] srcPix = srcTex.GetPixels32();
                Color[] outPix = new Color[outSize * outSize];

                for (int y = 0; y < outSize; y++)
                {
                    float v = y / (float)(outSize - 1);
                    int sy = Mathf.Clamp(Mathf.RoundToInt(v * (sh - 1)), 0, sh - 1);

                    for (int x = 0; x < outSize; x++)
                    {
                        float u = x / (float)(outSize - 1);
                        int sx = Mathf.Clamp(Mathf.RoundToInt(u * (sw - 1)), 0, sw - 1);

                        Color32 c32 = srcPix[sy * sw + sx];
                        Color c = new Color(c32.r / 255f, c32.g / 255f, c32.b / 255f, 1f);
                        float lum = c.r * 0.299f + c.g * 0.587f + c.b * 0.114f;

                        // Region 1: Face, Eyes & Hands (top-right UV island) -> preserve realistic skin with subtle cool Matrix tone
                        bool inSkinRegion = u > 0.34f && v > 0.56f;
                        if (inSkinRegion)
                        {
                            outPix[y * outSize + x] = Color.Lerp(new Color(lum, lum, lum, 1f), c, 0.90f);
                            continue;
                        }

                        // Region 2: White Shirt + Center Tie + Silver Tie Clip (bottom-right shirt UV island)
                        bool inShirtIsland = u >= 0.61f && u <= 0.77f && v >= 0.19f && v <= 0.38f;
                        if (inShirtIsland)
                        {
                            bool inTieStrip = u >= 0.684f && u <= 0.714f && v >= 0.212f && v <= 0.338f && lum < 0.75f;
                            bool inTieClip = u >= 0.686f && u <= 0.712f && v >= 0.268f && v <= 0.276f;

                            if (inTieClip)
                            {
                                // Crisp bright metallic silver tie bar (Hugo Weaving signature!)
                                outPix[y * outSize + x] = new Color(0.84f, 0.87f, 0.85f, 1f);
                            }
                            else if (inTieStrip)
                            {
                                // Jet-black silk tie
                                float tl = Mathf.Clamp(lum * 0.14f, 0.025f, 0.09f);
                                outPix[y * outSize + x] = new Color(tl, tl * 1.04f, tl * 1.02f, 1f);
                            }
                            else if (lum > 0.62f && (c.b - c.r) < 0.08f)
                            {
                                // Crisp bright ironed white dress shirt
                                outPix[y * outSize + x] = new Color(
                                    Mathf.Min(1f, c.r * 1.08f),
                                    Mathf.Min(1f, c.g * 1.09f),
                                    Mathf.Min(1f, c.b * 1.08f), 1f);
                            }
                            else
                            {
                                // Dark jacket lapels flanking the white shirt
                                float sl = Mathf.Clamp(lum * 0.34f, 0.03f, 0.14f);
                                outPix[y * outSize + x] = new Color(sl * 0.88f, sl * 1.00f, sl * 0.96f, 1f);
                            }
                            continue;
                        }

                        // Region 3: Brown Leather Dress Shoes -> Polished Black Agent Dress Shoes
                        bool inShoeBox = u >= 0.40f && u <= 0.96f && v >= 0.33f && v <= 0.61f;
                        bool isBrownLeather = inShoeBox && c.r > c.g && c.g > c.b && (c.r - c.b) > 0.045f && c.r < 0.54f;
                        if (isBrownLeather)
                        {
                            float bl = Mathf.Clamp(lum * 0.28f, 0.025f, 0.11f);
                            outPix[y * outSize + x] = new Color(bl, bl * 1.02f, bl * 1.02f, 1f);
                            continue;
                        }

                        // Region 4: Navy-Blue Suit Jacket, Trousers, Vest & Dotted Tie Strip -> Dark Charcoal-Emerald Matrix Agent Suit
                        bool isNavyCloth = (c.b > c.r + 0.018f && lum < 0.60f) || (u >= 0.92f && v >= 0.40f && v <= 0.60f);
                        if (isNavyCloth)
                        {
                            float sl = Mathf.Clamp(lum * 0.36f, 0.032f, 0.15f);
                            outPix[y * outSize + x] = new Color(sl * 0.88f, sl * 1.00f, sl * 0.95f, 1f);
                            continue;
                        }

                        // Everything else (sleeves/cuffs/collar edges): keep natural crisp tones
                        outPix[y * outSize + x] = c;
                    }
                }

                Texture2D dstTex = new Texture2D(outSize, outSize, TextureFormat.RGBA32, true);
                dstTex.SetPixels(outPix);
                dstTex.Apply();
                File.WriteAllBytes(dstPath, dstTex.EncodeToPNG());
                UnityEngine.Object.DestroyImmediate(srcTex);
                UnityEngine.Object.DestroyImmediate(dstTex);

                AssetDatabase.ImportAsset(dstPath, ImportAssetOptions.ForceSynchronousImport);
                TextureImporter ti = AssetImporter.GetAtPath(dstPath) as TextureImporter;
                if (ti != null)
                {
                    ti.maxTextureSize = 1024;
                    ti.anisoLevel = 4;
                    ti.textureCompression = TextureImporterCompression.Compressed;
                    ti.SaveAndReimport();
                }
            }

            Texture2D agentDiff = AssetDatabase.LoadAssetAtPath<Texture2D>(dstPath);
            string matPath = $"{MixamoMatsFolder}/MAT_Mixamo_AgentSmith_Body.mat";
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
            Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
            if (mat == null)
            {
                mat = new Material(urpLit);
                AssetDatabase.CreateAsset(mat, matPath);
            }
            else
            {
                mat.shader = urpLit;
            }

            mat.SetColor("_BaseColor", Color.white);
            if (agentDiff != null) mat.SetTexture("_BaseMap", agentDiff);
            else if (templateBodyMat != null) mat.SetTexture("_BaseMap", templateBodyMat.GetTexture("_BaseMap"));

            if (normalTex != null)
            {
                mat.SetTexture("_BumpMap", normalTex);
                mat.SetFloat("_BumpScale", 1.0f);
                mat.EnableKeyword("_NORMALMAP");
            }
            mat.SetFloat("_Smoothness", 0.28f);
            mat.SetFloat("_Metallic", 0.04f);
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static Material BuildAgentSmithHairMaterial(Material templateHairMat)
        {
            string matPath = $"{MixamoMatsFolder}/MAT_Mixamo_AgentSmith_Hair.mat";
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
            Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
            if (mat == null)
            {
                mat = new Material(urpLit);
                AssetDatabase.CreateAsset(mat, matPath);
            }
            else
            {
                mat.shader = urpLit;
            }

            if (templateHairMat != null)
            {
                Texture diff = templateHairMat.GetTexture("_BaseMap");
                Texture norm = templateHairMat.GetTexture("_BumpMap");
                if (diff != null) mat.SetTexture("_BaseMap", diff);
                if (norm != null)
                {
                    mat.SetTexture("_BumpMap", norm);
                    mat.EnableKeyword("_NORMALMAP");
                }
            }

            // Stern neat dark-brown/slate Agent hair tone
            mat.SetColor("_BaseColor", new Color(0.76f, 0.72f, 0.66f, 1f));
            mat.SetFloat("_Smoothness", 0.22f);
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static Material[] BuildTexturedPedestrianMaterials(Material playerBodyMat)
        {
            Color[] tints =
            {
                new Color(0.94f, 0.96f, 0.95f, 1f), // Classic navy suit (original Mixamo texture)
                new Color(0.82f, 0.86f, 0.84f, 1f), // Muted slate suit
                new Color(0.88f, 0.85f, 0.80f, 1f)  // Warm grey-brown commuter suit
            };

            Material[] mats = new Material[tints.Length];
            Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
            Texture baseMap = playerBodyMat != null ? playerBodyMat.GetTexture("_BaseMap") : null;
            Texture bumpMap = playerBodyMat != null ? playerBodyMat.GetTexture("_BumpMap") : null;

            for (int i = 0; i < tints.Length; i++)
            {
                string path = $"{MixamoMatsFolder}/MAT_Mixamo_Pedestrian_{i:00}.mat";
                Material m = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (m == null)
                {
                    m = new Material(urpLit);
                    AssetDatabase.CreateAsset(m, path);
                }
                else
                {
                    m.shader = urpLit;
                }
                m.SetColor("_BaseColor", tints[i]);
                if (baseMap != null) m.SetTexture("_BaseMap", baseMap);
                if (bumpMap != null)
                {
                    m.SetTexture("_BumpMap", bumpMap);
                    m.EnableKeyword("_NORMALMAP");
                }
                m.SetFloat("_Smoothness", 0.22f);
                EditorUtility.SetDirty(m);
                mats[i] = m;
            }
            return mats;
        }

        private static Bounds ComputeLocalBounds(Transform space, Renderer[] renderers)
        {
            bool has = false;
            Bounds result = new Bounds();
            foreach (Renderer r in renderers)
            {
                if (r == null) continue;
                Bounds wb = r.bounds;
                Vector3 c = wb.center;
                Vector3 e = wb.extents;
                for (int ix = -1; ix <= 1; ix += 2)
                for (int iy = -1; iy <= 1; iy += 2)
                for (int iz = -1; iz <= 1; iz += 2)
                {
                    Vector3 lp = space.InverseTransformPoint(c + new Vector3(e.x * ix, e.y * iy, e.z * iz));
                    if (!has) { result = new Bounds(lp, Vector3.zero); has = true; }
                    else result.Encapsulate(lp);
                }
            }
            return result;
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

        private static void MakePart(string name, Transform parent, Vector3 localPos, Quaternion localRot, Vector3 localScale, Material mat)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localRotation = localRot;
            go.transform.localScale = localScale;
            UnityEngine.Object.DestroyImmediate(go.GetComponent<Collider>());
            Renderer r = go.GetComponent<Renderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = ShadowCastingMode.Off;
        }

        private static Material CreateOrUpdateLit(string name, Color col, float smoothness, float metallic)
        {
            string path = $"{MixamoMatsFolder}/{name}.mat";
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
            if (mat == null)
            {
                mat = new Material(urpLit);
                AssetDatabase.CreateAsset(mat, path);
            }
            else
            {
                mat.shader = urpLit;
            }
            mat.SetColor("_BaseColor", col);
            mat.SetFloat("_Smoothness", smoothness);
            mat.SetFloat("_Metallic", metallic);
            EditorUtility.SetDirty(mat);
            return mat;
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
