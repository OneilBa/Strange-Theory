#if UNITY_EDITOR
using UnityEngine;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine.SceneManagement;
using System.IO;
using System.Linq;
using System.Collections.Generic;

/// <summary>
/// One-click level builder for "Strange Theory".
///
/// In Unity:  Tools  ->  Build Strange Theory Scene
///
/// It builds a fresh scene containing:
///   - a directional "sun" light + soft ambient
///   - a big ground plane you can stand on
///   - the House (loaded from the .glb, with collision)
///   - the Girl NPC (loaded from the .obj, standing on the floor)
///   - a first-person Player (capsule + camera + controls)
///
/// Everything is created from the assets already in the project, so you
/// never have to place anything by hand.
/// </summary>
public class SceneBuilder : Editor
{
    // Paths to the imported models (relative to the project root).
    const string HousePath = "Assets/Models/House (furniture)/source/Sketchfab_2026_11_13_15_18_41.glb";
    const string NpcPath   = "Assets/Models/Character Model/source/girl_complete_03.obj";
    const string ScenePath = "Assets/Scenes/StrangeTheory.unity";

    [MenuItem("Tools/Build Strange Theory Scene")]
    public static void Build()
    {
        // --- 1. Start a clean, empty scene ---
        Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

        // --- 2. Lights ---
        GameObject sun = new GameObject("Sun");
        Light sunLight = sun.AddComponent<Light>();
        sunLight.type = LightType.Directional;
        sunLight.intensity = 1.3f;
        sunLight.shadows = LightShadows.Soft;
        sun.transform.rotation = Quaternion.Euler(55f, -30f, 0f);

        // Soft ambient fill so shadows aren't pure black.
        RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
        RenderSettings.ambientLight = new Color(0.55f, 0.58f, 0.62f);

        // --- 3. Ground ---
        GameObject ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
        ground.name = "Ground";
        ground.transform.position = Vector3.zero;
        ground.transform.localScale = new Vector3(50f, 1f, 50f); // 500 x 500 units
        Material groundMat = new Material(Shader.Find("Standard"));
        groundMat.color = new Color(0.32f, 0.38f, 0.30f); // muted grass/stone tone
        ground.GetComponent<Renderer>().material = groundMat;
        // A plane already comes with a MeshCollider -> you can stand on it.

        // --- 4. House ---
        GameObject housePrefab = AssetDatabase.LoadAssetAtPath<GameObject>(HousePath);
        if (housePrefab == null)
        {
            Debug.LogError("[SceneBuilder] House not found at: " + HousePath +
                "\nMake sure glTFast imported the .glb (Window > Package Manager > glTFast).");
        }
        else
        {
            GameObject house = (GameObject)PrefabUtility.InstantiatePrefab(housePrefab);
            house.name = "House";
            house.transform.position = Vector3.zero;

            // Give every mesh in the house a collider so you can't walk
            // through walls/floor. Non-convex is fine for static scenery.
            foreach (MeshFilter mf in house.GetComponentsInChildren<MeshFilter>())
            {
                if (mf.sharedMesh == null) continue;
                MeshCollider mc = mf.gameObject.AddComponent<MeshCollider>();
                mc.sharedMesh = mf.sharedMesh;
                mc.convex = false;
            }
        }

        // --- 5. Girl NPC ---
        // Force a clean re-import of the .obj with materials enabled. The OBJ's
        // .meta was broken (no ModelImporter block), which left the mesh with a
        // single null material and no submesh split -> grey/magenta and no way to
        // match textures by name. Re-importing with importMaterials=true generates
        // proper .mat assets (named after the .mtl entries) + per-material submeshes.
        ReimportNpc();
        GameObject npcPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(NpcPath);
        if (npcPrefab == null)
        {
            Debug.LogError("[SceneBuilder] NPC not found at: " + NpcPath);
        }
        else
        {
            GameObject npc = (GameObject)PrefabUtility.InstantiatePrefab(npcPrefab);
            npc.name = "NPC_Girl";
            npc.AddComponent<NPCController>();

            // The source .obj is exported in different units than the house, so
            // she can come in gigantic. Auto-fit her to a natural human height
            // (1.7 m) so she always matches the house scale, no matter the units.
            const float targetHeight = 1.7f; // metres
            Bounds b = MeasureBounds(npc);
            if (b.size.y > 0.0001f)
            {
                float scale = targetHeight / b.size.y;
                npc.transform.localScale = Vector3.one * scale;
            }

            // Re-measure after scaling, then drop her feet onto the floor (y = 0).
            b = MeasureBounds(npc);
            npc.transform.position = new Vector3(0f, -b.min.y, -3f);

            // Paint her: assign the real diffuse textures to the model materials.
            ApplyNpcTextures(npc);
        }

        // --- 6. First-person Player ---
        GameObject player = new GameObject("Player");
        player.transform.position = new Vector3(0f, 0.5f, 6f);

        CharacterController cc = player.AddComponent<CharacterController>();
        cc.height = 1.8f;
        cc.radius = 0.3f;
        cc.center = new Vector3(0f, 0.9f, 0f);
        player.AddComponent<FirstPersonController>();

        GameObject cam = new GameObject("PlayerCamera");
        cam.transform.SetParent(player.transform);
        cam.transform.localPosition = new Vector3(0f, 1.6f, 0f);
        Camera camera = cam.AddComponent<Camera>();
        camera.clearFlags = CameraClearFlags.Color;
        camera.backgroundColor = new Color(0.53f, 0.71f, 0.92f); // sky blue
        camera.fieldOfView = 70f;
        camera.nearClipPlane = 0.1f;
        camera.farClipPlane = 1000f;
        cam.tag = "MainCamera";

        // --- 7. Save the scene ---
        Directory.CreateDirectory(Path.GetDirectoryName(ScenePath));
        EditorSceneManager.SaveScene(scene, ScenePath);
        AssetDatabase.SaveAssets();

        Debug.Log("Strange Theory scene built! Press the Play button (top center). " +
                  "WASD to move, mouse to look, Esc to free the cursor.");
    }

