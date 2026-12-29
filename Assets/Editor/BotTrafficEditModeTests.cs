using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using System.Reflection;
using NUnit.Framework;
using RAV.Scripts.AI.WaypointGraph;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public class BotTrafficEditModeTests
{
    private static MethodInfo Method(string type, string method) =>
        typeof(BotNavigator).Assembly.GetType("RAV.Scripts.AI.WaypointGraph." + type, true)
            .GetMethod(method, BindingFlags.Static | BindingFlags.NonPublic);

    [TestCase(0, 15, 0, -10, true)]
    [TestCase(9, 9, -8, -8, true)]
    [TestCase(0, 7, 0, 5, false)]
    [TestCase(10, 7, 0, -10, false)]
    [TestCase(0, 40, 0, -10, false)]
    public void PredictsTrafficWithinBrakingWindow(float x, float z, float vx, float vz, bool conflict)
    {
        object[] args = { new Vector3(x, 0, z), new Vector3(vx, 0, vz), 8f, 0f };
        Assert.AreEqual(conflict, Method("BotTrafficPlanner", "Conflict").Invoke(null, args));
    }

    [TestCase(0, 9, true)]
    [TestCase(3, 242, true)]
    [TestCase(0, -9, false)]
    [TestCase(0, 260, false)]
    [TestCase(6, 9, false)]
    public void FriendlyChassisNearEitherEndOfLongShot(float x, float z, bool blocked)
    {
        object[] args = { Vector3.zero, Vector3.forward * 250, new Vector3(x, 0, z), 16f };
        Assert.AreEqual(blocked, Method("BotCombatTacticSelector", "IsPointNearSegment").Invoke(null, args));
    }

    private static void CheckHangarRoute(WaypointPointSpawner source)
    {
        var owner = new GameObject("Hangar route test");
        try
        {
            var graph = owner.AddComponent<WaypointGraphRuntime>();
            var serialized = new SerializedObject(graph);
            serialized.FindProperty("source").objectReferenceValue = source;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            graph.Build();
            var finder = new WaypointAStarPathfinder(graph);
            foreach (var offset in new[] { Vector3.zero, Vector3.right * 500 })
            {
                graph.ApplyWorldOffset(offset);
                var start = graph.FindNearestNode(new Vector3(-379, -20, 85) + offset);
                var end = graph.FindNearestNode(new Vector3(-379, -23, 155) + offset);
                var path = new List<int>();
                Assert.IsTrue(finder.FindPath(start, end, path));
                Assert.IsTrue(path.Exists(i =>
                {
                    var local = graph.GetNodePosition(i) - offset;
                    return local.x > -387 && local.x < -368 && local.z > 100 && local.z < 125;
                }), $"The route misses the gap at room offset {offset}.");
            }
        }
        finally
        {
            Object.DestroyImmediate(owner);
        }
    }

    [Test]
    public void SouthHangarHasTwoHeavyVehicleLanes()
    {
        const string path = "Assets/Game/Scenes/Map.unity";
        var scene = SceneManager.GetSceneByPath(path);
        bool openedHere = !scene.isLoaded;
        if (openedHere) scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Additive);
        try
        {
            Physics.SyncTransforms();
            var rocks = scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<Transform>())
                .Where(t => t.name.StartsWith("BattleRock_")).ToArray();
            Assert.IsNotEmpty(rocks);
            foreach (var rock in rocks)
                Assert.AreEqual(8, rock.GetComponentInChildren<Collider>().gameObject.layer, rock.name);

            var source = scene.GetRootGameObjects()
                .SelectMany(root => root.GetComponentsInChildren<WaypointPointSpawner>(true)).Single();
            CheckHangarRoute(source);

            const float radius = 4.2f;
            foreach (float x in new[] { -384f, -374.75f })
            {
                Vector3 last = default;
                for (int z = 90; z <= 156; z += 2)
                {
                    Assert.IsTrue(Physics.Raycast(new Vector3(x, 100, z), Vector3.down, out var hit,
                        180f, 1 << 3, QueryTriggerInteraction.Ignore), $"Missing ground at {x}, {z}");
                    var center = hit.point + Vector3.up * radius;
                    Assert.IsFalse(Physics.CheckCapsule(z == 90 ? center : last, center, radius,
                        1 << 8, QueryTriggerInteraction.Ignore), $"Passage blocked at {x}, {z}");
                    last = center;
                }
            }
        }
        finally
        {
            if (openedHere) EditorSceneManager.CloseScene(scene, true);
        }
    }
}
