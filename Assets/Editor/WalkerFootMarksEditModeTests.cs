using NUnit.Framework;
using RAV.Scripts.Gameplay.Robots.t1;
using UnityEditor;
using UnityEngine;

public sealed class WalkerFootMarksEditModeTests
{
    private static readonly string[] WalkerPrefabPaths =
    {
        "Assets/Game/Content/Robots/NovaSyndicate/NV_L1_Starter/N-16 Whitecap.prefab",
        "Assets/Game/Content/Robots/NovaSyndicate/NV_L2_Colossus/Cormorant 8C.prefab",
        "Assets/Game/Content/Robots/NovaSyndicate/NV_L2_Guardian/ARGUS-7B.prefab",
        "Assets/Game/Content/Robots/NovaSyndicate/NV_L2_Scout/N-17.prefab"
    };

    [Test]
    public void FootprintSamplingStampsOnceAfterStableContactAndFadesSmoothly()
    {
        var contact = new WalkerFootMarks.FootContact();
        bool Sample(bool lifting, bool grounded, float x = 0f)
            => contact.TryStamp(lifting, grounded, .03f, .06f, Vector3.right * x, .5f);

        Assert.IsFalse(Sample(false, true), "Spawn");
        Assert.IsFalse(Sample(true, true), "No clearance");
        Assert.IsFalse(Sample(true, false));
        Assert.IsFalse(Sample(false, true));
        Assert.IsFalse(Sample(false, false), "Support flickered");
        Assert.IsFalse(Sample(false, true));
        Assert.IsTrue(Sample(false, true));
        Assert.IsFalse(Sample(false, false));
        Assert.IsFalse(Sample(false, true, 1f));
        Assert.IsFalse(Sample(false, true, 1f), "No new swing");
        Assert.IsFalse(Sample(true, false));
        Assert.IsFalse(Sample(false, true, .1f));
        Assert.IsFalse(Sample(false, true, .1f), "Nearly identical pivot print");
        Assert.IsFalse(Sample(true, false));
        Assert.IsFalse(Sample(false, true, 2f));
        Assert.IsTrue(Sample(false, true, 2f));
        Assert.That(WalkerFootMarks.ResolveContactTime(false, 0.06f, 0.12f), Is.EqualTo(0.06f).Within(0.0001f));
        Assert.That(WalkerFootMarks.ResolveContactTime(true, 0.06f, 0.12f), Is.EqualTo(0.12f).Within(0.0001f));
        Assert.That(WalkerFootMarks.EvaluateFadeAlpha(0f, 30f), Is.EqualTo(1f).Within(0.0001f));
        Assert.That(WalkerFootMarks.EvaluateFadeAlpha(15f, 30f), Is.EqualTo(0.5f).Within(0.0001f));
        Assert.That(WalkerFootMarks.EvaluateFadeAlpha(30f, 30f), Is.EqualTo(0f).Within(0.0001f));
    }

