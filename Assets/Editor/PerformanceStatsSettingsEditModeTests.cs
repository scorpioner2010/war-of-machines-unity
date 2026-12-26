using System.IO;
using System.Text.RegularExpressions;
using NUnit.Framework;
using RAV.Scripts.UI.Settings;
using UnityEngine;
using UnityEngine.UI;

public sealed class PerformanceStatsSettingsEditModeTests
{
    private bool _previousFpsEnabled;
    private bool _previousPingEnabled;

    [SetUp]
    public void SetUp()
    {
        _previousFpsEnabled = ClientGameplaySettings.FpsEnabled;
        _previousPingEnabled = ClientGameplaySettings.PingEnabled;
    }

    [TearDown]
    public void TearDown()
    {
        ClientGameplaySettings.SetFpsEnabled(_previousFpsEnabled);
        ClientGameplaySettings.SetPingEnabled(_previousPingEnabled);
    }

    [Test]
    public void FpsAndPingVisibilityPreferencesAreIndependent()
    {
        ClientGameplaySettings.SetFpsEnabled(false);
        ClientGameplaySettings.SetPingEnabled(true);

        Assert.That(ClientGameplaySettings.FpsEnabled, Is.False);
        Assert.That(ClientGameplaySettings.PingEnabled, Is.True);

        ClientGameplaySettings.SetFpsEnabled(true);
        ClientGameplaySettings.SetPingEnabled(false);

        Assert.That(ClientGameplaySettings.FpsEnabled, Is.True);
        Assert.That(ClientGameplaySettings.PingEnabled, Is.False);
    }

    [Test]
    public void SettingsModelSaveGeneralPersistsBothVisibilityPreferences()
    {
        var model = new SettingsModel
        {
            FpsEnabled = false,
            PingEnabled = true
        };

        model.SaveGeneral();

        Assert.That(ClientGameplaySettings.FpsEnabled, Is.False);
        Assert.That(ClientGameplaySettings.PingEnabled, Is.True);
    }

    [Test]
    public void GeneralTabViewAppliesBothVisibilityValuesWithoutCouplingThem()
    {
        var viewObject = new GameObject("GeneralTabViewTest");
        var fpsToggleObject = new GameObject("FpsToggleTest");
        var pingToggleObject = new GameObject("PingToggleTest");

        try
        {
            GeneralTabView view = viewObject.AddComponent<GeneralTabView>();
            view.FpsToggle = fpsToggleObject.AddComponent<Toggle>();
            view.PingToggle = pingToggleObject.AddComponent<Toggle>();

            view.SetData(new SettingsModel { FpsEnabled = false, PingEnabled = true });

            Assert.That(view.FpsToggle.isOn, Is.False);
            Assert.That(view.PingToggle.isOn, Is.True);

            view.SetData(new SettingsModel { FpsEnabled = true, PingEnabled = false });

            Assert.That(view.FpsToggle.isOn, Is.True);
            Assert.That(view.PingToggle.isOn, Is.False);
        }
        finally
        {
            Object.DestroyImmediate(viewObject);
            Object.DestroyImmediate(fpsToggleObject);
            Object.DestroyImmediate(pingToggleObject);
        }
    }

    [Test]
    public void ClientScenePlacesPerformanceStatsTextUnderGameplayHud()
    {
        string scenePath = Path.Combine(Application.dataPath, "Game/Scenes/Client.unity");
        string scene = File.ReadAllText(scenePath);

        Match textRectTransform = Regex.Match(
            scene,
            @"(?ms)^--- !u!224 &6586673663545711454\r?\n(?<block>.*?)(?=^--- !u!|\z)");
        Match gameplayHudRectTransform = Regex.Match(
            scene,
            @"(?ms)^--- !u!224 &2052894808\r?\n(?<block>.*?)(?=^--- !u!|\z)");
        Match uiTransform = Regex.Match(
            scene,
            @"(?ms)^--- !u!4 &728920639\r?\n(?<block>.*?)(?=^--- !u!|\z)");

        Assert.That(textRectTransform.Success, Is.True);
        Assert.That(gameplayHudRectTransform.Success, Is.True);
        Assert.That(uiTransform.Success, Is.True);
        Assert.That(textRectTransform.Groups["block"].Value, Does.Contain("m_Father: {fileID: 2052894808}"));
        Assert.That(gameplayHudRectTransform.Groups["block"].Value, Does.Contain("- {fileID: 6586673663545711454}"));
        Assert.That(uiTransform.Groups["block"].Value, Does.Not.Contain("- {fileID: 6586673663545711454}"));
    }
}
