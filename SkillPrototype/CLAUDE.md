# CLAUDE.md

This file provides guidance to Claude Code when working with code in this repository.

## Project

Unity **2022.3.62f3c1** (revision 1623fc0bbb97), Windows Standalone. The game is **Blade Lab** — a fixed orthographic top-down slash/drawing practice range: swordsman (`Swordsman` / `FighterArt`), training dummy (`Training dummy` / `DummyArt`), two slime monsters, and two guns (pistol + machine gun). Runtime code uses namespace `BladeLab`; editor code uses `BladeLab.Editor`.

Working directory is `SkillPrototype` (the Unity project). Git repo root is the parent `GameDesigner`, which also holds sibling tutorial projects and design notes. `.gitignore` excludes `/Library/`, `/Temp/`, `/Logs/`, `/obj/`, `/UserSettings/`, `/MemoryCaptures/`, `/.vs/`, `*.csproj`, `*.sln`.

## Commands

### Unity editor

Editor exe lives outside the repo: `D:/2.program/11.unity/Unity Editor/Unity 2022.3.62f3c1/Editor/Unity.exe`. Project is pinned to 2022.3.62f3c1.

### Build Windows player

Editor menu `Blade Lab → Build Windows player` (`Assets/Editor/PracticeBuild.cs`). Batch equivalent:

    Unity.exe -batchmode -quit -projectPath <SkillPrototype> -buildTarget Win64 -executeMethod BladeLab.Editor.PracticeBuild.BuildWindows -logFile <log>

- Output exe: `D:/21.project/3.mirororory/GameDesigner/Playable/BladeLab.exe` (two levels above `Assets`).
- productName "Blade Lab", companyName "GameDesigner", Windowed 1280x800, resizable, runInBackground.
- Success marker: `PLAYER BUILT <exe> | <bytes>`. Failure throws.

### Re-run player acceptance

From the build directory:

    .\BladeLab.exe -force-d3d11-bitblt-model -verifyBladeLab "<absolute screenshot output dir>" -logFile "<absolute log>"

Optional flags: `-controlGuide`, `-tuningRefresh`, `-waveSweepFrames`, `-travelPanels`, `-impactFrames`, `-movingGunFrames`, `-motionFrames`, `-gunFrames`, `-verifyOffscreenCamera`.

Success marker: `BLADE LAB PLAYER CHECKS PASSED`. `-verifyBladeLab` disables PlayerPrefs persistence for that run.

### Editor checks (batch mode)

There is **no Unity test framework** (no EditMode/PlayMode test folder). Verification runs through custom check classes invoked from batch mode or the player command line:

| Method | Purpose |
| --- | --- |
| `BladeLab.Editor.CombatWorkbench.VerifyEditor` | workbench layout + combat rules |
| `BladeLab.Editor.WorkbenchViewport.VerifyBatch` | viewport/input batch regression |
| `BladeLab.Editor.TuningPanelInputCheck.Run` | sends IMGUI events to the production tuning panel |
| `BladeLab.Editor.WorkbenchTrialChecks.Run` | **must not be run with `-quit`** (editor play-mode transitions) |
| `BladeLab.Editor.WorkbenchEnvironmentChecks.Run` | environment integration |
| `BladeLab.Editor.WorkbenchTerrainScene.Create` | builds `Assets/Scenes/TerrainPractice.unity` |
| `BladeLab.Editor.WorkbenchDraft.InstallAssets` | installs draft assets |
| `BladeLab.Editor.CombatWorkbench.VerifyWorkspaceLayout` | workspace layout |

Success markers: `BLADELAB_WORKBENCH_TRIALS_OK`, `WORKBENCH POST-PLAY PREVIEW RESTORED AND SCRUBBED`.

