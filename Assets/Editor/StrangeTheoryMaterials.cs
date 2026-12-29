using UnityEditor;
using UnityEngine;
using System.IO;

public static class StrangeTheoryMaterials
{
    const string Source = "Assets/SourceAssets/Character Model/textures/";
    const string Output = "Assets/Materials/Alice/";

    [MenuItem("Strange Theory/Create NPC material library")]
    public static void CreateMaterials()
    {
        if (!AssetDatabase.IsValidFolder(Source.TrimEnd('/')))
        {
            Debug.LogWarning("Import source assets first.");
            return;
        }
        Shader shader = Shader.Find("Standard");
        if (!shader) { Debug.LogError("Built-in Standard shader not found."); return; }
        Directory.CreateDirectory(Output);
        AssetDatabase.Refresh();
        foreach (string guid in AssetDatabase.FindAssets("t:Texture2D", new[] { Source.TrimEnd('/') }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            string name = Path.GetFileNameWithoutExtension(path);
            if (!name.EndsWith("_Diffuse", System.StringComparison.OrdinalIgnoreCase)) continue;
            string stem = name.Substring(0, name.Length - "_Diffuse".Length);
            string matPath = Output + stem + ".mat";
            if (File.Exists(matPath)) continue;
            var mat = new Material(shader);
            mat.name = stem;
            mat.mainTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            var normal = FindMap(stem, "_Normal");
            if (normal) { mat.SetTexture("_BumpMap", normal); mat.EnableKeyword("_NORMALMAP"); }
            var ao = FindMap(stem, "_ao");
            if (ao) { mat.SetTexture("_OcclusionMap", ao); mat.SetFloat("_OcclusionStrength", 1f); }
            mat.SetFloat("_Metallic", 0f);
            mat.SetFloat("_Glossiness", 0.3f);
            AssetDatabase.CreateAsset(mat, matPath);
        }
        AssetDatabase.SaveAssets();
        Debug.Log("NPC material library created. Assign materials to matching FBX slots manually. Hair opacity, roughness and eye shaders require additional setup.");
    }
    static Texture2D FindMap(string stem, string suffix)
    {
        foreach (string ext in new[] { ".png", ".jpeg", ".jpg", ".tga" })
        {
            var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(Source + stem + suffix + ext);
            if (tex) return tex;
        }
        return null;
    }
}
