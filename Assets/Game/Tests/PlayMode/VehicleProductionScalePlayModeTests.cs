#if UNITY_EDITOR
using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace RAV.Tests.PlayMode
{
    public sealed class VehicleProductionScalePlayModeTests
    {
        private const string Registry = "Assets/Game/Content/Configuration/Robots/RobotRegistry.asset";
        private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;

        private static Component[] Vehicles()
        {
            var registry = new SerializedObject(AssetDatabase.LoadMainAssetAtPath(Registry));
            var items = registry.FindProperty("items");
            return Enumerable.Range(0, items.arraySize).Select(i => items.GetArrayElementAtIndex(i))
                .Where(item => !item.FindPropertyRelative("isDevelopmentOnly").boolValue)
                .Select(item => (Component)item.FindPropertyRelative("prefab").objectReferenceValue).ToArray();
        }

        [Test]
        public void EveryRegisteredVisualMeshHasGeometryEvenWhenInactive()
        {
            foreach (var vehicle in Vehicles())
            {
                // Start at the renderer so a missing filter or empty mesh cannot skip this check.
                var visuals = vehicle.GetComponentsInChildren<MeshRenderer>(true)
                    .Where(renderer => renderer.name == "VisualMesh").ToArray();
                Assert.IsNotEmpty(visuals, vehicle.name);
                foreach (var renderer in visuals)
                {
                    var location = vehicle.name + "/" + renderer.transform.parent.name + "/" + renderer.name;
                    var filter = renderer.GetComponent<MeshFilter>();
                    Assert.IsNotNull(filter, location);
                    Assert.IsNotNull(filter.sharedMesh, location);
                    Assert.Greater(filter.sharedMesh.vertexCount, 0, location);
                }
            }
        }

        [Test]
        public void ScopedGunMasksOnlyRegisteredGunMeshesOnEveryProductionRobot()
        {
            var holder = new GameObject("Scope fixture");
            holder.SetActive(false);
            try
            {
                var vehicles = Vehicles();
                Assert.IsNotEmpty(vehicles);
                foreach (var prefab in vehicles)
                {
                    var root = Object.Instantiate(prefab, holder.transform);
                    Component Part(string name) => (Component)root.GetType().GetField(name).GetValue(root);
                    var visibility = Part("clientVisibility");
                    visibility.GetType().GetField("vehicleRoot").SetValue(visibility, root);
                    var aim = Part("weaponAimAtCamera");
                    var gun = (Transform)aim.GetType().GetField("gun").GetValue(aim);
                    var meshes = root.GetComponentsInChildren<Renderer>(true);
                    var modes = meshes.Select(m => m.shadowCastingMode).ToArray();
                    var mask = visibility.GetType().GetMethod("SetScopedGunHidden", Private);
                    mask.Invoke(visibility, new object[]{true});
                    int hidden = 0;
                    for (int i = 0; i < meshes.Length; i++)
                    {
                        var mesh = meshes[i];
                        if (mesh.enabled && mesh.transform.IsChildOf(gun) && mesh is MeshRenderer)
                        {
                            Assert.AreEqual(UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly, mesh.shadowCastingMode, prefab.name);
                            hidden++;
                        }
                        else
                        {
                            Assert.AreEqual(modes[i], mesh.shadowCastingMode, prefab.name);
                        }
                    }
                    Assert.Positive(hidden, prefab.name);
                    mask.Invoke(visibility, new object[]{false});
                    CollectionAssert.AreEqual(modes, meshes.Select(m => m.shadowCastingMode).ToArray(), prefab.name);
                }
            }
            finally
            {
                Object.DestroyImmediate(holder);
            }
        }

        [Test]
        public void HangarKeepsOriginalFramingAndVehicleWorldScale()
        {
            var scene = UnityEditor.SceneManagement.EditorSceneManager.OpenPreviewScene("Assets/Game/Scenes/Client.unity");
            try
            {
                var nodes = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<Transform>(true)).ToArray();
                var platform = nodes.Single(t => t.name == "RobotPlatform");
                var spawn = platform.Find("SpawnPoint");
                var target = platform.Find("CameraTarget");
                Assert.That(platform.localScale, Is.EqualTo(Vector3.one * 2));
                Assert.That(spawn.localPosition.x, Is.Zero);
                Assert.That(spawn.localPosition.z, Is.Zero);
                Assert.That(Vector3.ProjectOnPlane(spawn.position - target.position, Vector3.up).magnitude, Is.LessThan(0.001f));
                var orbit = new SerializedObject(nodes.Single(t => t.name == "Main Camera").GetComponent("CameraOrbit"));
                Assert.That(orbit.FindProperty("target").objectReferenceValue, Is.EqualTo(target));
                Assert.That(orbit.FindProperty("distance").floatValue, Is.EqualTo(22));
                Assert.That(orbit.FindProperty("heightOffset").floatValue, Is.EqualTo(2.4f));
                platform.gameObject.SetActive(false);
                foreach (var prefab in Vehicles())
                {
                    var preview = Object.Instantiate(prefab, spawn, true);
                    preview.transform.SetPositionAndRotation(spawn.position, spawn.rotation);
                    Assert.That(preview.transform.lossyScale.x, Is.EqualTo(6).Within(0.001f), prefab.name);
                }
            }
            finally { UnityEditor.SceneManagement.EditorSceneManager.ClosePreviewScene(scene); }
        }

        [UnityTest]
        public IEnumerator FlightSpeedAndDetachedGravityMatchProductionScale()
        {
            var stats = Type.GetType("RAV.Scripts.Gameplay.Robots.VehicleRuntimeStats, Assembly-CSharp", true);
            Assert.That(stats.GetMethod("FlightSpeed").Invoke(null, new object[] { 70f }), Is.EqualTo(157.5f));
            var gravity = Type.GetType("RAV.Scripts.Gameplay.Robots.DetachedPartGravity, Assembly-CSharp", true);
            var part = new GameObject("Detached").AddComponent<Rigidbody>();
            var other = new GameObject("Control").AddComponent<Rigidbody>();
            try
            {
                part.isKinematic = true;
                gravity.GetMethod("Release").Invoke(null, new object[] { part });
                for (int i = 0; i < 5; i++) yield return new WaitForFixedUpdate();
                Assert.That(other.linearVelocity.y, Is.LessThan(0));
                Assert.That(part.linearVelocity.y, Is.EqualTo(other.linearVelocity.y * 2).Within(0.01f));
            }
            finally
            {
                Object.DestroyImmediate(part.gameObject);
                Object.DestroyImmediate(other.gameObject);
            }
        }

        private static CharacterController Controller(Component vehicle)
        {
            var mover = (Component)vehicle.GetType().GetField("objectMover").GetValue(vehicle);
            return (CharacterController)mover.GetType().GetField("controller").GetValue(mover);
        }

        [Test]
        public void ProductionVehiclesDoubleGeometryAndWorldRatesWithoutScalingNameCanvas()
        {
            var vehicles = Vehicles();
            Assert.That(vehicles, Is.Not.Empty);
            var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            floor.transform.position = new Vector3(0, -0.5f, 0);
            floor.transform.localScale = new Vector3(100, 1, 100);
            try
            {
                foreach (var prefab in vehicles)
                {
                    Assert.IsNotNull(prefab);
                    Assert.That(prefab.transform.localScale, Is.EqualTo(Vector3.one * 6), prefab.name);
                    var old = Measure(prefab, 3);
                    var current = Measure(prefab, 6);
                    Debug.Log($"Scale check {prefab.name}: mesh height {old.height:F3} -> {current.height:F3}, " +
                        $"controller {old.controller:F3} -> {current.controller:F3}, speed {old.speed} -> {current.speed}, " +
                        $"camera {old.zoom} -> {current.zoom}, HUD {old.hud} -> {current.hud}");
                    Assert.That(current.height, Is.EqualTo(old.height * 2).Within(0.002f), prefab.name);
                    Assert.That(current.controller, Is.EqualTo(old.controller * 2).Within(0.002f), prefab.name);
                    Assert.That(current.speed, Is.EqualTo(old.speed * 2).Within(0.001f), prefab.name);
                    Assert.That(current.accel, Is.EqualTo(old.accel * 2).Within(0.001f), prefab.name);
                    Assert.That(current.zoom, Is.EqualTo(old.zoom * 2).Within(0.001f), prefab.name);
                    Assert.That(current.hud, Is.EqualTo(old.hud).Within(0.00001f), prefab.name);
                }
            }
            finally { Object.DestroyImmediate(floor); }
        }

        private static (float height, float controller, float speed, float accel, float zoom, float hud)
            Measure(Component prefab, int scale)
        {
            var holder = new GameObject("Scale fixture");
            holder.SetActive(false);
            try
            {
                var vehicle = Object.Instantiate(prefab, holder.transform);
                vehicle.transform.SetLocalPositionAndRotation(Vector3.up * 15, Quaternion.identity);
                vehicle.transform.localScale = Vector3.one * scale;
                foreach (var behaviour in vehicle.GetComponentsInChildren<MonoBehaviour>(true))
                    if (behaviour) behaviour.enabled = false;
                var controller = Controller(vehicle);
                foreach (var collider in vehicle.GetComponentsInChildren<Collider>(true))
                    collider.enabled = collider == controller;
                holder.SetActive(true);
                Physics.SyncTransforms();

                Component Part(string field) => (Component)vehicle.GetType().GetField(field).GetValue(vehicle);
                var movement = Part("objectMover");
                var camera = Part("cameraController");
                var hud = Part("vehicleHUD");
                foreach (var part in new[] { movement, camera, hud })
                    part.GetType().GetField("vehicleRoot").SetValue(part, vehicle);
                var settings = Activator.CreateInstance(movement.GetType().GetMethod("GetMaxSpeed", Private)
                    .GetParameters()[0].ParameterType);
                float Rate(string method) => (float)movement.GetType().GetMethod(method, Private)
                    .Invoke(movement, new[] { settings });
                float zoom = (float)camera.GetType().GetMethod("GetDistanceForZoomStep", Private)
                    .Invoke(camera, new object[] { 0 });
                hud.GetType().GetMethod("CaptureBaseLocalScale", Private).Invoke(hud, null);
                hud.GetType().GetMethod("ResetDistanceScale", Private).Invoke(hud, null);

                var meshes = vehicle.GetComponentsInChildren<MeshRenderer>().Where(r => r.enabled).ToArray();
                Assert.IsNotEmpty(meshes, prefab.name);
                Bounds bounds = meshes[0].bounds;
                foreach (var mesh in meshes) bounds.Encapsulate(mesh.bounds);
                float capsule = controller.bounds.size.y;
                Assert.Greater(capsule, 0, prefab.name);
                controller.Move(Vector3.down * 25);
                Assert.IsTrue(controller.isGrounded, prefab.name);
                float start = controller.transform.position.z;
                controller.Move(Vector3.forward * scale + Vector3.down * 0.2f);
                Assert.That(controller.transform.position.z - start, Is.EqualTo(scale).Within(0.02f), prefab.name);
                return (bounds.size.y, capsule, Rate("GetMaxSpeed"), Rate("GetAcceleration"), zoom,
                    hud.transform.lossyScale.x);
            }
            finally { Object.DestroyImmediate(holder); }
        }

        [UnityTest]
        public IEnumerator MapSpawnSpacingAccommodatesControllerDiameters()
        {
            yield return SceneManager.LoadSceneAsync("Map", LoadSceneMode.Additive);
            var map = SceneManager.GetSceneByName("Map");
            var points = map.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<Transform>(true))
                .Where(t => t.name.StartsWith("PlayerSpawn (", StringComparison.Ordinal)).ToArray();
            float gap = float.MaxValue;
            foreach (var a in points)
                foreach (var b in points)
                    if (a != b) gap = Mathf.Min(gap, Vector3.ProjectOnPlane(a.position - b.position, Vector3.up).magnitude);
            float diameter = Vehicles().Max(v =>
            {
                var c = Controller(v);
                Vector3 offset = c.transform.TransformPoint(c.center) - v.transform.position;
                return 2 * (c.radius * c.transform.lossyScale.x + new Vector2(offset.x, offset.z).magnitude);
            });
            yield return SceneManager.UnloadSceneAsync(map);
            Debug.Log($"Map spawn points={points.Length}, closest spacing={gap:F2}, controller envelope={diameter:F2}");
            Assert.Greater(points.Length, 1);
            Assert.Greater(gap, diameter);
        }
    }
}
#endif
