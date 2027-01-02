using NUnit.Framework;
using RAV.Scripts.Audio;
using UnityEditor;
using UnityEngine;

public class BattleAudioEditModeTests
{
    [TestCase("UA")]
    [TestCase("RU")]
    [TestCase("EN")]
    public void CommanderEventsResolveInBattleBank(string language)
    {
        var bank = Bank;
        foreach (string cue in new[] {"Pierce","Hit","Block","Kill","Damage","Deflect","Offline","Ready"})
        {
            string name = $"RAV_{language}_{cue}";
            var resource = bank.GetResource(name, SoundType.Sfx);
            CheckClips(resource, 1);
            foreach (var entry in resource.clips)
            {
                Assert.AreEqual(name, entry.clip.name);
                Assert.That(entry.clip.length, Is.InRange(0.3f, 2.1f));
            }
        }
    }

    [Test]
    public void CommanderSliderIsBoundAndIndependent()
    {
        var scene = UnityEditor.SceneManagement.EditorSceneManager.OpenScene(
            "Assets/Game/Scenes/Client.unity", UnityEditor.SceneManagement.OpenSceneMode.Additive);
        try
        {
            foreach (var root in scene.GetRootGameObjects())
            {
                var tab = root.GetComponentInChildren<RAV.Scripts.UI.Settings.SoundTabView>(true);
                if (!tab) continue;
                Assert.NotNull(tab.CommanderVolumeSlider);
                Assert.AreNotSame(tab.SfxVolumeSlider, tab.CommanderVolumeSlider);
                Assert.IsTrue(tab.CommanderVolumeSlider.handleRect.IsChildOf(tab.CommanderVolumeSlider.transform));
                Assert.IsTrue(tab.CommanderVolumeSlider.fillRect.IsChildOf(tab.CommanderVolumeSlider.transform));
                tab.SetData(new RAV.Scripts.UI.Settings.SettingsModel { SfxVolume = .78f, CommanderVolume = .25f });
                Assert.AreEqual(.25f, tab.CommanderVolumeSlider.value, .001f);
                Assert.AreEqual(.78f, tab.SfxVolumeSlider.value, .001f);
                return;
            }
            Assert.Fail("Client sound tab not found");
        }
        finally { UnityEditor.SceneManagement.EditorSceneManager.CloseScene(scene, true); }
    }

