using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using System.IO;

public static class StrangeTheorySceneSetup
{
    [MenuItem("Strange Theory/Create first person test scene")]
    public static void CreateScene()
    {
        const string path = "Assets/Scenes/FirstPersonTest.unity";
        if (File.Exists(path))
        {
            Debug.LogWarning("Test scene already exists. Open it from Assets/Scenes.");
            return;
        }
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        Directory.CreateDirectory("Assets/Scenes");
        Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        var ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
        ground.name = "Test Ground";
        ground.transform.localScale = new Vector3(5, 1, 5);
        var player = new GameObject("First Person Player");
        player.transform.position = new Vector3(0, 0.1f, 0);
        var controller = player.AddComponent<CharacterController>();
        controller.height = 1.8f;
        controller.center = new Vector3(0, 0.9f, 0);
        var camera = new GameObject("Player Camera");
        camera.tag = "MainCamera";
        camera.transform.SetParent(player.transform, false);
        camera.transform.localPosition = new Vector3(0, 1.65f, 0);
        camera.AddComponent<Camera>();
        camera.AddComponent<AudioListener>();
        var script = player.AddComponent<FirstPersonController>();
        var serialized = new SerializedObject(script);
        serialized.FindProperty("cameraPivot").objectReferenceValue = camera.transform;
        serialized.ApplyModifiedProperties();
        var sun = new GameObject("Directional Light");
        var light = sun.AddComponent<Light>();
        light.type = LightType.Directional;
        sun.transform.rotation = Quaternion.Euler(50, -30, 0);
        EditorSceneManager.SaveScene(scene, path);
        AssetDatabase.Refresh();
        Debug.Log("First-person test scene created. NPC remains separate.");
    }
}
