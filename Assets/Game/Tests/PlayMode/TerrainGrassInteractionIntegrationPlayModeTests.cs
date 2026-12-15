using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace RAV.Gameplay.Tests
{
    public sealed class TerrainGrassInteractionIntegrationPlayModeTests
    {
        private const string EmitterTypeName = "RAV.Scripts.Gameplay.Grass.TerrainGrassInteractionEmitter";
        private const string InteractionTypeName = "RAV.Scripts.Gameplay.Grass.GroundContactGrassInteraction";
        private const int MaxInteractions = 32;

        private static readonly int InteractionPointsId = Shader.PropertyToID("_RAV_GrassInteractionPoints");
        private static readonly int InteractionDataId = Shader.PropertyToID("_RAV_GrassInteractionData");
        private static readonly int InteractionCountId = Shader.PropertyToID("_RAV_GrassInteractionCount");

        private readonly List<GameObject> _sources = new List<GameObject>();

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            for (int sourceIndex = 0; sourceIndex < _sources.Count; sourceIndex++)
            {
                if (_sources[sourceIndex] != null)
                {
                    UnityEngine.Object.Destroy(_sources[sourceIndex]);
                }
            }

            _sources.Clear();
            yield return null;
        }

        [UnityTest]
        public IEnumerator MovingGroundContactPublishesWorldPositionAndVelocityDirection()
        {
            GameObject source = CreateSource(Vector3.forward, 0.7f, 0.3f, new Vector3(4f, 2f, 7f));

            yield return new WaitForSeconds(0.5f);

            Vector4[] initialPoints = Shader.GetGlobalVectorArray(InteractionPointsId);
            Vector4[] initialData = Shader.GetGlobalVectorArray(InteractionDataId);
            Assert.That(GetActiveInteractionCount(), Is.EqualTo(1));
            Assert.That(Shader.GetGlobalFloat(InteractionCountId), Is.EqualTo(1f).Within(0.001f));
            Assert.That(initialPoints, Is.Not.Null);
            Assert.That(initialData, Is.Not.Null);
            Assert.That(initialPoints[0].x, Is.EqualTo(4f).Within(0.02f));
            Assert.That(initialPoints[0].y, Is.EqualTo(2f).Within(0.02f));
            Assert.That(initialPoints[0].z, Is.EqualTo(7f).Within(0.02f));
            Assert.That(initialData[0].w, Is.GreaterThanOrEqualTo(0.7f));

            ContinuousGrassTestMover mover = source.AddComponent<ContinuousGrassTestMover>();
            mover.Speed = 6f;
            yield return new WaitForSeconds(0.12f);

            Vector4[] movedPoints = Shader.GetGlobalVectorArray(InteractionPointsId);
            Vector4[] movedData = Shader.GetGlobalVectorArray(InteractionDataId);
            Assert.That(movedPoints[0].x, Is.GreaterThan(4.2f));
            Assert.That(movedData[0].x, Is.GreaterThan(0.45f));
            Assert.That(movedData[0].x, Is.LessThan(0.95f));
            Assert.That(movedData[0].z, Is.GreaterThan(0.05f));
            Assert.That(movedData[0].z, Is.LessThan(0.55f));
            Assert.That(movedData[0].w, Is.GreaterThan(0.7f));

            float movedDirectionX = movedData[0].x;
            float movedDirectionZ = movedData[0].z;
            float movedPressure = movedData[0].w;

            mover.Speed = 0f;
            source.transform.forward = Vector3.forward;
            yield return new WaitForSeconds(0.12f);

            Vector4 stationaryData = Shader.GetGlobalVectorArray(InteractionDataId)[0];
            Assert.That(GetActiveInteractionCount(), Is.EqualTo(1));
            Assert.That(stationaryData.x, Is.GreaterThan(movedDirectionX));
            Assert.That(stationaryData.z, Is.LessThan(movedDirectionZ));
            Assert.That(stationaryData.w, Is.GreaterThanOrEqualTo(0.7f));
            Assert.That(stationaryData.w, Is.LessThan(movedPressure));

            source.SetActive(false);
            yield return null;

            Assert.That(GetActiveInteractionCount(), Is.EqualTo(0));
            Assert.That(Shader.GetGlobalFloat(InteractionCountId), Is.EqualTo(0f).Within(0.001f));
            Assert.That(Shader.GetGlobalVectorArray(InteractionDataId)[0], Is.EqualTo(Vector4.zero));
        }

        [UnityTest]
        public IEnumerator GrassInteractionSmoothingContinuesWhenGameTimeIsPaused()
        {
            float originalTimeScale = Time.timeScale;
            Time.timeScale = 1f;

            try
            {
                GameObject source = CreateSource(Vector3.forward, 0.7f, 0f, new Vector3(4f, 2f, 7f));
                yield return new WaitForSecondsRealtime(0.12f);

                Vector4 initialPoint = Shader.GetGlobalVectorArray(InteractionPointsId)[0];
                source.transform.position += Vector3.right;
                Time.timeScale = 0f;
                yield return null;

                Vector4 pausedPoint = Shader.GetGlobalVectorArray(InteractionPointsId)[0];
                float targetX = source.transform.position.x;
                Assert.That(pausedPoint.x, Is.GreaterThan(initialPoint.x + 0.01f));
                Assert.That(pausedPoint.x, Is.LessThan(targetX - 0.01f));
            }
            finally
            {
                Time.timeScale = originalTimeScale;
            }
        }

        [UnityTest]
        public IEnumerator GrassPressesSmoothlyAndKeepsMovingTrailRecovering()
        {
            GameObject source = CreateSource(Vector3.forward, 1f, 0f, Vector3.zero);

            yield return new WaitForSecondsRealtime(0.05f);
            float firstPressure = GetMaximumPressure();

            yield return new WaitForSecondsRealtime(0.1f);
            float middlePressure = GetMaximumPressure();
            Assert.That(middlePressure, Is.GreaterThan(firstPressure));

            float earlyPressure = middlePressure;
            Assert.That(earlyPressure, Is.GreaterThan(0.1f));
            Assert.That(earlyPressure, Is.LessThan(0.95f));

            yield return new WaitForSecondsRealtime(0.3f);

            float pressedPressure = GetMaximumPressure();
            Vector4 initialPoint = Shader.GetGlobalVectorArray(InteractionPointsId)[0];
            Assert.That(pressedPressure, Is.GreaterThan(0.95f));

            source.transform.position += Vector3.right;
            yield return new WaitForSecondsRealtime(0.12f);

            Vector4[] points = Shader.GetGlobalVectorArray(InteractionPointsId);
            Vector4[] data = Shader.GetGlobalVectorArray(InteractionDataId);
            int activeInteractionCount = GetActiveInteractionCount();
            Assert.That(activeInteractionCount, Is.GreaterThanOrEqualTo(2));

            bool oldPositionStillPressed = false;
            for (int sampleIndex = 0; sampleIndex < activeInteractionCount; sampleIndex++)
            {
                if (Mathf.Abs(points[sampleIndex].x - initialPoint.x) < 0.1f && data[sampleIndex].w > 0.5f)
                {
                    oldPositionStillPressed = true;
                    break;
                }
            }

            Assert.That(oldPositionStillPressed, Is.True);

            source.transform.GetChild(0).gameObject.SetActive(false);
            yield return new WaitForSecondsRealtime(0.2f);

            float pressureAfterHalfSecond = FindPressureNearPoint(initialPoint);
            Assert.That(GetActiveInteractionCount(), Is.GreaterThanOrEqualTo(1));
            Assert.That(pressureAfterHalfSecond, Is.GreaterThan(0.5f));

            yield return new WaitForSecondsRealtime(5f);

            float pressureAfterFiveSeconds = FindPressureNearPoint(initialPoint);
            Assert.That(pressureAfterFiveSeconds, Is.GreaterThan(0.1f));
            Assert.That(pressureAfterFiveSeconds, Is.LessThan(pressureAfterHalfSecond));
        }

        [UnityTest]
        public IEnumerator InteractionFieldKeepsStrongestSamplesAndCleansUpAfterRepeatedLifecycle()
        {
            for (int sourceIndex = 0; sourceIndex < 40; sourceIndex++)
            {
                float pressure = 0.1f + sourceIndex * 0.02f;
                CreateSource(Vector3.forward, pressure, 0f, new Vector3(sourceIndex * 2f, 0f, 0f));
            }

            yield return new WaitForSeconds(0.16f);

            AssertPublishedStressField();

            for (int sourceIndex = 0; sourceIndex < _sources.Count; sourceIndex++)
            {
                _sources[sourceIndex].SetActive(false);
            }

            yield return null;

            Assert.That(GetActiveInteractionCount(), Is.EqualTo(0));
            Assert.That(Shader.GetGlobalFloat(InteractionCountId), Is.EqualTo(0f).Within(0.001f));

            for (int sourceIndex = 0; sourceIndex < _sources.Count; sourceIndex++)
            {
                _sources[sourceIndex].SetActive(true);
            }

            yield return new WaitForSeconds(0.16f);

            AssertPublishedStressField();
        }

        private GameObject CreateSource(Vector3 forward, float standingPressure, float movementPressure, Vector3 position)
        {
            int sensorLayer = LayerMask.NameToLayer("RobotGroundSensor");
            Assert.That(sensorLayer, Is.GreaterThanOrEqualTo(0));

            GameObject source = new GameObject("GrassInteractionSource");
            source.SetActive(false);
            source.transform.position = position;
            source.transform.forward = forward;

            GameObject contactObject = new GameObject("GroundContact_Left");
            contactObject.layer = sensorLayer;
            contactObject.transform.SetParent(source.transform, false);
            BoxCollider contact = contactObject.AddComponent<BoxCollider>();
            contact.isTrigger = true;
            contact.size = Vector3.one;

            Component interaction = source.AddComponent(FindGameType(InteractionTypeName));
            SetPrivateField(interaction, "standingPressure", standingPressure);
            SetPrivateField(interaction, "movementPressure", movementPressure);
            SetPrivateField(interaction, "scanInterval", 0.01f);

            source.SetActive(true);
            _sources.Add(source);
            return source;
        }

        private static void AssertPublishedStressField()
        {
            Assert.That(GetActiveInteractionCount(), Is.EqualTo(MaxInteractions));
            Assert.That(Shader.GetGlobalFloat(InteractionCountId), Is.EqualTo(MaxInteractions).Within(0.001f));

            Vector4[] data = Shader.GetGlobalVectorArray(InteractionDataId);
            Assert.That(data, Is.Not.Null);
            Assert.That(data.Length, Is.GreaterThanOrEqualTo(MaxInteractions));

            float expectedMinimumPressure = 0.1f + 8f * 0.02f;
            float highestPublishedPressure = 0f;
            for (int sampleIndex = 0; sampleIndex < MaxInteractions; sampleIndex++)
            {
                Assert.That(data[sampleIndex].w, Is.GreaterThanOrEqualTo(expectedMinimumPressure - 0.001f));
                highestPublishedPressure = Mathf.Max(highestPublishedPressure, data[sampleIndex].w);
            }

            Assert.That(highestPublishedPressure, Is.GreaterThan(0.85f));
        }

        private static int GetActiveInteractionCount()
        {
            Type emitterType = FindGameType(EmitterTypeName);
            return (int)emitterType.GetProperty("ActiveInteractionCount").GetValue(null, null);
        }

        private static float GetMaximumPressure()
        {
            int interactionCount = GetActiveInteractionCount();
            Vector4[] data = Shader.GetGlobalVectorArray(InteractionDataId);
            float maximumPressure = 0f;
            for (int interactionIndex = 0; interactionIndex < interactionCount && interactionIndex < data.Length; interactionIndex++)
            {
                maximumPressure = Mathf.Max(maximumPressure, data[interactionIndex].w);
            }

            return maximumPressure;
        }

        private static float FindPressureNearPoint(Vector4 targetPoint)
        {
            int interactionCount = GetActiveInteractionCount();
            Vector4[] points = Shader.GetGlobalVectorArray(InteractionPointsId);
            Vector4[] data = Shader.GetGlobalVectorArray(InteractionDataId);
            float maximumPressure = 0f;
            for (int interactionIndex = 0; interactionIndex < interactionCount && interactionIndex < points.Length; interactionIndex++)
            {
                Vector3 offset = new Vector3(
                    points[interactionIndex].x - targetPoint.x,
                    0f,
                    points[interactionIndex].z - targetPoint.z);
                if (offset.sqrMagnitude < 0.2f * 0.2f)
                {
                    maximumPressure = Mathf.Max(maximumPressure, data[interactionIndex].w);
                }
            }

            return maximumPressure;
        }

        private static void SetPrivateField(Component component, string fieldName, object value)
        {
            FieldInfo field = component.GetType().GetField(fieldName, BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.That(field, Is.Not.Null, fieldName);
            field.SetValue(component, value);
        }

        private static Type FindGameType(string fullName)
        {
            Assembly[] assemblies = AppDomain.CurrentDomain.GetAssemblies();
            for (int assemblyIndex = 0; assemblyIndex < assemblies.Length; assemblyIndex++)
            {
                Type type = assemblies[assemblyIndex].GetType(fullName);
                if (type != null)
                {
                    return type;
                }
            }

            Assert.Fail($"Game type '{fullName}' was not found.");
            return null;
        }
    }

    internal sealed class ContinuousGrassTestMover : MonoBehaviour
    {
        public float Speed { get; set; }

        private void Update()
        {
            transform.position += Vector3.right * (Speed * Time.deltaTime);
        }
    }
}
