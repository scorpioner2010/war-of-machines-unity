using NUnit.Framework;
using RAV.Scripts.Gameplay.Robots;
using UnityEngine;

public sealed class VehicleScaleUtilityEditModeTests
{
    [TestCase(1f, 5f, 5f)]
    [TestCase(3f, 5f, 15f)]
    [TestCase(6f, 5f, 30f)]
    public void ScalesWorldLengthByUniformRootScale(float rootScale, float value, float expected)
    {
        GameObject vehicle = new GameObject("VehicleScaleUtilityTest");
        try
        {
            vehicle.transform.localScale = Vector3.one * rootScale;

            float scaledValue = VehicleScaleUtility.ScaleWorldLength(vehicle.transform, value);

            Assert.That(scaledValue, Is.EqualTo(expected).Within(0.0001f));
        }
        finally
        {
            Object.DestroyImmediate(vehicle);
        }
    }

    [Test]
    public void MissingTransformUsesNeutralScale()
    {
        Assert.That(VehicleScaleUtility.ScaleWorldLength(null, 7f), Is.EqualTo(7f));
    }
}
