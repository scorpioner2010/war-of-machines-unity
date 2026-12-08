#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

[InitializeOnLoad]
static class ForestEnvironmentSamplePipelineScope
{
    private const string SampleScenePath = "Assets/Forest_EnvironmentSample/Scenes/Forest_EnvironmentSample.unity";
    private const string SamplePipelinePath = "Assets/Forest_EnvironmentSample/New HDRenderPipelineAsset.asset";
    private const string ProjectPipelinePath = "Assets/Game/Content/Configuration/UnitySettings/URP-HighFidelity.asset";

    private static RenderPipelineAsset previousQualityPipeline;
    private static RenderPipelineAsset previousDefaultPipeline;
    private static bool samplePipelineActive;

    static ForestEnvironmentSamplePipelineScope()
    {
        EditorSceneManager.activeSceneChangedInEditMode += OnActiveSceneChanged;
        EditorApplication.delayCall += SynchronizeWithActiveScene;
        EditorApplication.quitting += RestoreProjectPipeline;
    }

    private static void OnActiveSceneChanged(Scene previousScene, Scene activeScene)
    {
        ApplyForScene(activeScene);
    }

    private static void SynchronizeWithActiveScene()
    {
        ApplyForScene(EditorSceneManager.GetActiveScene());
    }

    private static void ApplyForScene(Scene scene)
    {
        if (scene.path == SampleScenePath)
        {
            ApplySamplePipeline();
            return;
        }

        RestoreProjectPipeline();
    }

    private static void ApplySamplePipeline()
    {
        var samplePipeline = AssetDatabase.LoadAssetAtPath<RenderPipelineAsset>(SamplePipelinePath);
        if (!samplePipeline)
            return;

        if (!samplePipelineActive)
        {
            previousQualityPipeline = QualitySettings.renderPipeline;
            previousDefaultPipeline = GraphicsSettings.defaultRenderPipeline;
            samplePipelineActive = true;
        }

        QualitySettings.renderPipeline = samplePipeline;
        GraphicsSettings.defaultRenderPipeline = samplePipeline;
    }

    private static void RestoreProjectPipeline()
    {
        if (!samplePipelineActive)
            return;

        var projectPipeline = AssetDatabase.LoadAssetAtPath<RenderPipelineAsset>(ProjectPipelinePath);
        QualitySettings.renderPipeline = projectPipeline ? projectPipeline : previousQualityPipeline;
        GraphicsSettings.defaultRenderPipeline = projectPipeline ? projectPipeline : previousDefaultPipeline;
        previousQualityPipeline = null;
        previousDefaultPipeline = null;
        samplePipelineActive = false;
    }
}
#endif
