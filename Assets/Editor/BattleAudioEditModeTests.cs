using NUnit.Framework;
using RAV.Scripts.Audio;
using UnityEditor;
using UnityEngine;

public class BattleAudioEditModeTests
{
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
