using System;
using System.Collections;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace RAV.Gameplay.Tests
{
    public sealed class TerrainGrassVariantRenderedPlayModeTests
    {
        private const int RenderWidth = 640;
        private const int RenderHeight = 480;
        private const float PressDuration = 0.75f;
        private RenderTexture _renderTexture;
        private static FieldInfo _beginCameraRenderingField;
        private static Delegate _removedLayerCullingCallback;

        [UnityTest]
        public IEnumerator RenderTextureVariantPressesMovesAndRecovers()
        {
            yield return RunVariant(
                "TerrainGrassRenderTextureTestScene",
                "RAV.Scripts.Gameplay.Grass.TerrainGrassRenderTextureInteraction",
                false);
        }

        [UnityTest]
        public IEnumerator RenderTextureVariantRecoversWithNoInputUpdates()
        {
            RemoveLayerCullingCallback();
            AsyncOperation load = SceneManager.LoadSceneAsync("TerrainGrassRenderTextureTestScene", LoadSceneMode.Single);
            Assert.That(load, Is.Not.Null);
            yield return load;
            yield return null;

            GameObject grass = GameObject.Find("SingleGrassBlade");
            GameObject cube = GameObject.Find("GrassTestCube");
            BoxCollider contact = GameObject.Find("GroundContact_Debug")?.GetComponent<BoxCollider>();
            Assert.That(grass, Is.Not.Null);
            Assert.That(cube, Is.Not.Null);
            Assert.That(contact, Is.Not.Null);

            Vector3 grassPosition = grass.transform.position;
            cube.transform.position = grassPosition + Vector3.up * 0.5f;
            contact.enabled = true;
            yield return new WaitForSecondsRealtime(0.75f);
            float heldPressure = ReadPublishedFieldPressure("TerrainGrassRenderTextureTestScene");

            contact.enabled = false;
            yield return new WaitForSecondsRealtime(0.75f);
            float recoveringPressure = ReadPublishedFieldPressure("TerrainGrassRenderTextureTestScene");

            yield return new WaitForSecondsRealtime(1.5f);
            float recoveredPressure = ReadPublishedFieldPressure("TerrainGrassRenderTextureTestScene");

            Assert.That(heldPressure, Is.GreaterThan(0.5f),
                $"RenderTexture field was not pressed while the stationary target was inside the contact box: {heldPressure:0.0000}.");
            Assert.That(recoveringPressure, Is.LessThan(heldPressure),
                $"RenderTexture field did not recover while no input was changing: held={heldPressure:0.0000}, recovering={recoveringPressure:0.0000}.");
            Assert.That(recoveredPressure, Is.LessThan(0.05f),
                $"RenderTexture field did not finish its two-second recovery without input: {recoveredPressure:0.0000}.");
        }

        [UnityTest]
        public IEnumerator ComputeFieldVariantPressesMovesAndRecovers()
        {
            yield return RunVariant(
                "TerrainGrassComputeFieldTestScene",
                "RAV.Scripts.Gameplay.Grass.TerrainGrassComputeFieldInteraction",
                false);
        }

        [UnityTest]
        public IEnumerator ComputeFieldVariantUsesTheExactBoxColliderFootprint()
        {
            RemoveLayerCullingCallback();
            AsyncOperation load = SceneManager.LoadSceneAsync("TerrainGrassComputeFieldTestScene", LoadSceneMode.Single);
            Assert.That(load, Is.Not.Null);
            yield return load;
            yield return null;

            GameObject grass = GameObject.Find("SingleGrassBlade");
            GameObject cube = GameObject.Find("GrassTestCube");
            BoxCollider contact = GameObject.Find("GroundContact_Debug")?.GetComponent<BoxCollider>();
            Assert.That(grass, Is.Not.Null);
            Assert.That(cube, Is.Not.Null);
            Assert.That(contact, Is.Not.Null);

            contact.enabled = false;
            cube.transform.position = grass.transform.position + new Vector3(2.4f, 0.5f, 2.4f);
            yield return new WaitForSecondsRealtime(0.15f);

            contact.enabled = true;
            cube.transform.position = grass.transform.position + Vector3.up * 0.5f;
            yield return new WaitForSecondsRealtime(0.5f);

            float insidePressure = ReadPublishedFieldPressureAtWorldPosition(
                "ComputeField",
                grass.transform.position + new Vector3(0.35f, 0f, 0.25f));
            float outsidePressure = ReadPublishedFieldPressureAtWorldPosition(
                "ComputeField",
                grass.transform.position + new Vector3(0.65f, 0f, 0.25f));

            Assert.That(insidePressure, Is.GreaterThan(0.5f),
                $"The point inside the 1.1 x 1.1 BoxCollider must be pressed, pressure={insidePressure:0.0000}.");
            Assert.That(outsidePressure, Is.LessThan(0.05f),
                $"The point outside the BoxCollider must not be pressed, pressure={outsidePressure:0.0000}.");
        }

        [UnityTest]
        public IEnumerator ComputeFieldVariantUsesSmoothBendingAndSlowConfiguredRecovery()
        {
            RemoveLayerCullingCallback();
            AsyncOperation load = SceneManager.LoadSceneAsync("TerrainGrassComputeFieldTestScene", LoadSceneMode.Single);
            Assert.That(load, Is.Not.Null);
            yield return load;
            yield return null;

            GameObject grass = GameObject.Find("SingleGrassBlade");
            GameObject cube = GameObject.Find("GrassTestCube");
            BoxCollider contact = GameObject.Find("GroundContact_Debug")?.GetComponent<BoxCollider>();
            Assert.That(grass, Is.Not.Null);
            Assert.That(cube, Is.Not.Null);
            Assert.That(contact, Is.Not.Null);

            Vector3 grassPosition = grass.transform.position;
            Vector3 awayPosition = grassPosition + Vector3.right * 2.4f;
            contact.enabled = false;
            cube.transform.position = awayPosition;
            yield return new WaitForSecondsRealtime(0.15f);

            contact.enabled = true;
            cube.transform.position = grassPosition + Vector3.up * 0.5f;
            yield return null;
            float earlyPressure = ReadPublishedFieldPressureAtWorldPosition("ComputeField", grassPosition);
            contact.enabled = false;
            cube.transform.position = awayPosition;

            yield return new WaitForSecondsRealtime(0.5f);
            float heldPressure = ReadPublishedFieldPressureAtWorldPosition("ComputeField", grassPosition);
            yield return new WaitForSecondsRealtime(0.5f);
            float earlyRecoveryPressure = ReadPublishedFieldPressureAtWorldPosition("ComputeField", grassPosition);

            Assert.That(earlyPressure, Is.GreaterThan(0f));
            Assert.That(earlyPressure, Is.LessThan(0.8f),
                $"ComputeField bending should ramp over 0.4 seconds, early pressure={earlyPressure:0.0000}.");
            Assert.That(heldPressure, Is.GreaterThan(0.99f),
                $"ComputeField did not reach the contact pressure after its 0.4 second bend ramp: {heldPressure:0.0000}.");
            Assert.That(earlyRecoveryPressure, Is.LessThan(heldPressure));
            Assert.That(earlyRecoveryPressure, Is.GreaterThan(0.8f),
                $"ComputeField recovered too quickly despite the configured 180 second recovery: {earlyRecoveryPressure:0.0000}.");
        }

        [UnityTest]
        public IEnumerator ComputeFieldVariantRecoveryDurationChangesHighPrecisionRecoveryRate()
        {
            RemoveLayerCullingCallback();
            AsyncOperation load = SceneManager.LoadSceneAsync("TerrainGrassComputeFieldTestScene", LoadSceneMode.Single);
            Assert.That(load, Is.Not.Null);
            yield return load;
            yield return null;

            GameObject grass = GameObject.Find("SingleGrassBlade");
            GameObject cube = GameObject.Find("GrassTestCube");
            BoxCollider contact = GameObject.Find("GroundContact_Debug")?.GetComponent<BoxCollider>();
            Type ownerType = FindGameType("RAV.Scripts.Gameplay.Grass.TerrainGrassComputeFieldInteraction");
            Behaviour owner = cube?.GetComponent(ownerType) as Behaviour;
            Assert.That(grass, Is.Not.Null);
            Assert.That(cube, Is.Not.Null);
            Assert.That(contact, Is.Not.Null);
            Assert.That(owner, Is.Not.Null);

            RenderTexture field = Shader.GetGlobalTexture("_RAV_CS_Field") as RenderTexture;
            Assert.That(field, Is.Not.Null);
            Assert.That(field.format, Is.EqualTo(RenderTextureFormat.ARGBFloat));

            Vector3 grassPosition = grass.transform.position;
            Vector3 awayPosition = grassPosition + Vector3.right * 2.4f;
            SetPrivateField(owner, "recoveryDuration", 200f);
            contact.enabled = false;
            cube.transform.position = awayPosition;
            yield return new WaitForSecondsRealtime(0.15f);

            contact.enabled = true;
            cube.transform.position = grassPosition + Vector3.up * 0.5f;
            yield return new WaitForSecondsRealtime(0.75f);
            float heldPressureAt200 = ReadPublishedFieldPressureAtWorldPosition("ComputeField", grassPosition);

            contact.enabled = false;
            cube.transform.position = awayPosition;
            yield return new WaitForSecondsRealtime(1f);
            float recoveredPressureAt200 = ReadPublishedFieldPressureAtWorldPosition("ComputeField", grassPosition);

            contact.enabled = true;
            cube.transform.position = grassPosition + Vector3.up * 0.5f;
            yield return new WaitForSecondsRealtime(0.75f);
            SetPrivateField(owner, "recoveryDuration", 2000f);

            contact.enabled = false;
            cube.transform.position = awayPosition;
            yield return new WaitForSecondsRealtime(1f);
            float recoveredPressureAt2000 = ReadPublishedFieldPressureAtWorldPosition("ComputeField", grassPosition);

            Assert.That(heldPressureAt200, Is.GreaterThan(0.8f));
            Assert.That(recoveredPressureAt200, Is.LessThan(recoveredPressureAt2000 - 0.0015f),
                $"Recovery duration did not change the field rate: 200s={recoveredPressureAt200:0.000000}, 2000s={recoveredPressureAt2000:0.000000}.");
            Assert.That(recoveredPressureAt2000, Is.LessThan(0.99999f),
                $"The 2000-second recovery field did not advance at all: {recoveredPressureAt2000:0.000000}.");
        }

        [UnityTest]
        public IEnumerator StructuredBufferVariantPressesMovesAndRecovers()
        {
            yield return RunVariant(
                "TerrainGrassStructuredBufferTestScene",
                "RAV.Scripts.Gameplay.Grass.TerrainGrassStructuredBufferInteraction",
                false);
        }

        [UnityTest]
        public IEnumerator CpuGridVariantPressesMovesAndRecovers()
        {
            yield return RunVariant(
                "TerrainGrassCpuGridTestScene",
                "RAV.Scripts.Gameplay.Grass.TerrainGrassCpuGridInteraction",
                false);
        }

        [UnityTest]
        public IEnumerator PerBladePhysicsVariantPressesMovesAndRecovers()
        {
            yield return RunVariant(
                "TerrainGrassPerBladePhysicsTestScene",
                "RAV.Scripts.Gameplay.Grass.TerrainGrassPerBladePhysicsInteraction",
                true);
        }

        private IEnumerator RunVariant(string sceneName, string ownerTypeName, bool ownerIsOnGrass)
        {
            RemoveLayerCullingCallback();
            AsyncOperation load = SceneManager.LoadSceneAsync(sceneName, LoadSceneMode.Single);
            Assert.That(load, Is.Not.Null, $"The scene '{sceneName}' must be present in Build Settings.");
            yield return load;
            yield return null;

            GameObject grass = GameObject.Find("SingleGrassBlade");
            GameObject cube = GameObject.Find("GrassTestCube");
            Camera camera = GameObject.Find("DebugCamera")?.GetComponent<Camera>();
            Type ownerType = FindGameType(ownerTypeName);
            GameObject ownerObject = ownerIsOnGrass ? grass : cube;
            Behaviour owner = ownerObject?.GetComponent(ownerType) as Behaviour;
            BoxCollider contact = GameObject.Find("GroundContact_Debug")?.GetComponent<BoxCollider>();

            Assert.That(grass, Is.Not.Null, sceneName);
            Assert.That(cube, Is.Not.Null, sceneName);
            Assert.That(camera, Is.Not.Null, sceneName);
            Assert.That(owner, Is.Not.Null, sceneName);
            Assert.That(contact, Is.Not.Null, sceneName);
            MeshRenderer[] grassRenderers = grass.GetComponentsInChildren<MeshRenderer>(true);
            Assert.That(grassRenderers, Has.Length.EqualTo(1), sceneName);
            Assert.That(GameObject.Find("GrassInteractionDebugProbe"), Is.Null, sceneName);
            Assert.That(GameObject.Find("DebugTerrain"), Is.Null, sceneName);
            DisableGrassWind(grassRenderers[0]);

            _renderTexture = new RenderTexture(RenderWidth, RenderHeight, 24, RenderTextureFormat.ARGB32)
            {
                name = $"{sceneName}_RenderedTest"
            };
            _renderTexture.Create();
            camera.targetTexture = _renderTexture;

            Vector3 grassPosition = grass.transform.position;
            Vector3 awayPosition = grassPosition + Vector3.right * 2.4f;
            owner.enabled = true;
            contact.enabled = false;
            cube.transform.position = awayPosition;
            yield return new WaitForSecondsRealtime(0.25f);
            Color32[] baseline = RenderAndRead(camera);

            contact.enabled = true;
            cube.transform.position = grassPosition + Vector3.up * 0.5f;
            yield return new WaitForSecondsRealtime(PressDuration);
            Color32[] held = RenderAndRead(camera);
            float heldDifference = CompareGrass(baseline, held, camera, grassPosition).DifferenceEnergy;
            float heldFieldPressure = ReadPublishedFieldPressure(sceneName);
            Debug.Log($"[TerrainGrassVariantFieldHeld] scene={sceneName}, fieldPressure={heldFieldPressure:0.0000}");
            Assert.That(heldDifference, Is.GreaterThan(0.003f), $"{sceneName} held difference={heldDifference:0.0000}");

            cube.transform.position = awayPosition;
            yield return new WaitForSecondsRealtime(0.12f);
            contact.enabled = false;
            yield return new WaitForSecondsRealtime(0.18f);
            Color32[] released = RenderAndRead(camera);
            if (sceneName == "TerrainGrassComputeFieldTestScene")
            {
                // Compare identical geometry after the cube has moved off the grass.
                Vector4 settings = Shader.GetGlobalVector("_RAV_CS_Darkening");
                Assert.That(settings.x, Is.EqualTo(0.2f).Within(0.0001f));
                try
                {
                    Shader.SetGlobalVector("_RAV_CS_Darkening", Vector4.zero);
                    Color32[] unshaded = RenderAndRead(camera);
                    SaveColorComparison("cube", released);
                    SaveColorComparison("cube-original", unshaded);
                    long delta = 0;
                    for (int i = 0; i < released.Length; i++)
                        delta += unshaded[i].r + unshaded[i].g + unshaded[i].b
                            - released[i].r - released[i].g - released[i].b;
                    Debug.Log($"ComputeField grass color delta={delta}");
                    Assert.That(delta, Is.GreaterThan(1000L));
                }
                finally
                {
                    Shader.SetGlobalVector("_RAV_CS_Darkening", settings);
                }
            }
            float releasedDifference = CompareGrass(baseline, released, camera, grassPosition).DifferenceEnergy;
            float releasedPressure = GetDebugPressure(sceneName, ownerIsOnGrass);
            float releasedFieldPressure = ReadPublishedFieldPressure(sceneName);
            Debug.Log(
                $"[TerrainGrassVariantField] scene={sceneName}, fieldPressure={releasedFieldPressure:0.0000}, "
                + $"debugPressure={releasedPressure:0.0000}");
            Assert.That(releasedDifference, Is.GreaterThan(0.0005f), $"{sceneName} release difference={releasedDifference:0.0000}");
            if (!ownerIsOnGrass && !sceneName.Contains("StructuredBuffer"))
            {
                Assert.That(releasedFieldPressure, Is.GreaterThan(0.05f),
                    $"{sceneName} published field pressure={releasedFieldPressure:0.0000}");
            }
            Assert.That(releasedPressure, Is.GreaterThan(0.05f), $"{sceneName} release pressure={releasedPressure:0.0000}");

            yield return new WaitForSecondsRealtime(2f);
            Color32[] recovering = RenderAndRead(camera);
            float recoveringDifference = CompareGrass(baseline, recovering, camera, grassPosition).DifferenceEnergy;
            float recoveringPressure = GetDebugPressure(sceneName, ownerIsOnGrass);
            Assert.That(recoveringPressure, Is.LessThan(releasedPressure),
                $"{sceneName} did not recover: releasePressure={releasedPressure:0.0000}, recoveryPressure={recoveringPressure:0.0000}");

            AssertVariantOutput(sceneName, ownerIsOnGrass);
            Debug.Log(
                $"[TerrainGrassVariant] scene={sceneName}, held={heldDifference:0.0000}, "
                + $"released={releasedDifference:0.0000}, recovering={recoveringDifference:0.0000}, "
                + $"releasePressure={releasedPressure:0.0000}, recoveryPressure={recoveringPressure:0.0000}");
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            Time.timeScale = 1f;
            RestoreLayerCullingCallback();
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

        private void AssertVariantOutput(string sceneName, bool ownerIsOnGrass)
        {
            if (ownerIsOnGrass)
            {
                Assert.That(Shader.GetGlobalFloat("_RAV_GrassVariantMode"), Is.EqualTo(0f));
                return;
            }

            if (sceneName.Contains("RenderTexture"))
            {
                Assert.That(Shader.GetGlobalFloat("_RAV_RT_Count"), Is.EqualTo(1f));
            }
            else if (sceneName.Contains("ComputeField"))
            {
                Assert.That(Shader.GetGlobalFloat("_RAV_CS_Count"), Is.EqualTo(1f));
            }
            else if (sceneName.Contains("StructuredBuffer"))
            {
                Assert.That(Shader.GetGlobalFloat("_RAV_SB_Count"), Is.EqualTo(1f));
            }
            else
            {
                Assert.That(Shader.GetGlobalTexture("_RAV_CPU_Field"), Is.Not.Null);
            }
        }

        private static void SaveColorComparison(string name, Color32[] pixels)
        {
            System.IO.Directory.CreateDirectory("Logs/MapGrass");
            var image = new Texture2D(RenderWidth, RenderHeight, TextureFormat.RGBA32, false);
            image.SetPixels32(pixels);
            image.Apply();
            System.IO.File.WriteAllBytes($"Logs/MapGrass/{name}.png", image.EncodeToPNG());
            Object.Destroy(image);
        }

        private Color32[] RenderAndRead(Camera camera)
        {
            RenderTexture previous = RenderTexture.active;
            RenderTexture.active = _renderTexture;
            camera.Render();
            Texture2D texture = new Texture2D(RenderWidth, RenderHeight, TextureFormat.RGBA32, false);
            texture.ReadPixels(new Rect(0, 0, RenderWidth, RenderHeight), 0, 0, false);
            texture.Apply(false, false);
            Color32[] pixels = texture.GetPixels32();
            Object.Destroy(texture);
            RenderTexture.active = previous;
            return pixels;
        }

        private static RenderComparison CompareGrass(
            Color32[] baseline,
            Color32[] current,
            Camera camera,
            Vector3 worldPosition)
        {
            Vector3 screenPoint = camera.WorldToScreenPoint(worldPosition);
            int centerX = Mathf.RoundToInt(screenPoint.x);
            int centerY = Mathf.RoundToInt(screenPoint.y);
            int outerRadius = 58;
            int innerRadius = 4;
            int samples = 0;
            float energy = 0f;

            int minX = Mathf.Max(0, centerX - outerRadius);
            int maxX = Mathf.Min(RenderWidth - 1, centerX + outerRadius);
            int minY = Mathf.Max(0, centerY - outerRadius);
            int maxY = Mathf.Min(RenderHeight - 1, centerY + outerRadius);
            for (int y = minY; y <= maxY; y++)
            {
                for (int x = minX; x <= maxX; x++)
                {
                    float distance = Vector2.Distance(new Vector2(x, y), new Vector2(centerX, centerY));
                    if (distance < innerRadius || distance > outerRadius)
                    {
                        continue;
                    }

                    int pixelIndex = y * RenderWidth + x;
                    energy += (
                        Mathf.Abs(baseline[pixelIndex].r - current[pixelIndex].r)
                        + Mathf.Abs(baseline[pixelIndex].g - current[pixelIndex].g)
                        + Mathf.Abs(baseline[pixelIndex].b - current[pixelIndex].b)) / (255f * 3f);
                    samples++;
                }
            }

            return new RenderComparison(samples, samples > 0 ? energy / samples : 0f);
        }

        private static Type FindGameType(string fullName)
        {
            Assembly[] assemblies = AppDomain.CurrentDomain.GetAssemblies();
            for (int index = 0; index < assemblies.Length; index++)
            {
                Type type = assemblies[index].GetType(fullName);
                if (type != null)
                {
                    return type;
                }
            }

            Assert.Fail($"Game type '{fullName}' was not found.");
            return null;
        }

        private static void SetPrivateField(object target, string fieldName, object value)
        {
            FieldInfo field = target.GetType().GetField(fieldName, BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.That(field, Is.Not.Null, $"Private field '{fieldName}' was not found on {target.GetType().Name}.");
            field.SetValue(target, value);
        }

        private static void DisableGrassWind(MeshRenderer renderer)
        {
            Material material = renderer.material;
            string[] windProperties =
            {
                "Wind_Intensity",
                "Wind_Speed",
                "Wind_Blast",
                "Wind_Turbulence",
                "Wind_Ripples"
            };
            for (int index = 0; index < windProperties.Length; index++)
            {
                if (material.HasProperty(windProperties[index]))
                {
                    material.SetFloat(windProperties[index], 0f);
                }
            }
        }

        private static float GetDebugPressure(string sceneName, bool ownerIsOnGrass)
        {
            string propertyName = ownerIsOnGrass
                ? "_RAV_BLADE_DebugPressure"
                : sceneName.Contains("RenderTexture")
                    ? "_RAV_RT_DebugPressure"
                    : sceneName.Contains("ComputeField")
                        ? "_RAV_CS_DebugPressure"
                        : sceneName.Contains("StructuredBuffer")
                            ? "_RAV_SB_DebugPressure"
                            : "_RAV_CPU_DebugPressure";
            return Shader.GetGlobalFloat(propertyName);
        }

        private static float ReadPublishedFieldPressure(string sceneName)
        {
            if (sceneName.Contains("StructuredBuffer") || sceneName.Contains("PerBladePhysics"))
            {
                return 0f;
            }

            string textureName = sceneName.Contains("RenderTexture")
                ? "_RAV_RT_Field"
                : sceneName.Contains("ComputeField")
                    ? "_RAV_CS_Field"
                    : "_RAV_CPU_Field";
            Texture texture = Shader.GetGlobalTexture(textureName);
            if (texture is Texture2D texture2D)
            {
                return texture2D.GetPixelBilinear(0.5f, 0.5f).r;
            }

            if (texture is RenderTexture renderTexture)
            {
                RenderTexture previous = RenderTexture.active;
                RenderTexture.active = renderTexture;
                TextureFormat sampleFormat = renderTexture.format == RenderTextureFormat.ARGB32
                    ? TextureFormat.RGBA32
                    : TextureFormat.RGBAFloat;
                Texture2D sample = new Texture2D(1, 1, sampleFormat, false, sampleFormat == TextureFormat.RGBAFloat);
                int x = Mathf.Clamp(renderTexture.width / 2, 0, renderTexture.width - 1);
                int y = Mathf.Clamp(renderTexture.height / 2, 0, renderTexture.height - 1);
                sample.ReadPixels(new Rect(x, y, 1, 1), 0, 0, false);
                sample.Apply(false, false);
                float pressure = sample.GetPixel(0, 0).r;
                Object.Destroy(sample);
                RenderTexture.active = previous;
                return pressure;
            }

            return 0f;
        }

        private static float ReadPublishedFieldPressureAtWorldPosition(string sceneName, Vector3 worldPosition)
        {
            if (sceneName.Contains("StructuredBuffer") || sceneName.Contains("PerBladePhysics"))
            {
                return 0f;
            }

            string textureName = sceneName.Contains("RenderTexture")
                ? "_RAV_RT_Field"
                : sceneName.Contains("ComputeField")
                    ? "_RAV_CS_Field"
                    : "_RAV_CPU_Field";
            Texture texture = Shader.GetGlobalTexture(textureName);
            Vector2 uv = new Vector2(
                (worldPosition.x + 4f) / 8f,
                (worldPosition.z + 4f) / 8f);
            uv = new Vector2(Mathf.Clamp01(uv.x), Mathf.Clamp01(uv.y));

            if (texture is Texture2D texture2D)
            {
                return texture2D.GetPixelBilinear(uv.x, uv.y).r;
            }

            if (texture is RenderTexture renderTexture)
            {
                RenderTexture previous = RenderTexture.active;
                RenderTexture.active = renderTexture;
                TextureFormat sampleFormat = renderTexture.format == RenderTextureFormat.ARGB32
                    ? TextureFormat.RGBA32
                    : TextureFormat.RGBAFloat;
                Texture2D sample = new Texture2D(1, 1, sampleFormat, false, sampleFormat == TextureFormat.RGBAFloat);
                int x = Mathf.Clamp(Mathf.FloorToInt(uv.x * renderTexture.width), 0, renderTexture.width - 1);
                int y = Mathf.Clamp(Mathf.FloorToInt(uv.y * renderTexture.height), 0, renderTexture.height - 1);
                sample.ReadPixels(new Rect(x, y, 1, 1), 0, 0, false);
                sample.Apply(false, false);
                float pressure = sample.GetPixel(0, 0).r;
                Object.Destroy(sample);
                RenderTexture.active = previous;
                return pressure;
            }

            return 0f;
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
            for (int index = 0; index < callbacks.Length; index++)
            {
                Delegate callback = callbacks[index];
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

        private readonly struct RenderComparison
        {
            public readonly int SampleCount;
            public readonly float DifferenceEnergy;

            public RenderComparison(int sampleCount, float differenceEnergy)
            {
                SampleCount = sampleCount;
                DifferenceEnergy = differenceEnergy;
            }
        }
    }
}
