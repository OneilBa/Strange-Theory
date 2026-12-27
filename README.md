# Strange Theory

A first-person game built in Unity 2022.1.24f1.
Walk around the house and meet the girl NPC. (Animations come later.)

## What's in here
- `Assets/Models/House (furniture)/` — the environment (`.glb`)
- `Assets/Models/Character Model/` — the girl NPC (`.obj`)
- `Assets/Scripts/` — first-person controller + NPC placeholder
- `Assets/Editor/SceneBuilder.cs` — the one-click level builder
- `Packages/manifest.json` — auto-installs **glTFast** so the `.glb` imports

## How to run it (first time)
1. Open **GitHub Desktop** → make sure you are on branch `arena/a594e694-strange-theory`.
2. Click **Fetch origin**, then **Pull origin** to get the latest files.
3. Open **Unity Hub** → **Open** → select this `Strange-Theory` folder.
   - First open takes a minute: Unity installs glTFast and imports the house + NPC.
4. In Unity's top menu: **Tools ▸ Build Strange Theory Scene** (one click).
5. Press the **Play** button (top center).
   - **WASD** move · **Mouse** look · **Space** jump · **Esc** frees the cursor.

## Controls
| Key | Action |
|-----|--------|
| W A S D | Move |
| Mouse | Look |
| Space | Jump |
| Esc | Release / lock mouse |

## Notes
- The NPC currently appears as a flat-shaded model (her texture maps aren't
  wired into the `.mtl` yet). Texturing + animation are planned next.
- The house `.glb` is self-contained (textures included).
