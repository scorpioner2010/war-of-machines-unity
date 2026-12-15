using NUnit.Framework;
using RAV.Scripts.Gameplay.Grass;
using UnityEditor;
using UnityEngine;

namespace RAV.Editor.Tests
{
    public sealed class GroundContactGrassInteractionEditModeTests
    {
        private static readonly string[] RobotPrefabPaths =
        {
            "Assets/Game/Content/Robots/IronAlliance/IA_L1_Starter/TZ-18.prefab",
            "Assets/Game/Content/Robots/IronAlliance/IA_L2_Colossus/YUG Titan.prefab",
            "Assets/Game/Content/Robots/IronAlliance/IA_L2_Guardian/TZ-42.prefab",
            "Assets/Game/Content/Robots/IronAlliance/IA_L2_Scout/TZ-23 101F.prefab",
            "Assets/Game/Content/Robots/NovaSyndicate/NV_L1_Starter/N-16 Whitecap.prefab",
            "Assets/Game/Content/Robots/NovaSyndicate/NV_L2_Colossus/Cormorant 8C.prefab",
            "Assets/Game/Content/Robots/NovaSyndicate/NV_L2_Guardian/ARGUS-7B.prefab",
            "Assets/Game/Content/Robots/NovaSyndicate/NV_L2_Scout/N-17.prefab"
        };

        [Test]
        public void RegisteredRobotGroundContactsAreSensorOnlyAndConfigured()
        {
            int sensorLayer = LayerMask.NameToLayer("RobotGroundSensor");
            Assert.That(sensorLayer, Is.GreaterThanOrEqualTo(0));

            for (int i = 0; i < RobotPrefabPaths.Length; i++)
            {
                GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(RobotPrefabPaths[i]);
                Assert.That(prefab, Is.Not.Null, RobotPrefabPaths[i]);

                GroundContactGrassInteraction interaction = prefab.GetComponent<GroundContactGrassInteraction>();
                Assert.That(interaction, Is.Not.Null, RobotPrefabPaths[i]);

                BoxCollider[] contacts = interaction.GroundContacts;
                Assert.That(contacts, Is.Not.Null);
                Assert.That(contacts.Length, Is.GreaterThan(0), RobotPrefabPaths[i]);

                for (int contactIndex = 0; contactIndex < contacts.Length; contactIndex++)
                {
                    BoxCollider contact = contacts[contactIndex];
                    Assert.That(contact, Is.Not.Null, RobotPrefabPaths[i]);
                    Assert.That(contact.isTrigger, Is.True, contact.name);
                    Assert.That(contact.gameObject.layer, Is.EqualTo(sensorLayer), contact.name);
                    Assert.That(contact.GetComponent<Rigidbody>(), Is.Null, contact.name);
                    Assert.That(contact.GetComponent<MeshCollider>(), Is.Null, contact.name);
                }
            }
        }

        [Test]
        public void GrassPatchReactionAcceptsPressureWithoutPhysicsComponents()
        {
            GameObject patchObject = new GameObject("GrassPatchReactionTest");
            try
            {
                GrassPatchReaction reaction = patchObject.AddComponent<GrassPatchReaction>();
                reaction.ApplyPressure(Vector3.forward, 1f);

                Assert.That(reaction.CurrentPressure, Is.EqualTo(1f).Within(0.001f));
                Assert.That(patchObject.GetComponent<Rigidbody>(), Is.Null);
                Assert.That(patchObject.GetComponent<MeshCollider>(), Is.Null);
            }
            finally
            {
                Object.DestroyImmediate(patchObject);
            }
        }
    }
}
