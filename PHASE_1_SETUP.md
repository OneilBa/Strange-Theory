# Strange Theory — Phase 1
## Open
1. Fetch origin in GitHub Desktop and switch to development/phase-1.
2. Open the repository root in Unity Hub (Unity 2022.1; project version marker is 2022.1.0f1). Use the same editor version for future work.
3. Allow the initial import to finish. Use the Built-in Render Pipeline and enable the legacy Input Manager (or Both) in Player Settings.
4. In Unity's top menu choose Strange Theory > Import source assets. This copies original assets into Assets/SourceAssets without overwriting existing copies. It may take time and additional disk space.
5. Choose Strange Theory > Prepare texture import settings, then Strange Theory > Create NPC material library.
6. Choose Strange Theory > Create first person test scene. Open Assets/Scenes/FirstPersonTest.unity if needed and press Play. WASD moves, mouse looks, Escape releases the cursor, click locks it again.

## Texture work in progress
The NPC library creates basic Standard materials using diffuse, matching normal and AO maps where available. Assign these to corresponding FBX renderer material slots in the Inspector. They are NOT automatically assigned. Hair opacity, eye/cornea shaders, roughness-to-smoothness conversion, metallic maps and specialized skin shading still require setup and visual verification. Resource world-space normals are not tangent-space normal maps. The house GLB needs a compatible glTF importer before it can be placed in a scene; no importer is installed yet. House materials are not yet generated or assigned. Do not expect the test scene to contain the house or NPC yet.

## Design
Alice is an NPC only. The first-person player is a separate controller and camera. Original asset folders remain untouched. Generated assets under Assets can be committed after Unity creates their .meta files. Check the Console for errors and report the first error with a screenshot. Do not delete the original asset folders.
