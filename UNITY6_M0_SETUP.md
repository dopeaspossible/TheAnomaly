# Milestone M0 — Unity 6 URP + WebGL Setup Guide

Follow these steps to initialize the Unity 6 project inside a clean subfolder (`w:\TheAnomaly-Game\TheAnomaly`) so your planning docs stay at the repo root and Unity Hub does not complain about a non-empty folder.

---

## Step 1: Create the Unity 6 Project in Unity Hub

1. Open **Unity Hub** and ensure **Unity 6 (`6000.x` LTS)** is installed **with the `Web Build Support` module** checked.
2. Click **New project** and configure:
   - **Template**: `Universal 3D` (URP)
   - **Project name**: `TheAnomaly`
   - **Location**: `w:\TheAnomaly-Game`
   - *(Resulting path: `w:\TheAnomaly-Game\TheAnomaly`)*
3. Click **Create project** and wait for the Editor to open.

---

## Step 2: Install & Verify Required Packages

Open **Window → Package Manager**, switch the dropdown to **Unity Registry**, and install/verify:

1. **Input System** (`com.unity.inputsystem`)
   - When prompted to enable the new input backend, click **Yes** (or verify under **Edit → Project Settings → Player → Other Settings → Active Input Handling** is set to **Input System Package (New)** or **Both**).
2. **Cinemachine** (`com.unity.cinemachine` — version `3.x`)
3. **AI Navigation** (`com.unity.ai.navigation`)
4. **ProBuilder** (`com.unity.probuilder`) — recommended for rapid `8m / 4m` brutalist blockouts.

---

## Step 3: Switch to the Unity 6 Web Build Profile

1. Open **File → Build Profiles**.
2. Select **Web** (under Platforms) and click **Switch Profile**.
3. Click **Player Settings…** and configure the **Web** tab:
   - **Resolution and Presentation**:
     - Default Canvas Width: `1280`, Default Canvas Height: `720`
     - Run In Background: `Unchecked` (pauses cleanly when user switches browser tabs)
     - Web Template: `Minimal` or `Default`
   - **Other Settings**:
     - Color Space: `Linear`
     - Auto Graphics API: `Checked` (uses WebGL 2.0)
   - **Publishing Settings**:
     - Compression Format: `Gzip` *(switch to `Brotli` only when deploying to a server configured for Brotli headers)*
     - **Decompression Fallback**: `Checked` *(ensures local dev servers, GitHub Pages, and itch.io always boot cleanly)*
     - Data Caching: `Checked`
     - Enable Exceptions: `Explicitly Thrown Exceptions Only`

---

## Step 4: Lock In the WebGL URP Quality & Renderer Asset (Critical!)

> **Why this matters:** Unity 6 assigns different URP Pipeline Assets per Quality Level. Adding a CRT or Wireframe Renderer Feature to the PC asset while WebGL uses a different Quality Level will make effects appear in the Editor and silently vanish in the browser.

1. Create the folder structure inside Project view:
   - `Assets/_Project/Scenes`
   - `Assets/_Project/Settings/Input`
   - `Assets/_Project/Settings/URP`
   - `Assets/_Project/Scripts/Core`
   - `Assets/_Project/Scripts/Editor`
2. Open **Edit → Project Settings → Quality** and check which Quality Level is active (green checkmark) in the **Web** column (usually `Low` or `Balanced`).
3. Create (or duplicate from `Assets/Settings/`) a dedicated URP pair inside `Assets/_Project/Settings/URP/`:
   - `WebGL_RPAsset.asset` (**Universal Render Pipeline Asset**)
   - `WebGL_Renderer.asset` (**Universal Renderer Data**) — linked inside `WebGL_RPAsset` under **Renderer List**.
4. Assign `WebGL_RPAsset` to:
   - **Project Settings → Quality → Web active level → Render Pipeline Asset**
   - **Project Settings → Graphics → Default Render Pipeline** *(so Editor Play Mode matches the WebGL look 1:1)*.
5. Configure `WebGL_RPAsset` for locked 60 FPS in browsers:
   - **Anti Aliasing (MSAA)**: `Disabled` *(enable **FXAA** directly on the Main Camera instead)*
   - **HDR**: `Enabled` *(needed for clean `#39FF7A` phosphor bloom/contrast later; toggle off if testing low-end devices)*
   - **Shadows → Main Light**: `Cast Shadows` checked, Shadow Resolution `1024`, Max Distance `60`, Cascade Count `1`
6. Open **Edit → Project Settings → Graphics → Render Graph** and confirm **Compatibility Mode (Render Graph Disabled)** is **Unchecked** so Unity 6 Render Graph features work natively.

---

## Step 5: Run the M0 Browser Smoke Test

1. Save a minimal scene at `Assets/_Project/Scenes/Boot.unity` (Main Camera with FXAA enabled, solid `#0D1613` background, 1 Directional Light, and a single brutalist test cube).
2. Open **File → Build Profiles**, click **Add Open Scenes** so `Boot.unity` is index `0`.
3. Click **Build And Run** (save build output outside `Assets/`, e.g., `w:\TheAnomaly-Game\TheAnomaly\Builds\WebGL_M0\`).
4. Confirm the build opens in **Chrome or Edge**, renders smoothly at **60 FPS**, and logs zero WebGL shader/console errors in DevTools (`F12`).

---

## Next Step (Ready When You Are)

Once you've created `w:\TheAnomaly-Game\TheAnomaly` in Unity Hub and confirmed Step 1–4, let me know and I will scaffold the `Assets/_Project/` folders and generate the first M0 C# scripts directly into your project:
- `WebGLBootGate.cs` (diegetic `[CLICK TO CONNECT]` screen unlocking Web Audio & Pointer Lock)
- `WebGLPointerLock.cs` (graceful `Esc` unlock / pause / click-to-relock handling)
- `GameEvents.cs` (decoupled C# event bus for Bullet Time, Inspector Vision, Trace, and Hotfixes)
- `BarycentricMeshBaker.cs` (Editor utility preparing meshes for WebGL 2.0 wireframe rendering in M3)
