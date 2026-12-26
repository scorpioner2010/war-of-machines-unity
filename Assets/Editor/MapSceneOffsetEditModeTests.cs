using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using RAV.Scripts.AI.WaypointGraph;
using RAV.Scripts.Networking.Lobby;
using RAV.Scripts.Gameplay.Robots;
using RAV.Scripts.World.Spawns;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public sealed class MapSceneOffsetEditModeTests
{
    private Scene _testScene;
    private GameObject _root;

    [TearDown]
    public void TearDown()
    {
        if (_root != null)
        {
            Object.DestroyImmediate(_root);
        }

        if (_testScene.IsValid() && _testScene.isLoaded)
        {
            EditorSceneManager.ClosePreviewScene(_testScene);
        }
    }

    [TestCase("IA_L2_Guardian/TZ-42", 4096, -387.545f, 532.465f)]
    [TestCase("IA_L2_Colossus/YUG Titan", 4096, -385.701f, -1.693f)]
    [TestCase("IA_L2_Colossus/YUG Titan", 8192, -385.701f, -1.693f)]
    [TestCase("IA_L2_Guardian/TZ-42", 0, -387.545f, 532.465f)]
    public void NetworkSpawnKeepsServerHeadingEvenBeforeMapOffset(string model, int offset, float x, float z)
    {
        _testScene = EditorSceneManager.NewPreviewScene();
        _root = new GameObject("RespawnTrigger");
        SceneManager.MoveGameObjectToScene(_root, _testScene);
        Vector3 center = new Vector3(-421, -43.9f, 253);
        Vector3 spawn = new Vector3(x + offset, -15, z);
        _root.transform.position = center + Vector3.right * offset;
        Quaternion heading = MatchSpawnOrientationResolver.ResolveRotation(_testScene, spawn, Quaternion.identity);
        _root.transform.position = center;

        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(
            $"Assets/Game/Content/Robots/IronAlliance/{model}.prefab");
        Assert.IsNotNull(prefab);
        var holder = new GameObject("Replica");
        holder.SetActive(false);
        SceneManager.MoveGameObjectToScene(holder, _testScene);
        var vehicle = Object.Instantiate(prefab, spawn, heading, holder.transform).GetComponent<VehicleRoot>();
        // Exercise the real network callback without registering a preview object for combat or rendering.
        vehicle.networkObject = null;
        vehicle.clientVisibility = null;
        vehicle.OnStartClient();
        _root.transform.position += Vector3.right * offset;

        Transform chassis = vehicle.objectMover.transform;
        Vector3 travel = new Vector3(16, 2, 72);
        chassis.localPosition = Vector3.Scale(travel, new Vector3(
            1f / vehicle.transform.lossyScale.x, 1f / vehicle.transform.lossyScale.y, 1f / vehicle.transform.lossyScale.z));
        Assert.Less(Vector3.Distance(chassis.position, spawn + heading * travel), .005f,
            "Server and client must resolve local FishNet movement to the same world position.");
    }


    [Test]
    public void SecondBattleSceneOffsetMovesSerializedWaypointTargetsWithTheMap()
    {
        WaypointGraphRuntime graph = CreateGraph(new Vector3(-400f, -20f, 100f));
        Vector3 authoredPosition = graph.GetNodePosition(0);

        new MatchSceneOffsetService().ApplyOffset(_testScene, 500);

        Assert.That(graph.transform.position.x, Is.EqualTo(500f).Within(0.001f));
        Assert.That(graph.GetNodePosition(0), Is.EqualTo(authoredPosition + Vector3.right * 500f));
    }

    [Test]
    public void FirstBattleSceneWithZeroOffsetKeepsAuthoredWaypointTargets()
    {
        WaypointGraphRuntime graph = CreateGraph(new Vector3(-400f, -20f, 100f));
        Vector3 authoredPosition = graph.GetNodePosition(0);

        new MatchSceneOffsetService().ApplyOffset(_testScene, 0);

        Assert.That(graph.transform.position, Is.EqualTo(Vector3.zero));
        Assert.That(graph.GetNodePosition(0), Is.EqualTo(authoredPosition));
    }

    [Test]
    public void SecondBattleSceneOffsetMakesTranslatedMapRuntimeDynamic()
    {
        _testScene = EditorSceneManager.NewPreviewScene();
        _root = new GameObject("StaticMapRoot")
        {
            isStatic = true
        };
        GameObject child = new GameObject("StaticMapCollider")
        {
            isStatic = true
        };
        child.transform.SetParent(_root.transform, false);
        SceneManager.MoveGameObjectToScene(_root, _testScene);

        new MatchSceneOffsetService().ApplyOffset(_testScene, 500);

        Assert.That(_root.transform.position, Is.EqualTo(Vector3.right * 500f));
        Assert.That(_root.isStatic, Is.False);
        Assert.That(child.isStatic, Is.False);
    }

    [Test]
    public void RuntimeTranslatedBattleMapContainsNoStaticObjects()
    {
        const string mapScenePath = "Assets/Game/Scenes/Map.unity";
        Scene mapScene = SceneManager.GetSceneByPath(mapScenePath);
        bool openedByTest = false;
        if (!mapScene.IsValid() || !mapScene.isLoaded)
        {
            mapScene = EditorSceneManager.OpenScene(mapScenePath, OpenSceneMode.Additive);
            openedByTest = true;
        }

        try
        {
            new MatchSceneOffsetService().ApplyOffset(mapScene, 500);
            GameObject[] rootObjects = mapScene.GetRootGameObjects();
            for (int rootIndex = 0; rootIndex < rootObjects.Length; rootIndex++)
            {
                Transform[] transforms = rootObjects[rootIndex].GetComponentsInChildren<Transform>(true);
                for (int transformIndex = 0; transformIndex < transforms.Length; transformIndex++)
                {
                    Assert.That(
                        transforms[transformIndex].gameObject.isStatic,
                        Is.False,
                        transforms[transformIndex].name + " must remain movable with its battle scene.");
                }
            }
        }
        finally
        {
            if (openedByTest)
            {
                EditorSceneManager.CloseScene(mapScene, true);
            }
        }
    }

    [Test]
    public void ReentryOffsetKeepsTerrainBoundaryAndGeometryAligned()
    {
        const string mapScenePath = "Assets/Game/Scenes/Map.unity";
        Scene mapScene = SceneManager.GetSceneByPath(mapScenePath);
        bool openedByTest = false;
        if (!mapScene.IsValid() || !mapScene.isLoaded)
        {
            mapScene = EditorSceneManager.OpenScene(mapScenePath, OpenSceneMode.Additive);
            openedByTest = true;
        }

        try
        {
            GameObject boundary = FindGameObject(mapScene, "MapBorder");
            Terrain terrain = FindComponent<Terrain>(mapScene);
            Renderer geometry = FindComponent<Renderer>(mapScene);
            TerrainCollider terrainCollider = terrain != null ? terrain.GetComponent<TerrainCollider>() : null;
            Assert.IsNotNull(boundary, "MapBorder must be present in the battle scene.");
            Assert.IsNotNull(terrain, "Terrain must be present in the battle scene.");
            Assert.IsNotNull(geometry, "Map geometry must be present in the battle scene.");
            Assert.IsNotNull(terrainCollider, "TerrainCollider must be present in the battle scene.");

            Vector3 boundaryPosition = boundary.transform.position;
            Vector3 terrainPosition = terrain.transform.position;
            Vector3 geometryCenter = geometry.bounds.center;
            Vector3 terrainColliderCenter = terrainCollider.bounds.center;
            Vector3 offset = Vector3.right * 500f;

            new MatchSceneOffsetService().ApplyOffset(mapScene, 500);

            Assert.That(boundary.transform.position, Is.EqualTo(boundaryPosition + offset));
            Assert.That(terrain.transform.position, Is.EqualTo(terrainPosition + offset));
            Assert.That(Vector3.Distance(geometry.bounds.center, geometryCenter + offset), Is.LessThan(0.01f));
            Assert.That(Vector3.Distance(terrainCollider.bounds.center, terrainColliderCenter + offset), Is.LessThan(0.01f));
        }
        finally
        {
            if (openedByTest)
            {
                EditorSceneManager.CloseScene(mapScene, true);
            }
        }
    }

    private WaypointGraphRuntime CreateGraph(Vector3 authoredPosition)
    {
        _testScene = EditorSceneManager.NewPreviewScene();
        _root = new GameObject("WaypointGraphRoot");
        SceneManager.MoveGameObjectToScene(_root, _testScene);

        WaypointPointSpawner source = _root.AddComponent<WaypointPointSpawner>();
        WaypointGraphRuntime graph = _root.AddComponent<WaypointGraphRuntime>();
        SetField(graph, "source", source);
        SetField(source, "waypointPoints", new List<Vector3> { authoredPosition });
        SetField(source, "connections", new List<WaypointPointSpawner.WaypointConnection>());
        graph.Build();
        return graph;
    }

    private static T FindComponent<T>(Scene scene) where T : Component
    {
        GameObject[] rootObjects = scene.GetRootGameObjects();
        for (int rootIndex = 0; rootIndex < rootObjects.Length; rootIndex++)
        {
            T component = rootObjects[rootIndex].GetComponentInChildren<T>(true);
            if (component != null)
            {
                return component;
            }
        }

        return null;
    }

    private static GameObject FindGameObject(Scene scene, string objectName)
    {
        GameObject[] rootObjects = scene.GetRootGameObjects();
        for (int rootIndex = 0; rootIndex < rootObjects.Length; rootIndex++)
        {
            Transform[] transforms = rootObjects[rootIndex].GetComponentsInChildren<Transform>(true);
            for (int transformIndex = 0; transformIndex < transforms.Length; transformIndex++)
            {
                if (transforms[transformIndex].name == objectName)
                {
                    return transforms[transformIndex].gameObject;
                }
            }
        }

        return null;
    }

    private static void SetField(object target, string fieldName, object value)
    {
        FieldInfo field = target.GetType().GetField(fieldName, BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.IsNotNull(field, "Missing field " + fieldName + ".");
        field.SetValue(target, value);
    }
}
