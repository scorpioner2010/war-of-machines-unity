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
    public void OneLegSupportsTheFullSwingAcrossWalkAndPivot(string prefab)
    {
        var root = Spawn(prefab);
        try
        {
            var gait = root.walkerAnimationController;
            var settings = RAV.Scripts.Server.RobotMovementGlobalSettings.Default;
            var type = gait.GetType();
            var sample = type.GetMethod("ComputeWalkOffset", Hidden);
            Vector3 Offset(float phase) => (Vector3)sample.Invoke(gait, new object[] { phase, settings });
            foreach (float walk in new[] { 1f, .5f, 0f })
            {
                type.GetField("_currentWalkWeight", Hidden).SetValue(gait, walk);
                type.GetField("_currentTurnWeight", Hidden).SetValue(gait, 1f - walk);
                float height = Mathf.Lerp(gait.turnLiftHeight, gait.stepHeight * settings.leggedStepHeightMultiplier, walk);
                Assert.That(height, Is.GreaterThan(0f));
                Assert.That(Offset(.75f).y, Is.EqualTo(height).Within(.001f));
                for (int i = 0; i < 100; i++)
                {
                    float phase = i / 100f;
                    Vector3 a = Offset(phase);
                    Vector3 b = Offset((phase + .5f) % 1f);
                    Assert.That(Mathf.Min(a.y, b.y), Is.EqualTo(0f).Within(.001f));
                    Assert.That(Mathf.Max(a.y, b.y), Is.InRange(0f, height + .001f));
                }
            }
        }
        finally { Object.DestroyImmediate(root.gameObject); }
    }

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

    [TestCase(30)]
    [TestCase(60)]
    [TestCase(120)]
    public void KneeAndSwingRemainBoundedAndPlantedSoleKeepsItsContact(int fps)
    {
        var root = Spawn(Scout);
        try
        {
            var gait = root.walkerAnimationController;
            gait.GetType().GetMethod("Start", Hidden).Invoke(gait, null);
            var foot = gait.leftFoot;
            var finish = gait.GetType().GetMethod("FinishStep", Hidden);
            float dt = 1f / fps;
            Vector3 contact = foot.transform.position;
            foot.planted = true;
            void Frame(Vector3 goal)
            {
                foot.transform.position = goal;
                finish.Invoke(gait, new object[] { foot, dt });
            }
            Frame(contact);
            for (int i = 0; i < fps / 5; i++)
            {
                foot.parent.position += Vector3.forward * (4f * dt);
                Frame(contact);
                Assert.AreEqual(contact.z, foot.transform.position.z, .001f);
            }
            foot.planted = false;
            for (int i = 0; i < fps; i++)
            {
                float beforeBend = foot.bend, beforeSwing = foot.swing;
                var target = contact + (i < fps / 2 ? Vector3.up * 1.5f + Vector3.forward * 2f : Vector3.down * 5f);
                Frame(target);
                Assert.LessOrEqual(Mathf.Abs(foot.bend - beforeBend), gait.maxKneeSpeed * dt + .001f);
                Assert.LessOrEqual(Mathf.Abs(foot.swing - beforeSwing), gait.maxSwingSpeed * dt + .001f);
            }
            // The deep bend can exceed 115 degrees, so it cannot safely reach
            // full extension within half a second at 230 degrees per second.
            for (int i = 0; i < fps / 2; i++)
                Frame(contact + Vector3.down * 5f);
            Assert.That(foot.bend, Is.InRange(3.99f, 4.1f));
            gait.GetType().GetMethod("OnDisable", Hidden).Invoke(gait, null);
            Assert.IsFalse(foot.hasPose);
            Assert.IsFalse(foot.planted);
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
