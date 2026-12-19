# THE ANOMALY — Engineering Milestones & Checklist

Track progress across the Vertical Slice (**M0–M6**) and post-slice full game expansion (**M7–M10**). Never check off a milestone until its **Browser Verification** passes in a real WebGL 2.0 build (Chrome/Edge).

---

## M0 — Unity 6 URP + WebGL Bootstrap & First Browser Smoke Test
> Follow [UNITY6_M0_SETUP.md](file:///w:/TheAnomaly-Game/UNITY6_M0_SETUP.md) to initialize `TheAnomaly/` first.

- [x] Create Unity 6 (`6000.x`) project using **Universal 3D (URP)** template inside `w:\TheAnomaly-Game\TheAnomaly`
- [x] Verify/install packages: `Input System`, `Cinemachine` (3.x / 6.x), `AI Navigation`, `ProBuilder`
- [x] Switch active Build Profile to **Web** (`1280×720`, Linear color space, Gzip + Decompression Fallback, Explicit Exceptions)
- [x] Create `Assets/_Project/Settings/URP/WebGL_RPAsset.asset` + `WebGL_Renderer.asset`, assign to Web Quality Level, disable MSAA (use FXAA), enable Render Graph
- [x] Create `Assets/_Project/Scenes/Boot.unity` with diegetic `[CLICK TO CONNECT]` gate unlocking Web Audio & Pointer Lock (`WebGLBootGate.cs`, `WebGLPointerLock.cs`)
- [x] Add `GameEvents.cs` (decoupled C# event bus) and `BarycentricMeshBaker.cs` (Editor prep for M3)
- [x] **Browser Verification**: Run **The Anomaly → Setup → Configure M0 Boot Scene**, save `Boot.unity`, and `Build And Run` in Chrome/Edge; confirm clicking `[CLICK TO ATTACH TO PROCESS]` plays the boot chime and locks the cursor, and `Esc`/`P` pauses cleanly with click-to-resume.

---

## M1 — 2×2 Brutalist Greybox, Third-Person Movement & Raycast Arcade Driving
- [x] Block out `Sector04_VerticalSlice.unity` (`160m × 160m` on an `8m / 4m` grid): SW Spawn & Alley, S Intersection, SE Maintenance Alcove + locked gate, N Intersection, NE Concrete Plaza, NW Rooftop Relay + stairwell, Broken North Overpass, Out-of-Bounds Dev Room shell (`Sector04GreyboxGenerator.cs`)
- [x] Implement `PlayerMotor.cs` (`CharacterController` walk, sprint, jump, slope/mantle handling)
- [x] Implement `ArcadeCarController.cs` (4-point raycast suspension `Rigidbody` car with snappy GTA-style steering, drift, and exposed `mass` / `gravityScale` / `surfaceFriction` parameters)
- [x] Implement `VehicleInteraction.cs` (enter/exit starter 1999 sedan with `F`)
- [x] Set up `CameraStateController.cs` + Cinemachine rigs (`Cam_OnFoot`, `Cam_Driving` with speed FOV)
- [x] **Browser Verification**: Walk, sprint, jack the sedan, drift around all 4 quadrants of `Sector_04`, and approach the broken North Overpass cleanly in WebGL.

---

## M2 — Bullet Time, Parkour Super-Jump & Stagger Trails
- [x] Implement `BulletTimeController.cs` (`Q` / RMB hold): smooth `Time.timeScale` lerp (`1.0 -> 0.25`), proportional `Time.fixedDeltaTime`, Focus meter drain/regen, and `AudioPitchManager.cs` (`1.0 -> 0.65` + sub-bass rumble)
- [x] Implement `ParkourBoost.cs`: holding/pressing `Space` in Bullet Time triggers upward + forward Super-Jump (works seamlessly off moving vehicle roofs)
- [x] Add secondary stagger sidearm / kinetic pulse (`DisruptorWeapon.cs`) with glowing capsule/`LineRenderer` bullet trails
- [x] Build initial `DiegeticHUD.cs` (Focus bar, Permission tier badge `GUEST`, minimal reticle)
- [x] **Browser Verification**: Jump off a moving stolen car in slow motion onto a low-poly rooftop in WebGL with zero physics jitter or audio clipping.

---

## M3 — Inspector Vision (WebGL Wireframe) & 3 Engine Hacks
- [x] Author `HLSL_BarycentricWireframe.shader` using `fwidth()` over baked barycentric coordinates (`UV2`/TEXCOORD2) + `#39FF7A` edge / `#000000` unlit face
- [x] Configure Code Layer override (instant 1-frame material swap + fog off + `#000000` background + `#FF2A3C` anti-player node highlight, WebGL 2.0 safe)
- [x] Implement `InspectorVisionController.cs` (`Tab` / `E`): 1-frame snap disabling Fog, switching to `Cam_InspectorAim` (OTS zoom), and showing `InspectorTagUI.cs` world-space stats
- [x] Implement `IHackable`, `HackableTarget.cs`, and `RuntimeExploitRegistry.cs` (central `ExploitRecord` list with `Revert()` callbacks)
- [x] Implement Hack 1 — Variable Injection (aim + scroll/click to modify `mass = 0.01`, `gravity = -1`, `friction = 0`)
- [x] Implement Hack 2 — Collider Toggle (disable `Collider` + swap to translucent green wireframe ghost)
- [x] Implement Hack 3 — Prefab Copy/Paste (`C` to copy, `V` to paste clone with preserved original materials, **capped at 3 active clones** FIFO)
- [x] **Browser Verification**: Toggle Inspector Vision in WebGL 2 with razor-sharp `#39FF7A` wireframes; launch a car with `gravity = -1`, walk through a disabled gate, and paste a ramp mid-air.

---

## M4 — Exception Trace, Agent Possession, Live Hotfix AI & Hardline Payphones
- [x] Implement `NPCStateMachine.cs` (lightweight looping pedestrians on `NavMesh` with stiff 3-line subtitle barks)
- [x] Implement `AnomalySystem.cs` (`0–100` Exception Trace: low gain for normal chaos, high spike for engine-rule breaking in NPC line of sight)
- [x] Implement `AgentPossession.cs` (selects nearest pedestrian within 42m at trace `>= 30`, 0.35s glitch flash + static burst, swaps to matte-black Agent; re-possesses another NPC if disrupted)
- [x] Implement `AgentDaemonAI.cs` (pursuit, stagger reaction to player shots, and **Live Hotfix** at trace `>= 65`: queries `RuntimeExploitRegistry` within 12m, fires 0.8s red beam, invokes `ExploitRecord.Revert()`)
- [x] Implement `HardlinePhone.cs` (ringing audio loop, `#39FF7A` beacon, hold `F` 1.5s to flush Exception Trace to `0`, release Agents, and refill Focus)
- [x] **Browser Verification**: Trigger an exploit in front of a pedestrian, get chased by a possessed Agent, watch the Agent re-enable a wall collider behind you, and flush trace at a ringing payphone.

---

## M5 — System Lock #1 (`COMMUTE_LOOP`) & Dev Room Teaser
- [x] Implement `SystemLockManager.cs` tracking lock states and Permission escalation (`GUEST -> DEV -> ADMIN`)
- [x] Build Lock Layer A — `TrafficBiasController.cs`: red-light flip + box-truck lane intercept at N Intersection, plus 1-frame red HUD tell (`[ERR: TrafficBias.Intercept]`), hum audio, red Inspector spline to SE Maintenance Alcove terminal, and disable interaction
- [x] Build Lock Layer B — `PlayerDampeningZone.cs`: mid-air velocity bleed over Broken North Overpass, HUD tell (`[WARN: PlayerDampeningZone.ClampVel]`), red Inspector bounding volume wired to NW Rooftop node, and disable interaction
- [x] Wire `HardlinePhone #1` ring in Act II to grant `Permission: DEV` (with terminal escalation toast)
- [x] Build `DevRoomTrigger.cs` & **Out-of-Bounds Dev Room**: untextured prototype blocks, **Abandoned Build Dev Log #01**, and desk monitor rendering a live `RenderTexture` top-down feed of `Sector_04` with the player's blinking dot (*Recursive Mirror* teaser)
- [ ] **Browser Verification**: Complete the entire 10–15 minute Vertical Slice loop from initial spawn -> discovering the gaslighting -> dismantling `COMMUTE_LOOP` -> breaching the Dev Room in WebGL.

---

## M6 — 1999 Neo-Noir Polish, Audio & WebGL Optimization Pass
- [x] Tune URP Global Volume (Exponential Squared Fog `#0D1613`, Color Adjustments, Split Toning, Film Grain `0.22`, Vignette `0.26` via `VP_NeoNoir1999.asset`)
- [x] Implement `HLSL_CRTOverlay.shader` + `GlitchOverlay.cs` (WebGL 2.0-safe CRT scanlines + vignette + triggered RGB glitch tear bands that snap OFF in Inspector Vision alongside the URP Volume)
- [x] Author `256×256` tileable brutalist concrete, wet asphalt, and repeating office window textures (`ProceduralTextureGenerator.cs`, compressed with Point/Bilinear filtering)
- [x] Add core soundscape (`AmbientSoundscape.cs`: procedural overcast city rain/wind + 60Hz hum that ducks during Inspector Vision, plus payphone ring, Bullet Time rumble, disruptor pulse, and glitch bursts)
- [x] Add WebGL readiness audit (`M6SceneSetup.LogWebGLAudit()` verifying active RP, MSAA=Disabled/FXAA, and 256×256 textures)
- [ ] **Browser Verification**: Locked 60 FPS in Chrome/Edge, clear visual shock between gritty 1999 CRT mode and razor-sharp `#39FF7A` Code Layer, ready to host/playtest.

---

## Post-Slice Full Game Roadmap (M7–M10)
- [ ] **M7 — 4×4 District Expansion & Permission Tiers**: Expand `Sector_04` to full 4×4 grid with `Guest -> Dev -> Admin -> Root` capability unlocks
- [ ] **M8 — System Locks #2–#4**: Implement `NAV_GASLIGHT` (GPS/sign swapping), `CROWD_BOTTLENECK` (NPC clumping), and `SKYBOX_DOME` (fake sky + looping edge)
- [ ] **M9 — Max-Heat Instability (`ADMIN` / `ROOT`)**: Firewall laser barriers, texture-stripping waves, fake-lag zones, and sector-unload countdowns
- [ ] **M10 — *Interstellar* Wireframe Tesseract & Creator Finale**: Stacked 3D wireframe city layers, live Unity Inspector mirror room, and final choice sequence (exit script / wake Creator / rewrite build)
