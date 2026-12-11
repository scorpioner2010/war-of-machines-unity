using System;
using System.Collections;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
#if UNITY_EDITOR
using UnityEditor;
#endif

namespace RAV.Tests.PlayMode
{
    public sealed class HangarRobotAutonomousMovementPlayModeTests
    {
        private GameObject _controllerObject;
        private GameObject _vehicleObject;
        private GameObject _groundObject;
        private GameObject _prefabVehicleObject;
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
            if (_controllerObject != null)
            {
                UnityEngine.Object.DestroyImmediate(_controllerObject);
            }

            if (_vehicleObject != null)
            {
                UnityEngine.Object.DestroyImmediate(_vehicleObject);
            }

            if (_prefabVehicleObject != null)
            {
                UnityEngine.Object.DestroyImmediate(_prefabVehicleObject);
            }

            if (_groundObject != null)
            {
                UnityEngine.Object.DestroyImmediate(_groundObject);
            }

            if (_settingsObject != null)
            {
                UnityEngine.Object.DestroyImmediate(_settingsObject);
            }

            SetStaticField(FindType("RAV.Scripts.Client.ClientSettings"), "In", _previousSettings);
            yield return null;
        }

        [UnityTest]
        public IEnumerator AutonomousCommandsMoveMenuVehicleThroughCharacterController()
        {
            object settings = CreateDeterministicSettings();
            Type rootType = FindType("RAV.Scripts.Gameplay.Robots.VehicleRoot");
            Type inputType = FindType("RAV.Scripts.Gameplay.Robots.VehicleInputController");
            Type movementType = FindType("RAV.Scripts.Gameplay.Robots.VehicleMovementController");
            Type autonomousType = FindType("RAV.Scripts.UI.MainMenu.HangarRobotAutonomousController");
            Assert.IsNotNull(rootType);
            Assert.IsNotNull(inputType);
            Assert.IsNotNull(movementType);
            Assert.IsNotNull(autonomousType);

            _vehicleObject = new GameObject("AutonomousHangarVehicle");
            _vehicleObject.SetActive(false);
            Component input = _vehicleObject.AddComponent(inputType);
            CharacterController characterController = _vehicleObject.AddComponent<CharacterController>();
            Component movement = _vehicleObject.AddComponent(movementType);
            Behaviour movementBehaviour = (Behaviour)movement;
            movementBehaviour.enabled = false;
            Type networkObjectType = Type.GetType("FishNet.Object.NetworkObject, FishNet.Runtime");
            Assert.IsNotNull(networkObjectType);
            Component networkObject = _vehicleObject.AddComponent(networkObjectType);
            Component vehicleRoot = _vehicleObject.AddComponent(rootType);
            SetField(vehicleRoot, "networkObject", networkObject);
            SetField(vehicleRoot, "inputManager", input);
            SetField(vehicleRoot, "objectMover", movement);
            SetField(input, "vehicleRoot", vehicleRoot);
            SetField(movement, "vehicleRoot", vehicleRoot);
            SetField(movement, "controller", characterController);
            InvokeInstance(movement, "SetVehicleRoot", vehicleRoot);
            SetProperty(vehicleRoot, "IsMenu", true);
            _vehicleObject.SetActive(true);
            movementBehaviour.enabled = true;
            Assert.IsTrue((bool)GetProperty(vehicleRoot, "IsMenu"));
            Assert.IsNotNull(GetField(vehicleRoot, "inputManager"));
            Assert.AreSame(vehicleRoot, GetField(movement, "vehicleRoot"));
            Assert.AreSame(characterController, GetField(movement, "controller"));
            Assert.IsTrue(characterController.enabled);
            Assert.IsTrue(_vehicleObject.activeInHierarchy);

            _controllerObject = new GameObject("HangarRobotAutonomousController");
            Component autonomous = _controllerObject.AddComponent(autonomousType);
            Vector3 startPosition = _vehicleObject.transform.position;

            InvokeInstance(autonomous, "Play", vehicleRoot);
            Assert.IsTrue((bool)GetProperty(autonomous, "IsPlaying"));
            InvokeInstance(autonomous, "Update");
            Assert.Greater(((Vector2)GetProperty(input, "Move")).magnitude, 0.001f);
            InvokeInstance(movement, "SimulateMovement", 0.1f);
            Assert.Greater((float)GetProperty(movement, "CurrentForwardSpeed"), 0f);
            yield return new WaitForSecondsRealtime(0.12f);

            Vector3 horizontalDisplacement = _vehicleObject.transform.position - startPosition;
            horizontalDisplacement.y = 0f;
            Assert.Greater(horizontalDisplacement.magnitude, 0.001f);

            InvokeInstance(autonomous, "Stop");
            yield return null;

            Assert.That(((Vector2)GetProperty(input, "Move")).sqrMagnitude, Is.EqualTo(0f).Within(0.0001f));
        }

