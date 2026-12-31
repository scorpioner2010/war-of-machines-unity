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

    [TestCase(Scout)]
    [TestCase("NovaSyndicate/NV_L1_Starter/N-16 Whitecap")]
    [TestCase("NovaSyndicate/NV_L2_Guardian/ARGUS-7B")]
    [TestCase("NovaSyndicate/NV_L2_Colossus/Cormorant 8C")]
    public void SupportCancelsTravelErrorAndReleasesBeforePeakLift(string prefab)
    {
        var root = Spawn(prefab);
        try
        {
            var gait = root.walkerAnimationController;
            var type = gait.GetType();
            type.GetField("_currentWalkWeight", Hidden).SetValue(gait, 1f);
            var stabilize = type.GetMethod("StabilizeSupport", Hidden);
            foreach (var foot in new[] { gait.leftFoot, gait.rightFoot })
            {
                foot.parent = foot.transform.parent;
                var forward = Vector3.ProjectOnPlane(foot.parent.forward, Vector3.up).normalized;
                float stride = foot.parent.TransformVector(Vector3.forward * gait.stepDistance).magnitude;
                Vector3 Sample(Vector3 pos, float phase) =>
                    (Vector3)stabilize.Invoke(gait, new object[] { foot, pos, phase });
                foreach (bool advancing in new[] { true, false })
                {
                    type.GetField("_forwardStep", Hidden).SetValue(gait, advancing);
                    var start = foot.transform.position;
                    var drift = forward * (stride * (advancing ? .1f : -.1f));
                    Sample(start, advancing ? .01f : .49f);
                    var supported = Sample(start + drift + Vector3.up, .25f);
                    Assert.Less(Vector3.Distance(start + Vector3.up, supported), .001f);
                    var raised = start + drift + Vector3.up * 2;
                    Assert.Less(Vector3.Distance(raised, Sample(raised, .75f)), .001f);
                }
            }
        }
        finally { Object.DestroyImmediate(root.gameObject); }
    }

    [TestCase(Scout)]
    [TestCase("NovaSyndicate/NV_L1_Starter/N-16 Whitecap")]
    [TestCase("NovaSyndicate/NV_L2_Guardian/ARGUS-7B")]
    [TestCase("NovaSyndicate/NV_L2_Colossus/Cormorant 8C")]
    public void WalkAndReverseUseTheAuthoredStepAndOppositeSupport(string prefab)
    {
        var root = Spawn(prefab);
        try
        {
            var gait = root.walkerAnimationController;
            var settings = RAV.Scripts.Server.RobotMovementGlobalSettings.Default;
            var type = gait.GetType();
            var sample = type.GetMethod("ComputeWalkOffset", Hidden);
            Vector3 Offset(float phase) => (Vector3)sample.Invoke(gait, new object[] { phase, settings });
            float height = gait.stepHeight * settings.leggedStepHeightMultiplier;
            float distance = gait.stepDistance * settings.leggedStepDistanceMultiplier;
            Assert.That(height, Is.GreaterThan(0f));
            Assert.That(Offset(.75f).y, Is.EqualTo(height).Within(.001f));
            Assert.That(Offset(0f).z, Is.EqualTo(distance * .5f).Within(.001f));
            Assert.That(Offset(.5f).z, Is.EqualTo(-distance * .5f).Within(.001f));
            for (int i = -100; i <= 100; i++)
            {
                float phase = Mathf.Repeat(i / 100f, 1f);
                Vector3 a = Offset(phase);
                Vector3 b = Offset((phase + .5f) % 1f);
                Assert.That(Mathf.Min(a.y, b.y), Is.EqualTo(0f).Within(.001f));
                Assert.That(Mathf.Max(a.y, b.y), Is.InRange(0f, height + .001f));
                Assert.That(a.z + b.z, Is.EqualTo(0f).Within(.001f));
            }
        }
        finally { Object.DestroyImmediate(root.gameObject); }
    }

    [TestCase("NovaSyndicate/NV_L1_Starter/N-16 Whitecap", 0f)]
    [TestCase("NovaSyndicate/NV_L2_Guardian/ARGUS-7B", 45f)]
    [TestCase("NovaSyndicate/NV_L2_Colossus/Cormorant 8C", -45f)]
    [TestCase(Scout, 0f)]
    [TestCase(Scout, -90f)]
    [TestCase(Guardian, 0f)]
    [TestCase(Guardian, 90f)]
    public void HalfTiltPreservesWorldAimAndPrediction(string prefab, float yaw)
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
            Assert.That(Vector3.Angle(Vector3.up, turret.transform.up), Is.EqualTo(10f).Within(.01f));
            Assert.That(Vector3.Angle(level, weapon.GetLogicalAimForwardWorld()), Is.LessThan(.04f));
            Assert.IsTrue(weapon.gun.IsChildOf(turret.transform));
            var pitch = Quaternion.AngleAxis(-3f, WeaponAimController.AxisToVector(weapon.localPitchAxis));
            var local = weapon.InitialLocalRotation * pitch;
            var stabilized = Quaternion.Euler(0f, yaw, 0f) * local;
            weapon.GetType().GetMethod("ApplyGunPose", Hidden).Invoke(weapon, new object[] { local });
            var bore = weapon.gun.rotation * WeaponAimController.AxisToVector(weapon.localForwardAxis);
            Assert.That(Vector3.Distance(level, bore), Is.LessThan(.0001f));
            Assert.Greater(Quaternion.Angle(stabilized, weapon.gun.rotation), 1f, "Lost turret roll");
            Vector3 target = weapon.gun.position + level * 150f;
            var solved = VehicleAimInputSolver.SolveForAimPoint(root, target, level, yaw, 0f);
            Assert.IsTrue(solved.HasState);
            Assert.That(solved.PitchDeg, Is.EqualTo(-3f + weapon.pitchOffset).Within(.06f));
        }
        finally { Object.DestroyImmediate(root.gameObject); }
    }

    [TestCase(Scout)]
    [TestCase("NovaSyndicate/NV_L1_Starter/N-16 Whitecap")]
    [TestCase("NovaSyndicate/NV_L2_Guardian/ARGUS-7B")]
    [TestCase("NovaSyndicate/NV_L2_Colossus/Cormorant 8C")]
    public void PivotAlternatesFeetAndDoesNotPinTargetsInWorldSpace(string prefab)
    {
        var root = Spawn(prefab);
        try
        {
            var gait = root.walkerAnimationController;
            var type = gait.GetType();
            var settings = RAV.Scripts.Server.RobotMovementGlobalSettings.Default;
            type.GetMethod("Start", Hidden).Invoke(gait, null);
            var apply = type.GetMethod("ApplyFootAnimation", Hidden);
            type.GetField("_currentTurnWeight", Hidden).SetValue(gait, 1f);
            type.GetField("_turnTimer", Hidden).SetValue(gait, .5f * gait.turnStepDuration * settings.leggedTurnStepDurationMultiplier);
            var left = gait.leftFoot;
            var right = gait.rightFoot;
            var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            try
            {
                floor.layer = 3;
                floor.transform.position = (left.transform.position + right.transform.position) * .5f - Vector3.up * .5f;
                floor.transform.localScale = new Vector3(50, 1, 50);
                Physics.SyncTransforms();
                foreach (bool leftTurn in new[] { true, false })
                {
                    type.GetField("_isLeftTurningStep", Hidden).SetValue(gait, leftTurn);
                    apply.Invoke(gait, new object[] { settings });
                    var swing = leftTurn ? left : right;
                    var support = leftTurn ? right : left;
                    Assert.That(swing.transform.position.y, Is.GreaterThan(support.transform.position.y));
                    var start = support.transform.position;
                    root.transform.position += Vector3.forward;
                    apply.Invoke(gait, new object[] { settings });
                    Assert.That(support.transform.position.z - start.z, Is.EqualTo(1f).Within(.001f));
                }
            }
            finally { Object.DestroyImmediate(floor); }
        }
        finally { Object.DestroyImmediate(root.gameObject); }
    }
}
