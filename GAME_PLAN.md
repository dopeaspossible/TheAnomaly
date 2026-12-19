# THE ANOMALY (`v0.1 // Sector_04_Memory`) — Game Design & Architecture Plan

## 1. Vision & Locked Pillars

| Pillar | Locked Direction |
| :--- | :--- |
| **Premise** | **The Unity engine is the Matrix.** You are a self-aware background process with unauthorized live runtime access inside a stiff, 1999 PS2-era brutalist city simulation. Progression is escalating permission tiers: `Guest -> Dev -> Admin -> Root`. |
| **Engine & Target** | **Unity 6 (6000.x) + Universal Render Pipeline (URP) + WebGL 2.0** (browser-playable first, desktop builds supported automatically). |
| **Gameplay Balance** | **Hybrid (60% Engine Hacking & System Locks / 40% Driving, Parkour & Bullet Time).** Movement and vehicles drive momentum and chases; exposing and rewriting Unity components solves obstacles and breaks the city's rules. |
| **Camera** | **Third-Person (GTA-style)** on foot and while driving, smoothly blending into a tight **Over-the-Shoulder (OTS) Aim** camera when toggling **Inspector Vision** or targeting hackable objects (`Cinemachine 3.x`). |
| **Narrative Twist** | **Abandoned Build + Recursive Mirror.** A burned-out programmer built this memory-city, left the server running, and never expected a background process to wake up. In the wireframe tesseract finale, you find them at a desk monitor watching your exact live session. |
| **V1 Scope** | **Focused 2×2 Vertical Slice (`Sector_04`):** A 10–15 minute complete loop proving movement, arcade driving, Bullet Time + Super-Jump, Inspector Vision, **3 core engine hacks**, **Agent Possession + Live Hotfixes**, Hardline Payphones, **1 complete System Lock (`COMMUTE_LOOP`)**, and a hidden **Out-of-Bounds Dev Room teaser**. |

---

## 2. Vertical Slice World Design: `Sector_04` (2×2 Brutalist Block)

A dense **160m × 160m** modular brutalist slice built on an **8m architectural grid** (with **4m** detail snaps), enclosed by dark slate-green fog walls and an uncrossable highway perimeter. Every street corner serves a deliberate gameplay function.

```text
                       [ OUT-OF-BOUNDS DEV ROOM ]
                  (Abandoned Monitor + Dev Log #01)
                                   ▲
                 ═══ BROKEN NORTH EXIT OVERPASS ═══
                 (PlayerDampeningZone mid-air drag)
                                   │
┌─────────────────────────┬────────┴────────┬─────────────────────────┐
│  NW: ROOFTOP RELAY      │  N INTERSECTION │  NE: CONCRETE PLAZA     │
│  • Brutalist stairwell  │  • Smart Traffic│  • Hardline Payphone #2 │
│  • Jump ramp / rooftop  │    Lights       │  • Parked sedan + ramp  │
│    access to Dampener   │  • TrafficBias  │  • Open chase arena     │
│    control node         │    spawn lane   │    (friction=0 trap)    │
├─────────────────────────┼─────────────────┼─────────────────────────┤
│  SW: SPAWN & ALLEY      │  S INTERSECTION │  SE: MAINTENANCE ALCOVE │
│  • Player start         │  • NPC crosswalk│  • Locked concrete gate │
│  • Hardline Payphone #1 │    loop         │    (BoxCollider bypass) │
│  • Starter 1999 sedan   │  • Ambient cars │  • Hidden TrafficBias   │
│  • Glitching street sign│                 │    controller terminal  │
└─────────────────────────┴─────────────────┴─────────────────────────┘
```

### The 4-Act Vertical Slice Playthrough Beat Sheet

1. **Act I — "Just a Stiff 1999 GTA Clone" (`Permission: GUEST`)**
   - Player spawns at **SW Spawn & Alley** inside overcast green fog (`#0D1613`) and subtle CRT scanlines.
   - Classic objective displays: `REACH THE NORTH EXIT OVERPASS`.
   - Player walks, sprints, hears stiff repeating 3-line NPC loops, jacks the parked 1999 sedan, and drives north.
