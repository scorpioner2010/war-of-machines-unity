using System.Reflection;
using NUnit.Framework;
using RAV.Scripts.Gameplay.Robots;
using RAV.Scripts.Gameplay.Robots.t1;
using UnityEditor;
using UnityEngine;

public sealed class VehicleStanceEditModeTests
{
    private const string Scout = "NovaSyndicate/NV_L2_Scout/N-17";
    private const string Guardian = "IronAlliance/IA_L2_Guardian/TZ-42";
    private const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;

    private static VehicleRoot Spawn(string path)
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Content/Robots/" + path + ".prefab");
        return Object.Instantiate(prefab).GetComponent<VehicleRoot>();
    }

    [TestCase(Scout, 0f)]
    [TestCase(Scout, -90f)]
    [TestCase(Guardian, 0f)]
    [TestCase(Guardian, 90f)]
    public void QuarterTiltPreservesWorldAimAndPrediction(string prefab, float yaw)
    {
        var root = Spawn(prefab);
        try
        {
            var turret = root.robotHullRotation;
            var weapon = root.weaponAimAtCamera;
            turret.SetVehicleRoot(root);
            weapon.SetVehicleRoot(root);
            var hull = root.groundAlignmentController.targets[0].transform;
            hull.rotation = Quaternion.identity;
            turret.Init();
            weapon.Init(null);
            weapon.SetTargetPitch(-3f);
            var yawField = turret.GetType().GetField("_localYaw", Hidden);
            var pose = turret.GetType().GetMethod("ApplyPose", Hidden);
            yawField.SetValue(turret, yaw);
            pose.Invoke(turret, null);
            Vector3 level = weapon.GetLogicalAimForwardWorld();
            hull.rotation = Quaternion.AngleAxis(20f, new Vector3(.8f, 0f, .6f));
            pose.Invoke(turret, null);
            Assert.That(Vector3.Angle(Vector3.up, turret.transform.up), Is.EqualTo(5f).Within(.01f));
            Assert.That(Vector3.Angle(level, weapon.GetLogicalAimForwardWorld()), Is.LessThan(.04f));
            Vector3 target = weapon.gun.position + level * 150f;
            var solved = VehicleAimInputSolver.SolveForAimPoint(root, target, level, yaw, 0f);
            Assert.IsTrue(solved.HasState);
            Assert.That(solved.PitchDeg, Is.EqualTo(-3f + weapon.pitchOffset).Within(.06f));
        }
        finally { Object.DestroyImmediate(root.gameObject); }
    }

    [Test]
    public void PlantedSoleDoesNotMoveWithThePelvisAndReleasesOnLift()
    {
        var root = Spawn(Scout);
        try
        {
            var gait = root.walkerAnimationController;
            gait.GetType().GetMethod("Start", Hidden).Invoke(gait, null);
            var foot = gait.leftFoot;
            var solve = gait.GetType().GetMethod("SetFootTarget", Hidden);
            void Step(float blend) => solve.Invoke(gait, new object[] { foot, Vector3.zero, blend });
            Step(1f);
            var start = foot.transform.position;
            var advance = new Vector3(.3f, 0f, .44f);
            foot.parent.position += advance;
            Step(1f);
            Assert.That((foot.transform.position - start).magnitude, Is.LessThan(.001f));
            Step(0f);
            Assert.That((foot.transform.position - start - advance).magnitude, Is.LessThan(.001f));
        }
        finally { Object.DestroyImmediate(root.gameObject); }
    }
}
