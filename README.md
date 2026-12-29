# Strange-Theory

A first-person Unity game (stage 1: fade in at the house entrance, walk inside, and Alice
comes out to greet you in a short entrance cutscene).

## ▶ How to get the scene in 3 clicks

You do **not** need to build anything by hand. The whole scene is created by one editor button.

1. **Open the project in Unity Hub**
   - Unity Hub → **Add project** (or **Open**) → select this repo folder (`Strange-Theory`) → open it.
   - This repo *is* a Unity project now (it has `Packages/` + `ProjectSettings/` + `Assets/`).
   - The project is tagged for Unity **2022.1.24f1**, so if that's the editor you have installed,
     Hub opens it directly — nothing to install. (Newer editors like 2022.3 LTS / Unity 6 also work:
     in the Hub dialog just pick your installed version from the dropdown.)
   - **No package downloads needed.** The house `.glb` is imported by a small importer that ships
     inside this project (`Assets/StrangeTheory/Editor/StrangeTheoryGlbImporter.cs`), so the project
     works even on networks where Unity's package registry (packages.unity.com) is unreachable.
   - First opening takes a while: Unity imports your ~270 MB of models (including the big house
     `.glb`, using the built-in project importer). Wait until the import bar finishes.

2. **Press the button**
   - Top menu → **Tools > Strange Theory > Build Main Scene**
   - That's the only click you need. It finds your assets, sets Alice + the animations to
     Humanoid, builds her animation controller, and creates the complete scene.

3. **Press Play**
   - The scene is saved automatically to `Assets/Scenes/MainScene.unity` and is already
     first in **File > Build Settings**.

Running the button again anytime simply rebuilds the scene fresh (safe — it only replaces
the generated scene, your models/scripts are untouched).

## 🎮 Controls

| Input | Action |
|---|---|
| `W A S D` (or arrow keys) | Walk |
| Mouse | Look around (click the Game view once to lock the cursor) |
| `Shift` | Sprint |
| `Space` | Jump |
| `Esc` | Free the mouse cursor (click again to re-lock) |

## 🏠 What's in the built scene (stage 1)

- **House** — your Sketchfab GLB, centred on the origin, sitting on the ground,
  with colliders on walls/floors so you can't walk through walls.
- **Ground** — a big 140 m × 140 m plane under everything.
- **NPC_Girl_Alice** — Alice waits just inside the house. When you walk through the front
  door, the **entrance cutscene** plays: she walks out to meet you, turns to face you,
  giggles (Laughing), then walks back outside — after which control returns to you.
  Her textures are handled for you: the builder copies her texture files next to `Alice.fbx`
  (where the FBX importer looks for them) — including `.jpg` copies of the `.jpeg` files, because
  her FBX references textures as `.jpg` — sets `*_Normal` files to NormalMap import type, and
  assigns any still-missing diffuse textures by material name. Her eyes get special handling:
  the cornea is a faint transparent shell over the eyeball (not a second opaque eyeball), and
  the eyelash colour/opacity maps are combined into one alpha texture so the lashes render as
  strands instead of solid cards.
- **House textures** — the `.glb`'s 106 embedded images are also extracted as real texture files
  in `HouseFurniture/ExtractedTextures/` (with a `textures.json` role manifest) and imported with
  correct sRGB/NormalMap settings; the tree/foliage vertex-color tint is baked into their
  material colour (Unity's Standard shader ignores vertex colours, and the TreeCards atlas is
  neutral — without this the trees render grey).
- **Player** — first-person controller + Main Camera. Pressing Play fades the screen in
  from black over ~3 seconds while you stand just outside the front door. Input is
  locked during the fade and the cutscene, then handed back to you.
- **Sun** — Directional Light + skybox.

Alice's component (`Assets/StrangeTheory/Scripts/NpcGirl.cs`) is the hook for later:
interaction (press E, dialogue) will be added there. Her animation controller already
contains states for all your clips (Idle, Walking, Sitting, SittingTalking, Laughing,
Praying, DrunkWalk, WalkStart/WalkStop, …). The entrance cutscene
(`Assets/StrangeTheory/Scripts/CutsceneController.cs`) uses WalkStart/Walking/WalkStop,
Idle and Laughing; the rest are ready for later interactions.

## 📁 Project layout