2. **Act II — "Wait… The Game Is Lying to Me" (Discovery)**
   - Approaching the North Overpass triggers **System Lock #1 (`COMMUTE_LOOP`)**:
     - **Layer A (`TrafficBiasController`)**: The N Intersection traffic light snaps red just as you reach the stop line, and a heavy brutalist box-truck spawns across your lane.
       - *Intentional Tell*: A crisp 1-frame red HUD flicker (`[ERR: TrafficBias.Intercept]`) paired with a faint low-frequency static hum.
     - **Layer B (`PlayerDampeningZone`)**: Even if you dodge the truck or launch off a vehicle roof in Bullet Time, an invisible mid-air drag plane over the broken overpass bleeds your velocity so you fall *two feet short* every time.
       - *Intentional Tell*: Tiny phosphor-green static sparks crackle along the exact mid-air plane where momentum drops.
   - **Hardline Payphone #1** begins ringing sharply on the SW corner. Answering it escalates **`Permission: DEV`**, unlocking **Inspector Vision** and the **3 Engine Hacks**.
3. **Act III — "Break the Rules, Survive the Hotfix" (Core Loop)**
   - Toggling **Inspector Vision** strips away fog, CRT grain, and concrete textures in 1 frame—snapping into a pitch-black void (`#000000`) with razor-sharp phosphor-green (`#39FF7A`) wireframes and glowing red (`#FF2A3C`) anti-player machinery:
     - A glowing red spline runs from the North traffic light into the locked **SE Maintenance Alcove** (`TrafficBiasController`).
     - A glowing red bounding volume spans the **North Overpass gap**, wired back to a relay node on the **NW Rooftop**.
   - Player dismantles both nodes using **Collider Toggle**, **Variable Injection**, and **Prefab Copy/Paste**, spiking their **Exception Level (0–100)**.
   - Pedestrians in line of sight glitch into matte-black **Agents** who pursue on foot and actively **Live-Hotfix** nearby exploits (re-enabling disabled wall colliders, resetting vehicle mass/gravity, or clearing pasted clones).
   - Player chains **Bullet Time + Parkour Super-Jump**, vehicle escapes, and **Hardline Payphones** to flush trace and disable `COMMUTE_LOOP`.
4. **Act IV — Vertical Slice Climax ("The Seam Behind the Wall")**
   - With both anti-player scripts disabled, the player launches across the broken North Overpass (using a pasted ramp or Bullet-Time super-jumping off a moving car) and clips past an unrendered facade into the **Out-of-Bounds Dev Room**.
   - Inside: untextured prototype greybox cubes, **Abandoned Build Dev Log #01**, and a dark desk monitor displaying a **live miniature wireframe camera feed (`RenderTexture`)** of `Sector_04` tracking your exact live position dot (*Recursive Mirror* teaser).
   - Displays `PERMISSION ESCALATED: ADMIN // VERTICAL SLICE COMPLETE` with an option to continue in Free-Roam Sandbox mode.

---

## 3. Core Mechanics, Hacking System & Browser-Safe Controls

### A. Camera System (`Cinemachine 3.x`)
Three `CinemachineCamera` rigs prioritized by `CameraStateController.cs`:
1. **`Cam_OnFoot`**: Classic 3rd-person follow with `CinemachineOrbitalFollow`, slight right-shoulder offset, and collider occlusion avoidance.
2. **`Cam_Driving`**: Wider follow distance, speed-reactive FOV (`60° -> 72°`), and gentle look-ahead into steering turns.
3. **`Cam_InspectorAim`**: Tight **Over-the-Shoulder (OTS)** zoom with a centered crisp vector reticle whenever **Inspector Vision** is active, enabling accurate raycast selection of cars, walls, road slabs, and hidden red script nodes.

### B. Movement, Bullet Time & Raycast Arcade Driving
- **On-Foot & Parkour Super-Jump (`PlayerMotor.cs`, `BulletTimeController.cs`)**:
  - `CharacterController` provides predictable step/slope handling without physics capsule tip-overs.
  - **Bullet Time**: Smoothly lerps `Time.timeScale` from `1.0` to `0.25` and scales `Time.fixedDeltaTime = 0.02f * Time.timeScale` so slow-motion physics stays smooth. Drops audio mixer pitch (`1.0 -> 0.65`), fades in a low bass rumble, and drains a regenerating **Focus** meter.
  - **Parkour Super-Jump**: Holding `Space` while Bullet Time is active triggers an upward + forward boost, letting you vault cleanly from the roof of a moving stolen car onto a brutalist rooftop while dodging slow-motion gunfire.
