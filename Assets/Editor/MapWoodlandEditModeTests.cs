using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public class MapWoodlandEditModeTests
{
    [Test]
    public void BakedTreeRootsStillMatchActiveTerrain()
    {
        var scene = EditorSceneManager.OpenPreviewScene("Assets/Game/Scenes/Map.unity");
        try
        {
            var roots = scene.GetRootGameObjects();
            var tiles = roots.SelectMany(root => root.GetComponentsInChildren<Terrain>())
                .Where(tile => tile.enabled).ToArray();
            Assert.IsNotEmpty(tiles);
            var landscape = roots.Single(root => root.name == "MapGrassComputeField")
                .transform.Find("High Landscape");
            var vertices = landscape.GetComponent<MeshFilter>().sharedMesh.vertices;
            Assert.IsNotEmpty(vertices);
            Assert.AreEqual(0, vertices.Length % 4);
            int unsupported = 0;
            // Each woodland billboard stores its root once per corner.
            for (int i = 0; i < vertices.Length; i += 4)
            {
                var point = landscape.TransformPoint(vertices[i]);
                if (!tiles.Any(tile => Supported(tile, point))) unsupported++;
            }
            Assert.Zero(unsupported, "Run RAV/Map/Rebuild High Landscape after editing the terrain.");
        }
        finally
        {
            EditorSceneManager.ClosePreviewScene(scene);
        }
    }

    private static bool Supported(Terrain tile, Vector3 point)
    {
        var p = point - tile.transform.position;
        var data = tile.terrainData;
        return p.x >= 0 && p.z >= 0 && p.x < data.size.x && p.z < data.size.z &&
               Mathf.Abs(p.y - data.GetInterpolatedHeight(p.x / data.size.x, p.z / data.size.z)) < .25f;
    }
}
