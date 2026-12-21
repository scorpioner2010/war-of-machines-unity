using NUnit.Framework;
using RAV.Scripts.Gameplay.Robots;
using UnityEditor;
using UnityEngine;

public sealed class TrackedCabinePointPositionEditModeTests
{
    private static readonly string[] TrackedPrefabPaths =
    {
        "Assets/Game/Content/Robots/IronAlliance/IA_L1_Starter/TZ-18.prefab",
        "Assets/Game/Content/Robots/IronAlliance/IA_L2_Colossus/YUG Titan.prefab",
        "Assets/Game/Content/Robots/IronAlliance/IA_L2_Guardian/TZ-42.prefab",
        "Assets/Game/Content/Robots/IronAlliance/IA_L2_Scout/TZ-23 101F.prefab"
    };

    [Test]
    public void TrackedBodiesFollowCabinePointsAndKeepSpringOwners()
    {
        foreach (string prefabPath in TrackedPrefabPaths)
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
            Assert.IsNotNull(prefab, "Missing tracked prefab: " + prefabPath);

            Transform body = prefab.transform.Find("Body");
            Transform root = prefab.transform.Find("ChassisT2/ParentRoot/Root");
            Transform cabinePoint = root != null ? root.Find("CabinePoint") : null;
            Assert.IsNotNull(body, "Missing Body: " + prefabPath);
            Assert.IsNotNull(root, "Missing ChassisT2/ParentRoot/Root: " + prefabPath);
            Assert.IsNotNull(cabinePoint, "Missing Root/CabinePoint: " + prefabPath);

            PositionSync positionSync = body.GetComponent<PositionSync>();
            VehicleBodyVerticalSpringController spring =
                body.GetComponent<VehicleBodyVerticalSpringController>();
            Assert.IsNotNull(positionSync, "Missing Body PositionSync: " + prefabPath);
            Assert.IsNotNull(spring, "Missing Body vertical spring: " + prefabPath);
            Assert.That(positionSync.target, Is.SameAs(cabinePoint), prefabPath);
            Assert.That(spring.chassis, Is.SameAs(cabinePoint.parent), prefabPath);
        }
    }
}
