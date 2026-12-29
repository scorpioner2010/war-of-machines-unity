using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using RAV.Scripts.AI.WaypointGraph;
using RAV.Scripts.Gameplay.Robots;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public sealed class MapVehiclePassageEditModeTests
{
    [TestCase(3, false)]
    [TestCase(8, true)]
    public void IdenticalInclinesRespectTheSurfaceLayer(int layer, bool blocked)
    {
        var vehicle = new GameObject("Chassis probe");
        var ramp = new GameObject("Incline");
        try
        {
            var origin = new Vector3(1200, 50, 1200);
            vehicle.transform.position = origin + Vector3.up * 3.36f;
            var body = vehicle.AddComponent<CharacterController>();
            body.height = 6.72f;
            body.radius = 3.36f;
            ramp.layer = layer;
            ramp.transform.SetPositionAndRotation(origin + new Vector3(0, 1.25f, 6.25f),
                Quaternion.Euler(-19f, 0f, 0f));
            ramp.AddComponent<BoxCollider>().size = new Vector3(25, .45f, 16);
            Physics.SyncTransforms();
            bool stopped = false;
            for (int i = 0; i < 30; i++)
            {
                var move = new Vector3(.05f, -.1f, .2f);
                bool constrained = VehicleObstacleMotion.Constrain(body, ref move);
                Assert.That(move.x, Is.EqualTo(.05f).Within(.001f));
                Assert.That(move.y, Is.EqualTo(-.1f).Within(.001f));
                if (constrained && move.z < .001f)
                {
                    stopped = true;
                    break;
                }
                // Advance along the flat approach independently of gravity.
                vehicle.transform.position += new Vector3(move.x, 0f, move.z);
                Physics.SyncTransforms();
            }
            Assert.AreEqual(blocked, stopped);
            var reverse = Vector3.back;
            Assert.IsFalse(VehicleObstacleMotion.Constrain(body, ref reverse));
        }
        finally
        {
            Object.DestroyImmediate(vehicle);
            Object.DestroyImmediate(ramp);
        }
    }

    [Test]
    public void RealMapRoutesBothBanksOverTheDeckIncludingTranslatedRooms()
    {
        const string map = "Assets/Game/Scenes/Map.unity";
        var scene = SceneManager.GetSceneByPath(map);
        bool opened = !scene.isLoaded;
        if (opened) scene = EditorSceneManager.OpenScene(map, OpenSceneMode.Additive);
        var owner = new GameObject("Temporary route graph");
        try
        {
            var source = scene.GetRootGameObjects()
                .SelectMany(root => root.GetComponentsInChildren<WaypointPointSpawner>(true)).Single();
            Assert.IsTrue(source.validateSurface);
            Assert.GreaterOrEqual(source.connectionCheckRadius, 4.2f);
            foreach (var link in source.Connections)
            {
                Assert.GreaterOrEqual(source.WaypointPoints[link.fromIndex].y, source.minimumGroundY);
                Assert.GreaterOrEqual(source.WaypointPoints[link.toIndex].y, source.minimumGroundY);
            }

            var graph = owner.AddComponent<WaypointGraphRuntime>();
            var serialized = new SerializedObject(graph);
            serialized.FindProperty("source").objectReferenceValue = source;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            graph.Build();
            var finder = new WaypointAStarPathfinder(graph);
            var path = new List<int>();
            var along = new Vector3(.432f, 0, .902f).normalized;
            var side = Vector3.Cross(Vector3.up, along);
            foreach (var offset in new[] { Vector3.zero, Vector3.right * 500 })
            {
                graph.ApplyWorldOffset(offset);
                var center = new Vector3(-420.3f, -33.12f, 444.8f) + offset;
                foreach (int lane in new[] { -23, 0, 22 })
                {
                    var approach = center + side * lane;
                    int a = graph.FindNearestNode(approach - along * 41);
                    int b = graph.FindNearestNode(approach + along * 41);
                    Assert.IsTrue(finder.FindPath(a, b, path));
                    Assert.IsTrue(path.Exists(i =>
                    {
                        var delta = graph.GetNodePosition(i) - center;
                        return Mathf.Abs(Vector3.Dot(delta, along)) < 7f
                            && Mathf.Abs(Vector3.Dot(delta, side)) < 11f && Mathf.Abs(delta.y) < 1f;
                    }), $"No bridge crossing from lane {lane} at {offset}");
                }
            }
        }
        finally
        {
            Object.DestroyImmediate(owner);
            if (opened) EditorSceneManager.CloseScene(scene, true);
        }
    }
}
