using System;
using System.Collections.Generic;
using System.IO;
using RAV.Scripts.Gameplay.Grass;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace RAV.Editor
{
    public static class GrassInteractionVariantsSceneBuilder
    {
        private const string SceneRootFolder = "Assets/Game/Tests/Scenes/GrassInteraction";
        private const string SupportFolder = SceneRootFolder + "/00_Support";
        private const string VariantsFolder = SceneRootFolder + "/02_Independent_Variants";
        private const string RenderTextureFolder = VariantsFolder + "/01_RenderTexture_GPU";
        private const string ComputeFieldFolder = VariantsFolder + "/02_ComputeField_GPU";
        private const string StructuredBufferFolder = VariantsFolder + "/03_StructuredBuffer_GPU";
        private const string CpuGridFolder = VariantsFolder + "/04_CpuGrid_Burst";
        private const string PerBladeFolder = VariantsFolder + "/05_PerBladePhysics_Comparison";
        private const string GrassPrefabPath = "Assets/TerrainDemoScene_URP/Prefabs/Details/Grass_A.prefab";
        private const string CubeMaterialPath = SupportFolder + "/TerrainGrassInteractionDebugCube.mat";
        private const string StampShaderPath = "Assets/Game/Shaders/GrassInteractionStamp.shader";
        private const string ComputeShaderPath = "Assets/Game/Shaders/TerrainGrassComputeField.compute";
        private static readonly Vector4 FieldBounds = new Vector4(-4f, -4f, 8f, 8f);

        private static readonly VariantDefinition[] Definitions =
        {
            new VariantDefinition(
                "TerrainGrassRenderTextureTestScene",
                RenderTextureFolder + "/TerrainGrassRenderTextureTestScene.unity",
                VariantKind.RenderTexture),
            new VariantDefinition(
                "TerrainGrassComputeFieldTestScene",
                ComputeFieldFolder + "/TerrainGrassComputeFieldTestScene.unity",
                VariantKind.ComputeField),
            new VariantDefinition(
                "TerrainGrassStructuredBufferTestScene",
                StructuredBufferFolder + "/TerrainGrassStructuredBufferTestScene.unity",
                VariantKind.StructuredBuffer),
            new VariantDefinition(
                "TerrainGrassCpuGridTestScene",
                CpuGridFolder + "/TerrainGrassCpuGridTestScene.unity",
                VariantKind.CpuGrid),
            new VariantDefinition(
                "TerrainGrassPerBladePhysicsTestScene",
                PerBladeFolder + "/TerrainGrassPerBladePhysicsTestScene.unity",
                VariantKind.PerBladePhysics)
        };

        [MenuItem("RAV/Tests/Create Five Grass Interaction Variant Scenes")]
        public static void CreateAllScenes()
        {
            EnsureFolder();
            AssetDatabase.Refresh();
            Material cubeMaterial = LoadCubeMaterial();
            GameObject grassPrefab = LoadRequiredAsset<GameObject>(GrassPrefabPath, "Grass_A prefab");
            Shader stampShader = AssetDatabase.LoadAssetAtPath<Shader>(StampShaderPath);
            ComputeShader computeShader = AssetDatabase.LoadAssetAtPath<ComputeShader>(ComputeShaderPath);
            if (stampShader == null || computeShader == null)
            {
                throw new FileNotFoundException("Grass variant shader assets could not be imported.");
            }

            for (int definitionIndex = 0; definitionIndex < Definitions.Length; definitionIndex++)
            {
                CreateScene(Definitions[definitionIndex], cubeMaterial, grassPrefab, stampShader, computeShader);
            }

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("Created all five independent Map-compatible grass interaction variant scenes.");
        }

        private static void CreateScene(
            VariantDefinition definition,
            Material cubeMaterial,
            GameObject grassPrefab,
            Shader stampShader,
            ComputeShader computeShader)
        {
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            CreateGround();
            GameObject grass = CreateGrass(grassPrefab);
            GameObject cube = CreateCube(cubeMaterial, grass.transform, out GrassVariantContactSensor sensor);
            CreateOwner(definition.Kind, cube, grass, sensor, stampShader, computeShader);
            CreateCamera();
            CreateLighting();

            EditorSceneManager.SaveScene(scene, definition.ScenePath);
            AddSceneToBuildSettings(definition.ScenePath);
        }

        private static void CreateOwner(
            VariantKind kind,
            GameObject cube,
            GameObject grass,
            GrassVariantContactSensor sensor,
            Shader stampShader,
            ComputeShader computeShader)
        {
            switch (kind)
            {
                case VariantKind.RenderTexture:
                    cube.AddComponent<TerrainGrassRenderTextureInteraction>()
                        .Configure(sensor, stampShader, FieldBounds);
                    break;
                case VariantKind.ComputeField:
                    cube.AddComponent<TerrainGrassComputeFieldInteraction>()
                        .Configure(sensor, computeShader, FieldBounds);
                    break;
                case VariantKind.StructuredBuffer:
                    cube.AddComponent<TerrainGrassStructuredBufferInteraction>()
                        .Configure(sensor);
                    break;
                case VariantKind.CpuGrid:
                    cube.AddComponent<TerrainGrassCpuGridInteraction>()
                        .Configure(sensor, FieldBounds);
                    break;
                case VariantKind.PerBladePhysics:
                    grass.AddComponent<TerrainGrassPerBladePhysicsInteraction>()
                        .Configure(sensor, grass.transform);
                    break;
                default:
                    throw new ArgumentOutOfRangeException(nameof(kind), kind, null);
            }
        }

        private static GameObject CreateGround()
        {
            GameObject ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
            ground.name = "SingleBladeGround";
            ground.transform.position = Vector3.zero;
            ground.transform.localScale = Vector3.one;
            return ground;
        }

        private static GameObject CreateCube(
            Material cubeMaterial,
            Transform contactTarget,
            out GrassVariantContactSensor sensor)
        {
            GameObject cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
            cube.name = "GrassTestCube";
            cube.transform.position = new Vector3(0f, 0.5f, 0f);
            cube.GetComponent<MeshRenderer>().sharedMaterial = cubeMaterial;

            int sensorLayer = LayerMask.NameToLayer("RobotGroundSensor");
            GameObject contactObject = new GameObject("GroundContact_Debug");
            if (sensorLayer >= 0)
            {
                contactObject.layer = sensorLayer;
            }

            contactObject.transform.SetParent(cube.transform, false);
            contactObject.transform.localPosition = new Vector3(0f, -0.45f, 0f);
            BoxCollider contact = contactObject.AddComponent<BoxCollider>();
            contact.isTrigger = true;
            contact.size = new Vector3(1.1f, 0.2f, 1.1f);

            sensor = cube.AddComponent<GrassVariantContactSensor>();
            sensor.Configure(new[] { contact }, contactTarget);
            return cube;
        }

        private static GameObject CreateGrass(GameObject grassPrefab)
        {
            GameObject grass = PrefabUtility.InstantiatePrefab(grassPrefab) as GameObject;
            if (grass == null)
            {
                throw new InvalidOperationException("The Grass_A prefab could not be instantiated.");
            }

            grass.name = "SingleGrassBlade";
            grass.transform.position = Vector3.zero;
            grass.transform.rotation = Quaternion.identity;
            grass.transform.localScale = Vector3.one;
            return grass;
        }

        private static Camera CreateCamera()
        {
            GameObject cameraObject = new GameObject("DebugCamera");
            cameraObject.tag = "MainCamera";
            cameraObject.transform.position = new Vector3(0f, 2.8f, 5.2f);
            cameraObject.transform.rotation = Quaternion.LookRotation(
                new Vector3(0f, 0.6f, 0f) - cameraObject.transform.position,
                Vector3.up);

            Camera camera = cameraObject.AddComponent<Camera>();
            camera.fieldOfView = 36f;
            camera.nearClipPlane = 0.05f;
            camera.farClipPlane = 100f;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(0.12f, 0.18f, 0.24f, 1f);
            return camera;
        }

        private static void CreateLighting()
        {
            GameObject lightObject = new GameObject("DebugSun");
            lightObject.transform.rotation = Quaternion.Euler(50f, -30f, 0f);
            Light light = lightObject.AddComponent<Light>();
            light.type = LightType.Directional;
            light.intensity = 2f;
            light.color = new Color(1f, 0.93f, 0.8f);
            RenderSettings.ambientLight = new Color(0.25f, 0.3f, 0.35f);
        }

        private static Material LoadCubeMaterial()
        {
            Material material = AssetDatabase.LoadAssetAtPath<Material>(CubeMaterialPath);
            if (material != null)
            {
                return material;
            }

            Shader shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            material = new Material(shader) { name = "TerrainGrassInteractionDebugCube" };
            if (material.HasProperty("_BaseColor"))
            {
                material.SetColor("_BaseColor", new Color(0.95f, 0.25f, 0.05f, 1f));
            }

            AssetDatabase.CreateAsset(material, CubeMaterialPath);
            return material;
        }

        private static T LoadRequiredAsset<T>(string path, string description) where T : UnityEngine.Object
        {
            T asset = AssetDatabase.LoadAssetAtPath<T>(path);
            if (asset == null)
            {
                throw new FileNotFoundException($"Required {description} was not found.", path);
            }

            return asset;
        }

        private static void EnsureFolder()
        {
            EnsureFolderPath(SupportFolder);
            EnsureFolderPath(RenderTextureFolder);
            EnsureFolderPath(ComputeFieldFolder);
            EnsureFolderPath(StructuredBufferFolder);
            EnsureFolderPath(CpuGridFolder);
            EnsureFolderPath(PerBladeFolder);
        }

        private static void EnsureFolderPath(string folderPath)
        {
            string[] segments = folderPath.Split('/');
            string currentPath = segments[0];
            for (int segmentIndex = 1; segmentIndex < segments.Length; segmentIndex++)
            {
                string nextPath = currentPath + "/" + segments[segmentIndex];
                if (!AssetDatabase.IsValidFolder(nextPath))
                {
                    AssetDatabase.CreateFolder(currentPath, segments[segmentIndex]);
                }

                currentPath = nextPath;
            }
        }

        private static void AddSceneToBuildSettings(string scenePath)
        {
            List<EditorBuildSettingsScene> scenes = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
            for (int index = 0; index < scenes.Count; index++)
            {
                if (scenes[index].path == scenePath)
                {
                    scenes[index].enabled = true;
                    EditorBuildSettings.scenes = scenes.ToArray();
                    return;
                }
            }

            scenes.Add(new EditorBuildSettingsScene(scenePath, true));
            EditorBuildSettings.scenes = scenes.ToArray();
        }

        private readonly struct VariantDefinition
        {
            public readonly string SceneName;
            public readonly string ScenePath;
            public readonly VariantKind Kind;

            public VariantDefinition(string sceneName, string scenePath, VariantKind kind)
            {
                SceneName = sceneName;
                ScenePath = scenePath;
                Kind = kind;
            }
        }

        private enum VariantKind
        {
            RenderTexture,
            ComputeField,
            StructuredBuffer,
            CpuGrid,
            PerBladePhysics
        }
    }
}
