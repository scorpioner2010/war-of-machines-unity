using NUnit.Framework;
using RAV.Scripts.UI.HUD;
using RAV.Scripts.UI.Localization;
using UnityEngine;

public sealed class ClientPingEditModeTests
{
    [Test]
    public void PingFormattingUsesUnavailableMarkerBeforeConnection()
    {
        Assert.That(PingController.FormatPing(-1), Is.EqualTo("--"));
        Assert.That(PingController.FormatPing(42), Is.EqualTo("42"));
    }

    [Test]
    public void UnavailablePingKeepsClientLanguageTranslation()
    {
        Assert.That(
            ClientLocalizationRuntime.Translate("Ping: --", ClientLanguage.Ukrainian),
            Is.EqualTo("Пінг: --"));
        Assert.That(
            ClientLocalizationRuntime.Translate("Ping: --", ClientLanguage.Russian),
            Is.EqualTo("Пинг: --"));
    }

    [Test]
    public void PingColorUsesRequestedThresholds()
    {
        Assert.That(PingController.GetPingColor(100), Is.EqualTo(Color.white));
        Assert.That(PingController.GetPingColor(101), Is.EqualTo(Color.yellow));
        Assert.That(PingController.GetPingColor(150), Is.EqualTo(Color.yellow));
        Assert.That(PingController.GetPingColor(151), Is.EqualTo(Color.red));
    }

    [Test]
    public void PingFontSizeScalesFromFifteenToFortyAndCapsAtTwoHundred()
    {
        Assert.That(PingController.GetPingFontSize(-1), Is.EqualTo(15f));
        Assert.That(PingController.GetPingFontSize(0), Is.EqualTo(15f));
        Assert.That(PingController.GetPingFontSize(100), Is.EqualTo(27.5f).Within(0.001f));
        Assert.That(PingController.GetPingFontSize(200), Is.EqualTo(40f));
        Assert.That(PingController.GetPingFontSize(500), Is.EqualTo(40f));
    }
}
