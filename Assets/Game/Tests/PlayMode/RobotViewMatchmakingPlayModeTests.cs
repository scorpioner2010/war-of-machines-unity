using System;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

namespace RAV.Tests.PlayMode
{
    public sealed class RobotViewMatchmakingPlayModeTests
    {
        private GameObject _generatorObject;

        [TearDown]
        public void TearDown()
        {
            if (_generatorObject != null)
            {
                UnityEngine.Object.DestroyImmediate(_generatorObject);
            }
        }

        [Test]
        public void MatchmakingDisablesGeneratorAndRestoresPreviousActiveState()
        {
            Type robotViewType = FindType("RAV.Scripts.UI.MainMenu.RobotView");
            Assert.IsNotNull(robotViewType);

            _generatorObject = new GameObject("RobotViewGeneratorMatchmakingRegression");
            _generatorObject.AddComponent(robotViewType);

            RaiseMenuEvent("OnEnable", "Matchmaking");
            Assert.IsFalse(_generatorObject.activeSelf);

            RaiseMenuEvent("OnEnable", "MainMenu");
            Assert.IsTrue(_generatorObject.activeSelf);

            RaiseMenuEvent("OnEnable", "Matchmaking");
            RaiseMenuEvent("OnDisable", "Matchmaking");
            Assert.IsTrue(_generatorObject.activeSelf);

            _generatorObject.SetActive(false);
            RaiseMenuEvent("OnEnable", "Matchmaking");
            RaiseMenuEvent("OnEnable", "MainMenu");
            Assert.IsFalse(_generatorObject.activeSelf);
        }

        [Test]
        public void GameplayHidingCannotBeUndoneWhenMatchmakingCloses()
        {
            Type robotViewType = FindType("RAV.Scripts.UI.MainMenu.RobotView");
            Assert.IsNotNull(robotViewType);

            _generatorObject = new GameObject("RobotViewGameplayTransitionRegression");
            Component robotView = _generatorObject.AddComponent(robotViewType);
            GameObject platform = new GameObject("RobotPlatform");
            platform.transform.SetParent(_generatorObject.transform, false);
            SetField(robotView, "rootSpawnPlace", platform);

            RaiseMenuEvent("OnEnable", "Matchmaking");
            Assert.IsFalse(platform.activeSelf);

            InvokeStaticMethod(robotViewType, "HideForGameplay");
            RaiseMenuEvent("OnDisable", "Matchmaking");

            Assert.IsFalse(platform.activeSelf);
        }

        private static Type FindType(string typeName)
        {
            return Type.GetType(typeName + ", Assembly-CSharp");
        }

        private static void RaiseMenuEvent(string eventName, string menuName)
        {
            Type menuManagerType = FindType("RAV.Scripts.MenuController.MenuManager");
            Type menuType = FindType("RAV.Scripts.MenuController.MenuType");
            Assert.IsNotNull(menuManagerType);
            Assert.IsNotNull(menuType);

            FieldInfo eventField = menuManagerType.GetField(
                eventName,
                BindingFlags.Public | BindingFlags.Static);
            Assert.IsNotNull(eventField, "Missing menu event " + eventName + ".");

            Delegate callback = eventField.GetValue(null) as Delegate;
            Assert.IsNotNull(callback, "No subscriber for menu event " + eventName + ".");

            object menuValue = Enum.Parse(menuType, menuName);
            callback.DynamicInvoke(menuValue);
        }

        private static void InvokeStaticMethod(Type type, string methodName, params object[] args)
        {
            MethodInfo method = type.GetMethod(
                methodName,
                BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
            Assert.IsNotNull(method, "Missing method " + methodName + ".");
            method.Invoke(null, args);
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
