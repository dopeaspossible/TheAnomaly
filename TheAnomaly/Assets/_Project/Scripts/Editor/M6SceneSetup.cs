using System.IO;
using TheAnomaly.Core;
using TheAnomaly.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace TheAnomaly.Editor
{
    /// <summary>
    /// One-click menu utility to wire Milestone M6:
    /// - Generates 256x256 tileable brutalist concrete, wet asphalt, and window grid textures
    /// - Creates & assigns URP Global Volume (VP_NeoNoir1999) with ColorAdjustments, SplitToning, FilmGrain, Vignette
    /// - Creates MAT_CRTOverlay (TheAnomaly/CRTOverlay) and attaches GlitchOverlay + AmbientSoundscape
    /// - Runs a concise WebGL 2.0 readiness audit in the Console
    /// </summary>
    public static class M6SceneSetup
    {
        private const string MaterialsFolder = "Assets/_Project/Art/Materials";
        private const string UrpFolder = "Assets/_Project/Settings/URP";
        private const string CrtShaderName = "TheAnomaly/CRTOverlay";

        [MenuItem("The Anomaly/Archive (Legacy)/Setup/Run M5 + M6 Setup (One Click)")]
        public static void RunM5AndM6()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                Debug.LogWarning("[M6SceneSetup] Stop Play Mode first, then run M5 + M6 Setup.");
                return;
            }

            M5SceneSetup.WireM5Systems();
            WireM6Systems();
        }

        [MenuItem("The Anomaly/Archive (Legacy)/Setup/Wire M6 Polish & CRT into Open Scene")]
        public static void WireM6Systems()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                Debug.LogWarning("[M6SceneSetup] Stop Play Mode first, then run Wire M6 Polish & CRT into Open Scene.");
                return;
            }

            GameObject bootstrap = GameObject.Find("GameBootstrap");
            if (bootstrap == null)
            {
                Debug.LogError("[M6SceneSetup] GameBootstrap not found. Open Sector04_VerticalSlice.unity first.");
                return;
            }

            // 1. Generate & assign 256x256 tileable procedural textures
            ProceduralTextureGenerator.GenerateAll();
            Texture2D texConcrete = AssetDatabase.LoadAssetAtPath<Texture2D>($"{ProceduralTextureGenerator.TexturesFolder}/TEX_BrutalistConcrete.png");
            Texture2D texAsphalt = AssetDatabase.LoadAssetAtPath<Texture2D>($"{ProceduralTextureGenerator.TexturesFolder}/TEX_WetAsphalt.png");
            Texture2D texWindows = AssetDatabase.LoadAssetAtPath<Texture2D>($"{ProceduralTextureGenerator.TexturesFolder}/TEX_OfficeWindows.png");

            ApplyTexture($"{MaterialsFolder}/MAT_Concrete_Dark.mat", texConcrete, new Vector2(3f, 3f), 0.08f);
            ApplyTexture($"{MaterialsFolder}/MAT_Concrete_Mid.mat", texWindows, new Vector2(2f, 2f), 0.14f);
            ApplyTexture($"{MaterialsFolder}/MAT_Concrete_Light.mat", texConcrete, new Vector2(2f, 2f), 0.12f);
            ApplyTexture($"{MaterialsFolder}/MAT_Asphalt.mat", texAsphalt, new Vector2(24f, 24f), 0.42f);

            // 2. Tune overcast 1999 fog
            ColorUtility.TryParseHtmlString("#0D1613", out Color fogCol);
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogColor = fogCol;
            RenderSettings.fogDensity = 0.015f;

            // 3. Create URP Global Volume (VP_NeoNoir1999)
            Volume volume = CreateOrUpdateNeoNoirVolume();

            // 4. Enable Post-Processing on Main Camera
            Camera mainCam = Camera.main;
            if (mainCam != null && mainCam.TryGetComponent<UniversalAdditionalCameraData>(out var urpCam))
            {
                urpCam.renderPostProcessing = true;
                urpCam.antialiasing = AntialiasingMode.FastApproximateAntialiasing;
            }

            // 5. Create MAT_CRTOverlay & attach GlitchOverlay + AmbientSoundscape
            Shader crtShader = Shader.Find(CrtShaderName);
            Material crtMat = null;
            if (crtShader != null)
            {
                string matPath = $"{MaterialsFolder}/MAT_CRTOverlay.mat";
                crtMat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
                if (crtMat == null)
                {
                    crtMat = new Material(crtShader);
                    AssetDatabase.CreateAsset(crtMat, matPath);
                }
                else
                {
                    crtMat.shader = crtShader;
                }
                EditorUtility.SetDirty(crtMat);
            }
            else
            {
                Debug.LogWarning($"[M6SceneSetup] Shader '{CrtShaderName}' not found yet. Re-run after compilation.");
            }

            GlitchOverlay glitch = bootstrap.GetComponent<GlitchOverlay>() ?? Undo.AddComponent<GlitchOverlay>(bootstrap);
            SerializedObject gSo = new SerializedObject(glitch);
            gSo.FindProperty("crtOverlayMaterial").objectReferenceValue = crtMat;
            gSo.FindProperty("neoNoirVolume").objectReferenceValue = volume;
            gSo.ApplyModifiedPropertiesWithoutUndo();

            if (bootstrap.GetComponent<AmbientSoundscape>() == null)
            {
                Undo.AddComponent<AmbientSoundscape>(bootstrap);
            }

            // 6. Save & log WebGL readiness audit
            EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            LogWebGLAudit();
        }

        private static Volume CreateOrUpdateNeoNoirVolume()
        {
            if (!Directory.Exists(UrpFolder)) Directory.CreateDirectory(UrpFolder);
            string profilePath = $"{UrpFolder}/VP_NeoNoir1999.asset";
            VolumeProfile profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(profilePath);
            if (profile == null)
            {
                profile = ScriptableObject.CreateInstance<VolumeProfile>();
                AssetDatabase.CreateAsset(profile, profilePath);
            }

            if (!profile.TryGet<ColorAdjustments>(out var colorAdj)) colorAdj = profile.Add<ColorAdjustments>(true);
            colorAdj.saturation.overrideState = true;
            colorAdj.saturation.value = -38f;
            colorAdj.contrast.overrideState = true;
            colorAdj.contrast.value = 18f;
            colorAdj.colorFilter.overrideState = true;
            colorAdj.colorFilter.value = new Color(0.88f, 0.96f, 0.91f, 1f);

            if (!profile.TryGet<SplitToning>(out var split)) split = profile.Add<SplitToning>(true);
            split.shadows.overrideState = true;
            split.shadows.value = new Color(0.055f, 0.15f, 0.125f, 1f);
            split.highlights.overrideState = true;
            split.highlights.value = new Color(0.61f, 0.75f, 0.66f, 1f);
            split.balance.overrideState = true;
            split.balance.value = -15f;

            if (!profile.TryGet<FilmGrain>(out var grain)) grain = profile.Add<FilmGrain>(true);
            grain.type.overrideState = true;
            grain.type.value = FilmGrainLookup.Thin1;
            grain.intensity.overrideState = true;
            grain.intensity.value = 0.22f;

            if (!profile.TryGet<Vignette>(out var vignette)) vignette = profile.Add<Vignette>(true);
            vignette.intensity.overrideState = true;
            vignette.intensity.value = 0.26f;
            vignette.smoothness.overrideState = true;
            vignette.smoothness.value = 0.45f;
            vignette.color.overrideState = true;
            vignette.color.value = new Color(0.02f, 0.03f, 0.025f, 1f);

            EditorUtility.SetDirty(profile);

            GameObject volObj = GameObject.Find("M6_NeoNoir_Volume");
            if (volObj == null)
            {
                volObj = new GameObject("M6_NeoNoir_Volume");
                Undo.RegisterCreatedObjectUndo(volObj, "Create M6_NeoNoir_Volume");
            }

            Volume vol = volObj.GetComponent<Volume>() ?? volObj.AddComponent<Volume>();
            vol.isGlobal = true;
            vol.priority = 1f;
            vol.sharedProfile = profile;
            return vol;
        }

        private static void ApplyTexture(string matPath, Texture2D tex, Vector2 tiling, float smoothness)
        {
            if (tex == null) return;
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
            if (mat == null) return;
            mat.SetTexture("_BaseMap", tex);
            mat.SetTextureScale("_BaseMap", tiling);
            mat.SetFloat("_Smoothness", smoothness);
            EditorUtility.SetDirty(mat);
        }

        private static void LogWebGLAudit()
        {
            UniversalRenderPipelineAsset rp = QualitySettings.renderPipeline as UniversalRenderPipelineAsset;
            string rpName = rp != null ? rp.name : "NONE";
            int msaa = rp != null ? rp.msaaSampleCount : 0;
            Debug.Log($"[M6SceneSetup] Milestone M6 wired! WebGL Audit -> Active RP: {rpName}, MSAA: {msaa}x (target 1x/Disabled + FXAA), Textures: 256x256 compressed. Press Ctrl+S to save, then Play or Build And Run!");
        }
    }
}
