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
    public static class TerrainGrassInteractionDebugSceneBuilder
    {
        public const string ScenePath = "Assets/Game/Tests/Scenes/GrassInteraction/01_Legacy_Debug/TerrainGrassInteractionDebugScene.unity";
        public const string SceneName = "TerrainGrassInteractionDebugScene";
        public const string SingleBladeScenePath = "Assets/Game/Tests/Scenes/GrassInteraction/01_Legacy_Debug/TerrainGrassSingleBladeTestScene.unity";

        private const string SceneRootFolder = "Assets/Game/Tests/Scenes/GrassInteraction";
        private const string LegacyFolder = SceneRootFolder + "/01_Legacy_Debug";
        private const string SupportFolder = SceneRootFolder + "/00_Support";
        private const string TerrainDataPath = SupportFolder + "/TerrainGrassInteractionDebugTerrain.asset";
        private const string CubeMaterialPath = SupportFolder + "/TerrainGrassInteractionDebugCube.mat";
        private const string GrassPrefabPath = "Assets/TerrainDemoScene_URP/Prefabs/Details/Grass_A.prefab";
        private const int HeightmapResolution = 33;
        private const int DetailResolution = 64;
        private const int DetailPatchResolution = 16;

        [MenuItem("RAV/Tests/Create Terrain Grass Interaction Debug Scene")]
        public static void CreateOrUpdateScene()
        {
            EnsureFolder();

            TerrainData terrainData = CreateTerrainData();
            Material cubeMaterial = CreateCubeMaterial();

            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            CreateTerrain(terrainData);
            GroundContactGrassInteraction interaction = CreateTestCube(cubeMaterial);
            CreateDebugGrassInstances();
            Camera debugCamera = CreateCamera();
            CreateDebugProbe(interaction, debugCamera);
            CreateLighting();

            EditorSceneManager.SaveScene(scene, ScenePath);
            AddToBuildSettings();
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Selection.activeObject = AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath);
            Debug.Log($"Created {ScenePath} with terrain grass, a test cube, camera, and lighting.");
        }

        [MenuItem("RAV/Tests/Create Terrain Grass Single-Blade Test Scene")]
        public static void CreateSingleBladeTestScene()
        {
            EnsureFolder();

            Material cubeMaterial = CreateCubeMaterial();
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            CreateSingleBladeGround();
            GroundContactGrassInteraction interaction = CreateTestCube(cubeMaterial, new Vector3(0f, 0.5f, 0f));
            CreateSingleGrassBlade();
            Camera debugCamera = CreateSingleBladeCamera();
            CreateDebugProbe(interaction, debugCamera);
            CreateLighting();

            EditorSceneManager.SaveScene(scene, SingleBladeScenePath);
            AddSceneToBuildSettings(SingleBladeScenePath);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Selection.activeObject = AssetDatabase.LoadAssetAtPath<SceneAsset>(SingleBladeScenePath);
            Debug.Log($"Created {SingleBladeScenePath} with exactly one grass prefab instance and one test cube.");
        }

        private static TerrainData CreateTerrainData()
        {
            if (AssetDatabase.LoadAssetAtPath<TerrainData>(TerrainDataPath) != null)
            {
                AssetDatabase.DeleteAsset(TerrainDataPath);
            }

            TerrainData terrainData = new TerrainData
            {
                heightmapResolution = HeightmapResolution,
                size = new Vector3(24f, 2f, 24f)
            };

            terrainData.SetHeights(0, 0, new float[HeightmapResolution, HeightmapResolution]);
            terrainData.SetDetailResolution(DetailResolution, DetailPatchResolution);

            GameObject grassPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(GrassPrefabPath);
            if (grassPrefab == null)
            {
                throw new FileNotFoundException("Terrain detail grass prefab was not found.", GrassPrefabPath);
            }

            DetailPrototype grassPrototype = new DetailPrototype
            {
                prototype = grassPrefab,
                usePrototypeMesh = true,
                useInstancing = true,
                useDensityScaling = false,
                renderMode = DetailRenderMode.VertexLit,
                minWidth = 1.1f,
                maxWidth = 1.45f,
                minHeight = 1.4f,
                maxHeight = 1.9f,
                density = 2.5f,
                targetCoverage = 0.85f,
                noiseSpread = 0.1f,
                healthyColor = new Color(0.55f, 0.85f, 0.45f),
                dryColor = new Color(0.42f, 0.7f, 0.3f)
            };

            terrainData.detailPrototypes = new[] { grassPrototype };
            int[,] density = new int[DetailResolution, DetailResolution];
            for (int z = 4; z < DetailResolution - 4; z++)
            {
                for (int x = 4; x < DetailResolution - 4; x++)
                {
                    density[z, x] = 16;
                }
            }

            terrainData.SetDetailLayer(0, 0, 0, density);
            AssetDatabase.CreateAsset(terrainData, TerrainDataPath);
            return terrainData;
        }

        private static Material CreateCubeMaterial()
        {
            Material existingMaterial = AssetDatabase.LoadAssetAtPath<Material>(CubeMaterialPath);
            if (existingMaterial != null)
            {
                return existingMaterial;
            }

            Shader shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null)
            {
                shader = Shader.Find("Standard");
            }

            Material material = new Material(shader)
            {
                name = "TerrainGrassInteractionDebugCube"
            };
            if (material.HasProperty("_BaseColor"))
            {
                material.SetColor("_BaseColor", new Color(0.95f, 0.25f, 0.05f, 1f));
            }
            else if (material.HasProperty("_Color"))
            {
                material.SetColor("_Color", new Color(0.95f, 0.25f, 0.05f, 1f));
            }

            AssetDatabase.CreateAsset(material, CubeMaterialPath);
            return material;
        }

        private static void CreateTerrain(TerrainData terrainData)
        {
            GameObject terrainObject = Terrain.CreateTerrainGameObject(terrainData);
            terrainObject.name = "DebugTerrain";
            Terrain terrain = terrainObject.GetComponent<Terrain>();
            terrain.drawInstanced = true;
            terrain.detailObjectDistance = 50f;
            terrain.detailObjectDensity = 1f;
            terrain.heightmapPixelError = 1f;
            terrain.drawTreesAndFoliage = true;
        }

        private static GroundContactGrassInteraction CreateTestCube(Material cubeMaterial)
        {
            return CreateTestCube(cubeMaterial, new Vector3(12f, 0.5f, 12f));
        }

        private static GroundContactGrassInteraction CreateTestCube(Material cubeMaterial, Vector3 position)
        {
            GameObject cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
            cube.name = "GrassTestCube";
            cube.transform.position = position;
            cube.transform.localScale = Vector3.one;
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

            GroundContactGrassInteraction interaction = cube.AddComponent<GroundContactGrassInteraction>();
            SerializedObject serializedInteraction = new SerializedObject(interaction);
            SerializedProperty radiusPadding = serializedInteraction.FindProperty("interactionRadiusPadding");
            if (radiusPadding != null)
            {
                radiusPadding.floatValue = 0.75f;
            }

            serializedInteraction.ApplyModifiedPropertiesWithoutUndo();
            return interaction;
        }

        private static void CreateSingleBladeGround()
        {
            GameObject ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
            ground.name = "SingleBladeGround";
            ground.transform.position = Vector3.zero;
            ground.transform.localScale = Vector3.one;
        }

        private static void CreateSingleGrassBlade()
        {
            GameObject grassPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(GrassPrefabPath);
            if (grassPrefab == null)
            {
                throw new FileNotFoundException("Single-blade grass prefab was not found.", GrassPrefabPath);
            }

            GameObject grass = PrefabUtility.InstantiatePrefab(grassPrefab) as GameObject;
            if (grass == null)
            {
                throw new InvalidOperationException("The single-blade grass prefab could not be instantiated.");
            }

            grass.name = "SingleGrassBlade";
            grass.transform.position = Vector3.zero;
            grass.transform.rotation = Quaternion.identity;
            grass.transform.localScale = Vector3.one;
        }

        private static Camera CreateSingleBladeCamera()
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

        private static Camera CreateCamera()
        {
            GameObject cameraObject = new GameObject("DebugCamera");
            cameraObject.tag = "MainCamera";
            cameraObject.transform.position = new Vector3(12f, 7.5f, 19f);
            cameraObject.transform.rotation = Quaternion.LookRotation(
                new Vector3(12f, 0.25f, 12f) - cameraObject.transform.position,
                Vector3.up);

            Camera camera = cameraObject.AddComponent<Camera>();
            camera.fieldOfView = 42f;
            camera.nearClipPlane = 0.05f;
            camera.farClipPlane = 100f;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(0.18f, 0.25f, 0.32f, 1f);
            return camera;
        }

        private static void CreateDebugProbe(
            GroundContactGrassInteraction interaction,
            Camera debugCamera)
        {
            GameObject probeObject = new GameObject("GrassInteractionDebugProbe");
            TerrainGrassInteractionDebugSceneProbe probe =
                probeObject.AddComponent<TerrainGrassInteractionDebugSceneProbe>();
            probe.Configure(interaction, debugCamera);
        }

        private static void CreateDebugGrassInstances()
        {
            GameObject grassPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(GrassPrefabPath);
            if (grassPrefab == null)
            {
                throw new FileNotFoundException("Terrain debug grass prefab was not found.", GrassPrefabPath);
            }

            GameObject grassRoot = new GameObject("GrassDebugInstances");
            const int radius = 7;
            const float spacing = 0.7f;
            const float center = 12f;
            for (int z = -radius; z <= radius; z++)
            {
                for (int x = -radius; x <= radius; x++)
                {
                    if (x == 0 && z == 0)
                    {
                        continue;
                    }

                    GameObject grass = PrefabUtility.InstantiatePrefab(grassPrefab) as GameObject;
                    if (grass == null)
                    {
                        continue;
                    }

                    grass.name = $"Grass_Debug_{x + radius}_{z + radius}";
                    grass.transform.SetParent(grassRoot.transform, false);
                    grass.transform.position = new Vector3(
                        center + x * spacing,
                        0f,
                        center + z * spacing);
                    grass.transform.rotation = Quaternion.Euler(0f, (x * 37f + z * 17f) % 360f, 0f);
                    grass.transform.localScale = Vector3.one * 1.15f;
                }
            }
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

        private static void EnsureFolder()
        {
            EnsureFolderPath(LegacyFolder);
            EnsureFolderPath(SupportFolder);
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

        private static void AddToBuildSettings()
        {
            AddSceneToBuildSettings(ScenePath);
        }

        private static void AddSceneToBuildSettings(string scenePath)
        {
            List<EditorBuildSettingsScene> scenes = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
            for (int i = 0; i < scenes.Count; i++)
            {
                if (scenes[i].path == scenePath)
                {
                    scenes[i].enabled = true;
                    EditorBuildSettings.scenes = scenes.ToArray();
                    return;
                }
            }

            scenes.Add(new EditorBuildSettingsScene(scenePath, true));
            EditorBuildSettings.scenes = scenes.ToArray();
        }
    }
}
