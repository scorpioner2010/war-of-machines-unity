using NUnit.Framework;
using RAV.Scripts.UI.HUD;
using RAV.Scripts.UI.Localization;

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
}
