using System.Collections;
using System.Reflection;
using System;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace RAV.Gameplay.Tests
{
    public sealed class GrassGroundContactPlayModeTests
    {
        private GameObject _patchObject;
        private GameObject _robotObject;

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            if (_robotObject != null)
            {
                UnityEngine.Object.Destroy(_robotObject);
            }

            if (_patchObject != null)
            {
                UnityEngine.Object.Destroy(_patchObject);
            }

            yield return null;
        }

        [UnityTest]
        public IEnumerator GroundContactPressesGrassAndRecoversAfterLeaving()
        {
            int grassLayer = LayerMask.NameToLayer("GrassInteraction");
            int sensorLayer = LayerMask.NameToLayer("RobotGroundSensor");
            Assert.That(grassLayer, Is.GreaterThanOrEqualTo(0));
            Assert.That(sensorLayer, Is.GreaterThanOrEqualTo(0));

            _patchObject = new GameObject("GrassPatch");
            _patchObject.layer = grassLayer;
            BoxCollider patchCollider = _patchObject.AddComponent<BoxCollider>();
            patchCollider.isTrigger = true;
            patchCollider.size = new Vector3(4f, 1f, 4f);
            Component patch = _patchObject.AddComponent(FindGameType("RAV.Scripts.Gameplay.Grass.GrassPatchReaction"));

            _robotObject = new GameObject("Robot");
            GameObject contactObject = new GameObject("GroundContact_Left");
            contactObject.layer = sensorLayer;
            contactObject.transform.SetParent(_robotObject.transform);
            BoxCollider contact = contactObject.AddComponent<BoxCollider>();
            contact.isTrigger = true;
            contact.size = Vector3.one;
            Component interaction = _robotObject.AddComponent(FindGameType("RAV.Scripts.Gameplay.Grass.GroundContactGrassInteraction"));
            SetLegacyPatchReactions(interaction, true);

            yield return null;
            yield return null;

            Array contacts = (Array)interaction.GetType().GetProperty("GroundContacts").GetValue(interaction, null);
            Assert.That(contacts, Has.Length.EqualTo(1));
            Assert.That(GetCurrentPressure(patch), Is.GreaterThan(0f));
            Assert.That(GetActiveInteractionCount(), Is.GreaterThan(0));

            _robotObject.transform.position = new Vector3(10f, 0f, 0f);
            float pressureBeforeRecovery = GetCurrentPressure(patch);
            yield return new WaitForSeconds(0.5f);

            Assert.That(GetCurrentPressure(patch), Is.LessThan(pressureBeforeRecovery));

            UnityEngine.Object.Destroy(_robotObject);
            _robotObject = null;
            yield return null;
            Assert.That(GetActiveInteractionCount(), Is.EqualTo(0));
        }

        private static float GetCurrentPressure(Component patch)
        {
            return (float)patch.GetType().GetProperty("CurrentPressure").GetValue(patch, null);
        }

        private static int GetActiveInteractionCount()
        {
            Type emitterType = FindGameType("RAV.Scripts.Gameplay.Grass.TerrainGrassInteractionEmitter");
            return (int)emitterType.GetProperty("ActiveInteractionCount").GetValue(null, null);
        }

        private static void SetLegacyPatchReactions(Component interaction, bool enabled)
        {
            FieldInfo field = interaction.GetType().GetField(
                "enableLegacyPatchReactions",
                BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.That(field, Is.Not.Null);
            field.SetValue(interaction, enabled);
        }

        private static System.Type FindGameType(string fullName)
        {
            Assembly[] assemblies = System.AppDomain.CurrentDomain.GetAssemblies();
            for (int i = 0; i < assemblies.Length; i++)
            {
                System.Type type = assemblies[i].GetType(fullName);
                if (type != null)
                {
                    return type;
                }
            }

            Assert.Fail($"Game type '{fullName}' was not found.");
            return null;
        }
    }
}