    // Measures the combined world-space bounds of every mesh in an object.
    static Bounds MeasureBounds(GameObject go)
    {
        Bounds b = new Bounds(go.transform.position, Vector3.zero);
        bool first = true;
        foreach (Renderer r in go.GetComponentsInChildren<Renderer>())
        {
            if (first) { b = r.bounds; first = false; }
            else b.Encapsulate(r.bounds);
        }
        return b;
    }

    // Force Unity to (re)import the NPC .obj with materials enabled.
    // A broken/missing .meta can leave the mesh imported with no materials and a
    // single null material slot, which renders grey and can't be matched to
    // textures by name. Re-importing with importMaterials=true generates the
    // .mat assets (named after the .mtl entries) and splits the mesh into
    // per-material submeshes, so the renderer exposes named materials.
    static void ReimportNpc()
    {
        var importer = AssetImporter.GetAtPath(NpcPath) as ModelImporter;
        if (importer == null)
        {
            Debug.LogError("[SceneBuilder] Could not get ModelImporter for NPC .obj: " + NpcPath);
            return;
        }
        // Import materials straight from the .mtl (generates .mat assets).
        importer.importMaterials = true;
        importer.importMaterialName = MaterialImportMode.ImportViaMaterialDescription;
        importer.importVisibility = true;
        importer.SaveOutsideOfAssets = false;
        Debug.Log("[SceneBuilder] Re-importing NPC .obj with materials enabled...");
        importer.Import();
        AssetDatabase.Refresh();
    }