```
Assets/
  StrangeTheory/
    CharacterModel/      <- was "Character Model" (Alice.fbx + textures)
      source/model/Alice.fbx
      textures/
    HouseFurniture/      <- was "House (furniture)" (the house .glb + textures)
      source/Sketchfab_2026_11_13_15_18_41.glb
      textures/
    GameAnimations/      <- was "Game Animations" (Mixamo clips)
      Idle.fbx, Walking (1).fbx, Sitting.fbx, ...
    Scripts/
      FirstPersonController.cs   (WASD + mouse look player)
      CutsceneController.cs      (black fade-in + entrance greeting cutscene)
      NpcGirl.cs                 (Alice placeholder, Interact() stub for later)
    Editor/
      StrangeTheorySceneBuilder.cs   (Tools > Strange Theory > Build Main Scene)
Packages/manifest.json        (built-in Unity modules only — no downloads needed)
ProjectSettings/ProjectVersion.txt   (2022.1.24f1)
```

> **Why were the folders moved?** Unity only imports files that live under `Assets/`.
> The old root-level folders were invisible to Unity, so they were moved there
> (via `git mv`, so history is preserved) and renamed without spaces.
> The builder searches by file name, so you can rename/move them anywhere under
> `Assets/` later and the button will still find them.

## 🔧 Troubleshooting

- **No "Tools > Strange Theory" menu?** The Editor script didn't compile or isn't imported
  yet. Wait for the first import to finish, then check the Console (Window > General > Console)
  for red errors. The three scripts are in `Assets/StrangeTheory/Scripts` and `.../Editor`.
- **House is missing / pink / can't be imported:** the house is imported by the project's own
  importer (`Editor/StrangeTheoryGlbImporter.cs`) — no package needed. Check the Console for a
  `[Strange Theory GLB]` error; if the import is stuck from an earlier failed attempt, select the
  `.glb` in the Project window → right-click → **Reimport**. (If you still see a
  "com.unity.cloud.gltfast: Access denied / invalid dependencies" package error from an older
  version of this project: close Unity, delete the `Library` folder and
  `Packages/packages-lock.json`, pull this branch again, and reopen — the current manifest needs
  no downloads at all.)
- **Alice stands in T-pose and doesn't idle:** her rig (Character Creator `CC_Base_*` bones)
  must avatar-map as Humanoid. The builder sets Rig = Humanoid automatically; if Unity still
  can't build her avatar, a yellow warning appears in the Console. Fix once by hand:
  select `Alice.fbx` → Inspector **Rig** tab → Animation Type **Humanoid** → **Configure…**
  → check the green bones → **Apply**. The Mixamo clips are Humanoid too, so they retarget.
- **WASD/mouse do nothing in Play mode:** cursor not locked (click the Game view), or the
  project input handler. This project ships with legacy "Input Manager (Old)" input; if you
  changed it, set Edit > Project Settings > Player > Active Input Handling → **Input Manager (Old)**
  and restart the Editor once.
- **First import is slow:** normal — Alice (40 MB) + house (69 MB, 2245 parts) + 13 animations.
  Re-running the button afterwards is fast.
- **You walked through furniture:** only walls/floors/fences got colliders in stage 1 (furniture
  pieces are walk-through for now — collisions for furniture come in a later stage).
- **Something looks grey/untextured?** Check the Console for the builder's texture audit line
  (`[Strange Theory] Texture audit — House: X/Y ... Alice: A/B ...`). Materials without a base
  texture are also listed by name in a warning right after it. Note that a few materials are
  legitimately plain colours (glass, plain plaster) and will always count as untextured.
  The builder verifies the house import (extracted textures, tree vertex-colour tint and
  Standard-shader blend modes) and force-reimports the .glb once if it finds a stale import.
  For Alice, the builder also creates repaired diffuse materials under
  `StrangeTheory/Materials/Alice/` if the FBX importer left her white. If a "NormalMap
  settings" dialog ever appears anyway, leave it on **Ignore** (the builder already handles
  it) or press Fix now, both are safe.
- **"Render queue value outside of the allowed range" warnings?** Those came from MASK/BLEND
  materials whose render queue was set without the Standard shader `_Mode`. Importer v2 sets
  `_Mode` first (Cutout/Fade) and bumps the scripted-importer version so Unity reimports the
  house. If the warnings or the old look persist after pulling, close Unity, delete the
  project's `Library` folder (not `Assets`), reopen the project, and run the builder once.
- **Different Unity version?** Scripts target plain, long-stable Unity APIs (legacy Input,
  CharacterController, ModelImporter, AnimatorController) and are written to work on
  2022.1 LTS and newer (2022.3 LTS / Unity 6). If Hub asks you to pick/install an editor
  version, select the one you already have installed from the dropdown — no need to
  download a different editor. The .glb importer is built into the project, so no
  registry packages are required on any version.

## ➡ Next steps (later stages, not in this build)

1. Interaction: look at Alice + press E → dialogue UI (hook is `NpcGirl.Interact()`).
2. Alice behaviours: walking, sitting/talking, laughing states are already in her controller.
3. Interior lighting, furniture colliders, UI/HUD, menus.
