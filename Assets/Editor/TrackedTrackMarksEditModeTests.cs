using NUnit.Framework;
using RAV.Scripts.Gameplay.Robots.t2;
using UnityEditor;
using UnityEngine;

public sealed class TrackedTrackMarksEditModeTests
{
    private static readonly string[] TrackedPrefabPaths =
    {
        "Assets/Game/Content/Robots/IronAlliance/IA_L1_Starter/TZ-18.prefab",
        "Assets/Game/Content/Robots/IronAlliance/IA_L2_Colossus/YUG Titan.prefab",
        "Assets/Game/Content/Robots/IronAlliance/IA_L2_Guardian/TZ-42.prefab",
        "Assets/Game/Content/Robots/IronAlliance/IA_L2_Scout/TZ-23 101F.prefab"
    };

    [Test]
    public void MeshSamplesUseActualTrackDistanceAndSmoothLifetimeFade()
    {
        Assert.That(
            TrackedTrackMarks.ShouldAppendSample(Vector3.zero, Vector3.zero, new Vector3(0.1f, 0f, 0f), Vector3.zero, 0.16f),
            Is.False);
        Assert.That(
            TrackedTrackMarks.ShouldAppendSample(Vector3.zero, Vector3.zero, new Vector3(0.17f, 0f, 0f), Vector3.zero, 0.16f),
            Is.True);
        Assert.That(TrackedTrackMarks.EvaluateFadeAlpha(0f, 30f), Is.EqualTo(1f).Within(0.0001f));
        Assert.That(TrackedTrackMarks.EvaluateFadeAlpha(15f, 30f), Is.EqualTo(0.5f).Within(0.0001f));
        Assert.That(TrackedTrackMarks.EvaluateFadeAlpha(30f, 30f), Is.EqualTo(0f).Within(0.0001f));
    }

    [Test]
    public void TexturePatternUsesConfiguredStripePeriod()
    {
        Assert.That(
            TrackedTrackMarks.CalculateTexturePeriod(0.12f, 0.07f),
            Is.EqualTo(0.19f).Within(0.0001f));
    }

    [Test]
    public void RibbonIndicesKeepEachTrackOnItsOwnSampleVertices()
    {
        Assert.That(TrackedTrackMarks.GetPreviousRibbonVertexOffset(4, 4), Is.EqualTo(0));
        Assert.That(TrackedTrackMarks.GetPreviousRibbonVertexOffset(6, 4), Is.EqualTo(2));
    }

    [Test]
    public void RibbonLateralFollowsTrackPathWithoutChangingWidth()
    {
        Vector3 reverseTangent = new Vector3(0f, 0f, -1f);
        Vector3 lateral = TrackedTrackMarks.GetStableRibbonLateral(
            reverseTangent,
            Vector3.up,
            Vector3.right);

        Assert.That(lateral.magnitude, Is.EqualTo(1f).Within(0.0001f));
        Assert.That(Vector3.Dot(lateral, Vector3.right), Is.GreaterThan(0.99f));

        Vector3 turnTangent = new Vector3(1f, 0f, 1f);
        Vector3 turnLateral = TrackedTrackMarks.GetStableRibbonLateral(
            turnTangent,
            Vector3.up,
            lateral);

        Assert.That(turnLateral.magnitude, Is.EqualTo(1f).Within(0.0001f));
    }

    [Test]
    public void EveryRegisteredTrackedPrefabHasConfiguredTrackMarksOwner()
    {
        foreach (string prefabPath in TrackedPrefabPaths)
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
            Assert.That(prefab, Is.Not.Null, prefabPath);

            TrackedTrackMarks marks = prefab.GetComponent<TrackedTrackMarks>();
            Assert.That(marks, Is.Not.Null, prefabPath);

            SerializedObject serializedMarks = new SerializedObject(marks);
            Assert.That(serializedMarks.FindProperty("vehicleRoot").objectReferenceValue, Is.Not.Null, prefabPath);
            Assert.That(serializedMarks.FindProperty("trackedVehicleAnimator").objectReferenceValue, Is.Not.Null, prefabPath);
            Assert.That(serializedMarks.FindProperty("markLifetime").floatValue, Is.EqualTo(30f).Within(0.0001f), prefabPath);
            Assert.That(serializedMarks.FindProperty("minVertexDistance").floatValue, Is.EqualTo(0.16f).Within(0.0001f), prefabPath);
            Assert.That(serializedMarks.FindProperty("trackWidth").floatValue, Is.GreaterThan(0f), prefabPath);
            Assert.That(serializedMarks.FindProperty("stripeHeight").floatValue, Is.GreaterThan(0f), prefabPath);
            Assert.That(serializedMarks.FindProperty("stripeGap").floatValue, Is.GreaterThanOrEqualTo(0f), prefabPath);
            Assert.That(serializedMarks.FindProperty("markTexture").objectReferenceValue, Is.Not.Null, prefabPath);
            Assert.That(serializedMarks.FindProperty("maxSamples").intValue, Is.EqualTo(512), prefabPath);
            Assert.That(serializedMarks.FindProperty("teleportDistance").floatValue, Is.EqualTo(3f).Within(0.0001f), prefabPath);
            Assert.That(serializedMarks.FindProperty("markMaterial").objectReferenceValue, Is.Not.Null, prefabPath);
            Assert.That(serializedMarks.FindProperty("groundLayer").intValue, Is.EqualTo(264), prefabPath);
        }
    }
}
