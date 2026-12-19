using System.Collections.Generic;
using System.IO;
using TheAnomaly.Core;
using TheAnomaly.Player;
using TheAnomaly.Simulation;
using TheAnomaly.Vehicles;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace TheAnomaly.Editor
{
    /// <summary>
    /// Replaces greybox capsule/cube proxies with stylized, multi-part 1999 Neo-Noir low-poly
    /// 3D models (articulated trenchcoat people, detailed 1999 sedan & box truck, brutalist
    /// building architectural ribs/HVAC/antennas, streetlamps, curbs, crosswalks, and glass
    /// Hardline payphone booths).
    /// All generated meshes reuse barycentric-baked primitives so Inspector Vision wireframes
    /// stay razor-sharp at 60 FPS in WebGL 2.0.
    /// </summary>
    public static class ArtUpgradeGenerator
    {
        private const string MaterialsFolder = "Assets/_Project/Art/Materials";
        private const string BakedFolder = "Assets/_Project/Art/Meshes/Baked";

        private static Mesh _bakedCube;
        private static Mesh _bakedCylinder;

        [MenuItem("The Anomaly/Archive (Legacy)/Setup/Upgrade Visuals (People, Cars, Buildings & Props)")]
        public static void UpgradeAllVisuals()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                Debug.LogWarning("[ArtUpgradeGenerator] Stop Play Mode first, then run Upgrade Visuals.");
                return;
            }

            if (!Directory.Exists(MaterialsFolder)) Directory.CreateDirectory(MaterialsFolder);
            if (!Directory.Exists(BakedFolder)) Directory.CreateDirectory(BakedFolder);

            _bakedCube = GetOrBakePrimitive(PrimitiveType.Cube);
            _bakedCylinder = GetOrBakePrimitive(PrimitiveType.Cylinder);

            // Shared 1999 Neo-Noir palette materials
            Material matBlackCoat = GetOrCreateLit("MAT_MatteBlack", "#050706", 0.08f, 0.05f);
            Material matShirt = GetOrCreateLit("MAT_ShirtWhite", "#C9D4CE", 0.05f, 0f);
            Material matSkin = GetOrCreateLit("MAT_SkinNoir", "#9E9B92", 0.12f, 0f);
            Material matHair = GetOrCreateLit("MAT_HairDark", "#121514", 0.1f, 0f);
            Material matTrousers = GetOrCreateLit("MAT_TrousersDark", "#181E1C", 0.06f, 0f);
            Material matBoots = GetOrCreateLit("MAT_BootsLeather", "#0B0D0C", 0.28f, 0.1f);
            Material matPhosphor = GetOrCreateEmissive("MAT_PhosphorGreen", "#39FF7A", 2.2f);
            Material matWarnRed = GetOrCreateEmissive("MAT_WarningRed", "#FF2A3C", 2.2f);
            Material matPedVisor = GetOrCreateLit("MAT_PedestrianVisor", "#141D1A", 0.65f, 0.2f);

            Material[] pedCoats =
            {
                GetOrCreateLit("MAT_PedCoat_01", "#2B3531", 0.08f, 0f),
                GetOrCreateLit("MAT_PedCoat_02", "#3B4340", 0.08f, 0f),
                GetOrCreateLit("MAT_PedCoat_03", "#222A27", 0.10f, 0f)
            };

            // Vehicle materials
            Material matSedanBody = GetOrCreateLit("MAT_Sedan_Paint", "#1A2421", 0.58f, 0.35f);
            Material matCarTrim = GetOrCreateLit("MAT_CarTrim", "#0D100F", 0.22f, 0.1f);
            Material matCarGlass = GetOrCreateLit("MAT_CarGlass", "#091311", 0.88f, 0.25f);
            Material matChrome = GetOrCreateLit("MAT_ChromeRim", "#8FA198", 0.78f, 0.85f);
            Material matHeadlight = GetOrCreateEmissive("MAT_Headlight", "#D8F5E3", 2.4f);
            Material matTailLight = GetOrCreateEmissive("MAT_TailLight", "#FF2A3C", 2.0f);
            Material matTruckCargo = GetOrCreateLit("MAT_TruckCargo", "#3A4440", 0.12f, 0.05f);
            Material matTruckCab = GetOrCreateLit("MAT_TruckCab", "#202A26", 0.32f, 0.15f);

            // Architecture & street prop materials
            Material matTrimConcrete = GetOrCreateLit("MAT_Concrete_Trim", "#1E2522", 0.08f, 0f);
            Material matSteel = GetOrCreateLit("MAT_SteelDark", "#1A201E", 0.45f, 0.7f);
            Material matLampGlow = GetOrCreateEmissive("MAT_StreetlampGlow", "#98C9AD", 2.6f);
            Material matCurb = GetOrCreateLit("MAT_SidewalkCurb", "#4A544F", 0.1f, 0f);
            Material matCrosswalk = GetOrCreateLit("MAT_Crosswalk", "#7EA88E", 0.12f, 0f);
            Material matBoothGlass = GetOrCreateLit("MAT_BoothGlass", "#10211B", 0.85f, 0.1f);

            // 1. Upgrade PlayerRig
            UpgradePlayer(matBlackCoat, matTrousers, matShirt, matSkin, matHair, matBoots, matPhosphor);

            // 2. Upgrade all NPC Pedestrians
            UpgradeNPCs(pedCoats, matTrousers, matShirt, matSkin, matHair, matBoots, matPedVisor);

            // 3. Upgrade Sedan_1999 & BoxTruck_TrafficBias
            UpgradeSedan(matSedanBody, matCarTrim, matCarGlass, matChrome, matHeadlight, matTailLight);
            UpgradeBoxTruck(matTruckCab, matTruckCargo, matCarTrim, matCarGlass, matChrome, matHeadlight, matTailLight);

            // 4. Upgrade Hardline Payphone Booths
            UpgradePayphone("Hardline_Payphone_01", matSteel, matBoothGlass, matPhosphor, matBlackCoat);
            UpgradePayphone("Hardline_Payphone_02", matSteel, matBoothGlass, matPhosphor, matBlackCoat);

            // 5. Dress Brutalist Buildings & Streets (idempotent container)
            UpgradeBuildingsAndStreets(matTrimConcrete, matSteel, matLampGlow, matWarnRed, matCurb, matCrosswalk);

            EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[ArtUpgradeGenerator] Visual upgrade complete! (Articulated trenchcoat people, 1999 sedan, box truck, brutalist architecture, streetlamps, curbs, crosswalks & glass payphones). Press Ctrl+S to save!");
        }

        private static void UpgradePlayer(Material coat, Material trousers, Material shirt, Material skin, Material hair, Material boots, Material visor)
        {
            PlayerMotor motor = Object.FindAnyObjectByType<PlayerMotor>();
            if (motor == null) return;

            Transform root = motor.transform;
            RemoveChildIfExists(root, "Visual");
            RemoveChildIfExists(root, "SilhouetteBody");
            RemoveChildIfExists(root, "Visor");

            GameObject visual = BuildBipedModel(root, "Visual", coat, trousers, shirt, skin, hair, boots, visor, isLongTrenchcoat: true, out _, out _, out var pivots);

            ProceduralBipedAnimator anim = root.GetComponent<ProceduralBipedAnimator>() ?? Undo.AddComponent<ProceduralBipedAnimator>(root.gameObject);
            anim.AssignPivots(pivots.Hips, pivots.Torso, pivots.Head, pivots.LeftLeg, pivots.RightLeg, pivots.LeftArm, pivots.RightArm);

            VehicleInteraction vi = root.GetComponent<VehicleInteraction>();
            if (vi != null)
            {
                SerializedObject so = new SerializedObject(vi);
                so.FindProperty("visualRoot").objectReferenceValue = visual.transform;
                so.ApplyModifiedPropertiesWithoutUndo();
            }
        }

        private static void UpgradeNPCs(Material[] pedCoats, Material trousers, Material shirt, Material skin, Material hair, Material boots, Material visor)
        {
            NPCStateMachine[] npcs = Object.FindObjectsByType<NPCStateMachine>(FindObjectsSortMode.None);
            for (int i = 0; i < npcs.Length; i++)
            {
                NPCStateMachine npc = npcs[i];
                Transform root = npc.transform;
                RemoveChildIfExists(root, "Body");
                RemoveChildIfExists(root, "Visor");
                RemoveChildIfExists(root, "Visual");

                Material coat = pedCoats[i % pedCoats.Length];
                BuildBipedModel(root, "Visual", coat, trousers, shirt, skin, hair, boots, visor, isLongTrenchcoat: true, out Renderer[] coatRenderers, out Renderer visorRend, out var pivots);

                ProceduralBipedAnimator anim = root.GetComponent<ProceduralBipedAnimator>() ?? Undo.AddComponent<ProceduralBipedAnimator>(root.gameObject);
                anim.AssignPivots(pivots.Hips, pivots.Torso, pivots.Head, pivots.LeftLeg, pivots.RightLeg, pivots.LeftArm, pivots.RightArm);

                SerializedObject so = new SerializedObject(npc);
                so.FindProperty("pedestrianBodyMat").objectReferenceValue = coat;
                so.FindProperty("pedestrianVisorMat").objectReferenceValue = visor;
                so.FindProperty("bodyRenderer").objectReferenceValue = coatRenderers.Length > 0 ? coatRenderers[0] : null;
                so.FindProperty("visorRenderer").objectReferenceValue = visorRend;

                SerializedProperty arr = so.FindProperty("coatRenderers");
                arr.arraySize = coatRenderers.Length;
                for (int r = 0; r < coatRenderers.Length; r++)
                {
                    arr.GetArrayElementAtIndex(r).objectReferenceValue = coatRenderers[r];
                }
                so.ApplyModifiedPropertiesWithoutUndo();
            }
        }

        private struct BipedPivots
        {
            public Transform Hips, Torso, Head, LeftLeg, RightLeg, LeftArm, RightArm;
        }

        private static GameObject BuildBipedModel(
            Transform parent,
            string name,
            Material coatMat,
            Material trouserMat,
            Material shirtMat,
            Material skinMat,
            Material hairMat,
            Material bootMat,
            Material visorMat,
            bool isLongTrenchcoat,
            out Renderer[] coatRenderers,
            out Renderer visorRenderer,
            out BipedPivots pivots)
        {
            List<Renderer> coats = new List<Renderer>();
            GameObject visual = new GameObject(name);
            visual.transform.SetParent(parent, false);

            GameObject hips = new GameObject("Hips");
            hips.transform.SetParent(visual.transform, false);
            hips.transform.localPosition = new Vector3(0f, 0.88f, 0f);

            // Legs
            Transform leftLeg = CreatePivot("LeftLegPivot", hips.transform, new Vector3(-0.12f, 0f, 0f));
            CreatePart("L_Trouser", leftLeg, new Vector3(0f, -0.36f, 0f), new Vector3(0.16f, 0.72f, 0.17f), trouserMat, _bakedCube);
            CreatePart("L_Boot", leftLeg, new Vector3(0f, -0.78f, 0.04f), new Vector3(0.16f, 0.16f, 0.27f), bootMat, _bakedCube);

            Transform rightLeg = CreatePivot("RightLegPivot", hips.transform, new Vector3(0.12f, 0f, 0f));
            CreatePart("R_Trouser", rightLeg, new Vector3(0f, -0.36f, 0f), new Vector3(0.16f, 0.72f, 0.17f), trouserMat, _bakedCube);
            CreatePart("R_Boot", rightLeg, new Vector3(0f, -0.78f, 0.04f), new Vector3(0.16f, 0.16f, 0.27f), bootMat, _bakedCube);

            // Torso & Trenchcoat
            Transform torso = CreatePivot("TorsoPivot", hips.transform, new Vector3(0f, 0.06f, 0f));
            coats.Add(CreatePart("JacketChest", torso, new Vector3(0f, 0.28f, 0f), new Vector3(0.46f, 0.56f, 0.26f), coatMat, _bakedCube));
            coats.Add(CreatePart("Shoulders", torso, new Vector3(0f, 0.52f, 0f), new Vector3(0.54f, 0.12f, 0.28f), coatMat, _bakedCube));
            coats.Add(CreatePart("Collar", torso, new Vector3(0f, 0.60f, -0.02f), new Vector3(0.28f, 0.10f, 0.24f), coatMat, _bakedCube));

            if (isLongTrenchcoat)
            {
                coats.Add(CreatePart("CoatSkirtBack", torso, new Vector3(0f, -0.22f, -0.05f), new Vector3(0.46f, 0.52f, 0.18f), coatMat, _bakedCube));
                coats.Add(CreatePart("CoatSkirtLeft", torso, new Vector3(-0.15f, -0.20f, 0.04f), new Vector3(0.16f, 0.48f, 0.18f), coatMat, _bakedCube));
                coats.Add(CreatePart("CoatSkirtRight", torso, new Vector3(0.15f, -0.20f, 0.04f), new Vector3(0.16f, 0.48f, 0.18f), coatMat, _bakedCube));
            }

            // Crisp shirt V & narrow dark tie
            CreatePart("ShirtFront", torso, new Vector3(0f, 0.34f, 0.125f), new Vector3(0.14f, 0.42f, 0.03f), shirtMat, _bakedCube);
            CreatePart("Tie", torso, new Vector3(0f, 0.33f, 0.142f), new Vector3(0.045f, 0.38f, 0.02f), bootMat, _bakedCube);

            // Arms
            Transform leftArm = CreatePivot("LeftArmPivot", torso, new Vector3(-0.31f, 0.48f, 0f));
            coats.Add(CreatePart("L_Sleeve", leftArm, new Vector3(0f, -0.26f, 0f), new Vector3(0.14f, 0.56f, 0.15f), coatMat, _bakedCube));
            CreatePart("L_Hand", leftArm, new Vector3(0f, -0.58f, 0.01f), new Vector3(0.10f, 0.12f, 0.11f), skinMat, _bakedCube);

            Transform rightArm = CreatePivot("RightArmPivot", torso, new Vector3(0.31f, 0.48f, 0f));
            coats.Add(CreatePart("R_Sleeve", rightArm, new Vector3(0f, -0.26f, 0f), new Vector3(0.14f, 0.56f, 0.15f), coatMat, _bakedCube));
            CreatePart("R_Hand", rightArm, new Vector3(0f, -0.58f, 0.01f), new Vector3(0.10f, 0.12f, 0.11f), skinMat, _bakedCube);

            // Head, slicked-back hair, iconic neo-noir sunglasses
            Transform head = CreatePivot("HeadPivot", torso, new Vector3(0f, 0.64f, 0f));
            CreatePart("Neck", head, new Vector3(0f, 0.03f, 0f), new Vector3(0.12f, 0.09f, 0.12f), skinMat, _bakedCube);
            CreatePart("Skull", head, new Vector3(0f, 0.18f, 0.01f), new Vector3(0.22f, 0.25f, 0.24f), skinMat, _bakedCube);
            CreatePart("HairCap", head, new Vector3(0f, 0.27f, -0.01f), new Vector3(0.235f, 0.11f, 0.26f), hairMat, _bakedCube);
            CreatePart("HairBack", head, new Vector3(0f, 0.19f, -0.10f), new Vector3(0.22f, 0.18f, 0.07f), hairMat, _bakedCube);
            visorRenderer = CreatePart("Sunglasses", head, new Vector3(0f, 0.20f, 0.128f), new Vector3(0.22f, 0.065f, 0.04f), visorMat, _bakedCube);

            coatRenderers = coats.ToArray();
            pivots = new BipedPivots
            {
                Hips = hips.transform,
                Torso = torso,
                Head = head,
                LeftLeg = leftLeg,
                RightLeg = rightLeg,
                LeftArm = leftArm,
                RightArm = rightArm
            };
            return visual;
        }

        private static void UpgradeSedan(Material body, Material trim, Material glass, Material chrome, Material headlight, Material taillight)
        {
            GameObject car = GameObject.Find("Sedan_1999");
            if (car == null) return;

            // Keep original physics colliders intact; hide blocky proxy renderers
            HideRenderer(car.transform.Find("Chassis"));
            HideRenderer(car.transform.Find("Cabin"));
            RemoveChildIfExists(car.transform, "TailStrip");
            RemoveChildIfExists(car.transform, "Sedan_Visual");

            GameObject vis = new GameObject("Sedan_Visual");
            vis.transform.SetParent(car.transform, false);

            // Lower rocker body & sculpted hood/trunk (classic 1990s Continental / W124 silhouette)
            CreatePart("LowerBody", vis.transform, new Vector3(0f, 0.42f, 0f), new Vector3(1.98f, 0.48f, 4.55f), body, _bakedCube);
            CreatePart("FrontBumper", vis.transform, new Vector3(0f, 0.26f, 2.28f), new Vector3(2.02f, 0.24f, 0.22f), trim, _bakedCube);
            CreatePart("RearBumper", vis.transform, new Vector3(0f, 0.27f, -2.28f), new Vector3(2.02f, 0.24f, 0.22f), trim, _bakedCube);
            CreatePart("SideSkirt_L", vis.transform, new Vector3(-0.99f, 0.24f, 0f), new Vector3(0.06f, 0.14f, 2.2f), trim, _bakedCube);
            CreatePart("SideSkirt_R", vis.transform, new Vector3(0.99f, 0.24f, 0f), new Vector3(0.06f, 0.14f, 2.2f), trim, _bakedCube);

            // Hood & grille & dual headlights
            CreatePart("Hood", vis.transform, new Vector3(0f, 0.68f, 1.48f), new Vector3(1.88f, 0.14f, 1.45f), body, _bakedCube, Quaternion.Euler(2.5f, 0f, 0f));
            CreatePart("Grille", vis.transform, new Vector3(0f, 0.48f, 2.28f), new Vector3(0.92f, 0.22f, 0.06f), trim, _bakedCube);
            CreatePart("GrilleChrome", vis.transform, new Vector3(0f, 0.48f, 2.31f), new Vector3(0.96f, 0.04f, 0.03f), chrome, _bakedCube);
            CreatePart("Headlight_L", vis.transform, new Vector3(-0.68f, 0.49f, 2.28f), new Vector3(0.38f, 0.14f, 0.06f), headlight, _bakedCube);
            CreatePart("Headlight_R", vis.transform, new Vector3(0.68f, 0.49f, 2.28f), new Vector3(0.38f, 0.14f, 0.06f), headlight, _bakedCube);

            // Greenhouse cabin: sloped windshield, roof, rear window, dark side glass & pillars
            CreatePart("Roof", vis.transform, new Vector3(0f, 1.24f, -0.18f), new Vector3(1.66f, 0.09f, 1.85f), body, _bakedCube);
            CreatePart("CabinCoreGlass", vis.transform, new Vector3(0f, 0.96f, -0.18f), new Vector3(1.68f, 0.50f, 1.92f), glass, _bakedCube);
            CreatePart("Windshield", vis.transform, new Vector3(0f, 0.96f, 0.86f), new Vector3(1.66f, 0.54f, 0.10f), glass, _bakedCube, Quaternion.Euler(-28f, 0f, 0f));
            CreatePart("RearGlass", vis.transform, new Vector3(0f, 0.96f, -1.22f), new Vector3(1.66f, 0.52f, 0.10f), glass, _bakedCube, Quaternion.Euler(26f, 0f, 0f));

            // A/B/C pillars
            CreatePart("Pillar_B_L", vis.transform, new Vector3(-0.85f, 0.96f, -0.12f), new Vector3(0.06f, 0.54f, 0.14f), trim, _bakedCube);
            CreatePart("Pillar_B_R", vis.transform, new Vector3(0.85f, 0.96f, -0.12f), new Vector3(0.06f, 0.54f, 0.14f), trim, _bakedCube);
            CreatePart("Pillar_C_L", vis.transform, new Vector3(-0.83f, 0.96f, -1.16f), new Vector3(0.10f, 0.52f, 0.24f), body, _bakedCube, Quaternion.Euler(24f, 0f, 0f));
            CreatePart("Pillar_C_R", vis.transform, new Vector3(0.83f, 0.96f, -1.16f), new Vector3(0.10f, 0.52f, 0.24f), body, _bakedCube, Quaternion.Euler(24f, 0f, 0f));

            // Side mirrors
            CreatePart("Mirror_L", vis.transform, new Vector3(-1.05f, 0.82f, 0.62f), new Vector3(0.18f, 0.10f, 0.12f), body, _bakedCube);
            CreatePart("Mirror_R", vis.transform, new Vector3(1.05f, 0.82f, 0.62f), new Vector3(0.18f, 0.10f, 0.12f), body, _bakedCube);

            // Trunk deck, iconic 90s full-width tail-light bar & dual exhausts
            CreatePart("Trunk", vis.transform, new Vector3(0f, 0.68f, -1.75f), new Vector3(1.88f, 0.12f, 0.98f), body, _bakedCube);
            CreatePart("TailLightBar", vis.transform, new Vector3(0f, 0.52f, -2.28f), new Vector3(1.78f, 0.13f, 0.06f), taillight, _bakedCube);
            CreatePart("Exhaust_L", vis.transform, new Vector3(-0.52f, 0.20f, -2.36f), new Vector3(0.09f, 0.09f, 0.18f), chrome, _bakedCylinder, Quaternion.Euler(90f, 0f, 0f));
            CreatePart("Exhaust_R", vis.transform, new Vector3(0.52f, 0.20f, -2.36f), new Vector3(0.09f, 0.09f, 0.18f), chrome, _bakedCylinder, Quaternion.Euler(90f, 0f, 0f));

            // Metallic alloy rims on the 4 existing WheelVisuals
            for (int i = 0; i < 4; i++)
            {
                Transform wv = car.transform.Find($"WheelVisual_{i}");
                if (wv == null) continue;
                RemoveChildIfExists(wv, "AlloyRim");
                float side = (i % 2 == 0) ? -0.17f : 0.17f;
                CreatePart("AlloyRim", wv, new Vector3(side, 0f, 0f), new Vector3(0.42f, 0.04f, 0.42f), chrome, _bakedCylinder, Quaternion.Euler(0f, 0f, 90f));
            }
        }

        private static void UpgradeBoxTruck(Material cab, Material cargo, Material trim, Material glass, Material chrome, Material headlight, Material taillight)
        {
            GameObject truck = GameObject.Find("BoxTruck_TrafficBias");
            if (truck == null) return;

            // Note: BoxTruck root is scaled (9.5, 3, 3) along X (drives east-west across N Intersection)
            MeshRenderer rootRend = truck.GetComponent<MeshRenderer>();
            if (rootRend != null) rootRend.enabled = false;
            RemoveChildIfExists(truck.transform, "Truck_Visual");

            GameObject vis = new GameObject("Truck_Visual");
            vis.transform.SetParent(truck.transform, false);
            // Counter-scale so child units are world meters (truck faces +X)
            vis.transform.localScale = new Vector3(1f / 9.5f, 1f / 3.0f, 1f / 3.0f);

            // Heavy cab (+X front)
            CreatePart("Cab", vis.transform, new Vector3(3.4f, -0.15f, 0f), new Vector3(2.4f, 2.3f, 2.6f), cab, _bakedCube);
            CreatePart("CabWindshield", vis.transform, new Vector3(4.58f, 0.35f, 0f), new Vector3(0.1f, 0.85f, 2.3f), glass, _bakedCube);
            CreatePart("CabGrille", vis.transform, new Vector3(4.62f, -0.55f, 0f), new Vector3(0.08f, 0.65f, 1.5f), trim, _bakedCube);
            CreatePart("CabBumper", vis.transform, new Vector3(4.68f, -1.05f, 0f), new Vector3(0.24f, 0.32f, 2.7f), trim, _bakedCube);
            CreatePart("Headlight_L", vis.transform, new Vector3(4.62f, -0.68f, 0.98f), new Vector3(0.08f, 0.24f, 0.36f), headlight, _bakedCube);
            CreatePart("Headlight_R", vis.transform, new Vector3(4.62f, -0.68f, -0.98f), new Vector3(0.08f, 0.24f, 0.36f), headlight, _bakedCube);

            // Cargo box + vertical structural ribs
            CreatePart("CargoBox", vis.transform, new Vector3(-1.35f, 0.15f, 0f), new Vector3(6.6f, 2.7f, 2.85f), cargo, _bakedCube);
            for (int r = -2; r <= 2; r++)
            {
                float rx = -1.35f + r * 1.3f;
                CreatePart($"Rib_L_{r}", vis.transform, new Vector3(rx, 0.15f, 1.44f), new Vector3(0.14f, 2.65f, 0.06f), trim, _bakedCube);
                CreatePart($"Rib_R_{r}", vis.transform, new Vector3(rx, 0.15f, -1.44f), new Vector3(0.14f, 2.65f, 0.06f), trim, _bakedCube);
            }
            CreatePart("RearTailLights", vis.transform, new Vector3(-4.68f, -0.85f, 0f), new Vector3(0.08f, 0.22f, 2.4f), taillight, _bakedCube);

            // 4 heavy wheels
            float[] wx = { 3.3f, -2.8f };
            float[] wz = { 1.35f, -1.35f };
            foreach (float x in wx)
            {
                foreach (float z in wz)
                {
                    CreatePart("Wheel", vis.transform, new Vector3(x, -1.05f, z), new Vector3(0.95f, 0.28f, 0.95f), trim, _bakedCylinder, Quaternion.Euler(90f, 0f, 0f));
                    CreatePart("Rim", vis.transform, new Vector3(x, -1.05f, z + Mathf.Sign(z) * 0.24f), new Vector3(0.5f, 0.05f, 0.5f), chrome, _bakedCylinder, Quaternion.Euler(90f, 0f, 0f));
                }
            }
        }

        private static void UpgradePayphone(string objectName, Material steel, Material glass, Material phosphor, Material dark)
        {
            GameObject booth = GameObject.Find(objectName);
            if (booth == null) return;

            HideRenderer(booth.transform.Find("BoothShell"));
            RemoveChildIfExists(booth.transform, "Booth_Visual");

            GameObject vis = new GameObject("Booth_Visual");
            vis.transform.SetParent(booth.transform, false);

            // 4 steel corner posts
            float[] offs = { -0.52f, 0.52f };
            foreach (float x in offs)
                foreach (float z in offs)
                    CreatePart("Post", vis.transform, new Vector3(x, 1.3f, z), new Vector3(0.1f, 2.6f, 0.1f), steel, _bakedCube);

            // Base plinth, glowing roof canopy, 3 dark glass walls (front open)
            CreatePart("Base", vis.transform, new Vector3(0f, 0.08f, 0f), new Vector3(1.18f, 0.16f, 1.18f), steel, _bakedCube);
            CreatePart("Canopy", vis.transform, new Vector3(0f, 2.62f, 0f), new Vector3(1.26f, 0.28f, 1.26f), steel, _bakedCube);
            CreatePart("CanopySign", vis.transform, new Vector3(0f, 2.62f, 0f), new Vector3(1.30f, 0.14f, 1.30f), phosphor, _bakedCube);
            CreatePart("GlassBack", vis.transform, new Vector3(0f, 1.32f, -0.50f), new Vector3(0.95f, 2.3f, 0.04f), glass, _bakedCube);
            CreatePart("GlassLeft", vis.transform, new Vector3(-0.50f, 1.32f, 0f), new Vector3(0.04f, 2.3f, 0.95f), glass, _bakedCube);
            CreatePart("GlassRight", vis.transform, new Vector3(0.50f, 1.32f, 0f), new Vector3(0.04f, 2.3f, 0.95f), glass, _bakedCube);

            // Interior phone unit & glowing keypad
            CreatePart("PhoneUnit", vis.transform, new Vector3(0f, 1.35f, -0.36f), new Vector3(0.32f, 0.52f, 0.22f), dark, _bakedCube);
            CreatePart("KeypadGlow", vis.transform, new Vector3(0f, 1.32f, -0.24f), new Vector3(0.16f, 0.22f, 0.02f), phosphor, _bakedCube);
        }

        private static void UpgradeBuildingsAndStreets(Material trimConcrete, Material steel, Material lampGlow, Material warnRed, Material curb, Material crosswalk)
        {
            GameObject old = GameObject.Find("Sector04_ArtDress");
            if (old != null) Undo.DestroyObjectImmediate(old);

            GameObject dress = new GameObject("Sector04_ArtDress");
            Undo.RegisterCreatedObjectUndo(dress, "Create Sector04_ArtDress");

            // Dress major brutalist blocks with plinths, horizontal cornices, rooftop parapets, HVAC & antennas
            string[] towers = { "SW_Tower_Main", "SW_Alley_Slab", "SE_Block_North", "SE_Block_South", "NW_Relay_Building", "NE_Overpass_Tower" };
            foreach (string tName in towers)
            {
                GameObject b = GameObject.Find(tName);
                if (b == null) continue;
                DressBuilding(b.transform, dress.transform, trimConcrete, steel, warnRed);
            }

            // Sidewalk curbs framing the 4 central road intersections
            CreatePart("Curb_SW_N", dress.transform, new Vector3(-42f, 0.1f, -8.5f), new Vector3(68f, 0.2f, 1.2f), curb, _bakedCube);
            CreatePart("Curb_SW_E", dress.transform, new Vector3(-8.5f, 0.1f, -42f), new Vector3(1.2f, 0.2f, 68f), curb, _bakedCube);
            CreatePart("Curb_SE_N", dress.transform, new Vector3(42f, 0.1f, -8.5f), new Vector3(68f, 0.2f, 1.2f), curb, _bakedCube);
            CreatePart("Curb_SE_W", dress.transform, new Vector3(8.5f, 0.1f, -42f), new Vector3(1.2f, 0.2f, 68f), curb, _bakedCube);
            CreatePart("Curb_NW_S", dress.transform, new Vector3(-42f, 0.1f, 8.5f), new Vector3(68f, 0.2f, 1.2f), curb, _bakedCube);
            CreatePart("Curb_NW_E", dress.transform, new Vector3(-8.5f, 0.1f, 42f), new Vector3(1.2f, 0.2f, 68f), curb, _bakedCube);
            CreatePart("Curb_NE_S", dress.transform, new Vector3(42f, 0.1f, 8.5f), new Vector3(68f, 0.2f, 1.2f), curb, _bakedCube);
            CreatePart("Curb_NE_W", dress.transform, new Vector3(8.5f, 0.1f, 42f), new Vector3(1.2f, 0.2f, 68f), curb, _bakedCube);

            // Crosswalk zebra stripes at central intersection
            for (int i = -3; i <= 3; i++)
            {
                float off = i * 2.0f;
                CreatePart($"CW_N_{i}", dress.transform, new Vector3(off, 0.03f, 8.5f), new Vector3(0.9f, 0.02f, 3.2f), crosswalk, _bakedCube);
                CreatePart($"CW_S_{i}", dress.transform, new Vector3(off, 0.03f, -8.5f), new Vector3(0.9f, 0.02f, 3.2f), crosswalk, _bakedCube);
                CreatePart($"CW_E_{i}", dress.transform, new Vector3(8.5f, 0.03f, off), new Vector3(3.2f, 0.02f, 0.9f), crosswalk, _bakedCube);
                CreatePart($"CW_W_{i}", dress.transform, new Vector3(-8.5f, 0.03f, off), new Vector3(3.2f, 0.02f, 0.9f), crosswalk, _bakedCube);
            }

            // 12 brutalist arched streetlamps (emissive glow heads — zero real-time lights for WebGL 60 FPS)
            Vector3[] lampCoords =
            {
                new Vector3(-9.2f, 0f, -20f), new Vector3(9.2f, 0f, -20f),
                new Vector3(-9.2f, 0f, -44f), new Vector3(9.2f, 0f, -44f),
                new Vector3(-9.2f, 0f, 20f),  new Vector3(9.2f, 0f, 20f),
                new Vector3(-9.2f, 0f, 44f),  new Vector3(9.2f, 0f, 44f),
                new Vector3(-24f, 0f, 9.2f),  new Vector3(-24f, 0f, -9.2f),
                new Vector3(24f, 0f, 9.2f),   new Vector3(24f, 0f, -9.2f)
            };

            foreach (Vector3 pos in lampCoords)
            {
                float yaw = Mathf.Abs(pos.x) < 12f ? (pos.x < 0f ? 90f : -90f) : (pos.z < 0f ? 0f : 180f);
                CreateStreetlamp(dress.transform, pos, yaw, steel, lampGlow);
            }

            // Overpass steel guardrails on North Overpass deck
            CreatePart("Overpass_Rail_L", dress.transform, new Vector3(-6.8f, 5.45f, 78f), new Vector3(0.25f, 0.9f, 14f), steel, _bakedCube);
            CreatePart("Overpass_Rail_R", dress.transform, new Vector3(6.8f, 5.45f, 78f), new Vector3(0.25f, 0.9f, 14f), steel, _bakedCube);
        }

        private static void DressBuilding(Transform b, Transform parent, Material trimConcrete, Material steel, Material warnRed)
        {
            Vector3 pos = b.position;
            Vector3 s = b.localScale;
            float baseY = pos.y - s.y * 0.5f;
            float topY = pos.y + s.y * 0.5f;

            // Ground plinth & roofline parapet cornice
            CreatePart($"{b.name}_Plinth", parent, new Vector3(pos.x, baseY + 1.2f, pos.z), new Vector3(s.x + 1.0f, 2.4f, s.z + 1.0f), trimConcrete, _bakedCube);
            CreatePart($"{b.name}_Cornice", parent, new Vector3(pos.x, topY + 0.35f, pos.z), new Vector3(s.x + 1.2f, 0.9f, s.z + 1.2f), trimConcrete, _bakedCube);

            // Mid-height horizontal brutalist belt
            if (s.y >= 12f)
            {
                CreatePart($"{b.name}_Belt", parent, new Vector3(pos.x, pos.y, pos.z), new Vector3(s.x + 0.7f, 0.75f, s.z + 0.7f), trimConcrete, _bakedCube);
            }

            // Vertical brutalist corner pilasters
            float[] sx = { -s.x * 0.5f, s.x * 0.5f };
            float[] sz = { -s.z * 0.5f, s.z * 0.5f };
            foreach (float ox in sx)
                foreach (float oz in sz)
                    CreatePart($"{b.name}_Corner", parent, new Vector3(pos.x + ox, pos.y, pos.z + oz), new Vector3(1.1f, s.y + 0.4f, 1.1f), trimConcrete, _bakedCube);

            // Rooftop HVAC box & communications antenna (skip blocking NW_Relay_Building's terminal)
            if (b.name != "NW_Relay_Building")
            {
                CreatePart($"{b.name}_HVAC", parent, new Vector3(pos.x - s.x * 0.18f, topY + 1.6f, pos.z + s.z * 0.12f), new Vector3(3.6f, 2.0f, 2.8f), steel, _bakedCube);
                CreatePart($"{b.name}_Antenna", parent, new Vector3(pos.x + s.x * 0.22f, topY + 4.8f, pos.z - s.z * 0.18f), new Vector3(0.22f, 8.0f, 0.22f), steel, _bakedCube);
                CreatePart($"{b.name}_Beacon", parent, new Vector3(pos.x + s.x * 0.22f, topY + 8.9f, pos.z - s.z * 0.18f), new Vector3(0.42f, 0.42f, 0.42f), warnRed, _bakedCube);
            }
        }

        private static void CreateStreetlamp(Transform parent, Vector3 pos, float yaw, Material steel, Material glow)
        {
            GameObject lamp = new GameObject("Streetlamp");
            lamp.transform.SetParent(parent, false);
            lamp.transform.SetPositionAndRotation(pos, Quaternion.Euler(0f, yaw, 0f));

            CreatePart("Pole", lamp.transform, new Vector3(0f, 3.6f, 0f), new Vector3(0.22f, 7.2f, 0.22f), steel, _bakedCube);
            CreatePart("Arm", lamp.transform, new Vector3(0f, 7.1f, 1.1f), new Vector3(0.18f, 0.18f, 2.4f), steel, _bakedCube);
            CreatePart("LampHead", lamp.transform, new Vector3(0f, 6.95f, 2.15f), new Vector3(0.65f, 0.16f, 0.45f), glow, _bakedCube);
        }

        private static Renderer CreatePart(string name, Transform parent, Vector3 localPos, Vector3 localScale, Material mat, Mesh mesh, Quaternion? localRot = null)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localRotation = localRot ?? Quaternion.identity;
            go.transform.localScale = localScale;

            MeshFilter mf = go.AddComponent<MeshFilter>();
            mf.sharedMesh = mesh;

            MeshRenderer mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            return mr;
        }

        private static Transform CreatePivot(string name, Transform parent, Vector3 localPos)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            return go.transform;
        }

        private static void HideRenderer(Transform t)
        {
            if (t == null) return;
            MeshRenderer mr = t.GetComponent<MeshRenderer>();
            if (mr != null) mr.enabled = false;
        }

        private static void RemoveChildIfExists(Transform parent, string childName)
        {
            Transform child = parent.Find(childName);
            if (child != null) Object.DestroyImmediate(child.gameObject);
        }

        private static Mesh GetOrBakePrimitive(PrimitiveType type)
        {
            string assetPath = $"{BakedFolder}/{type}_WireBaked.asset";
            Mesh existing = AssetDatabase.LoadAssetAtPath<Mesh>(assetPath);
            if (existing != null) return existing;

            GameObject temp = GameObject.CreatePrimitive(type);
            Mesh src = temp.GetComponent<MeshFilter>().sharedMesh;
            Mesh baked = BarycentricMeshBaker.Bake(src);
            Object.DestroyImmediate(temp);

            if (baked != null) AssetDatabase.CreateAsset(baked, assetPath);
            return baked;
        }

        private static Material GetOrCreateLit(string name, string hex, float smoothness, float metallic)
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
            mat.SetFloat("_Metallic", metallic);
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static Material GetOrCreateEmissive(string name, string hex, float intensity)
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
            mat.EnableKeyword("_EMISSION");
            mat.SetColor("_EmissionColor", c * intensity);
            EditorUtility.SetDirty(mat);
            return mat;
        }
    }
}
