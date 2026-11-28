using NUnit.Framework;
using RAV.Scripts.UI.Settings;
using UnityEngine;

public sealed class DropdownScrollSettingsEditModeTests
{
    [SetUp]
    public void SetUp()
    {
        PlayerPrefs.DeleteKey(ClientDropdownScrollSettings.PlayerPrefsKey);
    }

    [TearDown]
    public void TearDown()
    {
        PlayerPrefs.DeleteKey(ClientDropdownScrollSettings.PlayerPrefsKey);
    }

    [Test]
    public void UsesConfiguredDefaultWhenNoValueIsStored()
    {
        Assert.That(
            ClientDropdownScrollSettings.Load(),
            Is.EqualTo(ClientDropdownScrollSettings.DefaultSensitivity));
    }

    [Test]
    public void ClampsAndPersistsConfiguredSensitivity()
    {
        ClientDropdownScrollSettings.Set(32f, false);

        Assert.That(ClientDropdownScrollSettings.Load(), Is.EqualTo(32f));

        ClientDropdownScrollSettings.Set(1000f, false);
        Assert.That(
            ClientDropdownScrollSettings.Load(),
            Is.EqualTo(ClientDropdownScrollSettings.MaxSensitivity));

        ClientDropdownScrollSettings.Set(-1000f, false);
        Assert.That(
            ClientDropdownScrollSettings.Load(),
            Is.EqualTo(ClientDropdownScrollSettings.MinSensitivity));
    }
}
