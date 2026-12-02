using System.Collections.Generic;
using NUnit.Framework;
using RAV.Scripts.Gameplay.Robots.t2;
using UnityEditor;
using UnityEngine;

public sealed class WheelSuspensionEditModeTests
{
    private static readonly string[] TrackedPrefabPaths =
    {
        "Assets/Game/Content/Robots/IronAlliance/IA_L1_Starter/TZ-18.prefab",
        "Assets/Game/Content/Robots/IronAlliance/IA_L2_Colossus/YUG Titan.prefab",
        "Assets/Game/Content/Robots/IronAlliance/IA_L2_Guardian/TZ-42.prefab",
        "Assets/Game/Content/Robots/IronAlliance/IA_L2_Scout/TZ-23 101F.prefab"
    };

    [Test]
    public void GroundContactUsesWheelRadiusAndClampsUpwardTravel()
    {
        Assert.That(
            WheelSuspensionController.CalculateTargetWorldY(0.1f, false, 0.8f, 0.2f, 0.2f),
            Is.EqualTo(0.1f).Within(0.0001f));
        Assert.That(
            WheelSuspensionController.CalculateTargetWorldY(0.1f, true, 0.2f, 0.06f, 0.2f),
            Is.EqualTo(0.26f).Within(0.0001f));
        Assert.That(
            WheelSuspensionController.CalculateTargetWorldY(0.1f, true, 0.5f, 0.2f, 0.2f),
            Is.EqualTo(0.3f).Within(0.0001f));
        Assert.That(
            WheelSuspensionController.CalculateTargetWorldY(0.1f, true, -0.2f, 0.1f, 0.2f),
            Is.EqualTo(0.1f).Within(0.0001f));
    }

    [Test]
    public void AllTrackedRobotsUseOnlyTheFourCentralWheelParents()
    {
        for (int prefabIndex = 0; prefabIndex < TrackedPrefabPaths.Length; prefabIndex++)
        {
            string prefabPath = TrackedPrefabPaths[prefabIndex];
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
            Assert.IsNotNull(prefab, "Missing tracked prefab: " + prefabPath);

            WheelSuspensionController controller = prefab.GetComponent<WheelSuspensionController>();
            Assert.IsNotNull(controller, "Missing wheel suspension controller: " + prefabPath);
            Assert.AreEqual(4, controller.wheelTargets.Length, "Unexpected wheel count: " + prefabPath);

            HashSet<Transform> assignedWheels = new HashSet<Transform>();
            int leftWheelCount = 0;
            int rightWheelCount = 0;
            for (int wheelIndex = 0; wheelIndex < controller.wheelTargets.Length; wheelIndex++)
            {
                Transform wheel = controller.wheelTargets[wheelIndex];
                Assert.IsNotNull(wheel, "Missing configured wheel " + wheelIndex + ": " + prefabPath);
                Assert.IsTrue(assignedWheels.Add(wheel), "Duplicate wheel target: " + wheel.name);
                Assert.That(
                    wheel.name == "WheelA1_02" || wheel.name == "WheelA1_03",
                    "Non-central wheel configured: " + wheel.name);
                Assert.IsNotNull(wheel.parent, "Wheel has no track-side parent: " + wheel.name);

                if (wheel.parent.name.StartsWith("LeftWhels"))
                {
                    leftWheelCount++;
                }
                else if (wheel.parent.name.StartsWith("RightWhels"))
                {
                    rightWheelCount++;
                }
                else
                {
                    Assert.Fail("Wheel is not under a tracked side: " + wheel.name);
                }
            }

            Assert.AreEqual(2, leftWheelCount, "Unexpected left wheel count: " + prefabPath);
            Assert.AreEqual(2, rightWheelCount, "Unexpected right wheel count: " + prefabPath);

            CaterpillarSuspensionController sharedSuspension =
                prefab.GetComponent<CaterpillarSuspensionController>();
            Assert.IsNotNull(sharedSuspension, "Missing shared caterpillar suspension controller: " + prefabPath);
            for (int targetIndex = 0; targetIndex < sharedSuspension.targets.Length; targetIndex++)
            {
                CaterpillarSuspensionController.SuspensionTarget target = sharedSuspension.targets[targetIndex];
                Assert.That(
                    target == null || target.transform == null || !target.transform.name.StartsWith("WheelA1_"),
                    "Shared suspension still owns a wheel target at index " + targetIndex + ": " + prefabPath);
            }
        }
    }
}
