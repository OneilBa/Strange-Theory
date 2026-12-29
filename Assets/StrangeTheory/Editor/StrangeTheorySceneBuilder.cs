using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace StrangeTheory.EditorTools
{
    /// <summary>
    /// Strange Theory — one-click scene builder.
    ///
    /// MENU:  Tools > Strange Theory > Build Main Scene
    ///
    /// What it does (in order):
    ///   1. Finds your assets anywhere under Assets/
    ///        - House:   HouseFurniture/source/Sketchfab_*.glb
    ///        - Girl:    CharacterModel/source/model/Alice.fbx
    ///        - Clips:   GameAnimations/*.fbx   (Mixamo, retargeted)
    ///   2. Sets Alice + every animation clip to Rig = Humanoid, so the
    ///      Mixamo clips retarget onto Alice's Character Creator rig.
    ///   3. Builds Assets/StrangeTheory/Animations/NpcGirl.controller
    ///      (Idle is the default state; the other clips become states
    ///      ready to use later, e.g. SittingTalking, Laughing, Walking).
    ///   4. Creates a fresh empty scene and fills it with:
    ///        - big Ground plane (with collider)
    ///        - your House (centred on origin, sitting on y=0,
    ///          wall/floor colliders added automatically)
    ///        - NPC_Girl_Alice standing by the main entry, Idle playing,
    ///          facing the player spawn, with collider + NpcGirl script
    ///        - Player first-person controller (WASD + mouse look,
    ///          Shift = sprint, Space = jump) with Main Camera
    ///        - Directional Light sun + skybox lighting
    ///   5. Saves everything to Assets/Scenes/MainScene.unity and puts
    ///      it first in File > Build Settings.
    ///
    /// Running it again simply rebuilds the scene from scratch.
    /// Requirements: none extra. The .glb house is imported by the built-in
    /// importer shipped in this project (Editor/StrangeTheoryGlbImporter.cs),
    /// so no package downloads are needed.
    /// </summary>
    public static class StrangeTheorySceneBuilder
    {
        private const string RootFolder = "Assets/StrangeTheory";
        private const string AnimationsFolder = RootFolder + "/Animations";
        private const string MaterialsFolder = RootFolder + "/Materials";
        private const string ScenesFolder = "Assets/Scenes";
        private const string ScenePath = ScenesFolder + "/MainScene.unity";
        private const string ControllerPath = AnimationsFolder + "/NpcGirl.controller";
        private const string GroundMaterialPath = MaterialsFolder + "/GroundMat.mat";

        // Animation file (without extension, lower-case) -> Animator state name + loop flag.
        // Only clips that actually exist in GameAnimations are used.
        private static readonly Dictionary<string, StateSpec> AnimationStates =
            new Dictionary<string, StateSpec>(StringComparer.OrdinalIgnoreCase)
            {
                { "idle",                 new StateSpec("Idle",           true) },
                { "walking",              new StateSpec("Walking",        true) },
                { "sitting",              new StateSpec("Sitting",        true) },
                { "sitting talking",      new StateSpec("SittingTalking", true) },
                { "laughing",             new StateSpec("Laughing",       true) },
                { "praying",              new StateSpec("Praying",        true) },
                { "drunk walk",           new StateSpec("DrunkWalk",      true) },
                { "female start walking", new StateSpec("WalkStart",      false) },
                { "female stop walking",  new StateSpec("WalkStop",       false) },
                { "right turn",           new StateSpec("RightTurn",      false) },
                { "fallen idle",          new StateSpec("FallenIdle",     true) },
                { "falling down",         new StateSpec("FallingDown",    false) },
                { "female laying pose",   new StateSpec("LayingPose",     true) },
            };

        private class StateSpec
        {
            public readonly string StateName;
            public readonly bool Loop;

            public StateSpec(string stateName, bool loop)
            {
                StateName = stateName;
                Loop = loop;
            }
        }

        [MenuItem("Tools/Strange Theory/Build Main Scene")]
        public static void BuildMainScene()
        {
            Scene currentScene = SceneManager.GetActiveScene();
            if (currentScene.isDirty)
            {
                bool build = EditorUtility.DisplayDialog(
                    "Strange Theory",
                    "Build a brand-new Main Scene?\n\n" +
                    "This replaces the contents of the current (unsaved) scene with:\n" +
                    "house + ground + Alice the NPC + first-person player.\n\n" +
                    "Your models and scripts are not touched.",
                    "Build Scene", "Cancel");
                if (!build)
                {
                    return;
                }
            }

            try
            {
                EditorUtility.DisplayProgressBar("Strange Theory", "1/7 Finding your assets...", 0.05f);
                AssetDatabase.Refresh();

                string alicePath = FindModelByFileName("Alice");
                string housePath = FindHouseModelPath();
                Dictionary<string, string> animationPaths = FindAnimationPaths();

                if (string.IsNullOrEmpty(housePath))
                {
                    EditorUtility.DisplayDialog(
                        "Strange Theory — house not found",
                        "I could not find the house model (.glb / .gltf).\n\n" +
                        "Expected something like:\nAssets/StrangeTheory/HouseFurniture/source/Sketchfab_....glb\n\n" +
                        "The project includes its own .glb importer " +
                        "(Editor/StrangeTheoryGlbImporter.cs), so no package install is needed. " +
                        "If the file is there, check the Console (Window > General > Console) " +
                        "for a '[Strange Theory GLB]' import error, fix that, then try again.",
                        "OK");
                    return;
                }

                if (string.IsNullOrEmpty(alicePath))
                {
                    EditorUtility.DisplayDialog(
                        "Strange Theory — Alice not found",
                        "I could not find Alice.fbx.\n\n" +
                        "Expected something like:\nAssets/StrangeTheory/CharacterModel/source/model/Alice.fbx\n\n" +
                        "Move the file back there (anywhere under Assets/ works) and try again.",
                        "OK");
                    return;
                }

                TrySetLegacyInputHandler();

                // Alice's diffuse/normal texture files live in
                // CharacterModel/textures/, but the FBX importer only looks in
                // the folder next to Alice.fbx (source/model/textures/), which
                // only contains the AO/metallic maps. Copy the missing texture
                // files over BEFORE configuring/reimporting her, so her skin,
                // clothes and hair actually get their textures.
                CopyAliceTexturesToModelFolder(alicePath);
                ConfigureAliceTextureImporters(alicePath);

                EditorUtility.DisplayProgressBar("Strange Theory", "2/7 Setting Alice + animations to Humanoid rig (this import can take a minute)...", 0.15f);
                ConfigureHumanoidRig(alicePath, false);
                foreach (KeyValuePair<string, string> entry in animationPaths)
                {
                    StateSpec spec;
                    bool loop = AnimationStates.TryGetValue(entry.Key, out spec) && spec.Loop;
                    ConfigureHumanoidRig(entry.Value, loop);
                }
                AssetDatabase.Refresh();

                EditorUtility.DisplayProgressBar("Strange Theory", "3/7 Building Alice's animation controller...", 0.35f);
                string controllerPath = BuildAnimatorController(animationPaths);
                Avatar aliceAvatar = FindAvatar(alicePath);
                if (aliceAvatar == null)
                {
                    Debug.LogWarning("[Strange Theory] No valid Humanoid avatar was created for Alice. " +
                                     "She will still appear in the scene, but the Mixamo idle may not move her. " +
                                     "In that case select Alice.fbx > Rig tab > configure/CC Base bones once in the Inspector.");
                }
                TryAssignAliceDiffuseTextures(alicePath);
                ConfigureExtractedHouseTextures(housePath);

                EditorUtility.DisplayProgressBar("Strange Theory", "4/7 Checking the house and Alice can be instantiated...", 0.45f);
                GameObject housePrefab = AssetDatabase.LoadAssetAtPath<GameObject>(housePath);
                if (housePrefab == null)
                {
                    EditorUtility.DisplayDialog(
                        "Strange Theory — house could not be imported",
                        "Unity found the .glb file but cannot turn it into a 3D object.\n\n" +
                        "The built-in importer (Editor/StrangeTheoryGlbImporter.cs) may have failed, " +
                        "or an older failed import is cached. Check the Console for a " +
                        "'[Strange Theory GLB]' error. If there is none: select the .glb file in the " +
                        "Project window, right-click -> Reimport, wait for it to finish, then run " +
                        "this menu again.",
                        "OK");
                    return;
                }

                GameObject alicePrefab = AssetDatabase.LoadAssetAtPath<GameObject>(alicePath);
                if (alicePrefab == null)
                {
                    EditorUtility.DisplayDialog(
                        "Strange Theory — Alice could not be imported",
                        "Unity found Alice.fbx but cannot load it as a model.\n" +
                        "Select Alice.fbx in the Project window and check the Console " +
                        "(Window > General > Console) for an import error, then try again.",
                        "OK");
                    return;
                }

                // Unity can keep a cached .glb import from an older importer
                // version. Verify the actual materials (extracted textures,
                // tree vertex-colour tint, Standard shader _Mode/render
                // queue) and force a clean synchronous reimport if stale.
                if (housePrefab != null)
                {
                    int houseTotalMaterials;
                    int houseTexturedMaterials;
                    List<string> houseMissingAtImport = new List<string>();
                    CountMaterialTextures(housePrefab, out houseTotalMaterials, out houseTexturedMaterials, houseMissingAtImport);
                    string houseRefreshReason;
                    bool houseNeedsRefresh = HouseNeedsTextureRefresh(housePrefab, housePath, out houseRefreshReason);
                    Debug.Log("[Strange Theory] House prefab check: " + houseTexturedMaterials + "/" + houseTotalMaterials +
                              " materials have a base texture; needs refresh: " + houseNeedsRefresh +
                              (string.IsNullOrEmpty(houseRefreshReason) ? "." : " (" + houseRefreshReason + ")."));
                    if (houseNeedsRefresh)
                    {
                        Debug.LogWarning("[Strange Theory] Forcing a clean house reimport: " + houseRefreshReason +
                                         " This takes a few minutes once, then future builds are fast.");
                        AssetDatabase.ImportAsset(housePath, ImportAssetOptions.ForceUpdate | ImportAssetOptions.ForceSynchronousImport);
                        housePrefab = AssetDatabase.LoadAssetAtPath<GameObject>(housePath);
                        if (housePrefab != null)
                        {
                            CountMaterialTextures(housePrefab, out houseTotalMaterials, out houseTexturedMaterials, houseMissingAtImport);
                            string afterReason;
                            bool stillNeedsRefresh = HouseNeedsTextureRefresh(housePrefab, housePath, out afterReason);
                            Debug.Log("[Strange Theory] House prefab check after reimport: " + houseTexturedMaterials + "/" + houseTotalMaterials +
                                      " materials have a base texture; still needs refresh: " + stillNeedsRefresh +
                                      (string.IsNullOrEmpty(afterReason) ? "." : " (" + afterReason + ")."));
                        }
                    }
                }

                EditorUtility.DisplayProgressBar("Strange Theory", "5/7 Creating the scene: ground, house, Alice, player...", 0.6f);
                Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

                SetupLightingAndSky();
                CreateGround();

                GameObject house = InstantiatePrefabRoot(housePrefab, "House");
                Bounds houseBounds;
                PositionHouse(house, out houseBounds);
                AddStructuralColliders(house);

                Vector3 playerSpawn;
                Vector3 playerLookTarget;
                Vector3 npcPosition;
                Vector3 girlStartPosition;
                Vector3 meetPosition;
                Vector3 doorwayPosition;
                Vector3 outsidePosition;
                Vector3 triggerCenterPosition;
                Vector3 entranceOutward;
                ComputeSpawnPoints(house, houseBounds,
                    out playerSpawn, out playerLookTarget, out npcPosition,
                    out girlStartPosition, out meetPosition, out doorwayPosition, out outsidePosition,
                    out triggerCenterPosition, out entranceOutward);

                GameObject alice = CreateNpc(alicePrefab, npcPosition, playerSpawn, controllerPath, aliceAvatar);
                string aliceRepairSummary = RepairAliceMaterials(alice, alicePath);
                GameObject player = CreatePlayer(playerSpawn, playerLookTarget);
                CreateCutscene(alice, player, girlStartPosition, meetPosition, doorwayPosition, outsidePosition, triggerCenterPosition, entranceOutward);

                string textureSummary = AuditTextures(house, alice) + " Alice repair: " + aliceRepairSummary + ".";

                EditorUtility.DisplayProgressBar("Strange Theory", "6/7 Saving Assets/Scenes/MainScene.unity...", 0.85f);
                EnsureFolder(ScenesFolder);
                EditorSceneManager.MarkSceneDirty(scene);
                bool saved = EditorSceneManager.SaveScene(scene, ScenePath);
                if (!saved)
                {
                    EditorUtility.DisplayDialog(
                        "Strange Theory — save failed",
                        "The scene was built but could not be saved to:\n" + ScenePath + "\n\n" +
                        "Use File > Save As... to save it manually.",
                        "OK");
                    return;
                }

                EditorBuildSettings.scenes = new[]
                {
                    new EditorBuildSettingsScene(ScenePath, true)
                };

                AssetDatabase.SaveAssets();
                AssetDatabase.Refresh();

                Selection.activeObject = player;
                SceneView.RepaintAll();

                Debug.Log("[Strange Theory] Done! Scene saved to " + ScenePath + ". Press Play: black fade-in at the house entrance, walk inside to trigger Alice's greeting cutscene, then WASD move, Mouse look, Shift sprint, Space jump, Esc free cursor.");
                EditorUtility.DisplayDialog(
                    "Strange Theory — scene ready!",
                    "Done! One click built the whole stage-1 scene:\n\n" +
                    "• House (with wall/floor colliders)\n" +
                    "• Ground\n" +
                    "• Alice the NPC girl — the entrance cutscene below\n" +
                    "• You: first-person player\n\n" +
                    "Press Play: the screen fades in from black at the front door.\n" +
                    "Walk into the house — Alice comes out to meet you,\n" +
                    "giggles, then heads back outside.\n\n" +
                    "Controls: WASD = walk, Mouse = look,\nShift = sprint, Space = jump, Esc = free cursor.\n\n" +
                    "Textures: " + textureSummary + "\n\n" +
                    "Saved as:\n" + ScenePath,
                    "OK");
            }
            catch (Exception exception)
            {
                Debug.LogError("[Strange Theory] Build failed:\n" + exception);
                EditorUtility.DisplayDialog(
                    "Strange Theory — build failed",
                    "Something went wrong while building the scene.\n\n" +
                    "Open Window > General > Console for the full error, then try again.\n\n" + exception.Message,
                    "OK");
            }
            finally
            {
                EditorUtility.ClearProgressBar();
            }
        }

        // ------------------------------------------------------------------
        // Asset finding
        // ------------------------------------------------------------------

        private static string FindModelByFileName(string fileNameWithoutExtension)
        {
            string[] guids = AssetDatabase.FindAssets(fileNameWithoutExtension + " t:Model");
            foreach (string guid in guids)
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                string name = Path.GetFileNameWithoutExtension(path);
                if (string.Equals(name, fileNameWithoutExtension, StringComparison.OrdinalIgnoreCase))
                {
                    return path;
                }
            }

            // Fallback: any asset with that file name (e.g. if the FBX is
            // imported with a different main-object type).
            guids = AssetDatabase.FindAssets(fileNameWithoutExtension);
            foreach (string guid in guids)
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (path.EndsWith(".fbx", StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(Path.GetFileNameWithoutExtension(path), fileNameWithoutExtension, StringComparison.OrdinalIgnoreCase))
                {
                    return path;
                }
            }

            return null;
        }

        private static string FindHouseModelPath()
        {
            string bestPath = null;
            int bestScore = -1;

            // Assets imported by a ScriptedImporter (our built-in GLB importer)
            // do not reliably match the "t:Model" / "t:Prefab" search filters,
            // so scan *every* asset in the database by file extension...
            try
            {
                foreach (string guid in AssetDatabase.FindAssets(""))
                {
                    string path = AssetDatabase.GUIDToAssetPath(guid);
                    int score = ScoreHousePath(path);
                    if (score > bestScore)
                    {
                        bestScore = score;
                        bestPath = path;
                    }
                }
            }
            catch (Exception exception)
            {
                Debug.LogWarning("[Strange Theory] Asset search failed: " + exception.Message);
            }

            // ...and fall back to scanning the actual files under Assets/.
            // This also finds the .glb if Unity has not indexed/imported it yet
            // (AssetDatabase.Refresh() at the start of the build imports it).
            try
            {
                string assetsRoot = Application.dataPath;
                foreach (string filePath in Directory.GetFiles(assetsRoot, "*.glb", SearchOption.AllDirectories))
                {
                    string assetPath = ToAssetPath(filePath);
                    int score = ScoreHousePath(assetPath);
                    if (score > bestScore)
                    {
                        bestScore = score;
                        bestPath = assetPath;
                    }
                }
                foreach (string filePath in Directory.GetFiles(assetsRoot, "*.gltf", SearchOption.AllDirectories))
                {
                    string assetPath = ToAssetPath(filePath);
                    int score = ScoreHousePath(assetPath);
                    if (score > bestScore)
                    {
                        bestScore = score;
                        bestPath = assetPath;
                    }
                }
            }
            catch (Exception exception)
            {
                Debug.LogWarning("[Strange Theory] File scan for the house model failed: " + exception.Message);
            }

            if (bestPath != null)
            {
                Debug.Log("[Strange Theory] House model found at: " + bestPath);
            }

            return bestPath;
        }

        private static int ScoreHousePath(string path)
        {
            if (string.IsNullOrEmpty(path))
            {
                return -1;
            }

            string lower = path.ToLowerInvariant();
            bool isGlb = lower.EndsWith(".glb") || lower.EndsWith(".gltf");
            if (!isGlb)
            {
                return -1;
            }

            int score = 10;
            if (lower.Contains("sketchfab")) score += 100;
            if (lower.EndsWith(".glb")) score += 50;
            if (lower.Contains("house")) score += 20;
            return score;
        }

        private static string ToAssetPath(string absoluteFilePath)
        {
            string fullPath = Path.GetFullPath(absoluteFilePath).Replace('\\', '/');
            string assetsRoot = Path.GetFullPath(Application.dataPath).Replace('\\', '/').TrimEnd('/');
            if (fullPath.StartsWith(assetsRoot, StringComparison.OrdinalIgnoreCase))
            {
                return "Assets" + fullPath.Substring(assetsRoot.Length);
            }
            return fullPath;
        }

        private static Dictionary<string, string> FindAnimationPaths()
        {
            Dictionary<string, string> paths = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            string[] guids = AssetDatabase.FindAssets("t:Model");
            foreach (string guid in guids)
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (!path.EndsWith(".fbx", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                // Animation-only FBXs live in GameAnimations. Alice doesn't.
                string fileName = Path.GetFileNameWithoutExtension(path);
                if (string.Equals(fileName, "Alice", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                // Prefer the GameAnimations folder if a name appears twice.
                string key = NormalizeAnimationKey(fileName);
                string existing;
                if (!paths.TryGetValue(key, out existing) ||
                    path.ToLowerInvariant().Contains("gameanimations"))
                {
                    paths[key] = path;
                }
            }

            return paths;
        }

        private static string NormalizeAnimationKey(string fileNameWithoutExtension)
        {
            string name = fileNameWithoutExtension.Trim();

            // "Walking (1)" -> "Walking"
            int parenthesisIndex = name.IndexOf(" (", StringComparison.Ordinal);
            if (parenthesisIndex > 0)
            {
                name = name.Substring(0, parenthesisIndex).Trim();
            }

            return name;
        }

        // ------------------------------------------------------------------
        // Import setup: Humanoid rig + looping clips
        // ------------------------------------------------------------------

        private static void ConfigureHumanoidRig(string assetPath, bool loopClips)
        {
            ModelImporter importer = AssetImporter.GetAtPath(assetPath) as ModelImporter;
            if (importer == null)
            {
                return;
            }

            try
            {
                // NOTE: the Humanoid enum member is called "Human" in some
                // Unity versions (incl. the 2022.1 docs) and "Humanoid" in
                // others, so resolve it by name at runtime instead of
                // referencing the member directly (which would not compile
                // on versions using the other name).
                System.Type animationTypeEnum = typeof(ModelImporterAnimationType);
                object humanoidValue = null;
                foreach (string memberName in new[] { "Human", "Humanoid" })
                {
                    if (System.Enum.IsDefined(animationTypeEnum, memberName))
                    {
                        humanoidValue = System.Enum.Parse(animationTypeEnum, memberName);
                        break;
                    }
                }
                if (humanoidValue != null)
                {
                    importer.animationType = (ModelImporterAnimationType)humanoidValue;
                }

                importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;

                // Make sure the importer actually imports materials+textures
                // (the enum member names differ between Unity versions, so
                // set it by reflection and log what it was).
                TrySetMaterialImportMode(importer, assetPath);

                // ModelImporter has no "clips" property: edited clip settings
                // live in clipAnimations, and the FBX takes are exposed as
                // defaultClipAnimations. Use the edited list if present,
                // otherwise start from the defaults (the documented pattern).
                ModelImporterClipAnimation[] clips = importer.clipAnimations;
                if (clips == null || clips.Length == 0)
                {
                    clips = importer.defaultClipAnimations;
                }

                if (clips != null && clips.Length > 0)
                {
                    for (int i = 0; i < clips.Length; i++)
                    {
                        // Mixamo clips are often all named similarly; the file
                        // name is the reliable hint for looping. On the
                        // importer clip the looping flag is called "loop"
                        // ("isLooping" only exists on the imported AnimationClip).
                        clips[i].loop = loopClips;
                    }
                    importer.clipAnimations = clips;
                }

                importer.SaveAndReimport();
            }
            catch (Exception exception)
            {
                Debug.LogWarning("[Strange Theory] Could not set Humanoid import on " + assetPath + ": " + exception.Message);
            }
        }

        private static void TrySetMaterialImportMode(ModelImporter importer, string assetPath)
        {
            try
            {
                System.Reflection.PropertyInfo property = typeof(ModelImporter).GetProperty("materialImportMode");
                if (property == null)
                {
                    return;
                }

                object currentValue = property.GetValue(importer, null);
                string[] candidateNames = { "ImportStandardMaterials", "ImportStandard", "ImportBuiltInMaterials", "ImportBuiltIn" };
                foreach (string candidateName in candidateNames)
                {
                    if (!System.Enum.IsDefined(property.PropertyType, candidateName))
                    {
                        continue;
                    }

                    object desiredValue = System.Enum.Parse(property.PropertyType, candidateName);
                    if (desiredValue.Equals(currentValue))
                    {
                        Debug.Log("[Strange Theory] " + assetPath + " material import mode is already '" + candidateName + "'.");
                    }
                    else
                    {
                        property.SetValue(importer, desiredValue, null);
                        Debug.Log("[Strange Theory] " + assetPath + " material import mode: '" + currentValue + "' -> '" + candidateName + "'.");
                    }
                    return;
                }

                Debug.LogWarning("[Strange Theory] " + assetPath + ": no known material import mode found (current: '" + currentValue + "'). " +
                                 "If textures are missing, select the model and set Materials > Material Import Mode in the Inspector.");
            }
            catch (Exception exception)
            {
                Debug.LogWarning("[Strange Theory] Could not set material import mode on " + assetPath + ": " + exception.Message);
            }
        }

        private static Avatar FindAvatar(string assetPath)
        {
            foreach (UnityEngine.Object asset in AssetDatabase.LoadAllAssetsAtPath(assetPath))
            {
                Avatar avatar = asset as Avatar;
                if (avatar != null)
                {
                    return avatar;
                }
            }

            return null;
        }

        /// <summary>
        /// Copies Alice's texture files from CharacterModel/textures/ into
        /// source/model/textures/ (next to Alice.fbx), skipping files that
        /// already exist there. The FBX importer resolves the texture paths
        /// embedded in the FBX relative to the model folder, so without this
        /// step her diffuse/normal maps are missing and she imports grey.
        /// Best-effort only — never fails the build.
        /// </summary>
        private static void CopyAliceTexturesToModelFolder(string alicePath)
        {
            try
            {
                string modelDir = Path.GetDirectoryName(alicePath).Replace('\\', '/');
                string characterRoot = Path.GetDirectoryName(Path.GetDirectoryName(modelDir)).Replace('\\', '/');
                string sourceDir = characterRoot + "/textures";
                string targetDir = modelDir + "/textures";

                string sourceAbs = ToAbsoluteAssetPath(sourceDir);
                string targetAbs = ToAbsoluteAssetPath(targetDir);
                if (!Directory.Exists(sourceAbs))
                {
                    Debug.LogWarning("[Strange Theory] Alice texture folder not found at " + sourceDir + " — skipping texture copy.");
                    return;
                }

                Directory.CreateDirectory(targetAbs);

                int copied = 0;
                foreach (string filePath in Directory.GetFiles(sourceAbs))
                {
                    string extension = Path.GetExtension(filePath);
                    bool isTexture =
                        extension.Equals(".png", StringComparison.OrdinalIgnoreCase) ||
                        extension.Equals(".jpg", StringComparison.OrdinalIgnoreCase) ||
                        extension.Equals(".jpeg", StringComparison.OrdinalIgnoreCase) ||
                        extension.Equals(".tga", StringComparison.OrdinalIgnoreCase);
                    if (!isTexture)
                    {
                        continue;
                    }

                    string destination = Path.Combine(targetAbs, Path.GetFileName(filePath));
                    if (!File.Exists(destination))
                    {
                        File.Copy(filePath, destination);
                        copied++;
                    }

                    // Alice's FBX references many textures as .jpg while the
                    // files in this repo are .jpeg (and vice versa). The FBX
                    // importer matches by exact file name, so provide both.
                    string variantExtension = null;
                    if (extension.Equals(".jpeg", StringComparison.OrdinalIgnoreCase))
                    {
                        variantExtension = ".jpg";
                    }
                    else if (extension.Equals(".jpg", StringComparison.OrdinalIgnoreCase))
                    {
                        variantExtension = ".jpeg";
                    }

                    if (variantExtension != null)
                    {
                        string variantDestination = Path.Combine(targetAbs, Path.GetFileNameWithoutExtension(filePath) + variantExtension);
                        if (!File.Exists(variantDestination))
                        {
                            File.Copy(filePath, variantDestination);
                            copied++;
                        }
                    }
                }

                Debug.Log("[Strange Theory] Copied " + copied + " Alice texture file(s) into " + targetDir + " so the FBX importer finds her diffuse/normal maps.");
                if (copied > 0)
                {
                    AssetDatabase.Refresh();
                }
            }
            catch (Exception exception)
            {
                Debug.LogWarning("[Strange Theory] Could not copy Alice textures next to her model: " + exception.Message);
            }
        }

        /// <summary>
        /// Sets Unity texture import types for the files next to Alice.fbx:
        /// *_Normal files become NormalMap (otherwise Unity pops up the
        /// "NormalMap settings" dialog and samples them wrong), diffuse files
        /// become Default + sRGB. Runs before Alice herself is reimported.
        /// </summary>
        private static void ConfigureAliceTextureImporters(string alicePath)
        {
            string modelDir = Path.GetDirectoryName(alicePath).Replace('\\', '/');
            string characterRoot = Path.GetDirectoryName(Path.GetDirectoryName(modelDir)).Replace('\\', '/');
            ConfigureTextureImportersInFolder(modelDir + "/textures", "Alice model folder");
            ConfigureTextureImportersInFolder(characterRoot + "/textures", "Alice textures folder");
        }

        private static void ConfigureTextureImportersInFolder(string assetFolder, string label)
        {
            try
            {
                string folderAbs = ToAbsoluteAssetPath(assetFolder);
                if (!Directory.Exists(folderAbs))
                {
                    return;
                }

                int normalMapsSet = 0;
                int diffuseChecked = 0;

                foreach (string filePath in Directory.GetFiles(folderAbs))
                {
                    string extension = Path.GetExtension(filePath);
                    bool isTexture =
                        extension.Equals(".png", StringComparison.OrdinalIgnoreCase) ||
                        extension.Equals(".jpg", StringComparison.OrdinalIgnoreCase) ||
                        extension.Equals(".jpeg", StringComparison.OrdinalIgnoreCase) ||
                        extension.Equals(".tga", StringComparison.OrdinalIgnoreCase);
                    if (!isTexture)
                    {
                        continue;
                    }

                    string assetPath = assetFolder + "/" + Path.GetFileName(filePath);
                    TextureImporter textureImporter = AssetImporter.GetAtPath(assetPath) as TextureImporter;
                    if (textureImporter == null)
                    {
                        continue;
                    }

                    string baseName = Path.GetFileNameWithoutExtension(filePath);
                    bool changed = false;

                    if (baseName.EndsWith("_Normal", StringComparison.OrdinalIgnoreCase))
                    {
                        if (textureImporter.textureType != TextureImporterType.NormalMap)
                        {
                            textureImporter.textureType = TextureImporterType.NormalMap;
                            changed = true;
                            normalMapsSet++;
                        }
                    }
                    else if (baseName.EndsWith("_Diffuse", StringComparison.OrdinalIgnoreCase) ||
                             baseName.EndsWith("_BaseColor", StringComparison.OrdinalIgnoreCase))
                    {
                        diffuseChecked++;
                        if (textureImporter.textureType != TextureImporterType.Default)
                        {
                            textureImporter.textureType = TextureImporterType.Default;
                            changed = true;
                        }
                        if (!textureImporter.sRGBTexture)
                        {
                            textureImporter.sRGBTexture = true;
                            changed = true;
                        }
                    }

                    if (changed)
                    {
                        textureImporter.SaveAndReimport();
                    }
                }

                Debug.Log("[Strange Theory] " + label + " texture import settings fixed in " + assetFolder +
                          " (normal maps set: " + normalMapsSet + ", diffuse files checked: " + diffuseChecked + ").");
            }
            catch (Exception exception)
            {
                Debug.LogWarning("[Strange Theory] Could not fix texture import settings in " + assetFolder + ": " + exception.Message);
            }
        }

        /// <summary>
        /// Makes sure the house textures extracted from the .glb
        /// (HouseFurniture/ExtractedTextures/image_###.png|.jpg, with roles in
        /// textures.json) are imported with the right settings BEFORE the GLB
        /// importer runs: base-color/emissive = Default + sRGB, normal-only =
        /// NormalMap, metallic/roughness-only = Default + linear.
        /// </summary>
        private static void ConfigureExtractedHouseTextures(string housePath)
        {
            try
            {
                string glbDir = Path.GetDirectoryName(housePath).Replace('\\', '/');
                string extractedDir = Path.GetDirectoryName(glbDir).Replace('\\', '/') + "/ExtractedTextures";
                string extractedAbs = ToAbsoluteAssetPath(extractedDir);
                if (!Directory.Exists(extractedAbs))
                {
                    Debug.LogWarning("[Strange Theory] Extracted house texture folder not found at " + extractedDir + " - the importer will fall back to embedded textures.");
                    return;
                }

                Dictionary<string, string> rolesByFile = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                string manifestAbs = Path.Combine(extractedAbs, "textures.json");
                if (File.Exists(manifestAbs))
                {
                    object parsed = MiniJson.Parse(File.ReadAllText(manifestAbs));
                    List<object> entries = parsed as List<object>;
                    if (entries != null)
                    {
                        foreach (object entryObject in entries)
                        {
                            Dictionary<string, object> entry = entryObject as Dictionary<string, object>;
                            if (entry == null)
                            {
                                continue;
                            }

                            object fileValue;
                            string fileName = entry.TryGetValue("file", out fileValue) ? fileValue as string : null;
                            if (string.IsNullOrEmpty(fileName))
                            {
                                continue;
                            }

                            object rolesValue;
                            List<object> roleList = entry.TryGetValue("roles", out rolesValue) ? rolesValue as List<object> : null;
                            string roleText = "";
                            if (roleList != null)
                            {
                                foreach (object roleObject in roleList)
                                {
                                    string roleName = roleObject as string;
                                    if (roleName != null)
                                    {
                                        roleText += "," + roleName;
                                    }
                                }
                            }
                            rolesByFile[fileName] = roleText;
                        }
                    }
                }

                int changedCount = 0;
                foreach (string filePath in Directory.GetFiles(extractedAbs))
                {
                    string extension = Path.GetExtension(filePath);
                    bool isTexture =
                        extension.Equals(".png", StringComparison.OrdinalIgnoreCase) ||
                        extension.Equals(".jpg", StringComparison.OrdinalIgnoreCase) ||
                        extension.Equals(".jpeg", StringComparison.OrdinalIgnoreCase);
                    if (!isTexture)
                    {
                        continue;
                    }

                    string fileName2 = Path.GetFileName(filePath);
                    string assetPath = extractedDir + "/" + fileName2;
                    TextureImporter textureImporter = AssetImporter.GetAtPath(assetPath) as TextureImporter;
                    if (textureImporter == null)
                    {
                        AssetDatabase.ImportAsset(assetPath);
                        continue;
                    }

                    string rolesText;
                    bool hasRoles = rolesByFile.TryGetValue(fileName2, out rolesText);
                    if (!hasRoles)
                    {
                        rolesText = "";
                    }

                    bool hasColorRole = rolesText.Contains("baseColor") || rolesText.Contains("emissive");
                    bool isNormalOnly = rolesText.Contains("normal") && !hasColorRole && !rolesText.Contains("metallicRoughness");

                    bool changed = false;
                    if (isNormalOnly)
                    {
                        if (textureImporter.textureType != TextureImporterType.NormalMap)
                        {
                            textureImporter.textureType = TextureImporterType.NormalMap;
                            changed = true;
                        }
                    }
                    else
                    {
                        if (textureImporter.textureType != TextureImporterType.Default)
                        {
                            textureImporter.textureType = TextureImporterType.Default;
                            changed = true;
                        }

                        bool wantSRGB = !hasRoles || hasColorRole;
                        if (textureImporter.sRGBTexture != wantSRGB)
                        {
                            textureImporter.sRGBTexture = wantSRGB;
                            changed = true;
                        }
                    }

                    if (changed)
                    {
                        textureImporter.SaveAndReimport();
                        changedCount++;
                    }
                    else
                    {
                        AssetDatabase.ImportAsset(assetPath);
                    }
                }

                AssetDatabase.Refresh();
                Debug.Log("[Strange Theory] Extracted house textures ready in " + extractedDir + " (settings changed for " + changedCount + " file(s)).");
            }
            catch (Exception exception)
            {
                Debug.LogWarning("[Strange Theory] Could not configure extracted house textures: " + exception.Message);
            }
        }

        private static string ToAbsoluteAssetPath(string assetPath)
        {
            string normalized = assetPath.Replace('\\', '/');
            if (normalized.StartsWith("Assets/", StringComparison.OrdinalIgnoreCase))
            {
                return Path.Combine(Application.dataPath, normalized.Substring("Assets/".Length));
            }
            return normalized;
        }

        /// <summary>
        /// Alice's FBX materials may come in without their diffuse textures.
        /// If a material has no main texture but the project contains a
        /// "&lt;Material&gt;_Diffuse" texture (CharacterModel/textures), assign it.
        /// Best-effort only — never fails the build.
        /// </summary>
        private static void TryAssignAliceDiffuseTextures(string alicePath)
        {
            try
            {
                Dictionary<string, string> diffuseByBaseName = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                foreach (string guid in AssetDatabase.FindAssets("t:Texture2D"))
                {
                    string path = AssetDatabase.GUIDToAssetPath(guid);
                    string baseName = Path.GetFileNameWithoutExtension(path);
                    if (baseName.EndsWith("_Diffuse", StringComparison.OrdinalIgnoreCase) ||
                        baseName.EndsWith("_BaseColor", StringComparison.OrdinalIgnoreCase))
                    {
                        diffuseByBaseName[baseName] = path;
                    }
                }

                foreach (UnityEngine.Object asset in AssetDatabase.LoadAllAssetsAtPath(alicePath))
                {
                    Material material = asset as Material;
                    if (material == null)
                    {
                        continue;
                    }

                    string texturePath = null;
                    bool foundTexture =
                        diffuseByBaseName.TryGetValue(material.name + "_Diffuse", out texturePath) ||
                        diffuseByBaseName.TryGetValue(material.name + "_BaseColor", out texturePath);
                    if (!foundTexture)
                    {
                        // Fallback: material names sometimes carry extra
                        // suffixes — take any "<Material>*_Diffuse" texture.
                        foreach (KeyValuePair<string, string> entry in diffuseByBaseName)
                        {
                            if (entry.Key.StartsWith(material.name, StringComparison.OrdinalIgnoreCase))
                            {
                                texturePath = entry.Value;
                                foundTexture = true;
                                break;
                            }
                        }
                    }
                    if (!foundTexture)
                    {
                        continue;
                    }

                    Texture2D texture = AssetDatabase.LoadAssetAtPath<Texture2D>(texturePath);
                    if (texture == null)
                    {
                        continue;
                    }

                    // Assign even if a slot already has something: after a
                    // reimport the slot can hold a missing/wrong texture, and
                    // the file we found by material name is the right one.
                    bool assigned = false;
                    if (material.HasProperty("_MainTex"))
                    {
                        material.SetTexture("_MainTex", texture);
                        assigned = true;
                    }
                    if (material.HasProperty("_BaseMap"))
                    {
                        material.SetTexture("_BaseMap", texture);
                        assigned = true;
                    }

                    if (assigned)
                    {
                        EditorUtility.SetDirty(material);
                        Debug.Log("[Strange Theory] Assigned diffuse texture " + texture.name + " to material " + material.name);
                    }
                }
            }
            catch (Exception exception)
            {
                Debug.LogWarning("[Strange Theory] Skipping Alice texture assignment: " + exception.Message);
            }
        }

        /// <summary>
        /// Last-resort Alice repair that runs on the instantiated scene copy.
        /// The FBX importer sometimes leaves her materials white (external
        /// texture paths inside the FBX point at the original author's
        /// machine), so for every renderer slot with a matching
        /// "&lt;Material&gt;_Diffuse" texture we assign a persistent repaired
        /// Standard material under Materials/Alice and put it on the scene
        /// instance. This survives saving the scene even if a later FBX
        /// reimport drops the texture links again.
        /// </summary>
        private static string RepairAliceMaterials(GameObject alice, string alicePath)
        {
            int repairedSlots = 0;
            int missingSlots = 0;
            int totalSlots = 0;

            try
            {
                if (alice == null || string.IsNullOrEmpty(alicePath))
                {
                    return "skipped";
                }

                string modelDir = Path.GetDirectoryName(alicePath).Replace('\\', '/');
                string characterRoot = Path.GetDirectoryName(Path.GetDirectoryName(modelDir)).Replace('\\', '/');

                Dictionary<string, string> diffusePaths = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                Dictionary<string, string> normalPaths = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                Dictionary<string, string> opacityPaths = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                Dictionary<string, Texture2D> combinedByMaterialName = new Dictionary<string, Texture2D>(StringComparer.OrdinalIgnoreCase);
                string[] folders = { characterRoot + "/textures", modelDir + "/textures" };

                foreach (string folder in folders)
                {
                    string folderAbs = ToAbsoluteAssetPath(folder);
                    if (!Directory.Exists(folderAbs))
                    {
                        continue;
                    }

                    foreach (string filePath in Directory.GetFiles(folderAbs))
                    {
                        string extension = Path.GetExtension(filePath);
                        bool isTexture =
                            extension.Equals(".png", StringComparison.OrdinalIgnoreCase) ||
                            extension.Equals(".jpg", StringComparison.OrdinalIgnoreCase) ||
                            extension.Equals(".jpeg", StringComparison.OrdinalIgnoreCase) ||
                            extension.Equals(".tga", StringComparison.OrdinalIgnoreCase);
                        if (!isTexture)
                        {
                            continue;
                        }

                        string baseName = Path.GetFileNameWithoutExtension(filePath);
                        string assetPath = folder + "/" + Path.GetFileName(filePath);
                        if (baseName.EndsWith("_Diffuse", StringComparison.OrdinalIgnoreCase) ||
                            baseName.EndsWith("_BaseColor", StringComparison.OrdinalIgnoreCase))
                        {
                            diffusePaths[baseName] = assetPath;
                        }
                        else if (baseName.EndsWith("_Normal", StringComparison.OrdinalIgnoreCase))
                        {
                            normalPaths[baseName] = assetPath;
                        }
                        else if (baseName.EndsWith("_Opacity", StringComparison.OrdinalIgnoreCase))
                        {
                            opacityPaths[baseName] = assetPath;
                        }
                    }
                }

                Shader standardShader = Shader.Find("Standard");
                if (standardShader == null)
                {
                    Debug.LogWarning("[Strange Theory] Alice repair skipped: Standard shader not found.");
                    return "no Standard shader";
                }

                EnsureFolder("Assets/StrangeTheory/Materials/Alice");
                Dictionary<string, Material> repairedByMaterialName = new Dictionary<string, Material>(StringComparer.OrdinalIgnoreCase);

                foreach (Renderer renderer in alice.GetComponentsInChildren<Renderer>(true))
                {
                    Material[] sourceMaterials = renderer.sharedMaterials;
                    if (sourceMaterials == null || sourceMaterials.Length == 0)
                    {
                        continue;
                    }

                    Material[] newMaterials = new Material[sourceMaterials.Length];
                    bool changed = false;

                    for (int i = 0; i < sourceMaterials.Length; i++)
                    {
                        totalSlots++;
                        Material sourceMaterial = sourceMaterials[i];
                        if (sourceMaterial == null)
                        {
                            newMaterials[i] = null;
                            missingSlots++;
                            continue;
                        }

                        string materialName = CleanMaterialName(sourceMaterial.name);
                        bool isCorneaMaterial = materialName.IndexOf("Cornea", StringComparison.OrdinalIgnoreCase) >= 0;
                        string diffusePath;
                        bool foundDiffuse =
                            TryFindTexturePath(diffusePaths, materialName, "_Diffuse", out diffusePath) ||
                            TryFindTexturePath(diffusePaths, materialName, "_BaseColor", out diffusePath);
                        if (!foundDiffuse && !isCorneaMaterial)
                        {
                            newMaterials[i] = sourceMaterial;
                            missingSlots++;
                            continue;
                        }

                        Texture2D diffuse = foundDiffuse ? LoadTexture2DAtAssetPath(diffusePath) : null;
                        if (diffuse == null && !isCorneaMaterial)
                        {
                            newMaterials[i] = sourceMaterial;
                            missingSlots++;
                            continue;
                        }

                        Texture2D normal = null;
                        string normalPath;
                        if (normalPaths.TryGetValue(materialName + "_Normal", out normalPath))
                        {
                            normal = LoadTexture2DAtAssetPath(normalPath);
                        }

                        // Eyelashes: the diffuse JPEG is a solid colour and the
                        // strand alpha lives in a separate *_Opacity map.
                        // Combine them into one RGBA texture, otherwise Unity
                        // renders solid dark cards around the eyes.
                        bool isEyelashMaterial = materialName.IndexOf("Eyelash", StringComparison.OrdinalIgnoreCase) >= 0;
                        string opacityPath;
                        if (isEyelashMaterial && diffuse != null &&
                            opacityPaths.TryGetValue(materialName + "_Opacity", out opacityPath))
                        {
                            Texture2D combinedDiffuse;
                            if (!combinedByMaterialName.TryGetValue(materialName, out combinedDiffuse))
                            {
                                combinedDiffuse = GetOrCreateCombinedDiffuseOpacityTexture(materialName, diffusePath, opacityPath);
                                combinedByMaterialName[materialName] = combinedDiffuse;
                            }
                            if (combinedDiffuse != null)
                            {
                                diffuse = combinedDiffuse;
                            }
                        }

                        Material repairedMaterial;
                        bool alreadyRepaired = repairedByMaterialName.TryGetValue(materialName, out repairedMaterial);
                        if (!alreadyRepaired)
                        {
                            string assetPath = "Assets/StrangeTheory/Materials/Alice/" + SanitizeMaterialFileName(materialName) + ".mat";
                            repairedMaterial = AssetDatabase.LoadAssetAtPath<Material>(assetPath);
                            if (repairedMaterial == null)
                            {
                                repairedMaterial = new Material(standardShader);
                                repairedMaterial.name = materialName;
                                AssetDatabase.CreateAsset(repairedMaterial, assetPath);
                            }

                            ApplyAliceTextureRepair(repairedMaterial, diffuse, normal, materialName, standardShader);
                            repairedByMaterialName[materialName] = repairedMaterial;
                        }

                        newMaterials[i] = repairedMaterial;
                        repairedSlots++;
                        if (repairedMaterial != sourceMaterial)
                        {
                            changed = true;
                        }
                    }

                    if (changed)
                    {
                        renderer.sharedMaterials = newMaterials;
                    }
                }

                if (repairedSlots > 0)
                {
                    AssetDatabase.SaveAssets();
                }

                Debug.Log("[Strange Theory] Alice texture repair: " + repairedSlots + "/" + totalSlots +
                          " material slots now use diffuse textures (" + missingSlots + " without a matching diffuse).");
                return repairedSlots + "/" + totalSlots + " textured";
            }
            catch (Exception exception)
            {
                Debug.LogWarning("[Strange Theory] Alice texture repair failed: " + exception.Message);
                return "failed: " + exception.Message;
            }
        }

        private static void ApplyAliceTextureRepair(Material repairedMaterial, Texture2D diffuse, Texture2D normal, string materialName, Shader standardShader)
        {
            if (repairedMaterial == null)
            {
                return;
            }

            if (standardShader != null && repairedMaterial.shader != standardShader)
            {
                repairedMaterial.shader = standardShader;
            }
            repairedMaterial.name = materialName;

            bool isCornea = materialName.IndexOf("Cornea", StringComparison.OrdinalIgnoreCase) >= 0;
            bool isEyeOcclusion = materialName.IndexOf("Eye_Occlusion", StringComparison.OrdinalIgnoreCase) >= 0;
            bool isEyeBall = !isCornea && !isEyeOcclusion &&
                             (materialName.IndexOf("Std_Eye_L", StringComparison.OrdinalIgnoreCase) >= 0 ||
                              materialName.IndexOf("Std_Eye_R", StringComparison.OrdinalIgnoreCase) >= 0);
            bool isEyelash = materialName.IndexOf("Eyelash", StringComparison.OrdinalIgnoreCase) >= 0;

            bool cutout = !isCornea &&
                          (materialName.IndexOf("Transparency", StringComparison.OrdinalIgnoreCase) >= 0 ||
                           materialName.IndexOf("Hair", StringComparison.OrdinalIgnoreCase) >= 0 ||
                           isEyelash);

            if (repairedMaterial.HasProperty("_Mode"))
            {
                // 0=Opaque, 1=Cutout, 2=Fade. The cornea is a transparent
                // shell over the eyeball, so Fade (not opaque, not cutout).
                repairedMaterial.SetFloat("_Mode", isCornea ? 2f : cutout ? 1f : 0f);
            }
            repairedMaterial.DisableKeyword("_ALPHATEST_ON");
            repairedMaterial.DisableKeyword("_ALPHABLEND_ON");
            repairedMaterial.DisableKeyword("_ALPHAPREMULTIPLY_ON");

            if (isCornea)
            {
                repairedMaterial.EnableKeyword("_ALPHABLEND_ON");
                if (repairedMaterial.HasProperty("_SrcBlend"))
                {
                    repairedMaterial.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
                }
                if (repairedMaterial.HasProperty("_DstBlend"))
                {
                    repairedMaterial.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                }
                if (repairedMaterial.HasProperty("_ZWrite"))
                {
                    repairedMaterial.SetFloat("_ZWrite", 0f);
                }
                repairedMaterial.renderQueue = 3000; // Transparent
            }
            else if (cutout)
            {
                repairedMaterial.EnableKeyword("_ALPHATEST_ON");
                if (repairedMaterial.HasProperty("_Cutoff"))
                {
                    repairedMaterial.SetFloat("_Cutoff", 0.35f);
                }
                if (repairedMaterial.HasProperty("_SrcBlend"))
                {
                    repairedMaterial.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.One);
                }
                if (repairedMaterial.HasProperty("_DstBlend"))
                {
                    repairedMaterial.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.Zero);
                }
                if (repairedMaterial.HasProperty("_ZWrite"))
                {
                    repairedMaterial.SetFloat("_ZWrite", 1f);
                }
                repairedMaterial.renderQueue = 2450;
            }
            else
            {
                if (repairedMaterial.HasProperty("_SrcBlend"))
                {
                    repairedMaterial.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.One);
                }
                if (repairedMaterial.HasProperty("_DstBlend"))
                {
                    repairedMaterial.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.Zero);
                }
                if (repairedMaterial.HasProperty("_ZWrite"))
                {
                    repairedMaterial.SetFloat("_ZWrite", 1f);
                }
                repairedMaterial.renderQueue = 2000;
            }

            // The cornea diffuse is the same full-eye image used by the
            // eyeball itself. Putting it on the transparent cornea shell
            // draws a second, misaligned eyeball in front of the real one.
            // The shell only needs a faint clearcoat-like tint.
            Texture2D mainTexture = isCornea ? null : diffuse;
            if (repairedMaterial.HasProperty("_MainTex"))
            {
                repairedMaterial.SetTexture("_MainTex", mainTexture);
            }
            if (repairedMaterial.HasProperty("_BaseMap"))
            {
                repairedMaterial.SetTexture("_BaseMap", mainTexture);
            }
            repairedMaterial.color = isCornea ? new Color(1f, 1f, 1f, 0.10f) : Color.white;

            Texture2D effectiveNormal = (isCornea || isEyelash) ? null : normal;
            if (repairedMaterial.HasProperty("_BumpMap"))
            {
                repairedMaterial.SetTexture("_BumpMap", effectiveNormal);
            }
            if (effectiveNormal != null)
            {
                repairedMaterial.EnableKeyword("_NORMALMAP");
                if (repairedMaterial.HasProperty("_BumpScale"))
                {
                    repairedMaterial.SetFloat("_BumpScale", isEyeBall ? 0.25f : 1f);
                }
            }
            else
            {
                repairedMaterial.DisableKeyword("_NORMALMAP");
            }

            if (repairedMaterial.HasProperty("_MetallicGlossMap"))
            {
                repairedMaterial.SetTexture("_MetallicGlossMap", null);
            }
            if (repairedMaterial.HasProperty("_Metallic"))
            {
                repairedMaterial.SetFloat("_Metallic", 0f);
            }

            float glossiness = isCornea ? 1f : isEyeBall ? 0.85f : isEyelash ? 0.25f : 0.55f;
            if (repairedMaterial.HasProperty("_Glossiness"))
            {
                repairedMaterial.SetFloat("_Glossiness", glossiness);
            }
            if (repairedMaterial.HasProperty("_Smoothness"))
            {
                repairedMaterial.SetFloat("_Smoothness", glossiness);
            }
            if ((isCornea || isEyeBall) && repairedMaterial.HasProperty("_SpecularColor"))
            {
                repairedMaterial.SetColor("_SpecularColor", Color.white);
            }
            if ((cutout || isCornea) && repairedMaterial.HasProperty("_Cull"))
            {
                repairedMaterial.SetInt("_Cull", 0);
            }

            EditorUtility.SetDirty(repairedMaterial);
        }

        private static Texture2D GetOrCreateCombinedDiffuseOpacityTexture(string materialName, string diffuseAssetPath, string opacityAssetPath)
        {
            string texturesFolder = "Assets/StrangeTheory/Materials/Alice/Textures";
            EnsureFolder(texturesFolder);
            string assetPath = texturesFolder + "/" + SanitizeMaterialFileName(materialName) + "_DiffuseAlpha_v2.asset";

            Texture2D existing = AssetDatabase.LoadAssetAtPath<Texture2D>(assetPath);
            if (existing != null)
            {
                return existing;
            }

            Texture2D diffuseTexture = LoadImageTextureFromAssetPath(diffuseAssetPath);
            Texture2D opacityTexture = LoadImageTextureFromAssetPath(opacityAssetPath);
            if (diffuseTexture == null || opacityTexture == null)
            {
                if (diffuseTexture != null)
                {
                    UnityEngine.Object.DestroyImmediate(diffuseTexture);
                }
                if (opacityTexture != null)
                {
                    UnityEngine.Object.DestroyImmediate(opacityTexture);
                }
                Debug.LogWarning("[Strange Theory] Could not load diffuse/opacity images while combining alpha for " + materialName + ".");
                return null;
            }

            try
            {
                Color[] diffusePixels = diffuseTexture.GetPixels();
                Color[] opacityPixels = opacityTexture.GetPixels();
                int width = diffuseTexture.width;
                int height = diffuseTexture.height;
                Color[] combinedPixels = new Color[width * height];

                for (int y = 0; y < height; y++)
                {
                    int opacityY = Mathf.Min(opacityTexture.height - 1, y * opacityTexture.height / Mathf.Max(1, height));
                    for (int x = 0; x < width; x++)
                    {
                        int opacityX = Mathf.Min(opacityTexture.width - 1, x * opacityTexture.width / Mathf.Max(1, width));
                        Color diffusePixel = diffusePixels[y * width + x];
                        Color opacityPixel = opacityPixels[opacityY * opacityTexture.width + opacityX];
                        float alpha = Mathf.Clamp01((opacityPixel.r + opacityPixel.g + opacityPixel.b) / 3f);
                        combinedPixels[y * width + x] = new Color(diffusePixel.r, diffusePixel.g, diffusePixel.b, alpha);
                    }
                }

                Texture2D combined = new Texture2D(width, height, TextureFormat.RGBA32, true);
                combined.name = materialName + "_DiffuseAlpha";
                combined.wrapMode = TextureWrapMode.Repeat;
                combined.filterMode = FilterMode.Bilinear;
                combined.SetPixels(combinedPixels);
                combined.Apply(false, false);
                AssetDatabase.CreateAsset(combined, assetPath);
                EditorUtility.SetDirty(combined);
                Debug.Log("[Strange Theory] Created combined diffuse+opacity texture for " + materialName + " at " + assetPath + ".");
                return combined;
            }
            catch (Exception exception)
            {
                Debug.LogWarning("[Strange Theory] Could not combine diffuse+opacity for " + materialName + ": " + exception.Message);
                return null;
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(diffuseTexture);
                UnityEngine.Object.DestroyImmediate(opacityTexture);
            }
        }

        private static Texture2D LoadImageTextureFromAssetPath(string assetPath)
        {
            try
            {
                string absolutePath = ToAbsoluteAssetPath(assetPath);
                if (!File.Exists(absolutePath))
                {
                    return null;
                }

                Texture2D texture = new Texture2D(2, 2, TextureFormat.RGBA32, true);
                if (!texture.LoadImage(File.ReadAllBytes(absolutePath)))
                {
                    UnityEngine.Object.DestroyImmediate(texture);
                    return null;
                }
                return texture;
            }
            catch (Exception)
            {
                return null;
            }
        }

        private static Texture2D LoadTexture2DAtAssetPath(string assetPath)
        {
            Texture2D texture = AssetDatabase.LoadAssetAtPath<Texture2D>(assetPath);
            if (texture == null)
            {
                AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceUpdate);
                texture = AssetDatabase.LoadAssetAtPath<Texture2D>(assetPath);
            }
            return texture;
        }

        private static bool TryFindTexturePath(Dictionary<string, string> pathsByBaseName, string materialName, string suffix, out string path)
        {
            if (pathsByBaseName.TryGetValue(materialName + suffix, out path))
            {
                return true;
            }

            string bestKey = null;
            foreach (KeyValuePair<string, string> entry in pathsByBaseName)
            {
                if (entry.Key.StartsWith(materialName, StringComparison.OrdinalIgnoreCase) &&
                    entry.Key.EndsWith(suffix, StringComparison.OrdinalIgnoreCase) &&
                    (bestKey == null || entry.Key.Length < bestKey.Length))
                {
                    bestKey = entry.Key;
                }
            }

            if (bestKey != null)
            {
                path = pathsByBaseName[bestKey];
                return true;
            }

            path = null;
            return false;
        }

        private static string CleanMaterialName(string materialName)
        {
            if (string.IsNullOrEmpty(materialName))
            {
                return "";
            }

            const string instanceSuffix = " (Instance)";
            if (materialName.EndsWith(instanceSuffix, StringComparison.Ordinal))
            {
                materialName = materialName.Substring(0, materialName.Length - instanceSuffix.Length);
            }
            return materialName.Trim();
        }

        private static string SanitizeMaterialFileName(string materialName)
        {
            if (string.IsNullOrEmpty(materialName))
            {
                return "Material";
            }

            char[] chars = materialName.ToCharArray();
            for (int i = 0; i < chars.Length; i++)
            {
                char c = chars[i];
                if (!char.IsLetterOrDigit(c) && c != '_' && c != '-')
                {
                    chars[i] = '_';
                }
            }
            return new string(chars);
        }

        // ------------------------------------------------------------------
        // Animator controller (Idle default + every clip found as a state)
        // ------------------------------------------------------------------

        private static string BuildAnimatorController(Dictionary<string, string> animationPaths)
        {
            EnsureFolder(AnimationsFolder);

            if (AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath) != null)
            {
                AssetDatabase.DeleteAsset(ControllerPath);
            }

            AnimatorController controller = AnimatorController.CreateAnimatorControllerAtPath(ControllerPath);
            AnimatorStateMachine stateMachine = controller.layers[0].stateMachine;

            // Start from a clean state machine.
            try
            {
                ChildAnimatorState[] existingStates = stateMachine.states;
                for (int i = 0; i < existingStates.Length; i++)
                {
                    stateMachine.RemoveState(existingStates[i].state);
                }
            }
            catch (Exception) { /* a fresh controller normally has no states */ }

            controller.AddParameter("Speed", AnimatorControllerParameterType.Float);

            AnimatorState idleState = null;
            AnimatorState firstState = null;

            foreach (KeyValuePair<string, string> entry in animationPaths)
            {
                StateSpec spec;
                if (!AnimationStates.TryGetValue(entry.Key, out spec))
                {
                    Debug.LogWarning("[Strange Theory] Animation '" + entry.Value + "' is not in the known list — skipping it in the controller.");
                    continue;
                }

                AnimationClip clip = FindFirstClip(entry.Value);
                if (clip == null)
                {
                    Debug.LogWarning("[Strange Theory] No animation clip found inside " + entry.Value);
                    continue;
                }

                // Guarantee looping clips really loop: without this the
                // imported clip can end after ~1s and the Animator holds
                // the last frame (legs frozen while she glides along).
                if (spec.Loop && !clip.isLooping)
                {
                    clip.isLooping = true;
                    EditorUtility.SetDirty(clip);
                }

                AnimatorState state = stateMachine.AddState(spec.StateName);
                state.motion = clip;
                state.speed = 1f;

                if (firstState == null)
                {
                    firstState = state;
                }
                if (spec.StateName == "Idle")
                {
                    idleState = state;
                }
            }

            if (idleState != null)
            {
                stateMachine.defaultState = idleState;
            }
            else if (firstState != null)
            {
                // A scene with no Idle still gets *some* animation playing.
                stateMachine.defaultState = firstState;
                Debug.LogWarning("[Strange Theory] Idle.fbx was not found, so the first available animation was set as default.");
            }

            EditorUtility.SetDirty(controller);
            AssetDatabase.SaveAssets();
            return ControllerPath;
        }

        private static AnimationClip FindFirstClip(string assetPath)
        {
            foreach (UnityEngine.Object asset in AssetDatabase.LoadAllAssetsAtPath(assetPath))
            {
                AnimationClip clip = asset as AnimationClip;
                if (clip != null && !clip.name.StartsWith("__preview__"))
                {
                    return clip;
                }
            }

            return null;
        }

        // ------------------------------------------------------------------
        // Scene creation
        // ------------------------------------------------------------------

        private static void SetupLightingAndSky()
        {
            GameObject sunObject = new GameObject("Directional Light (Sun)");
            sunObject.transform.rotation = Quaternion.Euler(50f, -30f, 0f);

            Light sun = sunObject.AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.intensity = 1.1f;
            sun.color = new Color(1f, 0.96f, 0.88f);
            sun.shadows = LightShadows.Soft;

            try
            {
                Material skybox = AssetDatabase.GetBuiltinExtraResource<Material>("Default-Skybox.mat");
                if (skybox != null)
                {
                    RenderSettings.skybox = skybox;
                    RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Skybox;
                }
                RenderSettings.sun = sun;
            }
            catch (Exception) { /* lighting defaults are fine too */ }

            RenderSettings.fog = false;
        }

        private static void CreateGround()
        {
            EnsureFolder(MaterialsFolder);

            Material groundMaterial = AssetDatabase.LoadAssetAtPath<Material>(GroundMaterialPath);
            if (groundMaterial == null)
            {
                Shader shader = Shader.Find("Standard");
                if (shader == null)
                {
                    shader = Shader.Find("Diffuse");
                }

                groundMaterial = new Material(shader);
                groundMaterial.name = "GroundMat";
                AssetDatabase.CreateAsset(groundMaterial, GroundMaterialPath);
            }

            // Linear-space values (material colors are linear in a Linear
            // project, so pick darker numbers than they look on screen).
            groundMaterial.color = new Color(0.10f, 0.16f, 0.08f);
            EditorUtility.SetDirty(groundMaterial);

            GameObject ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
            ground.name = "Ground";
            // 2 cm below the house floor (y = 0) to avoid z-fighting with
            // the house model's own ground/street meshes.
            ground.transform.position = new Vector3(0f, -0.02f, 0f);
            ground.transform.localScale = new Vector3(14f, 1f, 14f); // 140 m x 140 m
            ground.GetComponent<Renderer>().sharedMaterial = groundMaterial;
            ground.isStatic = true;
        }

        private static GameObject InstantiatePrefabRoot(GameObject prefab, string rootName)
        {
            GameObject instance = PrefabUtility.InstantiatePrefab(prefab) as GameObject;
            if (instance == null)
            {
                instance = UnityEngine.Object.Instantiate(prefab);
            }

            instance.name = rootName;
            instance.transform.SetParent(null);
            Undo.RegisterCreatedObjectUndo(instance, "Build Strange Theory Scene");
            return instance;
        }

        private static void PositionHouse(GameObject house, out Bounds finalBounds)
        {
            Bounds bounds;
            if (!TryGetRendererBounds(house, out bounds))
            {
                finalBounds = new Bounds(Vector3.zero, new Vector3(20f, 5f, 20f));
                Debug.LogWarning("[Strange Theory] The house model has no renderers — leaving it at the origin.");
                return;
            }

            // Safety net: if the importer brings the house in at the wrong
            // scale (e.g. centimetres), normalise it to about 50 m wide.
            float maxHorizontal = Mathf.Max(bounds.size.x, bounds.size.z);
            if (maxHorizontal > 120f || (maxHorizontal > 0.1f && maxHorizontal < 8f))
            {
                float scale = 50f / Mathf.Max(0.001f, maxHorizontal);
                house.transform.localScale = house.transform.localScale * scale;
                Debug.LogWarning("[Strange Theory] House looked wrongly scaled (" + maxHorizontal.ToString("0.0") + " m wide) — scaled by " + scale.ToString("0.00") + ".");
                TryGetRendererBounds(house, out bounds);
            }

            float groundY = EstimateGroundY(house, bounds);

            // Centre the whole diorama on the world origin and put its
            // walking floor exactly on y = 0.
            house.transform.position += new Vector3(-bounds.center.x, -groundY, -bounds.center.z);

            TryGetRendererBounds(house, out finalBounds);
            Debug.Log("[Strange Theory] House placed. Size: " + finalBounds.size.ToString("0.0") +
                      ", centre: " + finalBounds.center.ToString("0.0"));
        }

        private static float EstimateGroundY(GameObject house, Bounds houseBounds)
        {
            List<float> candidates = new List<float>();

            foreach (Renderer renderer in house.GetComponentsInChildren<Renderer>(true))
            {
                string lowerName = renderer.gameObject.name.ToLowerInvariant();
                bool isFloorBoard = lowerName.Contains("floorboard") || lowerName.Contains("sill");
                bool isThinFloor = lowerName.Contains("floor") && renderer.bounds.size.y < 0.35f;

                if (isFloorBoard || isThinFloor)
                {
                    candidates.Add(renderer.bounds.min.y);
                }
            }

            if (candidates.Count > 0)
            {
                candidates.Sort();
                return candidates[candidates.Count / 2]; // median = real floor level
            }

            // Fall back to the authored origin (the model's y=0 floor),
            // unless the whole model is floating/sunk by a sane amount.
            if (houseBounds.min.y >= -0.5f && houseBounds.min.y <= 0.5f)
            {
                return houseBounds.min.y;
            }

            return 0f;
        }

        private static void AddStructuralColliders(GameObject house)
        {
            int added = 0;

            foreach (Renderer renderer in house.GetComponentsInChildren<Renderer>(true))
            {
                string name = renderer.gameObject.name;
                bool structural =
                    name.IndexOf("Wall", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    name.IndexOf("Floorboard", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    name.IndexOf("Fence", StringComparison.OrdinalIgnoreCase) >= 0;

                if (!structural)
                {
                    continue;
                }

                MeshFilter meshFilter = renderer.GetComponent<MeshFilter>();
                if (meshFilter == null || meshFilter.sharedMesh == null)
                {
                    continue;
                }

                if (renderer.GetComponent<Collider>() != null)
                {
                    continue;
                }

                MeshCollider collider = renderer.gameObject.AddComponent<MeshCollider>();
                collider.sharedMesh = meshFilter.sharedMesh;
                collider.convex = false;
                added++;
            }

            Debug.Log("[Strange Theory] Added colliders to " + added + " house wall/floor pieces (so you cannot walk through walls).");
        }

        private static void ComputeSpawnPoints(GameObject house, Bounds houseBounds,
            out Vector3 playerSpawn, out Vector3 playerLookTarget, out Vector3 npcPosition,
            out Vector3 girlStartPosition, out Vector3 meetPosition, out Vector3 doorwayPosition,
            out Vector3 outsidePosition, out Vector3 triggerCenterPosition, out Vector3 entranceOutward)
        {
            // The doorway: prefer the model's Main_Entry transform,
            // otherwise fall back to the middle of the south face of the
            // whole diorama. "Outward" points from inside the building
            // out through the door; everything else is measured from it.
            Vector3 entryPosition = new Vector3(houseBounds.center.x, 0f, houseBounds.center.z + houseBounds.size.z * 0.5f);
            Vector3 outward = Vector3.forward;

            Transform entry = null;
            Vector3 buildingCentreSum = Vector3.zero;
            int buildingCentreCount = 0;

            foreach (Transform child in house.GetComponentsInChildren<Transform>(true))
            {
                if (entry == null && child.name.IndexOf("Main_Entry", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    entry = child;
                }

                if (child.name.StartsWith("Main_", StringComparison.OrdinalIgnoreCase))
                {
                    buildingCentreSum += child.position;
                    buildingCentreCount++;
                }
            }

            if (entry != null)
            {
                entryPosition = entry.position;
                entryPosition.y = 0f;

                Vector3 buildingCentre = buildingCentreCount > 0
                    ? buildingCentreSum / buildingCentreCount
                    : houseBounds.center;
                outward = entryPosition - buildingCentre;
                outward.y = 0f;
                if (outward.sqrMagnitude < 0.01f)
                {
                    outward = Vector3.forward;
                }
                outward.Normalize();
            }

            Vector3 side = new Vector3(-outward.z, 0f, outward.x);

            // Cutscene layout (all on the y=0 floor):
            //   player spawns just OUTSIDE the door for the fade-in,
            //   Alice waits a few metres INSIDE, walks to the meet point
            //   just inside the door, then leaves through the doorway
            //   point to the outside point.
            girlStartPosition = entryPosition - outward * 4.2f + side * 0.4f;
            girlStartPosition.y = 0f;
            meetPosition = entryPosition - outward * 1.1f + side * 0.55f;
            meetPosition.y = 0f;
            // Cross the threshold near the door centre so the exit path
            // goes through the opening, not through the wall beside it.
            // The lateral offset only grows once she is safely outside.
            doorwayPosition = entryPosition + outward * 0.2f + side * 0.1f;
            doorwayPosition.y = 0f;
            outsidePosition = entryPosition + outward * 6.0f + side * 1.2f;
            outsidePosition.y = 0f;
            triggerCenterPosition = entryPosition - outward * 0.7f;
            triggerCenterPosition.y = 1.1f;
            entranceOutward = outward;

            playerSpawn = entryPosition + outward * 2.2f;
            playerSpawn.y = 0f;
            npcPosition = girlStartPosition;
            playerLookTarget = girlStartPosition;
        }

        private static GameObject CreateNpc(GameObject alicePrefab, Vector3 npcPosition,
            Vector3 playerSpawn, string controllerPath, Avatar aliceAvatar)
        {
            GameObject npc = InstantiatePrefabRoot(alicePrefab, "NPC_Girl_Alice");
            npc.transform.position = new Vector3(npcPosition.x, 0f, npcPosition.z);

            // Normalise height if the FBX imported in centimetres etc.
            Bounds bounds;
            if (TryGetRendererBounds(npc, out bounds))
            {
                float height = bounds.size.y;
                if ((height > 2.3f && height < 1000f) || (height > 0.01f && height < 1.1f))
                {
                    float scale = 1.65f / height;
                    npc.transform.localScale = npc.transform.localScale * scale;
                    Debug.LogWarning("[Strange Theory] Alice looked " + height.ToString("0.00") + " m tall — scaled to ~1.65 m (factor " + scale.ToString("0.000") + ").");
                    TryGetRendererBounds(npc, out bounds);
                }

                // Put her feet exactly on the ground plane (y = 0),
                // whatever the FBX origin is.
                // (Go through a local variable: Transform.position returns a
                // copy, so "transform.position.y += ..." does not compile.)
                Vector3 feetPosition = npc.transform.position;
                feetPosition.y += -bounds.min.y;
                npc.transform.position = feetPosition;
            }

            // Face the player spawn point.
            Vector3 faceTarget = new Vector3(playerSpawn.x, npc.transform.position.y, playerSpawn.z);
            if ((faceTarget - npc.transform.position).sqrMagnitude > 0.001f)
            {
                npc.transform.LookAt(faceTarget);
            }

            Animator animator = npc.GetComponentInChildren<Animator>(true);
            if (animator == null)
            {
                animator = npc.AddComponent<Animator>();
            }

            AnimatorController controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(controllerPath);
            if (controller != null)
            {
                animator.runtimeAnimatorController = controller;
            }
            if (aliceAvatar != null && animator.avatar == null)
            {
                animator.avatar = aliceAvatar;
            }
            animator.applyRootMotion = false;

            // So the player can bump into her now and raycast her later.
            if (npc.GetComponent<CapsuleCollider>() == null)
            {
                CapsuleCollider capsule = npc.AddComponent<CapsuleCollider>();
                capsule.radius = 0.35f;
                capsule.height = 1.7f;
                capsule.center = new Vector3(0f, 0.85f, 0f);
            }

            NpcGirl girl = npc.GetComponent<NpcGirl>();
            if (girl == null)
            {
                girl = npc.AddComponent<NpcGirl>();
            }
            girl.npcName = "Alice";
            girl.animator = animator;
            girl.interactionRange = 3f;
            girl.idleStateName = "Idle";

            return npc;
        }

        private static GameObject CreatePlayer(Vector3 playerSpawn, Vector3 playerLookTarget)
        {
            GameObject player = new GameObject("Player");
            player.transform.position = new Vector3(playerSpawn.x, 0.05f, playerSpawn.z);

            Vector3 lookFlat = new Vector3(playerLookTarget.x, player.transform.position.y, playerLookTarget.z);
            if ((lookFlat - player.transform.position).sqrMagnitude > 0.001f)
            {
                player.transform.LookAt(lookFlat);
            }

            CharacterController controller = player.AddComponent<CharacterController>();
            controller.height = 1.8f;
            controller.radius = 0.3f;
            controller.center = new Vector3(0f, 0.9f, 0f);
            controller.stepOffset = 0.35f;
            controller.slopeLimit = 50f;
            controller.skinWidth = 0.05f;

            GameObject cameraObject = new GameObject("Main Camera");
            cameraObject.transform.SetParent(player.transform, false);
            cameraObject.transform.localPosition = new Vector3(0f, 1.62f, 0f);
            cameraObject.transform.localRotation = Quaternion.identity;
            cameraObject.tag = "MainCamera";

            Camera camera = cameraObject.AddComponent<Camera>();
            camera.fieldOfView = 70f;
            camera.nearClipPlane = 0.1f;
            camera.farClipPlane = 600f;
            camera.clearFlags = CameraClearFlags.Skybox;
            cameraObject.AddComponent<AudioListener>();

            FirstPersonController firstPerson = player.AddComponent<FirstPersonController>();
            firstPerson.cameraHolder = cameraObject.transform;
            firstPerson.walkSpeed = 4f;
            firstPerson.sprintSpeed = 7f;
            firstPerson.mouseSensitivity = 2f;
            // The cutscene controller unlocks this after the black fade-in.
            firstPerson.controlEnabled = false;

            return player;
        }

        /// <summary>
        /// Builds the Play-mode intro/cutscene rig in the scene:
        /// a black full-screen fade overlay, the marker transforms Alice
        /// walks between, and the entrance trigger (with the
        /// CutsceneController component) just inside the front door.
        /// </summary>
        private static void CreateCutscene(GameObject alice, GameObject player,
            Vector3 girlStartPosition, Vector3 meetPosition, Vector3 doorwayPosition,
            Vector3 outsidePosition, Vector3 triggerCenterPosition, Vector3 entranceOutward)
        {
            GameObject cutsceneRoot = new GameObject("Cutscene");
            cutsceneRoot.transform.position = Vector3.zero;

            Transform girlStartMarker = CreateMarker("Cutscene_GirlStart_Inside", girlStartPosition, cutsceneRoot.transform);
            Transform meetMarker = CreateMarker("Cutscene_MeetPoint", meetPosition, cutsceneRoot.transform);
            Transform doorwayMarker = CreateMarker("Cutscene_Doorway", doorwayPosition, cutsceneRoot.transform);
            Transform outsideMarker = CreateMarker("Cutscene_Outside", outsidePosition, cutsceneRoot.transform);

            // Black fade: a quad glued in front of the camera with a
            // depth-test-off unlit shader. (No UGUI package needed — this
            // project intentionally uses built-in modules only.)
            Transform fadeCameraHolder = player.transform.Find("Main Camera");
            Camera fadeCamera = fadeCameraHolder != null ? fadeCameraHolder.GetComponent<Camera>() : null;
            EnsureFolder(MaterialsFolder);

            Shader fadeShader = Shader.Find("Strange Theory/Black Fade");
            if (fadeShader == null)
            {
                fadeShader = Shader.Find("Unlit/Transparent");
            }
            if (fadeShader == null)
            {
                fadeShader = Shader.Find("Standard");
            }

            string fadeMaterialPath = MaterialsFolder + "/BlackFadeMat.mat";
            Material fadeMaterial = AssetDatabase.LoadAssetAtPath<Material>(fadeMaterialPath);
            if (fadeMaterial == null)
            {
                fadeMaterial = new Material(fadeShader);
                fadeMaterial.name = "BlackFadeMat";
                AssetDatabase.CreateAsset(fadeMaterial, fadeMaterialPath);
            }
            fadeMaterial.color = new Color(0f, 0f, 0f, 1f);
            fadeMaterial.renderQueue = 3100;
            if (fadeShader != null && fadeShader.name == "Standard" && fadeMaterial.HasProperty("_Mode"))
            {
                fadeMaterial.SetFloat("_Mode", 2f);
                fadeMaterial.EnableKeyword("_ALPHABLEND_ON");
            }
            EditorUtility.SetDirty(fadeMaterial);

            GameObject fadeQuad = GameObject.CreatePrimitive(PrimitiveType.Quad);
            fadeQuad.name = "BlackFadeQuad";
            if (fadeCameraHolder != null)
            {
                fadeQuad.transform.SetParent(fadeCameraHolder, false);
            }
            fadeQuad.transform.localPosition = new Vector3(0f, 0f, 0.35f);
            fadeQuad.transform.localRotation = Quaternion.identity;
            fadeQuad.transform.localScale = new Vector3(10f, 10f, 1f);
            Collider fadeCollider = fadeQuad.GetComponent<Collider>();
            if (fadeCollider != null)
            {
                UnityEngine.Object.DestroyImmediate(fadeCollider);
            }
            MeshRenderer fadeRenderer = fadeQuad.GetComponent<MeshRenderer>();
            if (fadeRenderer != null)
            {
                fadeRenderer.sharedMaterial = fadeMaterial;
                fadeRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                fadeRenderer.receiveShadows = false;
            }

            // Entrance trigger just inside the front door. The kinematic
            // Rigidbody makes CharacterController trigger events fire.
            GameObject trigger = new GameObject("EntranceCutsceneTrigger");
            trigger.transform.SetParent(cutsceneRoot.transform, false);
            trigger.transform.position = triggerCenterPosition;
            Vector3 triggerLookTarget = triggerCenterPosition + entranceOutward;
            triggerLookTarget.y = triggerCenterPosition.y;
            if ((triggerLookTarget - trigger.transform.position).sqrMagnitude > 0.001f)
            {
                trigger.transform.LookAt(triggerLookTarget);
            }

            BoxCollider triggerCollider = trigger.AddComponent<BoxCollider>();
            triggerCollider.isTrigger = true;
            // Generous volume: the cutscene script also polls the doorway
            // plane every frame, so this is a belt-and-braces backup.
            triggerCollider.size = new Vector3(4.5f, 3.0f, 3.0f);
            triggerCollider.center = Vector3.zero;

            Rigidbody triggerBody = trigger.AddComponent<Rigidbody>();
            triggerBody.isKinematic = true;
            triggerBody.useGravity = false;
            triggerBody.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;

            FirstPersonController firstPerson = player.GetComponent<FirstPersonController>();
            CutsceneController cutscene = trigger.AddComponent<CutsceneController>();
            cutscene.playerController = firstPerson;
            cutscene.playerTransform = player.transform;
            cutscene.playerCameraHolder = firstPerson != null ? firstPerson.cameraHolder : player.transform.Find("Main Camera");
            cutscene.npcTransform = alice.transform;
            cutscene.npcAnimator = alice.GetComponentInChildren<Animator>(true);
            cutscene.fadeMaterial = fadeMaterial;
            cutscene.fadeQuad = fadeQuad.transform;
            cutscene.fadeCamera = fadeCamera;
            cutscene.entranceOutward = entranceOutward;
            cutscene.girlStartMarker = girlStartMarker;
            cutscene.meetMarker = meetMarker;
            cutscene.doorwayMarker = doorwayMarker;
            cutscene.outsideMarker = outsideMarker;

            Debug.Log("[Strange Theory] Cutscene created: black fade-in at the entrance, trigger just inside the door, Alice greet-and-exit markers placed. " +
                      "Trigger at " + triggerCenterPosition + ", outward " + entranceOutward +
                      ", girl start " + girlStartPosition + ", meet " + meetPosition +
                      ", doorway " + doorwayPosition + ", outside " + outsidePosition + ".");
        }

        private static Transform CreateMarker(string markerName, Vector3 worldPosition, Transform parent)
        {
            GameObject marker = new GameObject(markerName);
            marker.transform.SetParent(parent, false);
            marker.transform.position = worldPosition;
            return marker.transform;
        }

        // ------------------------------------------------------------------
        // Helpers
        // ------------------------------------------------------------------

        private static bool HouseUsesExtractedTextures(GameObject housePrefab, string housePath)
        {
            string glbDir = Path.GetDirectoryName(housePath).Replace('\\', '/');
            string extractedDir = Path.GetDirectoryName(glbDir).Replace('\\', '/') + "/ExtractedTextures";
            if (!Directory.Exists(ToAbsoluteAssetPath(extractedDir)))
            {
                return true; // nothing to migrate to; embedded fallback is fine
            }

            foreach (Renderer renderer in housePrefab.GetComponentsInChildren<Renderer>(true))
            {
                foreach (Material material in renderer.sharedMaterials)
                {
                    if (material == null || !material.HasProperty("_MainTex"))
                    {
                        continue;
                    }

                    Texture texture = material.GetTexture("_MainTex");
                    if (texture == null)
                    {
                        continue;
                    }

                    string texturePath = AssetDatabase.GetAssetPath(texture);
                    if (!string.IsNullOrEmpty(texturePath) &&
                        texturePath.Replace('\\', '/').StartsWith(extractedDir, StringComparison.OrdinalIgnoreCase))
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        private static bool HouseNeedsTextureRefresh(GameObject housePrefab, string housePath, out string reason)
        {
            reason = null;
            if (housePrefab == null)
            {
                reason = "house prefab is missing";
                return true;
            }

            string glbDir = Path.GetDirectoryName(housePath).Replace('\\', '/');
            string extractedDir = Path.GetDirectoryName(glbDir).Replace('\\', '/') + "/ExtractedTextures";
            bool extractedDirExists = Directory.Exists(ToAbsoluteAssetPath(extractedDir));

            HashSet<Material> seen = new HashSet<Material>();
            int total = 0;
            int textured = 0;
            int extracted = 0;

            foreach (Renderer renderer in housePrefab.GetComponentsInChildren<Renderer>(true))
            {
                foreach (Material material in renderer.sharedMaterials)
                {
                    if (material == null || !seen.Add(material))
                    {
                        continue;
                    }

                    total++;
                    Texture texture = null;
                    if (material.HasProperty("_MainTex"))
                    {
                        texture = material.GetTexture("_MainTex");
                    }
                    if (texture == null && material.HasProperty("_BaseMap"))
                    {
                        texture = material.GetTexture("_BaseMap");
                    }

                    if (texture != null)
                    {
                        textured++;
                        string texturePath = AssetDatabase.GetAssetPath(texture).Replace('\\', '/');
                        if (extractedDirExists && texturePath.StartsWith(extractedDir, StringComparison.OrdinalIgnoreCase))
                        {
                            extracted++;
                        }
                    }

                    string materialName = material.name ?? "";
                    bool isTreeMaterial = materialName.StartsWith("TC_Grass_Method", StringComparison.OrdinalIgnoreCase);
                    if (isTreeMaterial)
                    {
                        if (texture == null)
                        {
                            reason = "tree material " + materialName + " has no texture";
                            return true;
                        }

                        Color color = material.color;
                        if (color.r > 0.95f && color.g > 0.95f && color.b > 0.95f)
                        {
                            reason = "tree material " + materialName + " has no baked vertex-colour tint";
                            return true;
                        }

                        if (material.HasProperty("_Mode") && Mathf.Abs(material.GetFloat("_Mode") - 1f) > 0.01f)
                        {
                            reason = "tree material " + materialName + " is not in Cutout mode (_Mode != 1)";
                            return true;
                        }

                        if (material.renderQueue != 2450)
                        {
                            reason = "tree material " + materialName + " render queue is " + material.renderQueue + " (expected 2450)";
                            return true;
                        }
                    }

                    if (materialName.IndexOf("Glass", StringComparison.OrdinalIgnoreCase) >= 0 &&
                        material.HasProperty("_Mode") &&
                        Mathf.Abs(material.GetFloat("_Mode") - 2f) > 0.01f)
                    {
                        reason = "glass material " + materialName + " is not in Fade/blend mode (_Mode != 2)";
                        return true;
                    }
                }
            }

            if (total > 0 && textured * 2 < total)
            {
                reason = "only " + textured + "/" + total + " materials have textures";
                return true;
            }

            if (extractedDirExists && textured > 0 && extracted < (int)(textured * 0.8f))
            {
                reason = "only " + extracted + "/" + textured + " textured materials use extracted texture files";
                return true;
            }

            return false;
        }

        private static string AuditTextures(GameObject house, GameObject alice)
        {
            List<string> houseMissing = new List<string>();
            List<string> aliceMissing = new List<string>();
            int houseTotal;
            int houseTextured;
            int aliceTotal;
            int aliceTextured;
            CountMaterialTextures(house, out houseTotal, out houseTextured, houseMissing);
            CountMaterialTextures(alice, out aliceTotal, out aliceTextured, aliceMissing);

            Debug.Log("[Strange Theory] Texture audit — House: " + houseTextured + "/" + houseTotal +
                      " materials have a base texture. Alice: " + aliceTextured + "/" + aliceTotal + ".");
            if (houseMissing.Count > 0)
            {
                Debug.LogWarning("[Strange Theory] House materials WITHOUT a base texture (first few): " + string.Join(", ", houseMissing.ToArray()));
            }
            if (aliceMissing.Count > 0)
            {
                Debug.LogWarning("[Strange Theory] Alice materials WITHOUT a base texture (first few): " + string.Join(", ", aliceMissing.ToArray()));
            }

            return "House " + houseTextured + "/" + houseTotal + ", Alice " + aliceTextured + "/" + aliceTotal + " materials have textures.";
        }

        private static void CountMaterialTextures(GameObject root, out int total, out int textured, List<string> missingNames)
        {
            total = 0;
            textured = 0;
            HashSet<Material> seen = new HashSet<Material>();

            foreach (Renderer renderer in root.GetComponentsInChildren<Renderer>(true))
            {
                foreach (Material material in renderer.sharedMaterials)
                {
                    if (material == null || !seen.Add(material))
                    {
                        continue;
                    }

                    total++;
                    bool hasTexture =
                        (material.HasProperty("_MainTex") && material.GetTexture("_MainTex") != null) ||
                        (material.HasProperty("_BaseMap") && material.GetTexture("_BaseMap") != null);
                    if (hasTexture)
                    {
                        textured++;
                    }
                    else if (missingNames.Count < 8)
                    {
                        missingNames.Add(material.name);
                    }
                }
            }
        }

        private static bool TryGetRendererBounds(GameObject root, out Bounds bounds)
        {
            bool initialized = false;
            bounds = new Bounds(Vector3.zero, Vector3.zero);

            foreach (Renderer renderer in root.GetComponentsInChildren<Renderer>(true))
            {
                if (renderer == null)
                {
                    continue;
                }

                if (!initialized)
                {
                    bounds = renderer.bounds;
                    initialized = true;
                }
                else
                {
                    bounds.Encapsulate(renderer.bounds);
                }
            }

            return initialized;
        }

        private static void EnsureFolder(string assetPath)
        {
            if (AssetDatabase.IsValidFolder(assetPath))
            {
                return;
            }

            int separatorIndex = assetPath.LastIndexOf('/');
            if (separatorIndex <= 0)
            {
                return;
            }

            string parent = assetPath.Substring(0, separatorIndex);
            string folderName = assetPath.Substring(separatorIndex + 1);

            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, folderName);
        }

        /// <summary>
        /// Our controller uses legacy UnityEngine.Input. Reflection is used
        /// for this one optional setting so the builder still compiles/runs
        /// on every Unity version, even if the API moves.
        /// </summary>
        private static void TrySetLegacyInputHandler()
        {
            try
            {
                System.Reflection.PropertyInfo property = typeof(PlayerSettings).GetProperty("activeInputHandler");
                if (property == null)
                {
                    return;
                }

                object legacyValue = Enum.Parse(property.PropertyType, "Legacy");
                object currentValue = property.GetValue(null, null);
                if (!legacyValue.Equals(currentValue))
                {
                    property.SetValue(null, legacyValue, null);
                    Debug.LogWarning("[Strange Theory] Input handler was changed to Legacy (needed for WASD/mouse). " +
                                     "Unity may ask to restart the Editor once — if it does, let it restart, reopen the project, and press the Tools menu button again.");
                }
            }
            catch (Exception exception)
            {
                Debug.LogWarning("[Strange Theory] Could not check the input handler setting: " + exception.Message +
                                 " If WASD/mouse don't work, set Edit > Project Settings > Player > Active Input Handling to 'Input Manager (Old)'.");
            }
        }
    }
}
