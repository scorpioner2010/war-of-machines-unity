using NUnit.Framework;
using RAV.Scripts.Gameplay.Robots.t2;
using UnityEditor;
using UnityEngine;

public sealed class TZ18WheelSuspensionEditModeTests
{
    private const string TZ18PrefabPath =
        "Assets/Game/Content/Robots/IronAlliance/IA_L1_Starter/TZ-18.prefab";

    [Test]
    public void GroundContactUsesWheelRadiusAndClampsUpwardTravel()
    {
        Assert.That(
            TZ18WheelSuspensionController.CalculateTargetWorldY(0.1f, false, 0.8f, 0.2f, 0.2f),
            Is.EqualTo(0.1f).Within(0.0001f));
        Assert.That(
            TZ18WheelSuspensionController.CalculateTargetWorldY(0.1f, true, 0.2f, 0.06f, 0.2f),
            Is.EqualTo(0.26f).Within(0.0001f));
        Assert.That(
            TZ18WheelSuspensionController.CalculateTargetWorldY(0.1f, true, 0.5f, 0.2f, 0.2f),
            Is.EqualTo(0.3f).Within(0.0001f));
        Assert.That(
            TZ18WheelSuspensionController.CalculateTargetWorldY(0.1f, true, -0.2f, 0.1f, 0.2f),
            Is.EqualTo(0.1f).Within(0.0001f));
    }

    [Test]
    public void TZ18UsesOnlyTheFourCentralWheelParents()
    {
        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(TZ18PrefabPath);
        Assert.IsNotNull(prefab, "Missing TZ-18 prefab");

        TZ18WheelSuspensionController controller = prefab.GetComponent<TZ18WheelSuspensionController>();
        Assert.IsNotNull(controller, "Missing TZ-18 wheel suspension controller");
        Assert.AreEqual(4, controller.wheelTargets.Length);

        for (int i = 0; i < controller.wheelTargets.Length; i++)
        {
            Transform wheel = controller.wheelTargets[i];
            Assert.IsNotNull(wheel, "Missing configured wheel " + i);
            Assert.That(
                wheel.name == "WheelA1_02" || wheel.name == "WheelA1_03",
                "Non-central wheel configured: " + wheel.name);
            Assert.That(
                wheel.parent != null
                && (wheel.parent.name == "LeftWhels1" || wheel.parent.name == "RightWhels1"),
                "Wheel is not under a TZ-18 track side: " + wheel.name);
        }

        CaterpillarSuspensionController sharedSuspension =
            prefab.GetComponent<CaterpillarSuspensionController>();
        Assert.IsNotNull(sharedSuspension, "Missing shared caterpillar suspension controller");
        for (int i = 0; i < sharedSuspension.targets.Length; i++)
        {
            CaterpillarSuspensionController.SuspensionTarget target = sharedSuspension.targets[i];
            Assert.That(
                target == null || target.transform == null || !target.transform.name.StartsWith("WheelA1_"),
                "Shared suspension still owns a wheel target at index " + i);
        }
    }
}
