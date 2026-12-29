using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public class ShorelineCollisionEditModeTests
{
    [Test]
    public void GuardianCanDriveBothWaysOnExposedBankEastOfBridge()
    {
        EditorSceneManager.OpenScene("Assets/Game/Scenes/Map.unity");
        Physics.SyncTransforms();
        var rocks = Object.FindObjectsByType<Collider>(FindObjectsSortMode.None)
            .Where(c => c.name == "Rock_Overgrown_I_LOD00" && c.bounds.center.x > -370 &&
                        c.bounds.center.x < -260 && c.bounds.center.z > 420 && c.bounds.center.z < 510).ToArray();
        Assert.IsNotEmpty(rocks);
        foreach (var rock in rocks)
        {
            Assert.IsInstanceOf<MeshCollider>(rock);
            Assert.AreEqual(rock.GetComponent<MeshFilter>().sharedMesh, ((MeshCollider)rock).sharedMesh);
        }

        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(
            "Assets/Game/Content/Robots/IronAlliance/IA_L2_Guardian/TZ-42.prefab");
        var template = prefab.GetComponentInChildren<CharacterController>();
        var probe = new GameObject("Shoreline drive probe") { layer = template.gameObject.layer };
        try
        {
            probe.transform.localScale = template.transform.lossyScale;
            var driver = probe.AddComponent<CharacterController>();
            EditorUtility.CopySerialized(template, driver);
            driver.enabled = true;
            Physics.SyncTransforms();
            float offset = driver.bounds.min.y;
            for (int x = -355; x <= -338; x++)
            {
                Assert.IsTrue(Physics.Raycast(new Vector3(x, 0, 470), Vector3.down, out var hit, 80f,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore));
                Assert.IsInstanceOf<TerrainCollider>(hit.collider, $"Ramp over shore at x={x}");
            }

            probe.transform.position = Ground(-355) + Vector3.up * (.1f - offset);
            Physics.SyncTransforms();
            foreach (int direction in new[] { 1, -1 })
            {
                for (int step = 0; step < 85; step++)
                {
                    driver.Move(new Vector3(direction * .2f, -.15f, 0));
                    float clearance = driver.bounds.min.y - Ground(probe.transform.position.x).y;
                    Assert.Less(clearance, 1f, $"Unexpected lift at {probe.transform.position}");
                }
                Assert.AreEqual(direction > 0 ? -338f : -355f, probe.transform.position.x, 1.2f);
            }
        }
        finally { Object.DestroyImmediate(probe); }
    }

    [Test]
    public void WaterDoesNotSupportTheChassisAboveTheRiverBed()
    {
        EditorSceneManager.OpenScene("Assets/Game/Scenes/Map.unity");
        Physics.SyncTransforms();
        var water = GameObject.Find("MapFull/Water/WaterPlane");
        Assert.IsTrue(water.GetComponent<Renderer>().enabled);
        Assert.IsNull(water.GetComponent<Collider>());
        float surface = water.GetComponent<Renderer>().bounds.center.y;

        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(
            "Assets/Game/Content/Robots/IronAlliance/IA_L2_Guardian/TZ-42.prefab");
        var template = prefab.GetComponentInChildren<CharacterController>();
        var probe = new GameObject("River bed probe") { layer = template.gameObject.layer };
        try
        {
            probe.transform.localScale = template.transform.lossyScale;
            var driver = probe.AddComponent<CharacterController>();
            EditorUtility.CopySerialized(template, driver);
            driver.enabled = true;
            Physics.SyncTransforms();
            float offset = driver.bounds.min.y;
            // Flat river bed just east of the bridge. Water is ~1.92 m deep here.
            Vector3 bed = new Vector3(-394f, 0, 428f);
            Assert.IsTrue(Physics.Raycast(bed, Vector3.down, out var hit, 100f,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore));
            Assert.IsInstanceOf<TerrainCollider>(hit.collider);
            Assert.Less(hit.point.y, surface - 1.75f);

            probe.transform.position = bed + Vector3.up * (surface + 1f - offset);
            Physics.SyncTransforms();
            for (int step = 0; step < 24; step++)
                driver.Move(Vector3.down * .25f);
            Assert.That(driver.bounds.min.y, Is.EqualTo(hit.point.y).Within(.3f));
            for (int step = 0; step < 20; step++)
                driver.Move(new Vector3(.15f, -.15f, 0));
            Assert.Greater(probe.transform.position.x, bed.x + 2.5f);
            Assert.Less(driver.bounds.min.y, surface - 1f);
        }
        finally { Object.DestroyImmediate(probe); }
    }

    private static Vector3 Ground(float x)
    {
        Assert.IsTrue(Physics.Raycast(new Vector3(x, 0, 470), Vector3.down, out var hit, 80f,
            LayerMask.GetMask("Ground"), QueryTriggerInteraction.Ignore));
        return hit.point;
    }
}
