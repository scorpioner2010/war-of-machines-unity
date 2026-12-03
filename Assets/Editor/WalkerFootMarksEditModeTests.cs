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
        Assert.That(
            WalkerFootMarks.ShouldStampFootstep(true, true, false, 0.03f, 0.06f, true),
            Is.False);
        Assert.That(
            WalkerFootMarks.ShouldStampFootstep(true, true, false, 0.06f, 0.06f, true),
            Is.True);
        Assert.That(
            WalkerFootMarks.ShouldStampFootstep(true, true, true, 0.12f, 0.06f, true),
            Is.False);
        Assert.That(
            WalkerFootMarks.ShouldStampFootstep(false, true, false, 0.12f, 0.06f, true),
            Is.False);
        Assert.That(
            WalkerFootMarks.ShouldStampFootstep(true, true, false, 0.12f, 0.06f, false),
            Is.False);
        Assert.That(WalkerFootMarks.ResolveContactTime(false, 0.06f, 0.12f), Is.EqualTo(0.06f).Within(0.0001f));
        Assert.That(WalkerFootMarks.ResolveContactTime(true, 0.06f, 0.12f), Is.EqualTo(0.12f).Within(0.0001f));
        Assert.That(WalkerFootMarks.EvaluateFadeAlpha(0f, 30f), Is.EqualTo(1f).Within(0.0001f));
        Assert.That(WalkerFootMarks.EvaluateFadeAlpha(15f, 30f), Is.EqualTo(0.5f).Within(0.0001f));
        Assert.That(WalkerFootMarks.EvaluateFadeAlpha(30f, 30f), Is.EqualTo(0f).Within(0.0001f));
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
            Assert.That(serializedMarks.FindProperty("markMaterial").objectReferenceValue, Is.Not.Null, prefabPath);
            Assert.That(serializedMarks.FindProperty("groundLayer").intValue, Is.EqualTo(264), prefabPath);
        }
    }
}
