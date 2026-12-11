using NUnit.Framework;
using RAV.Scripts.Client;
using RAV.Scripts.UI.MainMenu;

namespace Toras.Editor.Tests
{
    public sealed class HangarRobotPresentationEditModeTests
    {
        [Test]
        public void SpawnBounceWaveStartsAndEndsAtAuthoredPose()
        {
            Assert.That(HangarRobotPresentation.EvaluateSpawnBounceWave(0f), Is.EqualTo(0f).Within(0.0001f));
            Assert.That(HangarRobotPresentation.EvaluateSpawnBounceWave(1f), Is.EqualTo(0f).Within(0.0001f));
            Assert.That(HangarRobotPresentation.EvaluateSpawnBounceWave(0.125f), Is.GreaterThan(0.7f));
            Assert.That(HangarRobotPresentation.EvaluateSpawnBounceWave(0.375f), Is.LessThan(-0.3f));
        }

        [Test]
        public void IdleMotionProgressReachesAndHoldsFinalPose()
        {
            Assert.That(HangarRobotPresentation.EvaluateIdleMotionProgress(0f), Is.EqualTo(0f).Within(0.0001f));
            Assert.That(HangarRobotPresentation.EvaluateIdleMotionProgress(1f), Is.EqualTo(1f).Within(0.0001f));
            Assert.That(HangarRobotPresentation.EvaluateIdleMotionProgress(0.5f), Is.EqualTo(0.5f).Within(0.0001f));
        }

        [Test]
        public void HangarSettingsClampInvalidTimingAndRange()
        {
            GameplayRuntimeSettings settings = new GameplayRuntimeSettings
            {
                hangarRobotIdleDelayMinSeconds = 8f,
                hangarRobotIdleDelayMaxSeconds = 3f,
                hangarRobotIdleMotionDurationSeconds = 0f,
                hangarRobotIdleBodyYawMinDegrees = 90f,
                hangarRobotIdleBodyYawDegrees = 30f,
                hangarRobotSpawnBounceDurationSeconds = 0f,
                hangarRobotSpawnBounceOscillations = 0f,
                hangarRobotSpawnBounceDamping = 0f
            };

            settings.Validate();

            Assert.That(settings.hangarRobotIdleDelayMaxSeconds, Is.EqualTo(8f).Within(0.0001f));
            Assert.That(settings.hangarRobotIdleMotionDurationSeconds, Is.GreaterThan(0f));
            Assert.That(settings.hangarRobotIdleBodyYawDegrees, Is.GreaterThanOrEqualTo(settings.hangarRobotIdleBodyYawMinDegrees));
            Assert.That(settings.hangarRobotSpawnBounceDurationSeconds, Is.GreaterThan(0f));
            Assert.That(settings.hangarRobotSpawnBounceOscillations, Is.GreaterThan(0f));
            Assert.That(settings.hangarRobotSpawnBounceDamping, Is.GreaterThan(0f));
        }
    }
}