    // Wire the girl's real textures onto her materials.
    //
    // The .obj + .mtl import in Unity 2022 often gives the mesh materials that
    // use a shader Unity can no longer resolve (the old "Diffuse" legacy shader),
    // which renders as *flat magenta* ("pink"). Patching mainTexture on those
    // broken materials does nothing, so instead we REBUILD every material from
    // scratch as a known-good Standard material. That alone removes the magenta,
    // and then we paint the diffuse (and normal) maps where we have them.
    //
    // Anything the importer gave us that we don't have a texture for still gets
    // a valid Standard material (so it shows its base colour instead of pink).
    static void ApplyNpcTextures(GameObject npc)
    {
        // Possible texture folders (Unity sometimes imports as "texture" or "textures").
        string[] candidateFolders =
        {
            "Assets/Models/Character Model/source/texture/",
            "Assets/Models/Character Model/source/textures/",
        };
        string texFolder = candidateFolders.FirstOrDefault(f => Directory.Exists(f));
        if (texFolder == null)
        {
            Debug.LogWarning("[SceneBuilder] No NPC texture folder found (looked in 'texture/' and 'textures/').");
            texFolder = candidateFolders[0];
        }
        else
        {
            Debug.Log("[SceneBuilder] NPC textures folder: " + texFolder);
        }

        // The .mtl defines these materials in this order; the imported mesh's
        // submeshes follow the same order. We match textures by material NAME
        // (primary) and fall back to slot INDEX (when the material is null) so the
        // pass still works even if the import didn't generate named materials.
        string[] mtlOrder =
        {
            "ground", "body", "cloth", "ring", "light", "hair_inner",
            "hair_outer", "eyes_inner", "eyes_outer", "eyelash", "tear", "fur"
        };

        // diffuse parts: material name -> diffuse texture file
        var diffMap = new Dictionary<string, string>
        {
            { "body",       "body_diff_01.jpg" },
            { "cloth",      "cloth_diff_01.jpg" },
            { "eyes_inner", "eyes_diff_02.jpg" },
            { "eyes_outer", "eyes_diff_02.jpg" },
        };

        // alpha-only parts (cutout): material name -> alpha map file
        var alphaMap = new Dictionary<string, string>
        {
            { "hair_inner", "hair_inner_alpha_01.jpg" },
            { "hair_outer", "hair_outer_alpha_01.jpg" },
            { "eyelash",    "eyelash_alpha_01.jpg" },
            { "fur",        "fur_alpha_01.jpg" },
        };

        Shader standard = Shader.Find("Standard");
        if (standard == null)
        {
            Debug.LogError("[SceneBuilder] Standard shader not found! Cannot texture the NPC.");
            return;
        }

        var found = new List<string>();
        int textured = 0;

        foreach (Renderer r in npc.GetComponentsInChildren<Renderer>())
        {
            Material[] newMats = new Material[r.sharedMaterials.Length];
            for (int i = 0; i < r.sharedMaterials.Length; i++)
            {
                Material src = r.sharedMaterials[i];
                string srcName = src != null ? src.name : "";

                // Determine which material this slot is: by name, or by index.
                string key = srcName;
                if (string.IsNullOrEmpty(key))
                {
                    // Null/unnamed material: fall back to the .mtl order by slot index.
                    key = (i >= 0 && i < mtlOrder.Length) ? mtlOrder[i] : ("slot" + i);
                }
                string srcShader = src != null ? src.shader.name : "null";
                found.Add(key + " [" + srcShader + "]");

                // Fresh, guaranteed-valid Standard material -> kills any magenta/grey.
                Material mat = new Material(standard);
                mat.name = key + " (StrangeTheory)";
                if (src != null) mat.color = src.color; // carry over the .mtl base colour

                bool applied = false;

                // Alpha-cutout parts (hair/eyelash/fur): use the alpha map as mainTex.
                if (alphaMap.TryGetValue(key, out string alphaFile))
                {
                    Texture2D aTex = LoadTexture(texFolder + alphaFile, out string aErr);
                    if (aTex != null)
                    {
                        mat.SetTexture("_MainTex", aTex);
                        mat.color = Color.white;
                        mat.SetFloat("_AlphaCutoff", 0.5f);
                        mat.EnableKeyword("_ALPHATEST_ON");
                        // normal map if present
                        string normFile = alphaFile.Replace("_alpha_", "_norm_");
                        Texture2D nrm = LoadTexture(texFolder + normFile, out string nErr);
                        if (nrm != null)
                        {
                            mat.SetTexture("_BumpMap", nrm);
                            mat.EnableKeyword("_NORMALMAP");
                        }
                        Debug.Log("[SceneBuilder] Textured (alpha cutout) '" + key + "' <- " + texFolder + alphaFile);
                        textured++;
                        applied = true;
                    }
                    else
                    {
                        Debug.LogWarning("[SceneBuilder] alpha map not found: " + texFolder + alphaFile + " (" + aErr + ")");
                    }
                }
                // Diffuse parts (body/cloth/eyes).
                else if (diffMap.TryGetValue(key, out string diffFile))
                {
                    Texture2D tex = LoadTexture(texFolder + diffFile, out string diffErr);
                    if (tex != null)
                    {
                        mat.SetTexture("_MainTex", tex);
                        mat.color = Color.white; // clear the grey .mtl tint now that there's a map
                        // Matching normal map, if present.
                        string normFile = diffFile.Replace("_diff_", "_norm_");
                        Texture2D nrm = LoadTexture(texFolder + normFile, out string normErr);
                        if (nrm != null)
                        {
                            mat.SetTexture("_BumpMap", nrm);
                            mat.EnableKeyword("_NORMALMAP");
                        }
                        Debug.Log("[SceneBuilder] Textured '" + key + "' <- " + texFolder + diffFile);
                        textured++;
                        applied = true;
                    }
                    else
                    {
                        Debug.LogWarning("[SceneBuilder] diffuse not found: " + texFolder + diffFile + " (" + diffErr + ")");
                    }
                }
                // No texture available: leave a plain Standard material (solid base colour).
                if (!applied)
                    Debug.Log("[SceneBuilder] '" + key + "' -> plain Standard (no matching texture).");

                newMats[i] = mat;
            }
            r.materials = newMats; // assign the rebuilt instances
        }

        Debug.Log("[SceneBuilder] NPC materials found: " + string.Join(", ", found.Distinct()));
        Debug.Log("[SceneBuilder] NPC texture pass complete: " + textured + " material(s) textured.");
    }

    // Load a Texture2D by path, forcing a synchronous re-import first.
    // A texture whose .meta is missing the TextureImporter block (e.g. import was
    // interrupted) will be returned as null by a plain LoadAssetAtPath, which leaves
    // the material grey. ImportAsset with ForceUpdate fixes the .meta on the spot.
    private static Texture2D LoadTexture(string path, out string err)
    {
        err = "";
        Texture2D tex = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        if (tex != null && tex.width > 0)
            return tex;

        AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate | ImportAssetOptions.ForceSynchronousImport);
        tex = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        if (tex != null && tex.width > 0)
            return tex;

        err = "not imported as a valid Texture2D (width=" + (tex != null ? tex.width.ToString() : "null") + ")";
        return null;
    }
}
#endif
