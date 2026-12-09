using NUnit.Framework;
using UnityEngine;
using RAV.Scripts.Gameplay.TerrainTrees;

namespace RAV.Editor.Tests
{
    public sealed class TerrainTreeImpactEditModeTests
    {
        [Test]
        public void ReduceSpeed_RetainsExactlyHalfOfForwardAndReverseSpeed()
        {
            Assert.That(TerrainTreeImpactMath.ReduceSpeed(10f), Is.EqualTo(5f));
            Assert.That(TerrainTreeImpactMath.ReduceSpeed(-10f), Is.EqualTo(-5f));
        }

        [Test]
        public void ResolveFallDirection_PointsOppositeToRobotMovement()
        {
            Vector3 fallDirection = TerrainTreeImpactMath.ResolveFallDirection(
                new Vector3(0f, 4f, 1f),
                Vector3.right);

            Assert.That(fallDirection, Is.EqualTo(new Vector3(0f, 0f, -1f)));
        }

        [Test]
        public void ResolveFallDirectionFromImpact_PointsAwayFromRobot()
        {
            Vector3 fallDirection = TerrainTreeImpactMath.ResolveFallDirectionFromImpact(
                new Vector3(0f, 0f, 4f),
                new Vector3(0f, 0f, 1f),
                Vector3.forward,
                Vector3.forward);

            Assert.That(fallDirection, Is.EqualTo(Vector3.forward));
        }

        [Test]
        public void RemoveTreeCollision_ZeroesTerrainTreeScales()
        {
            TreeInstance treeInstance = new TreeInstance
            {
                widthScale = 1.5f,
                heightScale = 2f
            };

            TreeInstance hiddenTree = TerrainTreeImpactMath.RemoveTreeCollision(treeInstance);

            Assert.That(hiddenTree.widthScale, Is.EqualTo(0f));
            Assert.That(hiddenTree.heightScale, Is.EqualTo(0f));
        }

        [Test]
        public void ResolveFallAxis_IsPerpendicularToVerticalAndFallDirection()
        {
            Vector3 fallDirection = new Vector3(1f, 0f, 1f).normalized;
            Vector3 axis = TerrainTreeImpactMath.ResolveFallAxis(fallDirection);

            Assert.That(Vector3.Dot(axis, Vector3.up), Is.EqualTo(0f).Within(0.0001f));
            Assert.That(Vector3.Dot(axis, fallDirection), Is.EqualTo(0f).Within(0.0001f));
        }

        [Test]
        public void EvaluateFallProgress_AcceleratesFromRest()
        {
            Assert.That(TerrainTreeImpactMath.EvaluateFallProgress(0f), Is.EqualTo(0f));
            Assert.That(TerrainTreeImpactMath.EvaluateFallProgress(0.5f), Is.EqualTo(0.25f));
            Assert.That(TerrainTreeImpactMath.EvaluateFallProgress(1f), Is.EqualTo(1f));
        }

        [Test]
        public void EvaluateImpactRockAngle_OvershootsThenDampsToRest()
        {
            float firstRock = TerrainTreeImpactMath.EvaluateImpactRockAngle(0.15f, 5f);
            float secondRock = TerrainTreeImpactMath.EvaluateImpactRockAngle(0.5f, 5f);
            float finalRock = TerrainTreeImpactMath.EvaluateImpactRockAngle(1f, 5f);

            Assert.That(firstRock, Is.GreaterThan(0f));
            Assert.That(secondRock, Is.LessThan(0f));
            Assert.That(finalRock, Is.EqualTo(0f).Within(0.0001f));
        }
    }
}
