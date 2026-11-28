using NUnit.Framework;
using RAV.Scripts.API.Authentication;

public sealed class AuthAndSettingsPersistenceEditModeTests
{
    [SetUp]
    public void SetUp()
    {
        SavedLoginInfoStore.SetEnabled(false);
    }

    [TearDown]
    public void TearDown()
    {
        SavedLoginInfoStore.SetEnabled(false);
    }

    [Test]
    public void SavesAndRestoresCredentialsWhenEnabled()
    {
        SavedLoginInfoStore.SetEnabled(true);

        Assert.That(SavedLoginInfoStore.Save("test-login", "test-password"), Is.True);

        SavedLoginInfo savedLoginInfo = SavedLoginInfoStore.Load();
        Assert.That(savedLoginInfo.Login, Is.EqualTo("test-login"));
        Assert.That(savedLoginInfo.Password, Is.EqualTo("test-password"));
    }

    [Test]
    public void DisablingSaveLoginInfoClearsStoredCredentials()
    {
        SavedLoginInfoStore.SetEnabled(true);
        Assert.That(SavedLoginInfoStore.Save("test-login", "test-password"), Is.True);

        SavedLoginInfoStore.SetEnabled(false);

        Assert.That(SavedLoginInfoStore.Load().HasValues, Is.False);
    }
}
