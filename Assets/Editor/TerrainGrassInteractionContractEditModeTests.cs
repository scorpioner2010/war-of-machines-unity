using System;
using System.IO;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace RAV.Editor.Tests
{
    public sealed class TerrainGrassInteractionContractEditModeTests
    {
        private const string GraphPath = "Assets/TerrainDemoScene_URP/ShaderGraphs/TerrainGrass.shadergraph";
        private const string HlslPath = "Assets/Game/Shaders/TerrainGrassInteraction.hlsl";
        private const string MapComputePath = "Assets/Game/Shaders/TerrainGrassMapComputeField.compute";
        private const string MapOwnerScriptPath = "Assets/Game/Scripts/Gameplay/Environment/TerrainGrassMapComputeFieldInteraction.cs";
        private const string EmitterPath = "Assets/Game/Scripts/Gameplay/Environment/TerrainGrassInteractionEmitter.cs";
        private const string DebugScenePath = "Assets/Game/Tests/Scenes/GrassInteraction/01_Legacy_Debug/TerrainGrassInteractionDebugScene.unity";
        private const string DebugProbePath = "Assets/Game/Scripts/Gameplay/Environment/TerrainGrassInteractionDebugSceneProbe.cs";
        private const string MapScenePath = "Assets/Game/Scenes/Map.unity";
        private const string TerrainPrefabPath = "Assets/TerrainDemoScene_URP/Prefabs/Terrain/TerrainHigh.prefab";
        private const string TerrainHighPrefabGuid = "f514be6126461c64eab6f02358f894f3";
        private const string TerrainProxyPrefabGuid = "f011986bc36690b4d934f2708930e3a1";

        private static readonly string[] DetailMaterialPaths =
        {
            "Assets/TerrainDemoScene_URP/Prefabs/Details/Materials/Grass_A.asset",
            "Assets/TerrainDemoScene_URP/Prefabs/Details/Materials/Grass_C.asset",
            "Assets/TerrainDemoScene_URP/Prefabs/Details/Materials/Grass_Dry.asset"
        };

        [Test]
        public void TerrainGrassShaderGraphUsesInteractionFunctionAndHlslContract()
        {
            string projectRoot = Directory.GetParent(Application.dataPath).FullName;
            string graphText = File.ReadAllText(Path.Combine(projectRoot, GraphPath));
            string hlslText = File.ReadAllText(Path.Combine(projectRoot, HlslPath));
            string emitterText = File.ReadAllText(Path.Combine(projectRoot, EmitterPath));

            Assert.That(graphText, Does.Contain("RAV_ApplyTerrainGrassInteraction"));
            Assert.That(graphText, Does.Contain("7c6c1d1e0c8c40e78d7d37cf9c8d1d52"));
            Assert.That(hlslText, Does.Contain("_RAV_GrassInteractionPoints"));
            Assert.That(hlslText, Does.Contain("_RAV_GrassInteractionData"));
            Assert.That(hlslText, Does.Contain("_RAV_GrassInteractionCount"));
            Assert.That(hlslText, Does.Contain("_RAV_GrassInteractionBendStrength"));
            Assert.That(hlslText, Does.Contain("_RAV_GrassInteractionFlattenAmount"));
            Assert.That(hlslText, Does.Contain("interactionData.w * influence * max"));
            Assert.That(hlslText, Does.Contain("min(max(_RAV_GrassInteractionBendDistance, 0.0f), grassHeight)"));
            Assert.That(hlslText, Does.Contain("* vertexHeight * flattenAmount"));
            Assert.That(hlslText, Does.Contain("basePositionOS.y * (1.0f - flattenAmount)"));
            Assert.That(hlslText, Does.Contain("float flattenAmount = saturate(totalFlattenInfluence) * flattenStrength;"));
            Assert.That(hlslText, Does.Contain("TransformWorldToObject(finalWorldPosition + totalWorldOffset)"));
            Assert.That(hlslText, Does.Contain("TransformObjectToWorld(basePositionOS)"));
            Assert.That(hlslText, Does.Contain("TransformObjectToWorld(finalPositionOS)"));
            Assert.That(hlslText, Does.Contain("float influence = length(horizontalOffset) <= radius ? 1.0f : 0.0f;"));
            Assert.That(hlslText, Does.Not.Contain("influence *= influence"));
            Assert.That(hlslText, Does.Not.Contain("saturate(1.0f - length(horizontalOffset) / radius)"));
            Assert.That(emitterText, Does.Contain("public const float PressDuration = 0.4f;"));
            Assert.That(emitterText, Does.Contain("public const float RecoveryDuration = 60.0f;"));
            Assert.That(emitterText, Does.Contain("public const float ContactDirectionDuration = 0.12f;"));
            Assert.That(emitterText, Does.Contain("GetSmoothingFactor(PressDuration"));
            Assert.That(emitterText, Does.Contain("GetSmoothingFactor(RecoveryDuration"));
            Assert.That(emitterText, Does.Contain("GetSmoothingFactor(ContactDirectionDuration"));
            Assert.That(emitterText, Does.Contain("currentTime - state.LastUpdateTime"));

            Shader graphShader = AssetDatabase.LoadAssetAtPath<Shader>(GraphPath);
            Assert.That(graphShader, Is.Not.Null, GraphPath);
            Assert.That(ShaderUtil.ShaderHasError(graphShader), Is.False, GraphPath);
            Assert.That(graphText, Does.Contain("VertexDescription.GrassColorMultiplier#1"));

            for (int materialIndex = 0; materialIndex < DetailMaterialPaths.Length; materialIndex++)
            {
                Material material = AssetDatabase.LoadAssetAtPath<Material>(DetailMaterialPaths[materialIndex]);
                Assert.That(material, Is.Not.Null, DetailMaterialPaths[materialIndex]);
                Assert.That(material.shader, Is.SameAs(graphShader), DetailMaterialPaths[materialIndex]);
                Assert.That(material.enableInstancing, Is.True, DetailMaterialPaths[materialIndex]);
            }
        }

        [Test]
        public void ActiveTerrainUsesInstancedDetailPrototypes()
        {
            GameObject terrainPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(TerrainPrefabPath);
            Assert.That(terrainPrefab, Is.Not.Null, TerrainPrefabPath);

            Terrain[] terrains = terrainPrefab.GetComponentsInChildren<Terrain>(true);
            Assert.That(terrains, Is.Not.Empty, TerrainPrefabPath);

            for (int terrainIndex = 0; terrainIndex < terrains.Length; terrainIndex++)
            {
                Terrain terrain = terrains[terrainIndex];
                Assert.That(terrain.drawInstanced, Is.True, terrain.name);
                Assert.That(terrain.terrainData, Is.Not.Null, terrain.name);

                DetailPrototype[] detailPrototypes = terrain.terrainData.detailPrototypes;
                Assert.That(detailPrototypes, Is.Not.Empty, terrain.name);

                for (int prototypeIndex = 0; prototypeIndex < detailPrototypes.Length; prototypeIndex++)
                {
                    DetailPrototype prototype = detailPrototypes[prototypeIndex];
                    Assert.That(prototype.usePrototypeMesh, Is.True, $"{terrain.name} detail {prototypeIndex}");
                    Assert.That(prototype.useInstancing, Is.True, $"{terrain.name} detail {prototypeIndex}");
                    Assert.That(prototype.prototype, Is.Not.Null, $"{terrain.name} detail {prototypeIndex}");
                }
            }
        }

        [Test]
        public void DebugSceneProbeFramesPressMoveAndRecoveryStages()
        {
            string projectRoot = Directory.GetParent(Application.dataPath).FullName;
            string sceneText = File.ReadAllText(Path.Combine(projectRoot, DebugScenePath));
            string probeText = File.ReadAllText(Path.Combine(projectRoot, DebugProbePath));

            Assert.That(sceneText, Does.Contain("m_LocalPosition: {x: 12, y: 7.5, z: 19}"));
            Assert.That(sceneText, Does.Contain("m_LocalRotation: {x: 0, y: 0.9204875, z: -0.390772, w: 0}"));
            Assert.That(sceneText, Does.Contain("interactionRadiusPadding: 0.75"));
            Assert.That(probeText, Does.Contain("scene_probe_press_early.png"));
            Assert.That(probeText, Does.Contain("PressObservationDelay - EarlyPressObservationDelay"));
            Assert.That(probeText, Does.Contain("interaction.transform.position = initialPosition + Vector3.right * RecoveryMoveDistance"));
            Assert.That(probeText, Does.Contain("scene_probe_recovery.png"));
            Assert.That(probeText, Does.Contain("contactCollider.enabled = false"));
        }

        [Test]
        public void MapUsesActiveTerrainHighAndDisabledTerrainProxy()
        {
            string projectRoot = Directory.GetParent(Application.dataPath).FullName;
            string mapText = File.ReadAllText(Path.Combine(projectRoot, MapScenePath));

            string terrainHighBlock = GetPrefabInstanceBlock(mapText, TerrainHighPrefabGuid);
            string terrainProxyBlock = GetPrefabInstanceBlock(mapText, TerrainProxyPrefabGuid);

            Assert.That(HasActiveState(terrainHighBlock, "1"), Is.True, "TerrainHigh must be active in Map.");
            Assert.That(HasActiveState(terrainProxyBlock, "0"), Is.True, "TerrainProxy must remain disabled in Map.");
        }

        [Test]
        public void MapUsesIndependentComputeFieldOwnerAndPersistentGpuContract()
        {
            string projectRoot = Directory.GetParent(Application.dataPath).FullName;
            string mapText = File.ReadAllText(Path.Combine(projectRoot, MapScenePath));
            string hlslText = File.ReadAllText(Path.Combine(projectRoot, HlslPath));
            string computeText = File.ReadAllText(Path.Combine(projectRoot, MapComputePath));
            string ownerText = File.ReadAllText(Path.Combine(projectRoot, MapOwnerScriptPath));

            Assert.That(mapText, Does.Contain("m_Name: MapGrassComputeField"));
            Assert.That(mapText, Does.Contain("guid: a4332afc78224f838439a1c7f652b7ae"));
            Assert.That(mapText, Does.Contain("guid: a06f8176328b4876b5b614efe465e4d5"));
            Assert.That(mapText, Does.Contain("terrainRoot: {fileID: 1153229274}"));
            string reference = File.ReadAllText(Path.Combine(projectRoot,
                "Assets/Game/Tests/Scenes/GrassInteraction/02_Independent_Variants/02_ComputeField_GPU/TerrainGrassComputeFieldTestScene.unity"));
            foreach (string key in new[] { "fieldResolution", "directionSmoothingDuration", "standingPressure", "bendDuration", "recoveryDuration" })
            {
                string expected = Array.Find(reference.Split('\n'), line => line.StartsWith("  " + key + ":", StringComparison.Ordinal));
                Assert.IsNotNull(expected, key);
                CollectionAssert.Contains(mapText.Replace("\r", "").Split('\n'), expected.TrimEnd(), key);
            }
            Assert.That(mapText, Does.Contain("standingPressure: 1"));
            Assert.That(mapText, Does.Contain("bendDuration: 0.4"));
            Assert.That(mapText, Does.Contain("recoveryDuration: 180"));
            // The visual tuning is independently authored for the production map.
            Assert.That(mapText, Does.Match(@"(?m)^  darkeningStrength: (0(\.\d+)?|1)\r?$"));
            Assert.That(mapText, Does.Match(@"(?m)^  darkeningPower: [0-9]+(\.\d+)?\r?$"));
            Assert.That(hlslText, Does.Contain("_RAV_MapGrassField"));
            Assert.That(hlslText, Does.Contain("_RAV_MapGrassFieldEnabled"));
            Assert.That(hlslText, Does.Not.Contain("_RAV_MapGrassContactZones"));
            Assert.That(hlslText, Does.Contain("_RAV_MapGrassPages"));
            Assert.That(computeText, Does.Contain("RWStructuredBuffer<float2> _Field"));
            Assert.That(ownerText, Does.Contain("GroundContactGrassInteraction.ActiveSources"));
            Assert.That(ownerText, Does.Not.Contain("GameObject.CreatePrimitive"));
            Assert.That(ownerText, Does.Not.Contain("AddComponent<BoxCollider>"));
        }

        private static string GetPrefabInstanceBlock(string sceneText, string sourcePrefabGuid)
        {
            string sourceMarker = $"m_SourcePrefab: {{fileID: 100100000, guid: {sourcePrefabGuid}";
            int sourceIndex = sceneText.IndexOf(sourceMarker, StringComparison.Ordinal);
            Assert.That(sourceIndex, Is.GreaterThanOrEqualTo(0), sourcePrefabGuid);

            int blockStart = sceneText.LastIndexOf("--- !u!1001", sourceIndex, StringComparison.Ordinal);
            Assert.That(blockStart, Is.GreaterThanOrEqualTo(0), sourcePrefabGuid);

            return sceneText.Substring(blockStart, sourceIndex - blockStart + sourceMarker.Length)
                .Replace("\r\n", "\n");
        }

        private static bool HasActiveState(string prefabInstanceBlock, string expectedValue)
        {
            string[] lines = prefabInstanceBlock.Split('\n');
            for (int lineIndex = 0; lineIndex < lines.Length - 1; lineIndex++)
            {
                if (lines[lineIndex].Trim() == "propertyPath: m_IsActive" &&
                    lines[lineIndex + 1].Trim() == $"value: {expectedValue}")
                {
                    return true;
                }
            }

            return false;
        }
    }
}