Runtime-side verification classes live in `Assets/Scripts/World` (`MotorVerification`, `ControlsVerification`, `GunVerification`, `WaveSweepVerification`, `SlimeVerification`, `RollVerification`, `SpinVerification`, `MoveTuningVerification`, `ChargeImpactVerification`, `CombatAudioVerification`, `GunFootworkVerification`, `SlimeImpactVerification`, `MovingGunVerification`). They are `internal static`, take a `PracticeGame` plus an `Action<bool, string>` check delegate, and emit `Debug.Log` markers.

### Rebuild combat audio

    python Tools/build_combat_audio.py Logs/CombatAudioSource Assets/Resources/CombatAudio Logs/CombatAudio-Reel.wav

Needs local FFmpeg or `imageio_ffmpeg`-provided FFmpeg. Source recordings are not stored in the project; the script names each clip it actually uses.

## Architecture

- **Folders**: `Assets/Scripts/{Art, Combat, Hud, World}`, `Assets/Editor`, `Assets/Settings`, `Assets/Resources`, `Assets/Scenes`.
- **Partial-class subsystem split**: `PracticeGame` spans 20 files in `Assets/Scripts/Combat`; `FighterArt` 11 in `Assets/Scripts/Art`; `PracticeHud` 6 in `Assets/Scripts/Hud`; `CombatWorkbench` 8 in `Assets/Editor`. `CombatLibrary.cs` declares `[assembly: InternalsVisibleTo("Assembly-CSharp-Editor")]`.
- **Runtime flow**: `PracticeScene.Awake` sets `Application.targetFrameRate = 60`, builds fighter/dummy, adds `PracticeGame`, calls `Game.Initialize`, sets environment via `FindObjectOfType<PracticeEnvironment>`, adds `PracticeHud`. `Update() => TickControls(Time.unscaledDeltaTime * Speed)`. `Advance` slices `dt / Mathf.Ceil(dt * 120f)`. `SplitAt` cuts event boundaries. `Reached(elapsed, threshold) => elapsed + 0.00001f >= threshold`. `Milliseconds(v) => Mathf.RoundToInt(v * 1000f)`.
- **Damage grouping**: `meleeContacts`, `scoreHitGroups`, `scoreDummyGroups` — a given group against a given target settles once per swing.
- **Settings persistence**: PlayerPrefs version-migrated keys `BladeLab.Training.<Hash128>` plus `BladeLab.SlashSettings.v8` (current), v7…v1 legacy. `PracticeSettingsData.FormatVersion = 8`. Workbench key `"BladeLab.Workbench." + Application.dataPath`. Trial keys `BladeLab.WorkbenchTrialChecks.Stage/Payload/PreviousStart/PreviousScene`.
- **Arena constants**: `MaxHealth = 100`, `StepSeconds = 1/60`, `DummyClearance = 0.65f`, `DummyBarHeight = 1.90f`, ranged floor inset 31.4f, lean response 0.045f.
- **Data assets**: `Assets/Settings/Slash.asset`, `Assets/Settings/CombatActions/{Horizontal,Vertical,Thrust,Wave,Spin}.asset`, `Assets/Resources/CombatLibrary.asset`, `CombatPresentation.asset`, `ArtLighting.mat`. `CombatPresentation` caches `Current` statically and has a `RuntimeInitializeOnLoadMethod` `ResetRuntime`.
- **Scenes**: `Assets/Scenes/Practice.unity` (in EditorBuildSettings), `TerrainPractice.unity`.
- **Audio**: `Assets/Resources/CombatAudio` — 71 mono WAVs.

## Conventions

- Code comments are English; UI strings and player-facing docs are Chinese (`SwordMoves.Label` returns 横斩/竖劈/快刺/剑气/旋风斩). `试玩说明.md` is the player document.
- PascalCase for classes/methods/fields, camelCase for locals.
- Editor windows and menus live under the `Blade Lab` menu (`Blade Lab/战斗工作台`, `Blade Lab/创建坡面试验场`, `Blade Lab/武器与动作集`).
- ScriptableObject data assets under `Assets/Settings` use `[CreateAssetMenu]`.
- `PracticeScene.LateUpdate` reframes the camera (preview size `2.65 * Max(1, 1.6/aspect)`, encounter offset `(-1.9,0,.75)`, shake).
- `OnApplicationFocus` clears held input when unfocused and not `workbenchAutomatic`.
- `PracticeGame.Update` drives `TickControls` with scaled delta time; `Speed` scales the simulation.

