using NUnit.Framework;
using RAV.Scripts.UI.Localization;
using UnityEngine;

public sealed class ClientLocalizationEditModeTests
{
    [SetUp]
    public void SetUp()
    {
        PlayerPrefs.DeleteKey(ClientLanguageService.PreferenceKey);
        ClientLanguageService.SetLanguage(ClientLanguage.English, false);
    }

    [TearDown]
    public void TearDown()
    {
        PlayerPrefs.DeleteKey(ClientLanguageService.PreferenceKey);
        ClientLanguageService.SetLanguage(ClientLanguage.English, false);
    }

    [Test]
    public void LanguageDropdownUsesStableThreeLanguageOrder()
    {
        Assert.That(ClientLanguageUtility.GetDropdownLabels(), Is.EqualTo(new[] { "English", "Українська", "Русский" }));
        Assert.That(ClientLanguageUtility.FromDropdownIndex(0), Is.EqualTo(ClientLanguage.English));
        Assert.That(ClientLanguageUtility.FromDropdownIndex(1), Is.EqualTo(ClientLanguage.Ukrainian));
        Assert.That(ClientLanguageUtility.FromDropdownIndex(2), Is.EqualTo(ClientLanguage.Russian));
        Assert.That(ClientLanguageUtility.FromDropdownIndex(99), Is.EqualTo(ClientLanguage.English));
    }

    [Test]
    public void TranslatesClientTextAndPreservesDynamicValues()
    {
        Assert.That(
            ClientLocalizationRuntime.Translate("Settings", ClientLanguage.Ukrainian),
            Is.EqualTo("Налаштування"));
        Assert.That(
            ClientLocalizationRuntime.Translate("Available Free XP: 123", ClientLanguage.Russian),
            Is.EqualTo("Доступный свободный опыт: 123"));
        Assert.That(
            ClientLocalizationRuntime.Translate("PROFILE // Alice", ClientLanguage.Ukrainian),
            Is.EqualTo("ПРОФІЛЬ // Alice"));
        Assert.That(
            ClientLocalizationRuntime.Translate("AIM READY", ClientLanguage.Russian),
            Is.EqualTo("ПРИЦЕЛ ГОТОВ"));
        Assert.That(
            ClientLocalizationRuntime.Translate("Your ping is too high (>150 ms).\nFor a smooth gameplay experience, please\ncheck your internet connection. \nYou cannot join the game with this level of\nlatency.", ClientLanguage.Ukrainian),
            Does.Contain("перевірте підключення"));
    }

    [Test]
    public void UnknownAndApiTextRemainsUnchanged()
    {
        const string apiVehicleName = "Iron Alliance";
        const string apiMessage = "error_from_api_123";
        const string apiVehicleConfirmation = "Sell Iron Alliance?\nprice: 100";

        Assert.That(ClientLocalizationRuntime.Translate(apiVehicleName, ClientLanguage.Ukrainian), Is.EqualTo(apiVehicleName));
        Assert.That(ClientLocalizationRuntime.Translate(apiMessage, ClientLanguage.Russian), Is.EqualTo(apiMessage));
        Assert.That(
            ClientLocalizationRuntime.Translate(apiVehicleConfirmation, ClientLanguage.Ukrainian),
            Is.EqualTo("Продати Iron Alliance?\nціна: 100"));
    }

    [Test]
    public void TranslatedRuntimeTemplateCanSwitchBackToItsSource()
    {
        string ukrainianStatus = ClientLocalizationRuntime.Translate("Connection attempt 1 / 3", ClientLanguage.Ukrainian);

        Assert.That(
            ClientLocalizationCatalog.TryGetSource(ukrainianStatus, ClientLanguage.Ukrainian, out string source),
            Is.True);
        Assert.That(source, Is.EqualTo("Connection attempt 1 / 3"));
        Assert.That(
            ClientLocalizationRuntime.Translate(source, ClientLanguage.Russian),
            Is.EqualTo("Попытка подключения 1 / 3"));
    }

    [Test]
    public void LanguageSelectionPersistsSupportedPreferenceValue()
    {
        ClientLanguageService.SetLanguage(ClientLanguage.Russian);

        Assert.That(PlayerPrefs.GetString(ClientLanguageService.PreferenceKey), Is.EqualTo("Russian"));
        Assert.That(ClientLanguageService.Current, Is.EqualTo(ClientLanguage.Russian));
    }
}
