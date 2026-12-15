using System.Collections;
using System.IO;
using System;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace RAV.Gameplay.Tests
{
    public sealed class TerrainGrassInteractionRenderedPlayModeTests
    {
        private const string DebugSceneName = "TerrainGrassInteractionDebugScene";
        private const string SingleBladeSceneName = "TerrainGrassSingleBladeTestScene";
        private const string OutputFolder = "Temp/TerrainGrassInteractionDebug";
        private const float PressDuration = 0.4f;
        private static readonly int InteractionPointsId = Shader.PropertyToID("_RAV_GrassInteractionPoints");
        private RenderTexture _renderTexture;
        private static FieldInfo _beginCameraRenderingField;
        private static Delegate _removedLayerCullingCallback;

        [UnityTest]
        public IEnumerator SingleBladeScenePressesHoldsAndRecoversOneBlade()
        {
            RemoveLayerCullingCallback();
            AsyncOperation load = SceneManager.LoadSceneAsync(SingleBladeSceneName, LoadSceneMode.Single);
            Assert.That(load, Is.Not.Null, "The single-blade scene must be present in Build Settings.");
            yield return load;
            yield return null;

            GameObject grass = GameObject.Find("SingleGrassBlade");
            GameObject cube = GameObject.Find("GrassTestCube");
            Camera camera = GameObject.Find("DebugCamera")?.GetComponent<Camera>();
            Component interaction = cube?.GetComponent(FindGameType("RAV.Scripts.Gameplay.Grass.GroundContactGrassInteraction"));
            Behaviour interactionBehaviour = interaction as Behaviour;

            Assert.That(grass, Is.Not.Null);
            Assert.That(cube, Is.Not.Null);
            Assert.That(camera, Is.Not.Null);
            Assert.That(interactionBehaviour, Is.Not.Null);
            Assert.That(grass.GetComponentsInChildren<MeshRenderer>(true), Has.Length.EqualTo(1));
            Assert.That(GameObject.Find("GrassDebugInstances"), Is.Null);
            Assert.That(GameObject.Find("DebugTerrain"), Is.Null);

            _renderTexture = new RenderTexture(640, 480, 24, RenderTextureFormat.ARGB32)
            {
                name = "TerrainGrassSingleBladeRenderedTest"
            };
            _renderTexture.Create();
            camera.targetTexture = _renderTexture;

            Vector3 grassPosition = grass.transform.position;
            Vector3 awayPosition = grassPosition + Vector3.right * 2.4f;
            interactionBehaviour.enabled = false;
            cube.transform.position = awayPosition;
            Shader.SetGlobalFloat("_RAV_GrassInteractionCount", 0f);
            yield return new WaitForSecondsRealtime(0.2f);
            Color32[] baseline = RenderAndRead(camera);
            SaveImage(baseline, "single_blade_baseline.png");

            interactionBehaviour.enabled = true;
            cube.transform.position = grassPosition + Vector3.up * 0.5f;
            yield return new WaitForSecondsRealtime(0.2f);
            float earlyPressure = GetPressureNearWorldPosition(grassPosition);
            yield return new WaitForSecondsRealtime(0.55f);
            float heldPressure = GetPressureNearWorldPosition(grassPosition);
            Color32[] held = RenderAndRead(camera);
            SaveImage(held, "single_blade_held.png");

            Assert.That(earlyPressure, Is.GreaterThan(0.01f));
            Assert.That(heldPressure, Is.GreaterThan(0.5f));
            Assert.That(heldPressure, Is.GreaterThanOrEqualTo(earlyPressure));

            cube.transform.position = awayPosition;
            yield return new WaitForSecondsRealtime(0.15f);
            float immediateRecoveryPressure = GetPressureNearWorldPosition(grassPosition);
            Color32[] released = RenderAndRead(camera);
            SaveImage(released, "single_blade_released.png");
            RenderComparison releasedComparison = CompareGrassBlade(
                baseline,
                released,
                camera.WorldToScreenPoint(grassPosition),
                _renderTexture.width,
                _renderTexture.height);

            yield return new WaitForSecondsRealtime(5f);
            float fiveSecondRecoveryPressure = GetPressureNearWorldPosition(grassPosition);
            Color32[] recovering = RenderAndRead(camera);
            SaveImage(recovering, "single_blade_recovering.png");
            RenderComparison recoveringComparison = CompareGrassBlade(
                baseline,
                recovering,
                camera.WorldToScreenPoint(grassPosition),
                _renderTexture.width,
                _renderTexture.height);

            Assert.That(immediateRecoveryPressure, Is.GreaterThan(0.01f));
            Assert.That(fiveSecondRecoveryPressure, Is.LessThan(immediateRecoveryPressure));
            Assert.That(releasedComparison.DifferenceEnergy, Is.GreaterThan(0.001f), releasedComparison.ToString());
            Assert.That(recoveringComparison.DifferenceEnergy, Is.LessThan(releasedComparison.DifferenceEnergy));

            yield return new WaitForSecondsRealtime(60f);
            float finalRecoveryPressure = GetPressureNearWorldPosition(grassPosition);
            Color32[] recovered = RenderAndRead(camera);
            SaveImage(recovered, "single_blade_recovered.png");
            RenderComparison recoveredComparison = CompareGrassBlade(
                baseline,
                recovered,
                camera.WorldToScreenPoint(grassPosition),
                _renderTexture.width,
                _renderTexture.height);

            Debug.Log(
                $"[TerrainGrassSingleBlade] early={earlyPressure:0.000}, held={heldPressure:0.000}, "
                + $"immediate={immediateRecoveryPressure:0.000}, fiveSeconds={fiveSecondRecoveryPressure:0.000}, "
                + $"final={finalRecoveryPressure:0.000}, released={releasedComparison}, "
                + $"recovering={recoveringComparison}, recovered={recoveredComparison}");

            Assert.That(finalRecoveryPressure, Is.LessThan(0.01f));
            Assert.That(recoveredComparison.DifferenceEnergy, Is.LessThan(releasedComparison.DifferenceEnergy * 0.25f));

            camera.targetTexture = null;
        }

        [UnityTest]
        public IEnumerator SingleBladeSceneRepeatsReleaseWithoutSnapAndMovesContinuously()
        {
            RemoveLayerCullingCallback();
            AsyncOperation load = SceneManager.LoadSceneAsync(SingleBladeSceneName, LoadSceneMode.Single);
            Assert.That(load, Is.Not.Null, "The single-blade scene must be present in Build Settings.");
            yield return load;
            yield return null;

            GameObject grass = GameObject.Find("SingleGrassBlade");
            GameObject cube = GameObject.Find("GrassTestCube");
            Camera camera = GameObject.Find("DebugCamera")?.GetComponent<Camera>();
            Component interaction = cube?.GetComponent(FindGameType("RAV.Scripts.Gameplay.Grass.GroundContactGrassInteraction"));
            Behaviour interactionBehaviour = interaction as Behaviour;

            Assert.That(grass, Is.Not.Null);
            Assert.That(cube, Is.Not.Null);
            Assert.That(camera, Is.Not.Null);
            Assert.That(interactionBehaviour, Is.Not.Null);
            Assert.That(grass.GetComponentsInChildren<MeshRenderer>(true), Has.Length.EqualTo(1));

            _renderTexture = new RenderTexture(640, 480, 24, RenderTextureFormat.ARGB32)
            {
                name = "TerrainGrassSingleBladeRepeatedRenderedTest"
            };
            _renderTexture.Create();
            camera.targetTexture = _renderTexture;

            Vector3 grassPosition = grass.transform.position;
            Vector3 awayPosition = grassPosition + Vector3.right * 2.4f;
            interactionBehaviour.enabled = false;
            cube.transform.position = awayPosition;
            Shader.SetGlobalFloat("_RAV_GrassInteractionCount", 0f);
            yield return new WaitForSecondsRealtime(0.2f);
            Color32[] baseline = RenderAndRead(camera);

            for (int cycle = 0; cycle < 5; cycle++)
            {
                interactionBehaviour.enabled = true;
                cube.transform.position = grassPosition + Vector3.up * 0.5f;
                yield return new WaitForSecondsRealtime(0.75f);
                Assert.That(GetPressureNearWorldPosition(grassPosition), Is.GreaterThan(0.5f));

                Vector4[] previousPoints = GetPublishedInteractionPoints();
                cube.transform.position = awayPosition;
                float maximumFrameDisplacement = 0f;
                for (int frame = 0; frame < 30; frame++)
                {
                    yield return null;
                    Vector4[] currentPoints = GetPublishedInteractionPoints();
                    maximumFrameDisplacement = Mathf.Max(
                        maximumFrameDisplacement,
                        GetMaximumInteractionPointDisplacement(previousPoints, currentPoints));
                    previousPoints = currentPoints;
                }

                float immediatePressure = GetPressureNearWorldPosition(grassPosition);
                Color32[] released = RenderAndRead(camera);
                RenderComparison releasedComparison = CompareGrassBlade(
                    baseline,
                    released,
                    camera.WorldToScreenPoint(grassPosition),
                    _renderTexture.width,
                    _renderTexture.height);

                Debug.Log(
                    $"[TerrainGrassSingleBladeRepeat] cycle={cycle + 1}, immediate={immediatePressure:0.000}, "
                    + $"maxFrameDisplacement={maximumFrameDisplacement:0.0000}, released={releasedComparison}");
                Assert.That(immediatePressure, Is.GreaterThan(0.05f));
                Assert.That(releasedComparison.DifferenceEnergy, Is.GreaterThan(0.01f), releasedComparison.ToString());
                Assert.That(maximumFrameDisplacement, Is.LessThan(0.05f));
            }

            camera.targetTexture = null;
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            Time.timeScale = 1f;
            RestoreLayerCullingCallback();
            Shader.SetGlobalFloat("_RAV_GrassInteractionCount", 0f);

            Camera camera = GameObject.Find("DebugCamera")?.GetComponent<Camera>();
            if (camera != null)
            {
                camera.targetTexture = null;
            }

            if (_renderTexture != null)
            {
                RenderTexture.active = null;
                _renderTexture.Release();
                Object.Destroy(_renderTexture);
                _renderTexture = null;
            }

            yield return null;
        }

        [UnityTest]
        public IEnumerator TerrainGrassGeometryChangesWhenCubeContactIsPublished()
        {
            AsyncOperation load = SceneManager.LoadSceneAsync(
                DebugSceneName,
                LoadSceneMode.Single);
            Assert.That(load, Is.Not.Null, "The debug scene must be present in Build Settings.");
            yield return load;
            yield return null;

            Terrain terrain = Object.FindFirstObjectByType<Terrain>();
            Camera camera = GameObject.Find("DebugCamera")?.GetComponent<Camera>();
            GameObject cube = GameObject.Find("GrassTestCube");
            Component interaction = cube != null
                ? cube.GetComponent(FindGameType("RAV.Scripts.Gameplay.Grass.GroundContactGrassInteraction"))
                : null;
            Behaviour interactionBehaviour = interaction as Behaviour;

            Assert.That(terrain, Is.Not.Null);
            Assert.That(terrain.terrainData, Is.Not.Null);
            Assert.That(terrain.terrainData.detailPrototypes, Is.Not.Empty);
            Assert.That(camera, Is.Not.Null);
            Assert.That(cube, Is.Not.Null);
            Assert.That(interaction, Is.Not.Null);
            Assert.That(interactionBehaviour, Is.Not.Null);

            GameObject probe = GameObject.Find("GrassInteractionDebugProbe");
            if (probe != null)
            {
                probe.SetActive(false);
            }

            _renderTexture = new RenderTexture(640, 480, 24, RenderTextureFormat.ARGB32)
            {
                name = "TerrainGrassInteractionDebugRender"
            };
            _renderTexture.Create();
            camera.targetTexture = _renderTexture;
            Time.timeScale = 0f;
            Time.timeScale = 0f;

            interactionBehaviour.enabled = false;
            yield return null;
            Color32[] baseline = RenderAndRead(camera);
            SaveImage(baseline, "baseline.png");

            interactionBehaviour.enabled = true;
            yield return new WaitForSecondsRealtime(0.05f);
            Assert.That(GetActiveInteractionCount(), Is.GreaterThan(0));
            float earlyPressure = GetMaximumPressure();
            yield return new WaitForSecondsRealtime(0.1f);
            float middlePressure = GetMaximumPressure();
            yield return new WaitForSecondsRealtime(0.25f);
            float settledPressure = GetMaximumPressure();
            Color32[] contact = RenderAndRead(camera);
            SaveImage(contact, "contact.png");

            Assert.That(middlePressure, Is.GreaterThan(earlyPressure));
            Assert.That(settledPressure, Is.GreaterThan(middlePressure));
            Assert.That(earlyPressure, Is.LessThan(settledPressure));

            Vector3 screenPoint = camera.WorldToScreenPoint(cube.transform.position);
            RenderComparison comparison = CompareGrassRing(baseline, contact, screenPoint, _renderTexture.width, _renderTexture.height);
            Assert.That(comparison.SampleCount, Is.GreaterThan(0));
            Assert.That(comparison.DifferentPixels, Is.GreaterThan(4), comparison.ToString());
            Assert.That(comparison.DifferenceEnergy, Is.GreaterThan(0.01f), comparison.ToString());

            camera.targetTexture = null;
        }

        [UnityTest]
        public IEnumerator DebugSceneProbeCapturesPressMoveAndRecoveryStages()
        {
            string outputFolder = Path.GetFullPath(
                Path.Combine(Application.dataPath, "..", OutputFolder));
            string[] outputFiles =
            {
                "scene_probe_baseline.png",
                "scene_probe_press_early.png",
                "scene_probe_contact.png",
                "scene_probe_moved.png",
                "scene_probe_recovery.png"
            };

            for (int fileIndex = 0; fileIndex < outputFiles.Length; fileIndex++)
            {
                File.Delete(Path.Combine(outputFolder, outputFiles[fileIndex]));
            }

            AsyncOperation load = SceneManager.LoadSceneAsync(DebugSceneName, LoadSceneMode.Single);
            Assert.That(load, Is.Not.Null, "The debug scene must be present in Build Settings.");
            yield return load;
            Component probe = Object.FindFirstObjectByType(
                FindGameType("RAV.Scripts.Gameplay.Grass.TerrainGrassInteractionDebugSceneProbe")) as Component;
            Assert.That(probe, Is.Not.Null);
            probe.GetType().GetMethod("RunProbe").Invoke(probe, null);
            yield return new WaitForSecondsRealtime(1.25f);

            for (int fileIndex = 0; fileIndex < outputFiles.Length; fileIndex++)
            {
                string outputPath = Path.Combine(outputFolder, outputFiles[fileIndex]);
                Assert.That(File.Exists(outputPath), Is.True, outputFiles[fileIndex]);
                Assert.That(new FileInfo(outputPath).Length, Is.GreaterThan(0), outputFiles[fileIndex]);
            }
        }

        [UnityTest]
        public IEnumerator TerrainGrassGeometryFollowsCubeAfterItMoves()
        {
            AsyncOperation load = SceneManager.LoadSceneAsync(DebugSceneName, LoadSceneMode.Single);
            Assert.That(load, Is.Not.Null, "The debug scene must be present in Build Settings.");
            yield return load;
            yield return null;

            GameObject probe = GameObject.Find("GrassInteractionDebugProbe");
            if (probe != null)
            {
                probe.SetActive(false);
            }

            Camera camera = GameObject.Find("DebugCamera")?.GetComponent<Camera>();
            GameObject cube = GameObject.Find("GrassTestCube");
            Component interaction = cube?.GetComponent(FindGameType("RAV.Scripts.Gameplay.Grass.GroundContactGrassInteraction"));
            Behaviour interactionBehaviour = interaction as Behaviour;

            Assert.That(camera, Is.Not.Null);
            Assert.That(cube, Is.Not.Null);
            Assert.That(interactionBehaviour, Is.Not.Null);

            _renderTexture = new RenderTexture(640, 480, 24, RenderTextureFormat.ARGB32)
            {
                name = "TerrainGrassInteractionMovedDebugRender"
            };
            _renderTexture.Create();
            camera.targetTexture = _renderTexture;

            interactionBehaviour.enabled = false;
            cube.transform.position = new Vector3(12.7f, 0.5f, 12f);
            yield return new WaitForSeconds(0.12f);
            Color32[] baseline = RenderAndRead(camera);

            interactionBehaviour.enabled = true;
            yield return new WaitForSeconds(0.12f);

            Vector4[] points = Shader.GetGlobalVectorArray(InteractionPointsId);
            Assert.That(GetActiveInteractionCount(), Is.GreaterThan(0));
            Assert.That(points[0].x, Is.EqualTo(12.7f).Within(0.05f));
            Assert.That(points[0].z, Is.EqualTo(12f).Within(0.05f));
            Assert.That(points[0].w, Is.GreaterThan(0.95f));

            Color32[] contact = RenderAndRead(camera);
            Vector3 screenPoint = camera.WorldToScreenPoint(cube.transform.position);
            RenderComparison comparison = CompareGrassRing(
                baseline,
                contact,
                screenPoint,
                _renderTexture.width,
                _renderTexture.height);
            Assert.That(comparison.DifferentPixels, Is.GreaterThan(4), comparison.ToString());
            Assert.That(comparison.DifferenceEnergy, Is.GreaterThan(0.01f), comparison.ToString());

            camera.targetTexture = null;
        }

        [UnityTest]
        public IEnumerator TerrainGrassRecoveryRemainsVisibleThenFadesAtTheOldContactPosition()
        {
            AsyncOperation load = SceneManager.LoadSceneAsync(DebugSceneName, LoadSceneMode.Single);
            Assert.That(load, Is.Not.Null, "The debug scene must be present in Build Settings.");
            yield return load;
            yield return null;

            GameObject probe = GameObject.Find("GrassInteractionDebugProbe");
            if (probe != null)
            {
                probe.SetActive(false);
            }

            Camera camera = GameObject.Find("DebugCamera")?.GetComponent<Camera>();
            GameObject cube = GameObject.Find("GrassTestCube");
            Component interaction = cube?.GetComponent(FindGameType("RAV.Scripts.Gameplay.Grass.GroundContactGrassInteraction"));
            Behaviour interactionBehaviour = interaction as Behaviour;
            Assert.That(camera, Is.Not.Null);
            Assert.That(cube, Is.Not.Null);
            Assert.That(interactionBehaviour, Is.Not.Null);

            _renderTexture = new RenderTexture(640, 480, 24, RenderTextureFormat.ARGB32)
            {
                name = "TerrainGrassInteractionRecoveryDebugRender"
            };
            _renderTexture.Create();
            camera.targetTexture = _renderTexture;

            Vector3 initialPosition = new Vector3(12f, 0.5f, 12f);
            interactionBehaviour.enabled = false;
            cube.transform.position = initialPosition;
            yield return new WaitForSecondsRealtime(0.1f);
            Color32[] baseline = RenderAndRead(camera);
            SaveImage(baseline, "recovery_baseline.png");

            interactionBehaviour.enabled = true;
            yield return new WaitForSecondsRealtime(PressDuration + 0.15f);
            Color32[] pressed = RenderAndRead(camera);
            SaveImage(pressed, "recovery_pressed.png");
            RenderComparison pressedComparison = CompareGrassRing(
                baseline,
                pressed,
                camera.WorldToScreenPoint(initialPosition),
                _renderTexture.width,
                _renderTexture.height);
            Assert.That(pressedComparison.DifferenceEnergy, Is.GreaterThan(0.01f), pressedComparison.ToString());

            cube.transform.position = initialPosition + Vector3.right * 1.5f;
            yield return new WaitForSecondsRealtime(0.7f);
            Color32[] moved = RenderAndRead(camera);
            SaveImage(moved, "recovery_moved.png");
            RenderComparison movedComparison = CompareGrassRing(
                baseline,
                moved,
                camera.WorldToScreenPoint(initialPosition),
                _renderTexture.width,
                _renderTexture.height);
            Assert.That(movedComparison.DifferenceEnergy, Is.GreaterThan(0.01f), movedComparison.ToString());

            BoxCollider[] contacts = interaction.GetType()
                .GetProperty("GroundContacts", BindingFlags.Instance | BindingFlags.Public)
                ?.GetValue(interaction) as BoxCollider[];
            Assert.That(contacts, Is.Not.Null.And.Not.Empty);
            for (int contactIndex = 0; contactIndex < contacts.Length; contactIndex++)
            {
                if (contacts[contactIndex] != null)
                {
                    contacts[contactIndex].enabled = false;
                }
            }

            yield return new WaitForSecondsRealtime(0.5f);
            Color32[] recoveryHalfSecond = RenderAndRead(camera);
            float halfSecondPressure = GetPressureNearWorldPosition(initialPosition);
            RenderComparison halfSecondComparison = CompareGrassRing(
                baseline,
                recoveryHalfSecond,
                camera.WorldToScreenPoint(initialPosition),
                _renderTexture.width,
                _renderTexture.height);
            SaveImage(recoveryHalfSecond, "recovery_half_second.png");

            yield return new WaitForSecondsRealtime(4.5f);
            Color32[] recoveryFiveSeconds = RenderAndRead(camera);
            float fiveSecondPressure = GetPressureNearWorldPosition(initialPosition);
            RenderComparison fiveSecondComparison = CompareGrassRing(
                baseline,
                recoveryFiveSeconds,
                camera.WorldToScreenPoint(initialPosition),
                _renderTexture.width,
                _renderTexture.height);
            SaveImage(recoveryFiveSeconds, "recovery_five_seconds.png");

            Debug.Log(
                $"[TerrainGrassRenderedRecovery] halfSecondPressure={halfSecondPressure:0.000}, "
                + $"fiveSecondPressure={fiveSecondPressure:0.000}, "
                + $"halfSecond={halfSecondComparison}, fiveSecond={fiveSecondComparison}");

            Assert.That(halfSecondPressure, Is.GreaterThan(0.01f));
            Assert.That(fiveSecondPressure, Is.LessThan(halfSecondPressure));
            Assert.That(halfSecondComparison.DifferenceEnergy, Is.GreaterThan(0.005f), halfSecondComparison.ToString());
            Assert.That(fiveSecondComparison.DifferenceEnergy, Is.LessThan(halfSecondComparison.DifferenceEnergy));

            yield return new WaitForSecondsRealtime(55f);
            cube.transform.position = initialPosition + Vector3.forward * 20f;
            yield return null;
            Color32[] recoverySixtySeconds = RenderAndRead(camera);
            float sixtySecondPressure = GetPressureNearWorldPosition(initialPosition);
            RenderComparison sixtySecondComparison = CompareGrassRing(
                baseline,
                recoverySixtySeconds,
                camera.WorldToScreenPoint(initialPosition),
                _renderTexture.width,
                _renderTexture.height);
            SaveImage(recoverySixtySeconds, "recovery_sixty_seconds.png");

            interactionBehaviour.enabled = false;
            yield return null;
            Color32[] noInteractionReference = RenderAndRead(camera);
            RenderComparison noInteractionComparison = CompareGrassRing(
                noInteractionReference,
                recoverySixtySeconds,
                camera.WorldToScreenPoint(initialPosition),
                _renderTexture.width,
                _renderTexture.height);
            SaveImage(noInteractionReference, "recovery_no_interaction_reference.png");

            Debug.Log(
                $"[TerrainGrassRenderedRecovery] sixtySecondPressure={sixtySecondPressure:0.000}, "
                + $"sixtySecond={sixtySecondComparison}, "
                + $"noInteractionReference={noInteractionComparison}");

            Assert.That(sixtySecondPressure, Is.LessThan(0.01f));
            Assert.That(
                noInteractionComparison.DifferenceEnergy,
                Is.LessThan(halfSecondComparison.DifferenceEnergy * 0.01f),
                noInteractionComparison.ToString());

            camera.targetTexture = null;
        }

        private Color32[] RenderAndRead(Camera camera)
        {
            RenderTexture.active = _renderTexture;
            camera.Render();
            Texture2D texture = new Texture2D(_renderTexture.width, _renderTexture.height, TextureFormat.RGBA32, false);
            texture.ReadPixels(new Rect(0, 0, _renderTexture.width, _renderTexture.height), 0, 0, false);
            texture.Apply(false, false);
            Color32[] pixels = texture.GetPixels32();
            Object.Destroy(texture);
            RenderTexture.active = null;
            return pixels;
        }

        private static void SaveImage(Color32[] pixels, string fileName)
        {
            Directory.CreateDirectory(OutputFolder);
            Texture2D texture = new Texture2D(640, 480, TextureFormat.RGBA32, false);
            texture.SetPixels32(pixels);
            texture.Apply(false, false);
            File.WriteAllBytes(Path.Combine(OutputFolder, fileName), texture.EncodeToPNG());
            Object.Destroy(texture);
        }

        private RenderComparison CompareGrassRing(
            Color32[] baseline,
            Color32[] contact,
            Vector3 screenPoint,
            int width,
            int height)
        {
            return CompareGrassArea(baseline, contact, screenPoint, width, height, 125, 48);
        }

        private RenderComparison CompareGrassBlade(
            Color32[] baseline,
            Color32[] contact,
            Vector3 screenPoint,
            int width,
            int height)
        {
            return CompareGrassArea(baseline, contact, screenPoint, width, height, 45, 0);
        }

        private RenderComparison CompareGrassArea(
            Color32[] baseline,
            Color32[] contact,
            Vector3 screenPoint,
            int width,
            int height,
            int outerRadius,
            int innerRadius)
        {
            int centerX = Mathf.RoundToInt(screenPoint.x);
            int centerY = Mathf.RoundToInt(screenPoint.y);
            int sampleCount = 0;
            int differentPixels = 0;
            float differenceEnergy = 0f;

            int minX = Mathf.Max(0, centerX - outerRadius);
            int maxX = Mathf.Min(width - 1, centerX + outerRadius);
            int minY = Mathf.Max(0, centerY - outerRadius);
            int maxY = Mathf.Min(height - 1, centerY + outerRadius);

            for (int y = minY; y <= maxY; y++)
            {
                for (int x = minX; x <= maxX; x++)
                {
                    float distance = Vector2.Distance(new Vector2(x, y), new Vector2(centerX, centerY));
                    if (distance < innerRadius || distance > outerRadius)
                    {
                        continue;
                    }

                    int pixelIndex = y * width + x;
                    float difference = Mathf.Abs(baseline[pixelIndex].r - contact[pixelIndex].r)
                                       + Mathf.Abs(baseline[pixelIndex].g - contact[pixelIndex].g)
                                       + Mathf.Abs(baseline[pixelIndex].b - contact[pixelIndex].b);
                    sampleCount++;
                    differenceEnergy += difference / (255f * 3f);
                    if (difference > 18f)
                    {
                        differentPixels++;
                    }
                }
            }

            return new RenderComparison(sampleCount, differentPixels, differenceEnergy);
        }

        private readonly struct RenderComparison
        {
            public readonly int SampleCount;
            public readonly int DifferentPixels;
            public readonly float DifferenceEnergy;

            public RenderComparison(int sampleCount, int differentPixels, float differenceEnergy)
            {
                SampleCount = sampleCount;
                DifferentPixels = differentPixels;
                DifferenceEnergy = differenceEnergy;
            }

            public override string ToString()
            {
                return $"samples={SampleCount}, differentPixels={DifferentPixels}, differenceEnergy={DifferenceEnergy:0.0000}";
            }
        }

        private static int GetActiveInteractionCount()
        {
            Type emitterType = FindGameType("RAV.Scripts.Gameplay.Grass.TerrainGrassInteractionEmitter");
            return (int)emitterType.GetProperty("ActiveInteractionCount").GetValue(null, null);
        }

        private static float GetMaximumPressure()
        {
            int interactionCount = Mathf.RoundToInt(Shader.GetGlobalFloat("_RAV_GrassInteractionCount"));
            Vector4[] data = Shader.GetGlobalVectorArray("_RAV_GrassInteractionData");
            float maximumPressure = 0f;
            for (int interactionIndex = 0; interactionIndex < interactionCount && interactionIndex < data.Length; interactionIndex++)
            {
                maximumPressure = Mathf.Max(maximumPressure, data[interactionIndex].w);
            }

            return maximumPressure;
        }

        private static float GetPressureNearWorldPosition(Vector3 position)
        {
            int interactionCount = Mathf.RoundToInt(Shader.GetGlobalFloat("_RAV_GrassInteractionCount"));
            Vector4[] points = Shader.GetGlobalVectorArray("_RAV_GrassInteractionPoints");
            Vector4[] data = Shader.GetGlobalVectorArray("_RAV_GrassInteractionData");
            float pressure = 0f;
            for (int interactionIndex = 0;
                 interactionIndex < interactionCount && interactionIndex < points.Length && interactionIndex < data.Length;
                 interactionIndex++)
            {
                Vector3 offset = new Vector3(
                    points[interactionIndex].x - position.x,
                    0f,
                    points[interactionIndex].z - position.z);
                if (offset.magnitude <= points[interactionIndex].w)
                {
                    pressure = Mathf.Max(pressure, data[interactionIndex].w);
                }
            }

            return pressure;
        }

        private static Vector4[] GetPublishedInteractionPoints()
        {
            int interactionCount = Mathf.RoundToInt(Shader.GetGlobalFloat("_RAV_GrassInteractionCount"));
            Vector4[] points = Shader.GetGlobalVectorArray("_RAV_GrassInteractionPoints");
            int pointCount = Mathf.Min(interactionCount, points.Length);
            Vector4[] publishedPoints = new Vector4[pointCount];
            for (int interactionIndex = 0; interactionIndex < pointCount; interactionIndex++)
            {
                publishedPoints[interactionIndex] = points[interactionIndex];
            }

            return publishedPoints;
        }

        private static float GetMaximumInteractionPointDisplacement(Vector4[] previousPoints, Vector4[] currentPoints)
        {
            float maximumDisplacement = 0f;
            bool[] previousPointUsed = new bool[previousPoints.Length];
            for (int currentIndex = 0; currentIndex < currentPoints.Length; currentIndex++)
            {
                float closestDistance = float.MaxValue;
                int closestPreviousIndex = -1;
                for (int previousIndex = 0; previousIndex < previousPoints.Length; previousIndex++)
                {
                    if (previousPointUsed[previousIndex])
                    {
                        continue;
                    }

                    float distance = Vector3.Distance(currentPoints[currentIndex], previousPoints[previousIndex]);
                    if (distance < closestDistance)
                    {
                        closestDistance = distance;
                        closestPreviousIndex = previousIndex;
                    }
                }

                if (closestPreviousIndex >= 0)
                {
                    previousPointUsed[closestPreviousIndex] = true;
                    maximumDisplacement = Mathf.Max(maximumDisplacement, closestDistance);
                }
            }

            return maximumDisplacement;
        }

        private static Type FindGameType(string fullName)
        {
            Assembly[] assemblies = AppDomain.CurrentDomain.GetAssemblies();
            for (int i = 0; i < assemblies.Length; i++)
            {
                Type type = assemblies[i].GetType(fullName);
                if (type != null)
                {
                    return type;
                }
            }

            Assert.Fail($"Game type '{fullName}' was not found.");
            return null;
        }

        private static void RemoveLayerCullingCallback()
        {
            Type layerCullingType = FindGameType("LayerCulling");
            MethodInfo callbackMethod = layerCullingType.GetMethod(
                "UpdateLayerCulling",
                BindingFlags.Static | BindingFlags.NonPublic);
            _beginCameraRenderingField = typeof(RenderPipelineManager).GetField(
                "beginCameraRendering",
                BindingFlags.Static | BindingFlags.NonPublic);
            if (callbackMethod == null || _beginCameraRenderingField == null)
            {
                return;
            }

            Delegate currentCallbacks = _beginCameraRenderingField.GetValue(null) as Delegate;
            if (currentCallbacks == null)
            {
                return;
            }

            Delegate[] callbacks = currentCallbacks.GetInvocationList();
            for (int callbackIndex = 0; callbackIndex < callbacks.Length; callbackIndex++)
            {
                Delegate callback = callbacks[callbackIndex];
                if (callback.Method == callbackMethod)
                {
                    _removedLayerCullingCallback = callback;
                    currentCallbacks = Delegate.Remove(currentCallbacks, callback);
                }
            }

            _beginCameraRenderingField.SetValue(null, currentCallbacks);
        }

        private static void RestoreLayerCullingCallback()
        {
            if (_beginCameraRenderingField == null || _removedLayerCullingCallback == null)
            {
                return;
            }

            Delegate currentCallbacks = _beginCameraRenderingField.GetValue(null) as Delegate;
            _beginCameraRenderingField.SetValue(
                null,
                Delegate.Combine(currentCallbacks, _removedLayerCullingCallback));
            _removedLayerCullingCallback = null;
            _beginCameraRenderingField = null;
        }
    }
}
