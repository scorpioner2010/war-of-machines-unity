using NUnit.Framework;
using RAV.Scripts.Gameplay.Robots;
using UnityEditor;
using UnityEngine;

namespace RAV.Tests.Editor
{
    public sealed class TrackedChassisGroundAlignmentEditModeTests
    {
        [Test]
        public void GroundPlaneFitUsesAllSupportPoints()
        {
            var points = new[]
            {
                new Vector3(-1f, -0.05f, -0.5f),
                new Vector3(1f, -0.05f, -0.5f),
                new Vector3(-1f, 0.35f, 1.5f),
                new Vector3(1f, 0.35f, 1.5f),
                new Vector3(0f, 0.15f, 0.5f)
            };

            var fitted = TrackedChassisGroundAlignmentController.TryFitGroundPlane(
                points,
                points.Length,
                out var normal,
                out var coefficients);

            Assert.That(fitted, Is.True);
            Assert.That(Vector3.Dot(normal, new Vector3(0f, 1f, -0.2f).normalized), Is.GreaterThan(0.9999f));
            Assert.That(coefficients.x, Is.EqualTo(0f).Within(0.0001f));
            Assert.That(coefficients.y, Is.EqualTo(0.2f).Within(0.0001f));
            Assert.That(coefficients.z, Is.EqualTo(0.05f).Within(0.0001f));
        }

        [Test]
        public void TrackedPrefabsUsePointBasedAlignmentAndDisableLegacyAlignment()
        {
            var prefabPaths = new[]
            {
                "Assets/Game/Content/Robots/IronAlliance/IA_L1_Starter/TZ-18.prefab",
                "Assets/Game/Content/Robots/IronAlliance/IA_L2_Colossus/YUG Titan.prefab",
                "Assets/Game/Content/Robots/IronAlliance/IA_L2_Guardian/TZ-42.prefab",
                "Assets/Game/Content/Robots/IronAlliance/IA_L2_Scout/TZ-23 101F.prefab"
            };

            foreach (var prefabPath in prefabPaths)
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
                Assert.That(prefab, Is.Not.Null, prefabPath);

                var newAlignment = prefab.GetComponent<TrackedChassisGroundAlignmentController>();
                var oldAlignment = prefab.GetComponent<VehicleGroundAlignmentController>();

                Assert.That(newAlignment, Is.Not.Null, prefabPath);
                Assert.That(newAlignment.supportPoints, Has.Length.EqualTo(5), prefabPath);
                Assert.That(newAlignment.minimumValidPoints, Is.EqualTo(3), prefabPath);
                Assert.That(newAlignment.alignmentTarget, Is.Not.Null, prefabPath);
                Assert.That(newAlignment.bodySwayController, Is.Not.Null, prefabPath);
                Assert.That(newAlignment.applyVerticalCorrection, Is.False, prefabPath);
                Assert.That(newAlignment.enableFileDiagnostics, Is.False, prefabPath);
                Assert.That(oldAlignment, Is.Not.Null, prefabPath);
                Assert.That(oldAlignment.enabled, Is.False, prefabPath);

                for (var index = 0; index < newAlignment.supportPoints.Length; index++)
                {
                    Assert.That(newAlignment.supportPoints[index], Is.Not.Null, prefabPath);
                }
            }
        }
    }
}
