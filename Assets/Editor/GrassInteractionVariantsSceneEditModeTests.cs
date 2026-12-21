using System.Collections.Generic;
using NUnit.Framework;
using RAV.Scripts.Gameplay.Grass;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace RAV.Editor.Tests
{
    public sealed class GrassInteractionVariantsSceneEditModeTests
    {
        private const float ExpectedRecoveryDuration = 2f;

        private static readonly object[] SceneCases =
        {
            new object[]
            {
                "Assets/Game/Tests/Scenes/GrassInteraction/02_Independent_Variants/01_RenderTexture_GPU/TerrainGrassRenderTextureTestScene.unity",
                "TerrainGrassRenderTextureInteraction",
                false,
                ExpectedRecoveryDuration
            },
            new object[]
            {
                "Assets/Game/Tests/Scenes/GrassInteraction/02_Independent_Variants/02_ComputeField_GPU/TerrainGrassComputeFieldTestScene.unity",
                "TerrainGrassComputeFieldInteraction",
                false,
                180f
            },
            new object[]
            {
                "Assets/Game/Tests/Scenes/GrassInteraction/02_Independent_Variants/03_StructuredBuffer_GPU/TerrainGrassStructuredBufferTestScene.unity",
                "TerrainGrassStructuredBufferInteraction",
                false,
                ExpectedRecoveryDuration
            },
            new object[]
            {
                "Assets/Game/Tests/Scenes/GrassInteraction/02_Independent_Variants/04_CpuGrid_Burst/TerrainGrassCpuGridTestScene.unity",
                "TerrainGrassCpuGridInteraction",
                false,
                ExpectedRecoveryDuration
            },
            new object[]
            {
                "Assets/Game/Tests/Scenes/GrassInteraction/02_Independent_Variants/05_PerBladePhysics_Comparison/TerrainGrassPerBladePhysicsTestScene.unity",
                "TerrainGrassPerBladePhysicsInteraction",
                true,
                ExpectedRecoveryDuration
            }
        };

        [TestCaseSource(nameof(SceneCases))]
        public void VariantSceneHasOneBladeOneSensorAndOnlyItsOwner(
            string scenePath,
            string ownerTypeName,
            bool ownerIsOnGrass,
            float expectedRecoveryDuration)
        {
            Assert.That(AssetDatabase.LoadAssetAtPath<SceneAsset>(scenePath), Is.Not.Null, scenePath);
            Assert.That(IsSceneEnabled(scenePath), Is.True, scenePath);

            Scene scene = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Additive);
            try
            {
                GameObject grass = FindRoot(scene, "SingleGrassBlade");
                GameObject cube = FindRoot(scene, "GrassTestCube");
                Assert.That(grass, Is.Not.Null, scenePath);
                Assert.That(cube, Is.Not.Null, scenePath);
                Assert.That(grass.GetComponentsInChildren<MeshRenderer>(true), Has.Length.EqualTo(1), scenePath);
                GrassVariantContactSensor sensor = cube.GetComponent<GrassVariantContactSensor>();
                Assert.That(cube.GetComponentsInChildren<GrassVariantContactSensor>(true), Has.Length.EqualTo(1), scenePath);
                Assert.That(sensor, Is.Not.Null, scenePath);
                SerializedObject serializedSensor = new SerializedObject(sensor);
                SerializedProperty contactTarget = serializedSensor.FindProperty("contactTarget");
                Assert.That(contactTarget, Is.Not.Null, scenePath);
                Assert.That(contactTarget.objectReferenceValue, Is.Not.Null, scenePath);
                Assert.That(serializedSensor.FindProperty("interactionRadiusPadding"), Is.Null, scenePath);
                Assert.That(cube.GetComponent<GroundContactGrassInteraction>(), Is.Null, scenePath);
                Assert.That(GameObject.Find("GrassInteractionDebugProbe"), Is.Null, scenePath);

                GameObject ownerObject = ownerIsOnGrass ? grass : cube;
                Component owner = ownerObject.GetComponent(ownerTypeName);
                Assert.That(owner, Is.Not.Null, scenePath);
                SerializedObject serializedOwner = new SerializedObject(owner);
                SerializedProperty recoveryDuration = serializedOwner.FindProperty("recoveryDuration");
                Assert.That(recoveryDuration, Is.Not.Null, scenePath);
                Assert.That(recoveryDuration.floatValue, Is.EqualTo(expectedRecoveryDuration).Within(0.0001f), scenePath);
                if (ownerTypeName == "TerrainGrassComputeFieldInteraction")
                {
                    SerializedProperty bendDuration = serializedOwner.FindProperty("bendDuration");
                    Assert.That(bendDuration, Is.Not.Null, scenePath);
                    Assert.That(bendDuration.floatValue, Is.EqualTo(0.4f).Within(0.0001f), scenePath);
                }
            }
            finally
            {
                EditorSceneManager.CloseScene(scene, true);
            }
        }

        [Test]
        public void VariantContactSensorUsesExactRotatedBoxFootprint()
        {
            GameObject cube = new GameObject("ExactBoxContactTestCube");
            GameObject contactObject = new GameObject("GroundContact_Test");
            GameObject grass = new GameObject("ExactBoxTargetGrass");
            try
            {
                contactObject.transform.SetParent(cube.transform, false);
                contactObject.transform.localPosition = new Vector3(0.2f, 0.05f, -0.15f);
                contactObject.transform.localRotation = Quaternion.Euler(0f, 37f, 0f);
                contactObject.transform.localScale = new Vector3(1.4f, 1f, 0.8f);
                BoxCollider contact = contactObject.AddComponent<BoxCollider>();
                contact.center = new Vector3(0.1f, 0f, -0.2f);
                contact.size = new Vector3(1.2f, 0.2f, 0.9f);
                GrassVariantContactSensor sensor = cube.AddComponent<GrassVariantContactSensor>();
                sensor.Configure(new[] { contact }, grass.transform);

                Vector3 insideLocalPosition = contact.center + new Vector3(
                    contact.size.x * 0.49f,
                    0f,
                    contact.size.z * 0.49f);
                grass.transform.position = contact.transform.TransformPoint(insideLocalPosition);
                Assert.That(sensor.TryRead(out GrassVariantContactSample insideSample), Is.True);
                Assert.That(insideSample.Pressure, Is.GreaterThan(0f));
                Assert.That(insideSample.BoxLocalCenter, Is.EqualTo(contact.center));
                Assert.That(insideSample.BoxLocalHalfExtents, Is.EqualTo(contact.size * 0.5f));
                Assert.That(insideSample.ContactPlaneY, Is.EqualTo(grass.transform.position.y).Within(0.0001f));

                Vector3 outsideLocalPosition = contact.center + new Vector3(
                    contact.size.x * 0.51f,
                    0f,
                    0f);
                grass.transform.position = contact.transform.TransformPoint(outsideLocalPosition);
                Assert.That(sensor.TryRead(out _), Is.False,
                    "Pressure must stop outside the rotated and scaled BoxCollider footprint.");
            }
            finally
            {
                Object.DestroyImmediate(cube);
                Object.DestroyImmediate(grass);
            }
        }

        private static GameObject FindRoot(Scene scene, string objectName)
        {
            GameObject[] roots = scene.GetRootGameObjects();
            for (int index = 0; index < roots.Length; index++)
            {
                if (roots[index].name == objectName)
                {
                    return roots[index];
                }
            }

            return null;
        }

        private static bool IsSceneEnabled(string scenePath)
        {
            EditorBuildSettingsScene[] scenes = EditorBuildSettings.scenes;
            for (int index = 0; index < scenes.Length; index++)
            {
                if (scenes[index].path == scenePath)
                {
                    return scenes[index].enabled;
                }
            }

            return false;
        }
    }
}