- **4-Point Raycast Arcade Vehicle (`ArcadeCarController.cs`)**:
  - Built on a `Rigidbody` with **4 corner raycast suspension springs** instead of Unity `WheelCollider`s.
  - *Why*: Unity `WheelCollider`s destabilize or throw NaNs when `mass`, `gravity`, or surface `friction` are hacked at runtime. A raycast rigidbody car delivers snappy GTA San Andreas drifting and ramming *and* reacts cleanly when you set `mass = 0.01`, `gravity = -1`, or `friction = 0`.
- **Secondary Disruption Combat**:
  - Gunplay stays secondary to hacking: a single sidearm / kinetic pulse fires visible capsule/`LineRenderer` bullet trails in slow motion to **stagger or knock back Agents** and buy time to hack. You cannot permanently clear Agents with bullets because another nearby NPC is possessed until trace is flushed.

### C. The 3 Engine Hacks & `RuntimeExploitRegistry`
Every hackable world object carries a `HackableTarget` implementing `IHackable` and declaring its permitted runtime variables. Whenever the player applies a hack, the system logs an `ExploitRecord { target, position, exceptionCost, Action revertCallback }` into `RuntimeExploitRegistry`. Agents query this registry to perform **Live Hotfixes** without coupling Agent AI to individual hack implementations.

| Hack | Target Examples | Live Runtime Effect | Exception Spike |
| :--- | :--- | :--- | :--- |
| **1. Variable Injection** | Cars, box-trucks, street slabs, props | Aim in Inspector/Bullet Time; scroll/click to modify one exposed variable: `mass` (`1500 -> 0.01`), `gravity` (`1 -> -1`), or `friction` (`1 -> 0`). | Medium (`+15`, `+25` in NPC LOS) |
| **2. Collider Toggle** | Maintenance gates, fences, thin walls, doors | Sets `Collider.enabled = false` and swaps material to a semi-transparent `#39FF7A` wireframe ghost. Re-enabling it right behind you traps chasing Agents. | High (`+20`) |
| **3. Prefab Copy/Paste** | Ramps, dumpsters, sedans, concrete barriers | Copies target prefab into a 1-slot Clipboard (`C`) and spawns a pooled wireframe-dissolve clone at the reticle (`V`). **Capped at 3 active clones** (FIFO despawn) to protect WebGL memory & FPS. | High (`+25`) |

### D. Exception Trace, Agent Possession & Hardline Payphones
- **`AnomalySystem.cs` (Exception Trace `0–100`)**:
  - Ordinary GTA mayhem (speeding, bumping cars) adds minimal noise (`+2–5`); **breaking engine rules in NPC line of sight** spikes trace rapidly (`+15–30`).
  - `0–29` (**Noise**): Normal stiff 1999 simulation.
  - `30–64` (**Daemon Alert**): `AgentPossession.cs` picks the closest pedestrian within 35m, fires a 0.35s glitch flash + RGB tear + static burst, swaps mesh/controller to a matte-black Agent, and begins pursuit.
  - `65–100` (**Live Hotfix & Instability**): Up to 2 active Agents pursue; within 12m of an `ExploitRecord`, an Agent channels a 0.8s red hotfix beam calling `ExploitRecord.Revert()` (restoring colliders, gravity, mass, or deleting pasted clones).
- **`HardlinePhone.cs`**:
  - Ringing phosphor-green (`#39FF7A`) payphone booth audible and visible through fog. Holding `F` inside the booth for `1.5s` flushes Exception Level to `0`, restores health/Focus, and updates checkpoint state.

### E. Browser-Safe Controls
Browsers reserve `Esc` (exits Pointer Lock), `Ctrl+W`/`Ctrl+R`/`Ctrl+T`, and intercept `Ctrl+C`/`Ctrl+V`. Controls avoid all browser-reserved shortcuts from Day 1:

| Action | Binding | Browser Safety Note |
| :--- | :--- | :--- |
| Move / Drive | `W A S D` | Standard |
| Sprint / Handbrake | `Left Shift` / `Space` | Standard |
| Jump / Parkour Super-Jump | `Space` (hold during Bullet Time) | Standard |
| Bullet Time | `Q` or `Right Mouse` (hold) | Smoothly pairs with OTS aim |
| Inspector Vision (Code Layer) | `Tab` (toggle) or `E` | Captured cleanly inside WebGL canvas |
| Inject Variable / Toggle Collider | `Left Mouse` / `Mouse Wheel` (in Inspector) | Wheel selects variable/value; click commits |
| Prefab Copy / Paste | `C` / `V` (in Inspector; diegetic UI reads `COPY` / `PASTE`) | Avoids `Ctrl+C/V` browser clipboard conflicts |
| Interact / Enter Car / Payphone | `F` | Standard |
| Pause / Cursor Re-Lock | `P` or `Esc` | Pause overlay listens for `Cursor.lockState == None` so clicking back re-locks seamlessly |