        [UnityTest]
        public IEnumerator MenuVehicleSnapsItsCharacterControllerToGround()
        {
            CreateDeterministicSettings();
            Type rootType = FindType("RAV.Scripts.Gameplay.Robots.VehicleRoot");
            Type inputType = FindType("RAV.Scripts.Gameplay.Robots.VehicleInputController");
            Type movementType = FindType("RAV.Scripts.Gameplay.Robots.VehicleMovementController");

            _groundObject = GameObject.CreatePrimitive(PrimitiveType.Cube);
            _groundObject.name = "HangarGround";
            _groundObject.layer = LayerMask.NameToLayer("Ground");
            if (_groundObject.layer < 0)
            {
                _groundObject.layer = 3;
            }

            _groundObject.transform.position = new Vector3(0f, -0.05f, 0f);
            _groundObject.transform.localScale = new Vector3(8f, 0.1f, 8f);

            _vehicleObject = new GameObject("GroundedHangarVehicle");
            _vehicleObject.transform.position = new Vector3(0f, -1f, 0f);
            _vehicleObject.SetActive(false);
            Component input = _vehicleObject.AddComponent(inputType);
            CharacterController characterController = _vehicleObject.AddComponent<CharacterController>();
            characterController.height = 2f;
            characterController.radius = 0.5f;
            Component movement = _vehicleObject.AddComponent(movementType);
            Behaviour movementBehaviour = (Behaviour)movement;
            movementBehaviour.enabled = false;
            Component networkObject = _vehicleObject.AddComponent(Type.GetType("FishNet.Object.NetworkObject, FishNet.Runtime"));
            Component vehicleRoot = _vehicleObject.AddComponent(rootType);
            SetField(vehicleRoot, "networkObject", networkObject);
            SetField(vehicleRoot, "inputManager", input);
            SetField(vehicleRoot, "objectMover", movement);
            SetField(input, "vehicleRoot", vehicleRoot);
            SetField(movement, "vehicleRoot", vehicleRoot);
            SetField(movement, "controller", characterController);
            InvokeInstance(movement, "SetVehicleRoot", vehicleRoot);
            SetProperty(vehicleRoot, "IsMenu", true);
            _vehicleObject.SetActive(true);
            movementBehaviour.enabled = true;
            InvokeInstance(vehicleRoot, "Init", true);
            Physics.SyncTransforms();

            bool snapped = (bool)InvokeInstance(movement, "SnapMenuVehicleToGround");

            Assert.IsTrue(snapped);
            Assert.That(characterController.bounds.min.y, Is.EqualTo(0f).Within(0.01f));
            yield return null;
        }

#if UNITY_EDITOR
        [UnityTest]
        public IEnumerator TrackedVehicleUsesMenuTurnInputForTracksAndWheels()
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/Game/Content/Robots/IronAlliance/IA_L2_Guardian/TZ-42.prefab");
            Assert.IsNotNull(prefab);

            _prefabVehicleObject = UnityEngine.Object.Instantiate(prefab);
            _prefabVehicleObject.SetActive(false);
            Component vehicleRoot = _prefabVehicleObject.GetComponent(FindType("RAV.Scripts.Gameplay.Robots.VehicleRoot"));
            Component input = GetField(vehicleRoot, "inputManager") as Component;
            Component animator = GetField(vehicleRoot, "trackedVehicleAnimator") as Component;
            Assert.IsNotNull(vehicleRoot);
            Assert.IsNotNull(input);
            Assert.IsNotNull(animator);

            InvokeInstance(vehicleRoot, "DestroyConfiguredMenuStripComponents");
            yield return null;
            _prefabVehicleObject.SetActive(true);

            SetField(vehicleRoot, "health", null);
            SetProperty(vehicleRoot, "IsMenu", true);
            InvokeInstance(vehicleRoot, "Init", true);
            Component movement = GetField(vehicleRoot, "objectMover") as Component;
            if (movement is Behaviour movementBehaviour)
            {
                movementBehaviour.enabled = false;
            }

            yield return null;
            Assert.IsTrue(((Behaviour)animator).enabled);
            Assert.IsTrue(
                animator.gameObject.activeInHierarchy,
                $"animator={animator.name}, animatorSelf={animator.gameObject.activeSelf}, root={vehicleRoot.name}, rootSelf={vehicleRoot.gameObject.activeSelf}");

            Quaternion initialVehicleRotation = ((Component)vehicleRoot).transform.rotation;
            InvokeInstance(input, "SetMenuInput", new Vector2(1f, 0f));
            InvokeInstance(movement, "SimulateMovement", 0.1f);
            Assert.Greater(
                Quaternion.Angle(initialVehicleRotation, ((Component)vehicleRoot).transform.rotation),
                0.01f,
                "Menu turn must rotate the vehicle root through VehicleMovementController.");

            Array wheels = (Array)GetField(animator, "leftWheels");
            Assert.Greater(wheels.Length, 0);
            object wheel = wheels.GetValue(0);
            Transform wheelTransform = (Transform)wheel.GetType()
                .GetField("transform", BindingFlags.Public | BindingFlags.Instance)
                .GetValue(wheel);
            Material leftTrackMaterial = ((Renderer[])GetField(animator, "trackRenderers"))[0].material;
            Quaternion initialWheelRotation = wheelTransform.localRotation;
            Vector2 initialTrackOffset = leftTrackMaterial.mainTextureOffset;

