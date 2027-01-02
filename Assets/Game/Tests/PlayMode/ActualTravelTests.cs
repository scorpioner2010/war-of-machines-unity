#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;
using NUnit.Framework;
using System.Reflection;
using System.IO;
using System.Linq;
using System;
namespace RAV.Tests.PlayMode
{
    public class ActualTravelTests
    {
        private const BindingFlags Flags = BindingFlags.NonPublic | BindingFlags.Instance;
        [TestCase(30)]
        [TestCase(60)]
        [TestCase(120)]
        [TestCase(144)]
        public void RenderFramesPreserveDistanceBetweenThirtyHzUpdates(int fps)
        {
            var type = Type.GetType("RAV.Scripts.Gameplay.Robots.t2.TrackedVehicleAnimator, Assembly-CSharp");
            var obj = new GameObject("Track interpolation");
            obj.SetActive(false);
            try
            {
                var animator = obj.AddComponent(type);
                var take = type.GetMethod("TakeTravel", Flags);
                float dt = 1f / fps;
                // Two seconds of opposite wheel motion, then stand still and settle.
                float left = 0, right = 0, largestChange = 0;
                for (int frame = 0; frame < 3 * fps; frame++)
                {
                    int packets = frame >= fps * 2 ? 0 : (frame + 1) * 30 / fps - frame * 30 / fps;
                    float distance = packets * .20f;
                    float step = (float)take.Invoke(animator, new object[] { 0, distance, dt });
                    left += step;
                    right += (float)take.Invoke(animator, new object[] { 1, -.5f * distance, dt });
                    if (frame >= fps && frame < 2 * fps)
                        largestChange = Mathf.Max(largestChange, Mathf.Abs(step / (6 * dt) - 1));
                }
                Debug.Log($"Track interpolation {fps} fps, peak speed error {largestChange:P2}, distance {left:F5}");
                Assert.Less(largestChange, .16f);
                Assert.That(left, Is.EqualTo(12).Within(.0002f));
                Assert.That(right, Is.EqualTo(-6).Within(.0002f));
            }
            finally { UnityEngine.Object.DestroyImmediate(obj); }
        }

        [Test]
        public void BeltsAndWheelsFollowMeasuredTravelOnAllTracks()
        {
            var group = new GameObject("Motion audit");
            group.SetActive(false);
            int count = 0;
            try
            {
                foreach (var path in Directory.GetFiles("Assets/Game/Content/Robots/IronAlliance", "*.prefab", SearchOption.AllDirectories))
                {
                    var v = UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(path.Replace((char)92,'/')), group.transform);
                    var a = v.GetComponentsInChildren<MonoBehaviour>(true).First(x => x && x.GetType().Name == "TrackedVehicleAnimator");
                    var type = a.GetType();
                    var pitch = (Vector2)type.GetField("linkPitch",Flags).GetValue(a);
                    var renderers = (Renderer[])type.GetField("trackRenderers").GetValue(a);
                    var advance = type.GetMethod("Advance",Flags);
                    var tick = type.GetMethod("LateUpdate", Flags);
                    tick.Invoke(a, null);
                    foreach (var frame in renderers.Cast<SkinnedMeshRenderer>().Select(t => t.rootBone.parent).Distinct())
                        frame.localRotation *= Quaternion.Euler(13f, 0f, 24f);
                    for (int side = 0; side < 2; ++side)
                    {
                        var wheels = (Array)type.GetField(side == 0 ? "leftWheels" : "rightWheels").GetValue(a);
                        var hubs = wheels.Cast<object>().Select(w => (Transform)w.GetType().GetField("transform").GetValue(w)).ToArray();
                        var radii = wheels.Cast<object>().Select(w => (float)w.GetType().GetField("radius").GetValue(w)).ToArray();
                        var axes = hubs.Select(t => t.forward).ToArray();
                        var initial = hubs.Select(t => t.rotation).ToArray();
                        var skin = (SkinnedMeshRenderer)renderers[side];
                        var shoes = skin.bones;
                        float spacing = pitch[side];
                        Assert.That(spacing, Is.GreaterThan(.1f));
                        Assert.AreEqual(skin.sharedMesh.bindposes.Length, shoes.Length);
                        Assert.AreEqual(shoes.Length, shoes.Distinct().Count());
                        Assert.Greater(shoes.Length, 10);
                        Assert.Greater(hubs.Length, 2);

                        void Move(float distance) => advance.Invoke(a, new object[] { side, distance, wheels });
                        Move(0);
                        var lower = shoes.OrderBy(t => t.localPosition.y + .25f * Mathf.Abs(t.localPosition.z)).First();
                        var origin = lower.position;
                        float step = spacing * .37f;
                        Move(step);
                        Assert.That(Vector3.Dot(lower.position - origin, skin.rootBone.forward),
                            Is.EqualTo(-step).Within(.002f), path);
                        for (int i = 0; i < hubs.Length; i++)
                        {
                            var rotation = hubs[i].rotation * Quaternion.Inverse(initial[i]);
                            rotation.ToAngleAxis(out float angle, out Vector3 axis);
                            Assert.That(Vector3.Dot(axis, skin.rootBone.right), Is.GreaterThan(.999f), path);
                            Assert.That(angle * Mathf.Deg2Rad * radii[i], Is.EqualTo(step).Within(.002f), path);
                            Assert.Less((axes[i] - hubs[i].forward).magnitude, .00001f, path);
                        }
                        Move(-step);
                        for (int i = 0; i < hubs.Length; i++)
                            Assert.Less(Quaternion.Angle(initial[i], hubs[i].rotation), .1f, path);
                        Assert.Less(Vector3.Distance(origin, lower.position), .0002f, path);

                        // Exercise every pitch boundary, both arcs and the final wrap on a tilted frame.
                        var previous = shoes.Select(t => t.position).ToArray();
                        float worst = 0, tightest = float.PositiveInfinity;
                        for (int k = 0; k < shoes.Length * 8; k++)
                        {
                            Move(spacing / 8);
                            for (int i = 0; i < shoes.Length; i++)
                            {
                                var p = shoes[i].position;
                                float ratio = Vector3.Distance(p, previous[i]) * 8f / spacing;
                                worst = Mathf.Max(worst, ratio);
                                tightest = Mathf.Min(tightest, ratio);
                                previous[i] = p;
                            }
                        }
                        Debug.Log($"Rolling {v.name} {side} links {shoes.Length} step ratio {tightest:F4}..{worst:F4}");
                        Assert.Less(worst, 1.03f, path);
                        Assert.Greater(tightest, .88f, path);
                        Assert.Less(Vector3.Distance(origin, lower.position), .0002f, path);
                        for (int i = 0; i < hubs.Length; i++)
                            Assert.Less((axes[i] - hubs[i].forward).magnitude, .0001f, path);
                        count++;
                    }
                    var link = ((SkinnedMeshRenderer)renderers[0]).bones[0];
                    var start = link.localPosition;
                    v.transform.position += Vector3.forward * 50;
                    tick.Invoke(a, null);
                    Assert.Less(Vector3.Distance(start, link.localPosition), .00001f, path);
                    type.GetMethod("OnDisable", Flags).Invoke(a, null);
                    v.transform.position -= Vector3.forward;
                    tick.Invoke(a, null);
                    Assert.Less(Vector3.Distance(start, link.localPosition), .00001f, path);
                }
                Assert.AreEqual(8, count);
            }
            finally { UnityEngine.Object.DestroyImmediate(group); }
        }
    }
}
#endif