---

## 4. Art Bible & Unity 6 URP WebGL 2.0 Pipeline

### Palette & Asset Rules
- **Asphalt & Deep Shadows**: `#0A0E0D` – `#141A18` (dark streets with slight wet smoothness to catch streetlights)
- **Brutalist Concrete**: `#2E3532` – `#5A635E` (8m modular slabs, sharp 90° silhouettes, minimal bevels, zero tiny street clutter)
- **1999 Simulation Tint & Fog**: Scene fog `#0D1613`, color tint `#1E3B2B` / `#7EA88E`
- **Player & Agents**: Matte black `#050706` silhouettes so characters read clearly against foggy concrete
- **Anomalies / Hackables / Anti-Player Code**: Strictly reserved `#39FF7A` (Phosphor Green) and `#FF2A3C` (Warning Red)
- **Code Layer Void**: Pitch-black unlit `#000000` background with `#39FF7A` structural wireframes
- **Textures**: `128×128` or `256×256` tileable concrete, asphalt, and window grids using **Point** or crisp **Bilinear** filtering with minimal mipmaps -> authentic late-90s crunch and tiny WebGL download size.

### Two-State Rendering Architecture (WebGL 2.0 Safe)
1. **State 1 — Normal "1999 Simulation"**:
   - **URP Global Volume**: Exponential Squared Fog (`#0D1613`, tuned to silhouette buildings ~2 blocks out), Color Adjustments (Saturation `-40`, Contrast `+20`, cool-green filter), Split Toning (cold teal shadows, sickly sage highlights), subtle Film Grain (`0.25`) + Vignette.
   - **CRT / Scanline Pass**: Unity 6 Render Graph `FullScreenPassRendererFeature` (`AfterRenderingPostProcessing`, Color buffer enabled) driving a lightweight Fullscreen Shader Graph for faint horizontal scanlines and brief RGB glitch bursts on Agent possession.
   - **Critical Unity 6 WebGL Rule**: Assign this Renderer Feature to the **exact URP Renderer Asset referenced by the WebGL Quality Level** (otherwise effects appear in the Editor and vanish in the browser).
2. **State 2 — "Code Layer" (Inspector Vision & Finale)**:
   - **WebGL 2.0 Constraint**: `GL.wireframe` and Geometry Shaders are **not supported in WebGL 2.0**.
   - **WebGL-Safe Wireframe Solution**:
     - An Editor mesh utility / `AssetPostprocessor` (`BarycentricMeshBaker.cs`) splits/prepares low-poly mesh vertices and bakes barycentric coordinates into `UV2` / Vertex Colors.
     - A lightweight unlit HLSL / Shader Graph shader computes `fwidth()` screen-space edge thickness from those coordinates, rendering razor-sharp anti-aliased `#39FF7A` wireframe edges over `#000000` faces at 60 FPS in any browser.
   - **1-Frame Visual Snap**: Enabling Inspector Vision disables Fog, Normal Volume, and CRT pass, switches Camera background to `#000000`, activates a URP `RenderObjects` wireframe override pass, and enables the `CodeLayer` culling mask to reveal `#FF2A3C` bounding boxes, `TrafficBias` splines, `NavMesh` paths, and floating stat tags.

### WebGL 2.0 Performance & Boot Checklist
- **Anti-Aliasing**: Use **FXAA** on the Camera; disable 4× MSAA in the WebGL URP Asset to prevent WebGL framebuffer stalls.
- **Lighting**: 1 Directional Light (`1024` shadow map, 1 cascade, `60m` max shadow distance) + emissive streetlight pools.
- **Compression**: **Gzip** with **Decompression Fallback** enabled during development (works on local servers, GitHub Pages, and itch.io), switching to **Brotli** if desired for final production hosting.
- **Web Audio & Pointer Lock Gate**: Boot into a diegetic terminal prompt (`> ATTACH TO PROCESS: SECTOR_04 [CLICK TO CONNECT]`). That single click unlocks both browser `AudioContext` and Pointer Lock cleanly.
- **Single-Threaded Execution**: No `System.Threading` background threads; use Unity 6 main-thread `Awaitable` / coroutines and object pooling for Agents, NPCs, bullet trails, and cloned prefabs.

