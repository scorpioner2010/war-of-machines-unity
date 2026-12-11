using System;
using System.Collections;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace RAV.Tests.PlayMode
{
    public sealed class HangarRobotPresentationPlayModeTests
    {
        private GameObject _presentationObject;
        private GameObject _spawnPointObject;
        private GameObject _vehicleObject;
        private GameObject _settingsObject;
        private object _previousSettings;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            Type settingsType = FindType("RAV.Scripts.Client.ClientSettings");
            Assert.IsNotNull(settingsType);
            _previousSettings = GetStaticField(settingsType, "In");
            yield return null;
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            if (_presentationObject != null)
            {
                UnityEngine.Object.DestroyImmediate(_presentationObject);
            }

            if (_spawnPointObject != null)
            {
                UnityEngine.Object.DestroyImmediate(_spawnPointObject);
            }

            if (_vehicleObject != null)
            {
                UnityEngine.Object.DestroyImmediate(_vehicleObject);
            }

            if (_settingsObject != null)
            {
                UnityEngine.Object.DestroyImmediate(_settingsObject);
            }

            SetStaticField(FindType("RAV.Scripts.Client.ClientSettings"), "In", _previousSettings);
            yield return null;
        }

        [UnityTest]
        public IEnumerator SpawnBounceMovesAndRestoresSpawnPoint()
        {
            CreateDeterministicSettings();
            Component presentation = CreatePresentation(out Component vehicleRoot, out Transform spawnPoint);
            Vector3 basePosition = spawnPoint.localPosition;
            Quaternion baseRotation = spawnPoint.localRotation;

            InvokeInstance(presentation, "Play", vehicleRoot);
            yield return new WaitForSecondsRealtime(0.2f);

            Assert.Greater(spawnPoint.localPosition.y - basePosition.y, 0.001f);
            Assert.Less(Quaternion.Angle(spawnPoint.localRotation, baseRotation), 0.01f);

            yield return new WaitForSecondsRealtime(1.05f);

            Assert.Less(Vector3.Distance(spawnPoint.localPosition, basePosition), 0.0001f);
            Assert.Less(Quaternion.Angle(spawnPoint.localRotation, baseRotation), 0.01f);
        }

        [UnityTest]
        public IEnumerator IdleMotionMovesVisibleVehicleRootAndKeepsMechanicalTargetPose()
        {
            object settings = CreateDeterministicSettings();
            object runtime = GetField(settings, "gameplayRuntime");
            SetField(runtime, "hangarRobotIdleEnabled", true);
            SetField(runtime, "hangarRobotIdleDelayMinSeconds", 0f);
            SetField(runtime, "hangarRobotIdleDelayMaxSeconds", 0f);
            SetField(runtime, "hangarRobotIdleMotionDurationSeconds", 1f);
            SetField(runtime, "hangarRobotIdleBodyYawMinDegrees", 30f);
            SetField(runtime, "hangarRobotIdleBodyYawDegrees", 60f);
            SetField(runtime, "hangarRobotIdleTurretYawMinDegrees", 0f);
            SetField(runtime, "hangarRobotIdleTurretYawDegrees", 0f);
            SetField(runtime, "hangarRobotIdleGunPitchMinDegrees", 0f);
            SetField(runtime, "hangarRobotIdleGunPitchDegrees", 0f);
            InvokeInstance(runtime, "Validate");

            Component presentation = CreatePresentation(out Component vehicleRoot, out Transform spawnPoint);
            Quaternion baseRotation = vehicleRoot.transform.localRotation;

            InvokeInstance(presentation, "Play", vehicleRoot);
            yield return new WaitForSecondsRealtime(0.2f);

            Assert.Greater(Quaternion.Angle(vehicleRoot.transform.localRotation, baseRotation), 0.01f);

            SetField(runtime, "hangarRobotIdleDelayMinSeconds", 10f);
            SetField(runtime, "hangarRobotIdleDelayMaxSeconds", 10f);
            InvokeInstance(runtime, "Validate");

            yield return new WaitForSecondsRealtime(1.05f);

            float finalAngle = Quaternion.Angle(vehicleRoot.transform.localRotation, baseRotation);
            Assert.GreaterOrEqual(finalAngle, 30f);
            Quaternion heldRotation = vehicleRoot.transform.localRotation;
            yield return new WaitForSecondsRealtime(0.2f);

            Assert.Less(Quaternion.Angle(vehicleRoot.transform.localRotation, heldRotation), 0.01f);
            Assert.IsNotNull(spawnPoint);
        }

        private Component CreatePresentation(out Component vehicleRoot, out Transform spawnPoint)
        {
            Type presentationType = FindType("RAV.Scripts.UI.MainMenu.HangarRobotPresentation");
            Type vehicleRootType = FindType("RAV.Scripts.Gameplay.Robots.VehicleRoot");
            Assert.IsNotNull(presentationType);
            Assert.IsNotNull(vehicleRootType);

            _presentationObject = new GameObject("HangarRobotPresentationTest");
            Component presentation = _presentationObject.AddComponent(presentationType);

            _spawnPointObject = new GameObject("SpawnPoint");
            spawnPoint = _spawnPointObject.transform;
            spawnPoint.SetParent(_presentationObject.transform, false);
            spawnPoint.localPosition = new Vector3(0.4f, 1.2f, -0.7f);
            spawnPoint.localRotation = Quaternion.Euler(0f, 25f, 0f);
            SetField(presentation, "spawnPoint", spawnPoint);

            _vehicleObject = new GameObject("PreviewVehicle");
            _vehicleObject.transform.SetParent(spawnPoint, false);
            vehicleRoot = _vehicleObject.AddComponent(vehicleRootType);
            return presentation;
        }

        private object CreateDeterministicSettings()
        {
            Type settingsType = FindType("RAV.Scripts.Client.ClientSettings");
            _settingsObject = new GameObject("HangarRobotPresentationSettings");
            Component settings = _settingsObject.AddComponent(settingsType);
            object runtime = GetField(settings, "gameplayRuntime");
            SetField(runtime, "hangarRobotIdleEnabled", false);
            SetField(runtime, "hangarRobotSpawnBounceEnabled", true);
            SetField(runtime, "hangarRobotSpawnBounceDurationSeconds", 1f);
            SetField(runtime, "hangarRobotSpawnBounceHeight", 0.12f);
            InvokeInstance(runtime, "Validate");
            return settings;
        }

        private static Type FindType(string typeName)
        {
            return Type.GetType(typeName + ", Assembly-CSharp");
        }

        private static object GetStaticField(Type type, string fieldName)
        {
            FieldInfo field = type.GetField(fieldName, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
            Assert.IsNotNull(field, "Missing static field " + fieldName + ".");
            return field.GetValue(null);
        }

        private static void SetStaticField(Type type, string fieldName, object value)
        {
            FieldInfo field = type.GetField(fieldName, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
            Assert.IsNotNull(field, "Missing static field " + fieldName + ".");
            field.SetValue(null, value);
        }

        private static object GetField(object target, string fieldName)
        {
            FieldInfo field = target.GetType().GetField(
                fieldName,
                BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            Assert.IsNotNull(field, "Missing field " + fieldName + ".");
            return field.GetValue(target);
        }

        private static object InvokeInstance(object target, string methodName, params object[] args)
        {
            MethodInfo method = target.GetType().GetMethod(
                methodName,
                BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            Assert.IsNotNull(method, "Missing method " + methodName + ".");
            return method.Invoke(target, args);
        }

        private static void SetField(object target, string fieldName, object value)
        {
            FieldInfo field = target.GetType().GetField(
                fieldName,
                BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            Assert.IsNotNull(field, "Missing field " + fieldName + ".");
            field.SetValue(target, value);
        }
    }
}