            InvokeInstance(input, "SetMenuInput", new Vector2(1f, 0f));
            Assert.That(((Vector2)GetProperty(input, "AnimMove")).x, Is.EqualTo(1f).Within(0.001f));
            InvokeInstance(animator, "Update");
            yield return new WaitForSecondsRealtime(0.15f);

            Assert.Greater(Quaternion.Angle(initialWheelRotation, wheelTransform.localRotation), 0.01f);
            Assert.Greater(Vector2.Distance(initialTrackOffset, leftTrackMaterial.mainTextureOffset), 0.0001f);
        }

        [UnityTest]
        public IEnumerator WalkerVehicleUsesMenuTurnInputForLegAnimation()
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/Game/Content/Robots/NovaSyndicate/NV_L2_Scout/N-17.prefab");
            Assert.IsNotNull(prefab);

            _prefabVehicleObject = UnityEngine.Object.Instantiate(prefab);
            _prefabVehicleObject.SetActive(false);
            Component vehicleRoot = _prefabVehicleObject.GetComponent(FindType("RAV.Scripts.Gameplay.Robots.VehicleRoot"));
            Component input = GetField(vehicleRoot, "inputManager") as Component;
            Component animator = GetField(vehicleRoot, "walkerAnimationController") as Component;
            Assert.IsNotNull(vehicleRoot);
            Assert.IsNotNull(input);
            Assert.IsNotNull(animator);

            InvokeInstance(vehicleRoot, "DestroyConfiguredMenuStripComponents");
            yield return null;
            _prefabVehicleObject.SetActive(true);

            SetField(vehicleRoot, "health", null);
            SetProperty(vehicleRoot, "IsMenu", true);
            InvokeInstance(vehicleRoot, "Init", true);
            Component movement = GetField(vehicleRoot, "objectMover") as Component;
            if (movement is Behaviour movementBehaviour)
            {
                movementBehaviour.enabled = false;
            }

            yield return null;

            object leftFoot = GetField(animator, "leftFoot");
            Transform footTransform = (Transform)leftFoot.GetType()
                .GetField("transform", BindingFlags.Public | BindingFlags.Instance)
                .GetValue(leftFoot);
            Vector3 initialFootPosition = footTransform.localPosition;

            InvokeInstance(input, "SetMenuInput", new Vector2(1f, 0f));
            yield return new WaitForSecondsRealtime(0.15f);

            Assert.Greater(Vector3.Distance(initialFootPosition, footTransform.localPosition), 0.001f);
        }
#endif

        private object CreateDeterministicSettings()
        {
            Type settingsType = FindType("RAV.Scripts.Client.ClientSettings");
            _settingsObject = new GameObject("HangarRobotAutonomousMovementSettings");
            Component settings = _settingsObject.AddComponent(settingsType);
            object runtime = GetField(settings, "gameplayRuntime");
            SetField(runtime, "hangarRobotAutonomousMovementEnabled", true);
            SetField(runtime, "hangarRobotAutonomousMovementDelayMinSeconds", 0f);
            SetField(runtime, "hangarRobotAutonomousMovementDelayMaxSeconds", 0f);
            SetField(runtime, "hangarRobotAutonomousMovementDurationSeconds", 0.3f);
            SetField(runtime, "hangarRobotAutonomousMovementForwardInput", 0.35f);
            SetField(runtime, "hangarRobotAutonomousMovementTurnInput", 0.2f);
            SetField(runtime, "hangarRobotAutonomousMovementMaxDistance", 0.75f);
            InvokeInstance(runtime, "Validate");
            SetStaticField(settingsType, "In", settings);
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

        private static object GetProperty(object target, string propertyName)
        {
            PropertyInfo property = target.GetType().GetProperty(
                propertyName,
                BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            Assert.IsNotNull(property, "Missing property " + propertyName + ".");
            return property.GetValue(target);
        }

        private static void SetProperty(object target, string propertyName, object value)
        {
            PropertyInfo property = target.GetType().GetProperty(
                propertyName,
                BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            Assert.IsNotNull(property, "Missing property " + propertyName + ".");
            property.SetValue(target, value);
        }

        private static object InvokeInstance(object target, string methodName, params object[] args)
        {
            MethodInfo method = null;
            MethodInfo[] methods = target.GetType().GetMethods(
                BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            for (int i = 0; i < methods.Length; i++)
            {
                MethodInfo candidate = methods[i];
                if (candidate.Name == methodName && candidate.GetParameters().Length == args.Length)
                {
                    method = candidate;
                    break;
                }
            }

            Assert.IsNotNull(method, "Missing method " + methodName + ".");
            try
            {
                return method.Invoke(target, args);
            }
            catch (TargetInvocationException exception) when (exception.InnerException != null)
            {
                throw exception.InnerException;
            }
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
