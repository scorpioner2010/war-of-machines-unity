using NUnit.Framework;
using RAV.Scripts.UI.Settings;
using UnityEngine;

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
    public void GammaConversionRemainsFiniteAtSliderMinimum()
    {
        Assert.That(ClientVideoSettings.GetPostExposure(0f), Is.EqualTo(Mathf.Log(0.001f)).Within(0.0001f));
        Assert.That(ClientVideoSettings.GetPostExposure(1f), Is.EqualTo(0f).Within(0.0001f));
    }
}
