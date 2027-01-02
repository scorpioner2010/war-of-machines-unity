using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using RAV.Scripts.UI.Settings;
using UnityEngine;
using RAV.Scripts.UI.Localization;
using UnityEngine.Rendering.Universal;

public sealed class GraphicsSettingsEditModeTests
{
    [Test]
    public void NormalizesUnsupportedFullscreenModesToFullscreenWindow()
    {
        Assert.That(
            ClientVideoSettings.NormalizeFullScreenModeIndex((int)FullScreenMode.ExclusiveFullScreen),
            Is.EqualTo((int)FullScreenMode.FullScreenWindow));
        Assert.That(
            ClientVideoSettings.NormalizeFullScreenModeIndex((int)FullScreenMode.Windowed),
            Is.EqualTo((int)FullScreenMode.Windowed));
    }

    [Test]
    public void ClampsQualityIndexToAvailableQualityLevels()
    {
        int qualityCount = QualitySettings.names.Length;

        Assert.That(ClientVideoSettings.ClampQualityIndex(-1), Is.EqualTo(0));
        Assert.That(
            ClientVideoSettings.ClampQualityIndex(qualityCount + 1),
            Is.EqualTo(Mathf.Max(0, qualityCount - 1)));
    }

    [Test]
    public void VeryHighPreservesExistingQualityIndicesAndUsesItsOwnRenderer()
    {
        CollectionAssert.AreEqual(new[] { "Low", "Medium", "High", "Very High" }, QualitySettings.names);
        Assert.AreEqual(2, new SettingsModel().QualityIndex);
        Assert.AreEqual(3, ClientVideoSettings.ClampQualityIndex(3));
        Assert.AreEqual("Дуже висока", ClientLocalizationRuntime.Translate(QualitySettings.names[3], ClientLanguage.Ukrainian));
        Assert.AreEqual("Очень высокое", ClientLocalizationRuntime.Translate(QualitySettings.names[3], ClientLanguage.Russian));

        var high = (UniversalRenderPipelineAsset)QualitySettings.GetRenderPipelineAssetAt(2);
        var veryHigh = (UniversalRenderPipelineAsset)QualitySettings.GetRenderPipelineAssetAt(3);
        Assert.AreNotSame(high, veryHigh);
        Assert.Greater(veryHigh.renderScale, high.renderScale);
        Assert.Greater(veryHigh.mainLightShadowmapResolution, high.mainLightShadowmapResolution);
        Assert.Greater(veryHigh.shadowDistance, high.shadowDistance);
    }

    [Test]
    public void ClientVideoTabDisplaysSavedVeryHighAndCanReturnToHigh()
    {
        var scene = EditorSceneManager.OpenPreviewScene("Assets/Game/Scenes/Client.unity");
        try
        {
            var tab = scene.GetRootGameObjects()
                .SelectMany(root => root.GetComponentsInChildren<VideoTabView>(true)).Single();
            tab.Initialize(null);
            var options = tab.QualityDropdown;
            Assert.AreEqual(4, options.options.Count);
            foreach (int index in new[] { 2, 3, 2 })
            {
                tab.SetData(new SettingsModel { QualityIndex = index });
                Assert.AreEqual(index, options.value);
                Assert.AreEqual(ClientLocalizationRuntime.Translate(QualitySettings.names[index],
                    ClientLanguageService.Current), options.captionText.text);
            }
        }
        finally
        {
            EditorSceneManager.ClosePreviewScene(scene);
        }
    }

    [Test]
    public void DaylightUsesCompiledSkyShader()
    {
        var sky = AssetDatabase.LoadAssetAtPath<Material>(
            "Assets/Game/Content/Configuration/UnitySettings/MapHigh/MapHighSky.mat");
        Assert.AreEqual("RAV/Map/Daylight", sky.shader.name);
        Assert.IsNotNull(sky.GetTexture("_Tex"));
        Assert.IsFalse(ShaderUtil.ShaderHasError(sky.shader));
    }

    [Test]
    public void MapAtmosphereMaterialReferencesCompiledShader()
    {
        const string path = "Assets/Game/Content/Configuration/UnitySettings/MapHigh/MapSunShafts.mat";
        var material = AssetDatabase.LoadAssetAtPath<Material>(path);
        Assert.IsNotNull(material);
        Assert.AreEqual("Assets/Game/Shaders/MapSunShafts.shader", AssetDatabase.GetAssetPath(material.shader));
        Assert.IsFalse(ShaderUtil.ShaderHasError(material.shader));
    }

    [Test]
    public void GammaConversionRemainsFiniteAtSliderMinimum()
    {
        Assert.That(ClientVideoSettings.GetPostExposure(0f), Is.EqualTo(Mathf.Log(0.001f)).Within(0.0001f));
        Assert.That(ClientVideoSettings.GetPostExposure(1f), Is.EqualTo(0f).Within(0.0001f));
    }
}
