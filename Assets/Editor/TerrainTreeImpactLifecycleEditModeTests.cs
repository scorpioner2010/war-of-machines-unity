using NUnit.Framework;
using RAV.Scripts.Gameplay.TerrainTrees;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace RAV.Editor.Tests
{
    public sealed class TerrainTreeImpactLifecycleEditModeTests
    {
        private Scene _testScene;
        private Scene _managerScene;
        private Scene _previousActiveScene;
        private GameObject _managerObject;
        private GameObject _treePrefab;
        private Terrain _firstTerrain;
        private Terrain _secondTerrain;
        private TerrainData _terrainData;

        [SetUp]
        public void SetUp()
        {
            _previousActiveScene = SceneManager.GetActiveScene();
            _managerScene = EditorSceneManager.NewPreviewScene();
            _testScene = EditorSceneManager.NewPreviewScene();

            _terrainData = new TerrainData
            {
                name = "CodexTerrainTreeImpactLifecycle"
            };
            _terrainData.size = new Vector3(100f, 20f, 100f);

            _treePrefab = new GameObject("TerrainTreeImpactTestPrefab");
            SceneManager.MoveGameObjectToScene(_treePrefab, _managerScene);
            _terrainData.treePrototypes = new[]
            {
                new TreePrototype
                {
                    prefab = _treePrefab
                }
            };
            _terrainData.treeInstances = new[]
            {
                new TreeInstance
                {
                    position = new Vector3(0.25f, 0f, 0.25f),
                    widthScale = 1f,
                    heightScale = 1f,
                    prototypeIndex = 0
                },
                new TreeInstance
                {
                    position = new Vector3(0.75f, 0f, 0.75f),
                    widthScale = 1f,
                    heightScale = 1f,
                    prototypeIndex = 0
                }
            };

            _managerObject = new GameObject("TerrainTreeImpactLifecycleManager");
            SceneManager.MoveGameObjectToScene(_managerObject, _managerScene);
            _managerObject.AddComponent<TerrainTreeImpactManager>();
        }

        [TearDown]
        public void TearDown()
        {
            if (_testScene.IsValid() && _testScene.isLoaded)
            {
                EditorSceneManager.ClosePreviewScene(_testScene);
            }

            if (_managerScene.IsValid() && _managerScene.isLoaded)
            {
                EditorSceneManager.ClosePreviewScene(_managerScene);
            }

            if (_terrainData != null)
            {
                Object.DestroyImmediate(_terrainData);
            }

            if (_previousActiveScene.IsValid() && _previousActiveScene.isLoaded)
            {
                SceneManager.SetActiveScene(_previousActiveScene);
            }
        }

        [Test]
        public void ObserverImpactIgnoresDestroyedTerrainLookupAfterBattleSceneUnload()
        {
            _firstTerrain = CreateTerrain();

            TerrainTreeImpactManager.ApplyObserverImpact(
                _terrainData.name,
                0,
                Vector3.forward);

            EditorSceneManager.ClosePreviewScene(_testScene);
            _testScene = default;
            _firstTerrain = null;

            Assert.DoesNotThrow(() => TerrainTreeImpactManager.ApplyObserverImpact(
                _terrainData.name,
                1,
                Vector3.forward));
        }

        [Test]
        public void ReentryWithSameTerrainDataRebuildsLookupForNewTerrainInstance()
        {
            _firstTerrain = CreateTerrain();

            TerrainTreeImpactManager.ApplyObserverImpact(
                _terrainData.name,
                0,
                Vector3.forward);

            EditorSceneManager.ClosePreviewScene(_testScene);
            _testScene = default;
            _firstTerrain = null;
            _testScene = EditorSceneManager.NewPreviewScene();
            _secondTerrain = CreateTerrain();

            Assert.DoesNotThrow(() => TerrainTreeImpactManager.ApplyObserverImpact(
                _terrainData.name,
                1,
                Vector3.forward));

            Assert.That(_terrainData.treeInstances[1].widthScale, Is.EqualTo(0f));
            Assert.That(_terrainData.treeInstances[1].heightScale, Is.EqualTo(0f));
        }

        private Terrain CreateTerrain()
        {
            GameObject terrainObject = Terrain.CreateTerrainGameObject(_terrainData);
            SceneManager.MoveGameObjectToScene(terrainObject, _testScene);
            return terrainObject.GetComponent<Terrain>();
        }
    }
}
