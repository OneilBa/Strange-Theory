using UnityEditor;
using UnityEngine;
using System.IO;
using System.Linq;

public static class StrangeTheoryAssetSetup
{
    const string Destination = "Assets/SourceAssets";

    [MenuItem("Strange Theory/Import source assets")]
    public static void ImportSources()
    {
        string root = Directory.GetParent(Application.dataPath).FullName;
        foreach (string folder in new[] { "Character Model", "Game Animations", "House (furniture)" })
        {
            string source = Path.Combine(root, folder);
            if (!Directory.Exists(source)) continue;
            foreach (string file in Directory.GetFiles(source, "*", SearchOption.AllDirectories))
            {
                if (file.EndsWith(".meta") || file.EndsWith(".md")) continue;
                string relative = file.Substring(source.Length + 1);
                string target = Path.Combine(Destination, folder, relative);
                Directory.CreateDirectory(Path.GetDirectoryName(target));
                if (!File.Exists(target)) File.Copy(file, target);
            }
        }
        AssetDatabase.Refresh();
        Debug.Log("Source assets copied. GLB requires a compatible importer before use.");
    }

    [MenuItem("Strange Theory/Prepare texture import settings")]
    public static void PrepareTextures()
    {
        if (!AssetDatabase.IsValidFolder(Destination))
        {
            Debug.LogWarning("Import source assets first.");
            return;
        }
        foreach (string guid in AssetDatabase.FindAssets("t:Texture2D", new[] { Destination }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            string name = Path.GetFileNameWithoutExtension(path).ToLowerInvariant();
            var importer = AssetImporter.GetAtPath(path) as TextureImporter;
            if (importer == null) continue;
            bool normal = name.Contains("_normal") && !name.Contains("wsnormal");
            bool data = normal || name.Contains("roughness") || name.Contains("metallic") ||
                name.Contains("_ao") || name.Contains("mask") || name.Contains("opacity") ||
                name.Contains("flow map") || name.Contains("id map");
            importer.textureType = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
            importer.sRGBTexture = !data;
            importer.mipmapEnabled = true;
            importer.SaveAndReimport();
        }
        Debug.Log("Texture import settings prepared. Material assignments still need verification.");
    }
}