    [Test]
    public void CommanderVolumeCanBeMutedIndependently()
    {
        var key = AudioManager.CommanderVol;
        bool existed = PlayerPrefs.HasKey(key);
        float before = PlayerPrefs.GetFloat(key);
        var manager = new AudioManager(null, null);
        var method = typeof(AudioManager).GetMethod("GetVolume",
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
        float Gain(SoundType type) => (float)method.Invoke(manager, new object[] {type});
        var effects = Gain(SoundType.Sfx);
        try
        {
            manager.SetVolume(0f, SoundType.Commander);
            Assert.AreEqual(0f, Gain(SoundType.Commander));
            Assert.AreEqual(effects, Gain(SoundType.Sfx));
            manager.SetVolume(.63f, SoundType.Commander);
            var model = new RAV.Scripts.UI.Settings.SettingsModel();
            model.Load();
            Assert.AreEqual(.63f, model.CommanderVolume, .001f);
            Assert.AreEqual(effects, Gain(SoundType.Sfx));
        }
        finally
        {
            if (existed) PlayerPrefs.SetFloat(key, before);
            else PlayerPrefs.DeleteKey(key);
        }
    }

    private const string Folder = "Assets/Game/Content/Audio/Prefabs/";
    private static AudioResources Bank =>
        AssetDatabase.LoadAssetAtPath<GameObject>(Folder + "AudioManager.prefab").GetComponent<AudioResources>();

    [TestCase("ia_l2_scout", "TZ23")]
    [TestCase("ia_l2_guardian", "TZ42")]
    [TestCase("ia_l2_colossus", "Titan")]
    [TestCase("nv_l2_scout", "N17")]
    [TestCase("nv_l2_guardian", "Argus")]
    [TestCase("nv_l2_colossus", "Cormorant")]
    public void TierTwoUsesDedicatedCannonPair(string code, string prefix)
    {
        string name = code.EndsWith("colossus") ? AudioEventNames.HeavyShot : AudioEventNames.StandardShot;
        var resource = Bank.GetResource(name, SoundType.Sfx, code);
        CheckClips(resource, 2);
        foreach (var entry in resource.clips)
            Assert.That(entry.clip.name, Does.StartWith(prefix + "_"));
    }

    [Test]
    public void LocalBlockUsesTwoRearOneHullOneTurret()
    {
        var sounds = new string[4];
        for (int i = 0; i < 4; i++)
        {
            sounds[i] = AudioEventSelector.LocalBlockSound(i);
            CheckClips(Bank.GetResource(sounds[i], SoundType.Sfx), 1);
        }
        CollectionAssert.AreEquivalent(new[] {AudioEventNames.NoPenetrationRear, AudioEventNames.NoPenetrationRear,
            AudioEventNames.NoPenetrationHull, AudioEventNames.NoPenetrationTurret}, sounds);
        CheckClips(Bank.GetResource(AudioEventNames.UiEnemyDestroyed, SoundType.Ui), 1);
    }

    [TestCase("ia_l4_colossus_dreadnought", "Cannon_Heavy_01")]
    [TestCase("ia_l4_guardian_citadel", "Cannon_Heavy_01")]
    [TestCase("nv_l4_colossus_eclipse", "Cannon_Heavy_03")]
    [TestCase("nv_l4_scout_horizon", "Cannon_Heavy_03")]
    public void TierFourResolvesOriginalFactionClip(string code, string expected)
    {
        var stats = new RAV.Scripts.Gameplay.Robots.VehicleRuntimeStats { Level = 4, Code = code };
        Assert.IsTrue(AudioEventSelector.UsesTierFourCannon(stats));
        var bank = Bank.GetResource(AudioEventNames.TierFourShot, SoundType.Sfx, code);
        CheckClips(bank, 1);
        Assert.AreEqual(expected, bank.clips[0].clip.name);
        stats.Level = 2;
        Assert.IsFalse(AudioEventSelector.UsesTierFourCannon(stats));
    }

    [TestCase(AudioEventNames.DistantShot, 3)]
    [TestCase(AudioEventNames.DistantHeavyShot, 2)]
    [TestCase(AudioEventNames.GroundHit, 3)]
    [TestCase(AudioEventNames.OwnRobotDestroyed, 1)]
    [TestCase(AudioEventNames.HullBreak, 2)]
    [TestCase(AudioEventNames.BattleAir, 1)]
    public void BattlefieldEventsResolveOnEffectsChannel(string name, int variants)
    {
        CheckClips(Bank.GetResource(name, SoundType.Sfx), variants);
    }

    [Test]
    public void AllRobotEnginesHaveIdleDriveAndLoad()
    {
        var profiles = Bank.engineProfiles;
        Assert.That(profiles.Length, Is.GreaterThanOrEqualTo(8));
        foreach (var profile in profiles)
        {
            CheckClips(profile.idleLoop, 1);
            CheckClips(profile.runLoop, 1);
            CheckClips(profile.highLoop, 1);
        }
    }

    [Test]
    public void EnabledBankEntriesHaveUsableClipsAndGains()
    {
        var bank = Bank;
        Assert.That(bank.engineMasterVolume, Is.GreaterThan(0).And.LessThanOrEqualTo(1));
        foreach (var element in bank.uiClips)
            CheckClips(element, 1);
        foreach (var element in bank.musicClips)
        {
            if (element.name != "Map_Industry" && element.name != "Map_Wind")
                CheckClips(element, 1);
        }
        foreach (var category in bank.soundCategories)
        foreach (var group in category.robotGroups)
        foreach (var element in group.clips)
            CheckClips(element, 1);
        foreach (var profile in bank.engineProfiles)
        {
            CheckClips(profile.startClip, 1);
            // Five profiles fade directly back to idle without a separate stop event.
            if (profile.stopClip != null && !string.IsNullOrEmpty(profile.stopClip.name))
                CheckClips(profile.stopClip, 1);
            foreach (var acceleration in profile.accelerationClips)
                CheckClips(acceleration, 1);
        }
    }

    private static void CheckClips(AudionElement element, int count)
    {
        Assert.NotNull(element);
        Assert.That(element.volume, Is.GreaterThan(0).And.LessThanOrEqualTo(1), element.name);
        Assert.That(element.clips.Length, Is.GreaterThanOrEqualTo(count), element.name);
        foreach (var entry in element.clips)
        {
            Assert.NotNull(entry.clip, element.name);
            Assert.That(entry.clip.length, Is.Positive);
            Assert.That(entry.volume, Is.GreaterThan(0).And.LessThanOrEqualTo(1), entry.clip.name);
        }
    }
}