## Licensing constraints (must preserve)

- `CombatAudioCredits.md` and `InputSystemNotice.md` are copied next to the built exe by `PracticeBuild.BuildWindows`. Do not remove or alter them.
- **Gunshot Sounds © 2009 Vincent Sevedge (Tabasco)**, CC-BY 3.0 — clips `cz.wav`/`sks.wav` used in `PistolShot`/`MachineShot` and in recordings/audition reels containing those cues.
- Remaining samples are CC0.
- Do not modify files outside the project without explicit authorization.

## Repository state

- Repo root `GameDesigner`, branch `main`, **no configured push destination** (`git push` fails). Commits: `10a4257` "Import GameDesigner project", `2e16ae8` "Improve Blade Lab controls and tuning workflow".
- `Logs/` is gitignored but holds build/review logs and NAS design notes (e.g. `GunTravelNASNote.md`, `ControlsNas.md`, `GameDesigner-mobile-gun-design-33.md`).

## Combat workbench workflow

Authoritative sources: `34.挥砍练习场战斗编辑器与制作流程设计.md` (player-facing editor doc) and `35.战斗工作台动作编辑与时间轴扩展设计.md` (next-version design + 2026-12-09 / 2026-12-10 implementation records). Both sit at the project root.

- Open via menu `Blade Lab → 战斗工作台` (`Assets/Editor/CombatWorkbench.cs`). Pages: 动作 / 配置 / 试验场. Config groups: 角色移动 / 武器与发射物 / 命中反馈 / 声音事件 / 特效与挂点 / 敌人行为 / 输入映射 / 装备与动作集.
- Draft vs project: edits land in the workbench draft (`HideAndDontSave`, not auto-saved); `保存到项目` writes project assets; `导入本机手感` pulls local tuning. Workspace state (zoom, scroll, collapse, lock, solo-listen, current selection) lives in the editing session; content-enable state lives in the action draft and project assets.
- Timeline: Ctrl+wheel zooms around the mouse; Shift+wheel / middle-drag / bottom scrollbar pans; right-click add; Ctrl+C/V/D and Delete; 拉伸选择 (half/double); 局部循环; track lock and enable toggles. Scaling never changes move duration.
- Pose editing: `摆姿势` toggle, pick hand/foot/head/chest/weapon control points, W move / E rotate with numeric fields; `记录` writes the pending pose into the move's keyframe, `放弃` reverts. Skeleton nodes — shoulder/hip drive downstream limbs, elbow/knee adjust independently. Right-hand trail supports Bezier tangents; `刀锋轨迹` shows real blade-tip sampling.
- Three standing verification routes: dummy in-range vs out-of-range with identical conditions; roll invincibility end at 0.27 s with a charge at −1 ms and at the end (dodge vs damage); machine gun side-walk + aim + six-round burst, comparing sixth-shot muzzle direction and hit position.
- Data flow: five sword-move assets in `Assets/Settings/CombatActions`; movement, two guns and the five sword moves referenced in `Assets/Resources/CombatLibrary.asset`; sound/effect/enemy/input definitions in `Assets/Resources/CombatPresentation.asset`. Landing materials in `Assets/Settings` (PracticeFloor, training platform/ramp/steps/wall); character and effect materials are runtime-generated; sound files in `Assets/Resources/CombatAudio`.

## Remaining work (per doc 35)

Importing arbitrary skeletal characters, full curve editing, freely extending new execution mechanics, and weapon dynamic dismount attachment are still future work. Action-template variants still use the existing input slots; terrain monsters still use the original approach/attack behavior. Bezier sampling and segmented limb rotation are implemented by the project itself — the Animation Rigging / Splines packages are not installed.