    [Test]
    public void SolvedSoleDefinesContactEvenWhenTheAnimationTargetIsOffset()
    {
        var robot = new GameObject("Footprint rig");
        var surface = GameObject.CreatePrimitive(PrimitiveType.Cube);
        try
        {
            robot.SetActive(false);
            var marks = robot.AddComponent<WalkerFootMarks>();
            surface.layer = 8;
            surface.transform.position = new Vector3(0f, 499.5f, 0f);
            surface.transform.localScale = new Vector3(16f, 1f, 16f);
            var sole = new GameObject("GroundContact_Left").AddComponent<BoxCollider>();
            sole.transform.SetParent(robot.transform);
            sole.transform.SetPositionAndRotation(new Vector3(1f, 500.22f, 2f), Quaternion.Euler(-90, 60, 0));
            sole.size = new Vector3(.7f, .5f, .4f);
            sole.center = new Vector3(.1f, 0f, .05f);
            robot.transform.position = Vector3.zero;
            Physics.SyncTransforms();

            var poseMethod = typeof(WalkerFootMarks).GetMethod("TryGetFootPose",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            var target = new GameObject("IK target").transform;
            target.SetParent(robot.transform);
            target.position = new Vector3(0, 500, 0);
            object[] args = {target, sole, null, null};
            Assert.IsTrue((bool)poseMethod.Invoke(marks, args));
            var pose = args[3].GetType();
            Assert.IsTrue((bool)pose.GetField("grounded").GetValue(args[3]));
            var point = (Vector3)pose.GetField("position").GetValue(args[3]);
            var offset = Vector3.ProjectOnPlane(point - sole.transform.TransformPoint(sole.center), Vector3.up);
            Assert.Less(offset.magnitude, .001f);
            var visual = new GameObject("VisualMesh").AddComponent<MeshRenderer>();
            visual.transform.SetParent(sole.transform, false);
            visual.transform.localPosition = new Vector3(.2f, .05f, 0f);
            visual.localBounds = new Bounds(new Vector3(.02f, .04f, .03f), Vector3.one);
            args[2] = visual;
            Assert.IsTrue((bool)poseMethod.Invoke(marks, args));
            point = (Vector3)pose.GetField("position").GetValue(args[3]);
            var center = visual.transform.TransformPoint(visual.localBounds.center);
            Assert.Less(Vector3.ProjectOnPlane(point - center, Vector3.up).magnitude, .001f);
            sole.transform.position += Vector3.up * .6f;
            Assert.IsTrue((bool)poseMethod.Invoke(marks, args));
            Assert.IsFalse((bool)pose.GetField("grounded").GetValue(args[3]));
        }
        finally
        {
            Object.DestroyImmediate(robot);
            Object.DestroyImmediate(surface);
        }
    }

    [Test]
    public void EveryRegisteredWalkerPrefabHasFootMarksConfiguration()
    {
        foreach (string prefabPath in WalkerPrefabPaths)
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
            Assert.That(prefab, Is.Not.Null, prefabPath);

            WalkerFootMarks marks = prefab.GetComponent<WalkerFootMarks>();
            Assert.That(marks, Is.Not.Null, prefabPath);

            SerializedObject serializedMarks = new SerializedObject(marks);
            Assert.That(serializedMarks.FindProperty("vehicleRoot").objectReferenceValue, Is.Not.Null, prefabPath);
            Assert.That(serializedMarks.FindProperty("walkerAnimationController").objectReferenceValue, Is.Not.Null, prefabPath);
            foreach (string side in new[] { "Left", "Right" })
            {
                var sole = serializedMarks.FindProperty(side.ToLowerInvariant() + "Sole").objectReferenceValue as BoxCollider;
                Assert.That(sole, Is.Not.Null, prefabPath);
                Assert.That(sole.name, Is.EqualTo("GroundContact_" + side), prefabPath);
                var mesh = serializedMarks.FindProperty(side.ToLowerInvariant() + "FootMesh").objectReferenceValue as MeshRenderer;
                Assert.That(mesh, Is.Not.Null, prefabPath);
                Assert.That(mesh.name, Does.StartWith("VisualMesh"), prefabPath);
                Assert.That(mesh.transform.parent, Is.EqualTo(sole.transform.parent), prefabPath);
            }
            Assert.That(serializedMarks.FindProperty("markLifetime").floatValue, Is.EqualTo(30f).Within(0.0001f), prefabPath);
            Assert.That(serializedMarks.FindProperty("forwardBackwardContactTime").floatValue, Is.EqualTo(0.06f).Within(0.0001f), prefabPath);
            Assert.That(serializedMarks.FindProperty("turnContactTime").floatValue, Is.EqualTo(0.06f).Within(0.0001f), prefabPath);
            Assert.That(serializedMarks.FindProperty("markWidth").floatValue, Is.GreaterThan(0f), prefabPath);
            Assert.That(serializedMarks.FindProperty("markLength").floatValue, Is.GreaterThan(0f), prefabPath);
            Assert.That(serializedMarks.FindProperty("markSize").floatValue, Is.GreaterThan(0f), prefabPath);
            Assert.That(serializedMarks.FindProperty("markSpawnOffsetXZ"), Is.Not.Null, prefabPath);
            Assert.That(serializedMarks.FindProperty("markSpawnOffsetXZ").vector2Value, Is.EqualTo(Vector2.zero), prefabPath);
            Assert.That(serializedMarks.FindProperty("forwardZOffset"), Is.Null, prefabPath);
            Assert.That(serializedMarks.FindProperty("backwardZOffset"), Is.Null, prefabPath);
            Assert.That(serializedMarks.FindProperty("maxMarks").intValue, Is.EqualTo(256), prefabPath);
            Assert.That(serializedMarks.FindProperty("markTexture").objectReferenceValue, Is.Not.Null, prefabPath);
            var material = serializedMarks.FindProperty("markMaterial").objectReferenceValue as Material;
            Assert.That(material, Is.Not.Null, prefabPath);
            Assert.That(material.GetTexture("_SoleMap"), Is.Not.Null, prefabPath);
            var normal = material.GetTexture("_BumpMap") as Texture2D;
            Assert.That(normal, Is.Not.Null, prefabPath);
            var importer = (TextureImporter)AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(normal));
            Assert.That(importer.textureType, Is.EqualTo(TextureImporterType.NormalMap));
            Assert.That(normal.mipmapCount, Is.GreaterThan(1));
            Assert.That(material.GetFloat("_Depth"), Is.GreaterThan(0f));
            Assert.That(material.color.a, Is.InRange(.01f, .45f));
            Assert.That(serializedMarks.FindProperty("groundLayer").intValue, Is.EqualTo(264), prefabPath);
        }
    }
}