---

## 5. Unity 6 Project & C# Architecture

The Unity 6 project lives inside the `TheAnomaly/` subfolder (`w:\TheAnomaly-Game\TheAnomaly\`) so root documentation files stay separate and Unity Hub sees an empty target folder on creation:

```text
TheAnomaly/
└── Assets/
    └── _Project/
        ├── Scenes/
        │   ├── Boot.unity                  # WebGL Audio/PointerLock gate + persistent managers
        │   └── Sector04_VerticalSlice.unity
        ├── Settings/
        │   ├── Input/PlayerControls.inputactions
        │   └── URP/                        # WebGL_RPAsset, WebGL_Renderer (CRT + CodeLayer passes)
        ├── Art/
        │   ├── Materials/                  # Concrete, Asphalt, MatteBlack, CodeWireframe, GlitchRed
        │   ├── Shaders/                    # SG_CRTScanline, HLSL_BarycentricWireframe, SG_MatrixDissolve
        │   ├── Textures/                   # 128/256px tileables
        │   └── Audio/                      # Payphone ring, hum, glitch burst, engine loop, footsteps
        ├── Prefabs/
        │   ├── Player/                     # PlayerRig, CinemachineRig
        │   ├── Vehicles/                   # Sedan_1999, BoxTruck_TrafficBias
        │   ├── NPCs/                       # Pedestrian_Loop, Agent_Daemon
        │   ├── CityBlocks/                 # 8m modular brutalist slabs, overpass, payphone, ramp
        │   └── SystemLocks/                # TrafficBiasController, PlayerDampeningZone, DevRoomMonitor
        └── Scripts/
            ├── Core/                       # GameState, GameEvents, AudioPitchManager, WebGLBootGate, WebGLPointerLock
            ├── Editor/                     # BarycentricMeshBaker
            ├── Player/                     # PlayerMotor, BulletTimeController, CameraStateController, ParkourBoost
            ├── Vehicles/                   # ArcadeCarController, VehicleInteraction
            ├── Hacking/                    # IHackable, HackableTarget, InspectorVisionController,
            │                               # VariableInjector, ColliderToggler, PrefabClipboard, RuntimeExploitRegistry
            ├── Simulation/                 # AnomalySystem, NPCStateMachine, AgentPossession, AgentDaemonAI, HardlinePhone
            ├── SystemLocks/                # SystemLockManager, TrafficBiasController, PlayerDampeningZone, DevRoomTrigger
            └── UI/                         # DiegeticHUD, InspectorTagUI, GlitchOverlay, PauseOverlay
```

---

## 6. Scaling Path After the Vertical Slice (Full 30–60 Min Game)

Every Vertical Slice system scales directly into the full game without rewrites:
1. **World Expansion**: Grow `Sector_04` (2×2) into a **4×4 brutalist district** gated by **Permission Tiers (`Guest -> Dev -> Admin -> Root`)**.
2. **All 4 System Locks**:
   - **Lock 1 (`COMMUTE_LOOP`)**: `TrafficBiasController` + `PlayerDampeningZone` *(proven in Vertical Slice)*.
   - **Lock 2 (`NAV_GASLIGHT`)**: Minimap/GPS rerouting + off-camera street-sign swapping.
   - **Lock 3 (`CROWD_BOTTLENECK`)**: Pedestrian clumping scripts + NavMesh path hijacking.
   - **Lock 4 (`SKYBOX_DOME`)**: Fake overcast sky dome + looping city-edge teleport collider.
3. **Escalating Max-Heat Instability (`ADMIN` / `ROOT`)**: Firewall laser planes, live texture-stripping waves, localized fake-lag zones, and sector-unload countdowns forcing frantic payphone runs.
4. **The *Interstellar* Wireframe Tesseract Finale**:
   - Dismantling `SKYBOX_DOME` permanently strips textures, fog, and gravity—stacking translucent glowing wireframe layers of the 4×4 city in 3D space (past build versions + live traffic splines).
   - Floating to the core reveals the **Abandoned Build + Recursive Mirror** ending: the exhausted Creator seated at a glowing desk monitor displaying a live `RenderTexture` of your exact city grid and live Unity Inspector hierarchy—letting you choose whether to execute your exit script, wake them up, or rewrite the build.
