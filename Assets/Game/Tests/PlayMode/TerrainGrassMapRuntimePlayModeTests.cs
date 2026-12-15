#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace RAV.Gameplay.Tests
{
    public sealed class TerrainGrassMapRuntimePlayModeTests
    {
        private const string Folder = "Logs/MapGrass";
        private Scene _map;
        private Component _owner;
        private Camera _camera;
        private RenderTexture _target;
        private GameObject _robot;
        private BoxCollider _box;

        [UnityTest]
        public IEnumerator RobotPressesHoldsAndLeavesInstancedGrassInShiftedMap()
        {
            yield return SceneManager.LoadSceneAsync("Map", LoadSceneMode.Additive);
            _map = SceneManager.GetSceneByName("Map");
            Assert.IsTrue(_map.isLoaded);
            SceneManager.SetActiveScene(_map);
            yield return null;
            _owner = GameObject.Find("MapGrassComputeField").GetComponent("TerrainGrassMapComputeFieldInteraction");
            Assert.IsNotNull(_owner);
            Vector3 spot = FindGrass();
            CreateRobot();
            PlaceContact(spot);
            Debug.Log($"Map grass at {spot}, actual TZ-18 box {_box.bounds.size}");
            yield return new WaitForSecondsRealtime(0.6f);
            Debug.Log($"Map sample {spot} box={_box.bounds.center} grid={Shader.GetGlobalVector("_RAV_MapGrassGrid")} contacts={_owner.GetType().GetProperty("ActiveContactCount").GetValue(_owner)} pressure={Pressure(spot)}");
            Assert.That(Pressure(spot), Is.GreaterThan(0.95f));

            Type service = Type.GetType("RAV.Scripts.Networking.Lobby.MatchSceneOffsetService, Assembly-CSharp", true);
            service.GetMethod("ApplyOffset").Invoke(Activator.CreateInstance(service), new object[] { _map, 500 });
            spot.x += 500;
            yield return null;
            Debug.Log($"Map sample {spot} box={_box.bounds.center} grid={Shader.GetGlobalVector("_RAV_MapGrassGrid")} contacts={_owner.GetType().GetProperty("ActiveContactCount").GetValue(_owner)} pressure={Pressure(spot)}");
            Assert.That(Pressure(spot), Is.GreaterThan(0.95f));
            Assert.That(Pressure(spot - Vector3.right * 500), Is.Zero);
            ((Behaviour)_owner).enabled = false;
            PlaceContact(spot - Vector3.right * 6);
            ((Behaviour)_owner).enabled = true;
            yield return null;

            Directory.CreateDirectory(Folder);
            _camera = new GameObject("Map grass test camera").AddComponent<Camera>();
            _camera.enabled = false;
            _camera.farClipPlane = 35;
            _camera.fieldOfView = 47;
            _camera.transform.position = spot + new Vector3(1.3f, 6.1f, -4.7f);
            _camera.transform.LookAt(spot + Vector3.up * 0.4f);
            _target = new RenderTexture(800, 500, 24);
            _camera.targetTexture = _target;
            Capture("warmup");
            yield return null;
            var before = Capture("before");
            yield return new WaitForSecondsRealtime(0.25f);
            int wind = Differences(before, Capture("wind"));
            Debug.Log($"MapGrass wind pixels={wind}");
            Assert.That(Pressure(spot), Is.Zero);

            for (int i = 0; i <= 12; i++)
            {
                PlaceContact(spot + Vector3.right * (i * 0.5f - 6));
                yield return new WaitForSecondsRealtime(0.035f);
            }
            float moving = Pressure(spot);
            Capture("moving");
            yield return new WaitForSecondsRealtime(0.65f);
            float held = Pressure(spot);
            Capture("robot");
            foreach (var renderer in _robot.GetComponentsInChildren<Renderer>(true))
                renderer.enabled = false;
            Color32[] pressed = Capture("held");
            RenderPipelineManager.beginCameraRendering += WithoutField;
            Color32[] control;
            try { control = Capture("control"); }
            finally
            {
                RenderPipelineManager.beginCameraRendering -= WithoutField;
                Shader.SetGlobalFloat("_RAV_MapGrassFieldEnabled", 1);
            }
            int changed = Differences(pressed, control);
            yield return new WaitForSecondsRealtime(1);
            Assert.That(Pressure(spot), Is.GreaterThan(0.98f));
            for (int i = 1; i <= 14; i++)
            {
                PlaceContact(spot + Vector3.right * (i * 0.5f));
                yield return new WaitForSecondsRealtime(0.035f);
            }
            float released = Pressure(spot);
            Capture("departed");
            _robot.SetActive(false);
            yield return new WaitForSecondsRealtime(14.5f);
            float partial = Pressure(spot);
            Capture("half");
            yield return new WaitForSecondsRealtime(15.6f);
            float recovered = Pressure(spot);
            Capture("recovered");
            Debug.Log($"MapGrass moving={moving:F3} held={held:F3} departed={released:F3} half={partial:F3} recovered={recovered:F3} changed={changed}");
            Assert.That(wind, Is.GreaterThan(100));
            Assert.That(moving, Is.InRange(0.01f, 0.99f));
            Assert.That(held, Is.GreaterThan(0.98f));
            Assert.That(released, Is.InRange(0.85f, 0.9999f));
            Assert.That(partial, Is.InRange(0.4f, 0.56f));
            Assert.That(recovered, Is.Zero);
            Assert.That(changed, Is.GreaterThan(500), "No visible response in actual Terrain detail draw.");
            yield return CheckMultipleContacts(spot);
        }

        private IEnumerator CheckMultipleContacts(Vector3 spot)
        {
            // A full 20-walker match exceeds the old 32-contact cap.
            Type sensor = Type.GetType("RAV.Scripts.Gameplay.Grass.GroundContactGrassInteraction, Assembly-CSharp", true);
            var boxes = new BoxCollider[40];
            var group = new GameObject("Map test contacts");
            group.SetActive(false);
            for (int i = 0; i < boxes.Length; i++)
            {
                var child = new GameObject("GroundContact_" + i);
                child.transform.SetParent(group.transform);
                child.transform.position = spot + new Vector3(3 * i, 0, 12);
                child.transform.rotation = Quaternion.Euler(0, 35, 0);
                boxes[i] = child.AddComponent<BoxCollider>();
                boxes[i].size = new Vector3(0.6f, 1, 1.6f);
                boxes[i].isTrigger = true;
            }
            group.AddComponent(sensor);
            group.SetActive(true);
            yield return new WaitForSecondsRealtime(0.6f);
            foreach (var box in boxes)
            {
                Assert.That(Pressure(box.transform.position), Is.GreaterThan(0.95f));
                Assert.That(Pressure(box.transform.position + box.transform.right * 0.55f), Is.Zero);
            }
            Object.Destroy(group);
            yield return null;
            yield return null;
            Assert.That(_owner.GetType().GetProperty("ActiveContactCount").GetValue(_owner), Is.EqualTo(0));
        }

        private static void WithoutField(ScriptableRenderContext context, Camera camera)
            => Shader.SetGlobalFloat("_RAV_MapGrassFieldEnabled", 0);

        private static int Differences(Color32[] a, Color32[] b)
        {
            int count = 0;
            for (int i = 0; i < a.Length; i++)
                if (Math.Abs(a[i].r - b[i].r) + Math.Abs(a[i].g - b[i].g) + Math.Abs(a[i].b - b[i].b) > 30)
                    count++;
            return count;
        }

        private Vector3 FindGrass()
        {
            Terrain[] terrains = Terrain.activeTerrains;
            Array.Sort(terrains, (a, b) => string.CompareOrdinal(a.name, b.name));
            foreach (var terrain in terrains)
            {
                if (terrain.gameObject.scene != _map || !terrain.drawTreesAndFoliage || !terrain.name.StartsWith("Terrain_2_2_"))
                    continue;
                var data = terrain.terrainData;
                int n = data.detailPatchCount;
                var prototypes = data.detailPrototypes;
                int layer = Array.FindIndex(prototypes, item => item.prototype && item.prototype.name.StartsWith("Grass_"));
                if (layer < 0)
                    continue;
                for (int z = n / 3; z < n * 2 / 3; z++)
                for (int x = n / 3; x < n * 2 / 3; x++)
                {
                    var instances = data.ComputeDetailInstanceTransforms(x, z, layer, terrain.detailObjectDensity, out _);
                    if (instances.Length < 120)
                        continue;
                    var t = instances[instances.Length / 2];
                    if (data.GetSteepness(t.posX / data.size.x, t.posZ / data.size.z) > 10)
                        continue;
                    Assert.IsTrue(prototypes[layer].useInstancing);
                    Vector3 p = terrain.transform.position + new Vector3(t.posX, 0, t.posZ);
                    p.y += terrain.SampleHeight(p);
                    Debug.Log($"Map terrain {terrain.name} patch={instances.Length}, prototype={prototypes[layer].prototype.name}, scale={t.scaleXZ}/{t.scaleY}");
                    return p;
                }
            }
            Assert.Fail("No painted grass in Map");
            return default;
        }

        private void CreateRobot()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/Game/Content/Robots/IronAlliance/IA_L1_Starter/TZ-18.prefab");
            _robot = new GameObject("Controlled robot");
            _robot.SetActive(false);
            var model = Object.Instantiate(prefab, _robot.transform);
            foreach (var script in model.GetComponentsInChildren<MonoBehaviour>(true))
                if (script && script.GetType().Name != "GroundContactGrassInteraction")
                    script.enabled = false;
            foreach (var body in model.GetComponentsInChildren<Rigidbody>(true))
                body.isKinematic = true;
            foreach (var box in model.GetComponentsInChildren<BoxCollider>(true))
                if (box.name == "GroundContact")
                    _box = box;
            Assert.IsNotNull(_box);
            _robot.SetActive(true);
        }

        private void PlaceContact(Vector3 target)
        {
            _robot.transform.position += target - _box.transform.TransformPoint(_box.center);
            Physics.SyncTransforms();
        }

        private float Pressure(Vector3 p)
        {
            var grid = Shader.GetGlobalVector("_RAV_MapGrassGrid");
            int x = Mathf.FloorToInt((p.x - grid.x) * 8);
            int z = Mathf.FloorToInt((p.z - grid.y) * 8);
            if (x < 0 || z < 0)
                return 0;
            ComputeBuffer Buffer(string name) => (ComputeBuffer)_owner.GetType()
                .GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(_owner);
            int[] slot = new int[1];
            Buffer("_lookup").GetData(slot, 0, z / 64 * (int)grid.z + x / 64, 1);
            if (slot[0] == 0)
                return 0;
            var state = new Vector2[1];
            Buffer("_field").GetData(state, 0, (slot[0] - 1) * 4096 + z % 64 * 64 + x % 64, 1);
            return Mathf.Clamp01(state[0].x - grid.w);
        }

        private Color32[] Capture(string stage)
        {
            var previous = RenderTexture.active;
            _camera.Render();
            RenderTexture.active = _target;
            var texture = new Texture2D(_target.width, _target.height, TextureFormat.RGB24, false);
            texture.ReadPixels(new Rect(0, 0, texture.width, texture.height), 0, 0);
            File.WriteAllBytes($"{Folder}/{stage}.png", texture.EncodeToPNG());
            var pixels = texture.GetPixels32();
            Object.Destroy(texture);
            RenderTexture.active = previous;
            return pixels;
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            if (_target)
            {
                _camera.targetTexture = null;
                Object.Destroy(_target);
            }
            if (_map.IsValid() && _map.isLoaded)
                yield return SceneManager.UnloadSceneAsync(_map);
        }
    }
}
#endif
