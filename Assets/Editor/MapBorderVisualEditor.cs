using RAV.Scripts.Gameplay.MapBoundary;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

[CustomEditor(typeof(MapBorderVisual))]
public sealed class MapBorderVisualEditor : Editor
{
    private const string MapScenePath = "Assets/Game/Scenes/Map.unity";

    [MenuItem("RAV/Map/Generate and Save Map Border Visual")]
    private static void GenerateAndSaveMapBorderVisual()
    {
        Scene mapScene = SceneManager.GetSceneByPath(MapScenePath);
        bool openedMapScene = false;
        if (!mapScene.IsValid() || !mapScene.isLoaded)
        {
            mapScene = EditorSceneManager.OpenScene(MapScenePath, OpenSceneMode.Additive);
            openedMapScene = true;
        }

        MapBorderVisual[] borderVisuals = Resources.FindObjectsOfTypeAll<MapBorderVisual>();
        int generatedCount = 0;
        for (int index = 0; index < borderVisuals.Length; index++)
        {
            MapBorderVisual borderVisual = borderVisuals[index];
            if (borderVisual == null || borderVisual.gameObject.scene != mapScene)
            {
                continue;
            }

            borderVisual.GeneratePersistentSceneVisual(true);
            generatedCount++;
        }

        Debug.Log($"Generated and saved {generatedCount} map border visual(s).");
        if (openedMapScene)
        {
            EditorSceneManager.CloseScene(mapScene, true);
        }
    }

    public override void OnInspectorGUI()
    {
        serializedObject.Update();
        DrawDefaultInspector();
        serializedObject.ApplyModifiedProperties();

        EditorGUILayout.Space();
        EditorGUILayout.HelpBox(
            "The border is stored as a scene child with a saved mesh and material. Rebuild after changing terrain, colliders, or tuning values.",
            MessageType.Info);

        if (GUILayout.Button("Generate and Save Map Border Visual"))
        {
            for (int index = 0; index < targets.Length; index++)
            {
                MapBorderVisual borderVisual = targets[index] as MapBorderVisual;
                if (borderVisual != null)
                {
                    borderVisual.GeneratePersistentSceneVisual(true);
                }
            }
        }
    }
}
