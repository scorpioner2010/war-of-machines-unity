using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace RAV.Tests.PlayMode
{
    public sealed class BotBattle10v9PlayModeTests
    {
        private const int EnemyBotCount = 10;
        private const int AllyBotCount = 9;
        private const float SetupTimeoutSeconds = 45f;
        private const float BattleTimeoutSeconds = 300f;

#if UNITY_EDITOR
        private const string BenchmarkDirectory = "Assets/Game/Tests/Scenes/MapHighBattleTemporary";
        private const string BenchmarkScene = BenchmarkDirectory + "/Client.unity";
        private bool _benchmarkSceneCreated;

        [UnityTest]
        [Category("Integration")]
        [Timeout(360000)]
        public IEnumerator MeasureHighInLiveTwentyRobotHostBattle()
        {
            yield return StartMapBattle();
            var controller = _battleController;
            var type = controller.GetType();
            object room = GetPrivateField<object>(controller, "_testRoom");
            yield return MeasureBattle(controller, type, room, 2);
        }

        [UnityTest, Category("Integration"), Timeout(360000)]
        public IEnumerator MeasureVeryHighInLiveTwentyRobotHostBattle()
        {
            yield return StartMapBattle();
            var room = GetPrivateField<object>(_battleController, "_testRoom");
            yield return MeasureBattle(_battleController, _battleController.GetType(), room, 3);
        }

        private Component _battleController;

        [UnityTest]
        [Category("Integration")]
        public IEnumerator AdjacentMapSlotsHaveIndependentGround()
        {
            var settingsType = Type.GetType("RAV.Scripts.Server.MatchSceneGlobalSettings, Assembly-CSharp", true);
            object settings = Activator.CreateInstance(settingsType);
            var field = settingsType.GetField("sceneSlotSpacingX");
            field.SetValue(settings, 500); // Previously serialized server profile.
            settingsType.GetMethod("Validate").Invoke(settings, null);
            int spacing = (int)field.GetValue(settings);
            var service = Activator.CreateInstance(Type.GetType(
                "RAV.Scripts.Networking.Lobby.MatchSceneOffsetService, Assembly-CSharp", true));
            var apply = service.GetType().GetMethod("ApplyOffset");
            var spawnType = Type.GetType("RAV.Scripts.World.Spawns.SpawnPoint, Assembly-CSharp", true);
            var maps = new Scene[2];
            var ground = new Bounds[2];
            var spawns = new int[maps.Length];
            int foreignHits = 0;
            int grounded = 0;
            float legacyRise = 0f;
            TerrainCollider[] reference = null;
            for (int i = 0; i < maps.Length; i++)
            {
                yield return SceneManager.LoadSceneAsync("Assets/Game/Scenes/Map.unity", LoadSceneMode.Additive);
                Scene map = SceneManager.GetSceneAt(SceneManager.sceneCount - 1);
                maps[i] = map;
                apply.Invoke(service, new object[] { map, i * spacing });
                yield return new WaitForFixedUpdate();
                if (i == 0)
                {
                    reference = UnityEngine.Object.FindObjectsByType<TerrainCollider>(FindObjectsSortMode.None);
                }
            }

            // Query both rooms with every terrain active in the same physics world.
            for (int i = 0; i < maps.Length; i++)
            {
                Scene map = maps[i];
                bool initialized = false;
                foreach (GameObject root in map.GetRootGameObjects())
                {
                    foreach (var terrain in root.GetComponentsInChildren<TerrainCollider>())
                    {
                        if (!terrain.enabled)
                        {
                            continue;
                        }
                        if (!initialized)
                        {
                            ground[i] = terrain.bounds;
                            initialized = true;
                        }
                        ground[i].Encapsulate(terrain.bounds);
                    }
                    foreach (Component spawn in root.GetComponentsInChildren(spawnType, true))
                    {
                        spawns[i]++;
                        Vector3 local = spawn.transform.position - Vector3.right * (i * spacing);
                        float authoredY = float.NegativeInfinity;
                        float oldY = float.NegativeInfinity;
                        foreach (var surface in reference)
                        {
                            if (surface.Raycast(new Ray(local + Vector3.up * 100, Vector3.down), out var own, 200))
                            {
                                authoredY = Mathf.Max(authoredY, own.point.y);
                            }
                            if (surface.Raycast(new Ray(local + Vector3.right * 500 + Vector3.up * 100, Vector3.down), out var other, 200))
                            {
                                oldY = Mathf.Max(oldY, other.point.y);
                            }
                        }
                        if (float.IsFinite(authoredY))
                        {
                            legacyRise = Mathf.Max(legacyRise, oldY - authoredY);
                        }
                        bool matched = false;
                        foreach (var hit in Physics.RaycastAll(spawn.transform.position + Vector3.up * 100f,
                                     Vector3.down, 200f, ~0, QueryTriggerInteraction.Ignore))
                        {
                            if (hit.collider is TerrainCollider && Mathf.Abs(hit.point.y - authoredY) < 0.02f)
                            {
                                matched = true;
                            }
                            if (hit.collider.gameObject.scene != map)
                            {
                                foreignHits++;
                                Debug.Log($"Foreign ground at {spawn.transform.position}: {hit.collider.name} y={hit.point.y}");
                            }
                        }
                        if (matched)
                        {
                            grounded++;
                        }
                    }
                }
                Debug.Log($"Slot {i} grounded={grounded} legacyRise={legacyRise:F2} spacing={spacing} terrain={ground[i]} spawns={spawns[i]} foreign={foreignHits}");
            }
            foreach (Scene map in maps)
            {
                yield return SceneManager.UnloadSceneAsync(map);
            }
            Assert.GreaterOrEqual(spawns[0], 20);
            Assert.AreEqual(spawns[0], spawns[1]);
            Assert.AreEqual(spawns[0] + spawns[1], grounded);
            Assert.AreEqual(ground[0].size.x, ground[1].size.x, .01f);
            Assert.Greater(ground[0].size.x, 0f);
            Assert.AreEqual(0, foreignHits);
            Assert.Less(ground[0].max.x, ground[1].min.x);
        }


        private IEnumerator StartMapBattle(bool includeAllies = true, bool duel = false, string botCode = null)
        {
            Assert.IsFalse(UnityEditor.AssetDatabase.IsValidFolder(BenchmarkDirectory),
                "An earlier benchmark scene exists. Preserve it before rerunning.");
            UnityEditor.AssetDatabase.CreateFolder("Assets/Game/Tests/Scenes", "MapHighBattleTemporary");
            _benchmarkSceneCreated = true;
            string client = System.IO.File.ReadAllText("Assets/Game/Scenes/Client.unity");
            Assert.That(client, Does.Contain("enableVehicleTestMode: 0"));
            client = client.Replace("enableVehicleTestMode: 0", "enableVehicleTestMode: 1")
                .Replace("loadVehiclesFromApi: 1", "loadVehiclesFromApi: 0");
            System.IO.File.WriteAllText(BenchmarkScene, client);
            UnityEditor.AssetDatabase.ImportAsset(BenchmarkScene, UnityEditor.ImportAssetOptions.ForceSynchronousImport);
            yield return UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(
                BenchmarkScene, new LoadSceneParameters(LoadSceneMode.Single));

            var type = Type.GetType("RAV.Scripts.Testing.VehicleTestSceneController, Assembly-CSharp", true);
            Component controller = UnityEngine.Object.FindFirstObjectByType(type, FindObjectsInactive.Include) as Component;
            Assert.IsNotNull(controller);
            yield return WaitUntil(() => InvokePrivate<bool>(controller, "IsNetworkReady"),
                SetupTimeoutSeconds, "Vehicle test host/client did not become ready.");
            var localCatalog=InvokePrivate(controller, "BuildRegistryFallbackVehicles");
            SetPrivateField(controller, "_vehicles", localCatalog);
            Assert.Greater(GetPrivateArrayLength(controller, "_vehicles"), 0);
            // Use the same test defaults for the in-process client and authoritative
            // match spawner. Let any startup preload settle before seeding its cache.
            var provider=Type.GetType("RAV.Scripts.Gameplay.Robots.VehicleStatsProvider, Assembly-CSharp",true);
            const BindingFlags staticFields=BindingFlags.Static|BindingFlags.NonPublic;
            var loading=provider.GetField("_loading",staticFields);
            yield return WaitUntil(()=>!(bool)loading.GetValue(null),SetupTimeoutSeconds,"Initial vehicle preload did not settle");
            provider.GetField("_cache",staticFields).SetValue(null,localCatalog);
            provider.GetField("_cacheLoaded",staticFields).SetValue(null,true);
            type.GetField("showTestGui").SetValue(controller, false);
            SetPrivateField(controller, "_selectedIndex", 0);
            InvokePrivate(controller, "SpawnSelectedAsync");
            yield return WaitUntil(() => GetPrivateField<Component>(controller, "_spawnedVehicle") != null,
                SetupTimeoutSeconds, "Player failed to spawn. status="+GetPrivateField<string>(controller,"_status"));
            if (botCode != null)
            {
                var catalog = (Array)localCatalog;
                var pool = Array.CreateInstance(catalog.GetType().GetElementType(), 1);
                foreach (var item in catalog)
                {
                    var code = (string)item.GetType().GetField("Code").GetValue(item);
                    if (string.Equals(code, botCode, StringComparison.OrdinalIgnoreCase)) pool.SetValue(item, 0);
                }
                Assert.IsNotNull(pool.GetValue(0), botCode);
                SetPrivateField(controller, "_vehicles", pool);
            }
            int enemies = duel ? 1 : EnemyBotCount;
            int allies = duel ? 1 : includeAllies ? AllyBotCount : 0;
            for (int i = 0; i < enemies; i++)
            {
                yield return SpawnBot(controller, false, i + 1);
            }
            for (int i = 0; i < allies; i++)
            {
                yield return SpawnBot(controller, true, enemies + i + 1);
            }
            object room=GetPrivateField<object>(controller,"_testRoom");
            Assert.That(CountBots(room),Is.EqualTo(enemies + allies));
            Assert.That(GetPlayers(room).Count,Is.EqualTo(enemies + allies + 1));
            Assert.IsTrue(SceneManager.GetSceneByName("Map").isLoaded,"Map is missing from the live match");
            _battleController = controller;
        }

        [UnityTest, Category("Integration"), Timeout(120000)]
        public IEnumerator WalkerWreckRemainsAndBotDrivesAroundIt() => CheckWreck("nv_l2_scout", true);

        [UnityTest, Category("Integration"), Timeout(120000)]
        public IEnumerator TrackedWreckKeepsTracksAndDropsGun() => CheckWreck("ia_l2_guardian", false);

        [UnityTest, Category("Integration"), Timeout(120000)]
        public IEnumerator WreckForIaL1Starter() => CheckWreck("ia_l1_starter", false);
        [UnityTest, Category("Integration"), Timeout(120000)]
        public IEnumerator WreckForIaL2Scout() => CheckWreck("ia_l2_scout", false);
        [UnityTest, Category("Integration"), Timeout(120000)]
        public IEnumerator WreckForIaL2Colossus() => CheckWreck("ia_l2_colossus", false);
        [UnityTest, Category("Integration"), Timeout(120000)]
        public IEnumerator WreckForNvL1Starter() => CheckWreck("nv_l1_starter", true);
        [UnityTest, Category("Integration"), Timeout(120000)]
        public IEnumerator WreckForNvL2Guardian() => CheckWreck("nv_l2_guardian", true);
        [UnityTest, Category("Integration"), Timeout(120000)]
        public IEnumerator WreckForNvL2Colossus() => CheckWreck("nv_l2_colossus", true);

        [UnityTest, Category("Integration"), Timeout(120000)]
        public IEnumerator WreckForSidewaysWalker() => CheckWreck("nv_l2_guardian", true, 90f);

        [UnityTest, Category("Integration"), Timeout(120000)]
        public IEnumerator WreckForSidewaysTracked() => CheckWreck("ia_l2_guardian", false, -90f);

        private IEnumerator CheckWreck(string code, bool walker, float yaw = 0f)
        {
            yield return StartMapBattle(duel: true, botCode: code);
            var room = GetPrivateField<object>(_battleController, "_testRoom");
            Component victim = null, driver = null;
            foreach (var p in GetPlayers(room))
            {
                if (!GetPlayerField<bool>(p, "isBot")) continue;
                var robot = GetPlayerField<Component>(p, "playerRoot");
                var brain = GetComponentField(robot, "botBrain");
                brain.GetType().GetMethod("StopBrain").Invoke(brain, null);
                var visibility = GetComponentField(robot, "clientVisibility");
                visibility.GetType().GetMethod("SetVisibilityOverride").Invoke(visibility, new object[]{true,true});
                if (GetPlayerField<object>(p,"team").ToString() == "TeamA") victim = robot;
                else driver = robot;
            }

            Transform Park(Component robot, float z)
            {
                var mover = GetComponentField(robot, "objectMover").transform;
                var cc = mover.GetComponent<CharacterController>();
                float offset = mover.position.y - cc.bounds.min.y;
                Assert.IsTrue(Physics.Raycast(new Vector3(-379, 100, z), Vector3.down, out var hit,
                    180f, 1 << 3, QueryTriggerInteraction.Ignore));
                cc.enabled = false;
                mover.SetPositionAndRotation(hit.point + Vector3.up * (offset + .08f), Quaternion.identity);
                cc.enabled = true;
                return mover;
            }

            var at = Park(victim, 102);
            var bot = Park(driver, 74);
            Physics.SyncTransforms();
            yield return new WaitForSeconds(.9f);
            var origin = at.position;
            var liveTurret = GetComponentField(victim, "robotHullRotation").transform;
            if (yaw != 0f)
            {
                ((Behaviour)GetComponentField(victim, "robotHullRotation")).enabled = false;
                liveTurret.Rotate(Vector3.up, yaw, Space.World);
            }
            var turretStart = liveTurret.position;
            string shot = yaw == 0f ? code : code + "-side";
            var health = GetComponentField(victim, "health");
            var scene = victim.gameObject.scene;
            var wreckType = Type.GetType("RAV.Scripts.Gameplay.Robots.WreckObstacle, Assembly-CSharp", true);
            int CountWrecks() => UnityEngine.Object.FindObjectsByType(wreckType, FindObjectsSortMode.None).Length;
            Assert.AreEqual(0, CountWrecks());
            CaptureWreck(shot, "alive", origin);
            health.GetType().GetMethod("ServerKill").Invoke(health, new object[]{true});
            Assert.AreEqual(1, CountWrecks(), "Server must install solid before observer RPC");
            yield return WaitUntil(() => CountWrecks() == 1 &&
                UnityEngine.Object.FindFirstObjectByType(wreckType) is Component solidRoot &&
                solidRoot.GetComponent("MechanicalWreck"), 3f, "Death event not presented");
            yield return new WaitForSeconds(.22f);
            CaptureWreck(shot, "fall", origin);
            var wreckBody = (Component)UnityEngine.Object.FindFirstObjectByType(wreckType);
            var burnt = Array.Find(wreckBody.GetComponentsInChildren<MeshRenderer>(),
                m => m.sharedMaterial && m.sharedMaterial.HasProperty("_Burn"));
            Assert.IsNotNull(burnt, "Wreck armor material missing");
            Assert.That(burnt.sharedMaterial.GetFloat("_Burn"), Is.InRange(0.01f, .65f));
            yield return new WaitForSeconds(.78f);
            CaptureWreck(shot, "scorch", origin);
            Assert.That(burnt.sharedMaterial.GetFloat("_Burn"), Is.InRange(.4f, .95f));
            yield return new WaitForSeconds(1.12f);
            Assert.AreEqual(1f, burnt.sharedMaterial.GetFloat("_Burn"));
            Assert.AreEqual(1, CountWrecks());
            var wreck = (Component)UnityEngine.Object.FindFirstObjectByType(wreckType);
            Assert.AreEqual(scene, wreck.gameObject.scene);
            Assert.IsFalse(victim && victim.gameObject.activeInHierarchy);
            var pose = (Behaviour)wreck.GetComponent("MechanicalWreck");
            Assert.IsNotNull(pose);
            Assert.IsFalse(pose.enabled);
            Assert.AreEqual(2, wreck.GetComponentsInChildren<Collider>().Length, "Unexpected live hitbox");
            var turret = GetPrivateField<Transform>(pose,"_turret");
            var gun = GetPrivateField<Transform>(pose,"_gun");
            CaptureWreck(shot, "rest", origin);
            Debug.Log($"WreckQA {code} drop={turretStart.y-turret.position.y} gun={gun.forward} meshes={wreck.GetComponentsInChildren<MeshRenderer>().Length}");
            Assert.LessOrEqual(turret.position.y, turretStart.y + .001f, "Turret lifted off its seat");
            if (code == "ia_l2_colossus")
                Assert.Less(turretStart.y - turret.position.y, .05f, "Titan bearing must stop against its deck");
            if (walker) Assert.Less(turret.position.y, turretStart.y - 1f);
            else
            {
                int belts = 0;
                foreach (var mesh in wreck.GetComponentsInChildren<MeshFilter>())
                {
                    if (mesh.sharedMesh.name != "Stopped belt") continue;
                    var bounds = mesh.GetComponent<Renderer>().bounds;
                            Assert.That(bounds.size.z, Is.InRange(3f, 14f));
                    Assert.Less(Vector3.Distance(bounds.center, origin), 10f);
                    belts++;
                }
                Assert.AreEqual(2, belts);
            }
            Assert.Less(gun.forward.y, -.035f);
            if (yaw != 0f) Assert.Greater(Mathf.Abs(gun.forward.x), .85f);
            Assert.That(wreck.GetComponentsInChildren<MeshRenderer>().Length, Is.GreaterThanOrEqualTo(walker ? 10 : 17));
            Assert.IsTrue(Physics.Raycast(origin + Vector3.up * 10, Vector3.down, out var solid, 24f,
                1 << 8, QueryTriggerInteraction.Ignore));
            Assert.AreEqual(wreck.transform, solid.transform);
            if (code != "nv_l2_scout") yield break;

            var graphType = Type.GetType("RAV.Scripts.AI.WaypointGraph.WaypointGraphRuntime, Assembly-CSharp", true);
            var graph = graphType.GetMethod("FindOrCreateForScene").Invoke(null, new object[]{scene});
            var nav = GetComponentField(GetComponentField(driver, "botBrain"), "navigator");
            nav.GetType().GetMethod("Initialize").Invoke(nav, new object[]{driver, room, graph});
            nav.GetType().GetMethod("SetTargetPosition").Invoke(nav, new object[]{new Vector3(-379, origin.y, 139)});
            float start = Time.time, closest = float.PositiveInfinity;
            while (Time.time - start < 28 && bot.position.z < 118)
            {
                yield return new WaitForSeconds(.1f);
                closest = Mathf.Min(closest, Vector3.ProjectOnPlane(bot.position - origin, Vector3.up).magnitude);
            }
            Debug.Log($"WreckQA passage {bot.position} nearest={closest} t={Time.time-start}");
            Assert.Greater(bot.position.z, 117f);
            Assert.Greater(closest, 5f);
            Assert.IsTrue(solid.collider && solid.collider.enabled);
        }

        private static void CaptureWreck(string code, string phase, Vector3 origin)
        {
            string directory = Environment.GetEnvironmentVariable("RAV_WRECK_CAPTURE");
            if (string.IsNullOrEmpty(directory)) return;
            System.IO.Directory.CreateDirectory(directory);
            var cam = new GameObject("Wreck test").AddComponent<Camera>();
            cam.enabled = false;
            cam.fieldOfView = 39;
            var rt = new RenderTexture(800, 480, 24);
            var saved = RenderTexture.active;
            var image = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
            try
            {
                cam.targetTexture = rt;
                cam.transform.position = origin + new Vector3(19, 1, 5);
                cam.transform.LookAt(origin + Vector3.down * 1.6f);
                cam.Render();
                RenderTexture.active = rt;
                image.ReadPixels(new Rect(0,0,rt.width,rt.height),0,0);
                System.IO.File.WriteAllBytes(directory + "/" + code + "-" + phase + ".png", image.EncodeToPNG());
            }
            finally
            {
                cam.targetTexture = null;
                RenderTexture.active = saved;
                rt.Release();
                UnityEngine.Object.Destroy(rt);
                UnityEngine.Object.Destroy(cam.gameObject);
                UnityEngine.Object.Destroy(image);
            }
        }


        [UnityTest, Category("Integration"), Timeout(150000)]
        public IEnumerator TrackedTurretFollowsHalfTheBank()
        {
            yield return StartMapBattle(duel: true, botCode: "ia_l2_guardian");
            var room = GetPrivateField<object>(_battleController, "_testRoom");
            Component tracked = null;
            foreach (var player in GetPlayers(room))
            {
                if (!GetPlayerField<bool>(player, "isBot")) continue;
                tracked = GetPlayerField<Component>(player, "playerRoot");
                var brain = GetComponentField(tracked, "botBrain");
                brain.GetType().GetMethod("StopBrain").Invoke(brain, null);
            }
            Assert.IsNotNull(tracked);
            var visibility = GetComponentField(tracked, "clientVisibility");
            visibility.GetType().GetMethod("SetVisibilityOverride").Invoke(visibility, new object[]{true,true});
            var mover = GetComponentField(tracked, "objectMover").transform;
            var capsule = mover.GetComponent<CharacterController>();
            var body = GetComponentField(tracked, "robotHullRotation").transform;
            var chassis = mover.Find("ParentRoot/Root");
            var gun = body.Find("gun");
            Assert.IsNotNull(gun);
            float offset = mover.position.y - capsule.bounds.min.y;
            Assert.IsTrue(Physics.Raycast(new Vector3(-365f, 100f, 464f), Vector3.down, out var hit,
                180f, 1 << 3, QueryTriggerInteraction.Ignore));
            capsule.enabled = false;
            mover.SetPositionAndRotation(hit.point + Vector3.up * (offset + .08f), Quaternion.Euler(0f, 90f, 0f));
            capsule.enabled = true;
            Physics.SyncTransforms();
            yield return new WaitForSeconds(1.2f);
            float bank = Vector3.Angle(chassis.up, Vector3.up);
            float tilt = Vector3.Angle(body.up, Vector3.up);
            CaptureWreck("TZ-42", "bank", body.position);
            Debug.Log($"TrackedBank {tracked.name} bank={bank:F2} turret={tilt:F2}");
            Assert.Greater(bank, 8f);
            Assert.That(tilt, Is.EqualTo(bank * .5f).Within(.3f));
        }

        [UnityTest, Category("Integration"), Timeout(150000)]
        public IEnumerator ServerShotDropsOnlyTheHitTree()
        {
            yield return StartMapBattle(duel: true);
            var player = GetPrivateField<Component>(_battleController, "_spawnedVehicle");
            var gun = GetComponentField(player, "shooterNet");
            var resolve = gun.GetType().GetMethod("HandleAuthoritativeProjectileHit",
                BindingFlags.NonPublic | BindingFlags.Instance);
            var terrain = Array.Find(Terrain.activeTerrains, t => t.terrainData.name == "BattlefieldSouth");
            Assert.IsNotNull(terrain);
            var data = terrain.terrainData;
            var prototypes = data.treePrototypes;
            var trees = data.treeInstances;
            var collider = terrain.GetComponent<TerrainCollider>();
            for (int i = 0; i < trees.Length; i++)
            {
                var tree = trees[i];
                if (!prototypes[tree.prototypeIndex].prefab.name.StartsWith("Pine", StringComparison.Ordinal)) continue;
                var root = terrain.transform.TransformPoint(Vector3.Scale(tree.position, data.size));
                var origin = root + Vector3.up * (2f * tree.heightScale) - Vector3.forward * 4f;
                if (!Physics.Raycast(origin, Vector3.forward, out var hit, 4f, ~0, QueryTriggerInteraction.Ignore)
                    || hit.collider != collider || hit.point.y - terrain.SampleHeight(hit.point) - terrain.transform.position.y < .5f)
                    continue;

                string key = $"FallenTerrainTree_{data.name}_{i}";
                if (Physics.Raycast(origin, Vector3.down, out var ground, 20f, ~0, QueryTriggerInteraction.Ignore)
                    && ground.collider == collider)
                {
                    resolve.Invoke(gun, new object[] { null, 101, ground, Vector3.down });
                    Assert.IsNull(GameObject.Find(key));
                }
                resolve.Invoke(gun, new object[] { null, 102, hit, Vector3.forward });
                var pivot = GameObject.Find(key);
                Assert.IsNotNull(pivot, $"Tree {i} offset={hit.point - root} scale={tree.widthScale}");
                Assert.AreEqual(0f, terrain.terrainData.GetTreeInstance(i).widthScale);
                var trunk = pivot.GetComponentInChildren<Collider>();
                Assert.IsTrue(trunk.enabled);
                yield return new WaitForSeconds(1.4f);
                Assert.Less(Vector3.Angle(pivot.transform.up, Vector3.forward), .1f);
                Assert.IsFalse(trunk.enabled);
                Assert.IsFalse(Physics.Raycast(origin, Vector3.forward, hit.distance + .05f, ~0, QueryTriggerInteraction.Ignore));
                Debug.Log($"Server tree shot {key} settled with clear path");
                yield break;
            }
            Assert.Fail("No tree trunk in Map collision queries");
        }

        [UnityTest, Category("Integration"), Timeout(150000)]
        public IEnumerator WalkerFollowsRiverBedEastOfBridge()
        {
            yield return StartMapBattle(duel: true, botCode: "nv_l2_scout");
            var room = GetPrivateField<object>(_battleController, "_testRoom");
            Component scout = null;
            foreach (var participant in GetPlayers(room))
            {
                if (!GetPlayerField<bool>(participant, "isBot")) continue;
                var robot = GetPlayerField<Component>(participant, "playerRoot");
                var brain = GetComponentField(robot, "botBrain");
                brain.GetType().GetMethod("StopBrain").Invoke(brain, null);
                if (robot.name.StartsWith("N-17", StringComparison.Ordinal)) scout = robot;
            }
            Assert.IsNotNull(scout);
            var mover = GetComponentField(scout, "objectMover").transform;
            var capsule = mover.GetComponent<CharacterController>();
            var turret = GetComponentField(scout, "robotHullRotation").transform;
            var input = GetComponentField(scout, "inputManager");
            var drive = input.GetType().GetMethod("ApplyBotInput");
            object[] forward = { .58f, 0f };
            float surface = GameObject.Find("MapFull/Water/WaterPlane").GetComponent<Renderer>().bounds.center.y;
            Vector3 Ground(Vector3 position)
            {
                Assert.IsTrue(Physics.Raycast(position + Vector3.up * 20, Vector3.down, out var hit,
                    100f, 1 << 3, QueryTriggerInteraction.Ignore));
                Assert.IsInstanceOf<TerrainCollider>(hit.collider);
                return hit.point;
            }

            float offset = mover.position.y - capsule.bounds.min.y;
            capsule.enabled = false;
            mover.SetPositionAndRotation(Ground(new Vector3(-365, 0, 366)) + Vector3.up * (offset + .08f),
                Quaternion.identity);
            capsule.enabled = true;
            Physics.SyncTransforms();
            yield return new WaitForSeconds(.8f);
            float bankHeight = turret.position.y;
            GetComponentField(scout, "clientVisibility").GetType().GetMethod("SetVisibilityOverride")
                .Invoke(GetComponentField(scout, "clientVisibility"), new object[] { true, true });
            var rig = mover.Find("ChassisMain");
            var mount = rig.Find("RootParent");
            var left = rig.Find("legUpL");
            var right = rig.Find("legUpR");
            Vector3 leftAxis = left.InverseTransformDirection(rig.right);
            Vector3 rightAxis = right.InverseTransformDirection(rig.right);
            var sole = rig.Find("LFootTargetCinematic");
            var knee = left.Find("legDownL");
            Vector3 previous = sole.localPosition;
            Quaternion joint = knee.localRotation;
            float peakUp = 0f, peakMove = 0f, peakKnee = 0f;
            // A coroutine resumed after Update sees the current IK target but the
            // previous frame's Animator bones. Time those two samples separately.
            float sampleTime = 0f;
            float previousBoneTime = Time.time - Time.deltaTime;
            void SampleStride()
            {
                sampleTime += Time.deltaTime;
                float boneTime = Time.time - Time.deltaTime;
                float boneDt = boneTime - previousBoneTime;
                if (sampleTime < 1f / 60f || boneDt < 1f / 60f) return;
                previousBoneTime = boneTime;
                float dt = sampleTime;
                sampleTime = 0f;
                Vector3 change = Vector3.Scale(sole.localPosition - previous, rig.lossyScale);
                peakUp = Mathf.Max(peakUp, Mathf.Abs(change.y) / dt);
                peakMove = Mathf.Max(peakMove, change.magnitude / dt);
                peakKnee = Mathf.Max(peakKnee, Quaternion.Angle(knee.localRotation, joint) / boneDt);
                previous = sole.localPosition;
                joint = knee.localRotation;
            }

            // Change the height under only one foot, independent of capsule movement.
            var ledge = new GameObject("Test sole support");
            ledge.layer = 3;
            var support = ledge.AddComponent<BoxCollider>();
            support.size = new Vector3(1.2f, .15f, 1.2f);
            Physics.IgnoreCollision(capsule, support);
            Vector3 initial = sole.position;
            ledge.transform.position = initial + Vector3.up * .725f;
            Physics.SyncTransforms();
            float until = Time.time + .55f;
            while (Time.time < until) { yield return null; SampleStride(); }
            float rise = sole.position.y - initial.y;
            UnityEngine.Object.Destroy(ledge);
            until = Time.time + .6f;
            while (Time.time < until) { yield return null; SampleStride(); }
            Debug.Log($"StepEdge rise={rise:F3} peakY={peakUp:F2} speed={peakMove:F2} knee={peakKnee:F1} return={sole.position.y-initial.y:F3}");
            Assert.That(rise, Is.EqualTo(.8f).Within(.1f));
            Assert.That(sole.position.y, Is.EqualTo(initial.y).Within(.1f));
            Assert.Less(peakUp, 12f, "Foot snapped at a support change");
            Assert.Less(peakKnee, 300f);
            peakUp = peakMove = peakKnee = 0f;
            float maxBank = 0f, maxTurret = 0f, maxHipError = 0f;
            var marks = scout.GetComponent("WalkerFootMarks");
            var leftBox = GetPrivateField<BoxCollider>(marks, "leftSole");
            var rightBox = GetPrivateField<BoxCollider>(marks, "rightSole");
            int Prints() => GetPrivateField<int>(marks, "_markCount");
            float Clearance(BoxCollider box)
            {
                // Sample the actual animated sole, independent of the cinematic IK target.
                var center = box.transform.TransformPoint(box.center);
                Assert.IsTrue(Physics.Raycast(center + Vector3.up * 5f, Vector3.down, out var hit,
                    15f, 1 << 3, QueryTriggerInteraction.Ignore));
                var half = box.transform.TransformVector(Vector3.forward * (.5f * box.size.z));
                return Vector3.Dot(center - hit.point, hit.normal) - Mathf.Abs(Vector3.Dot(half, hit.normal));
            }

            int initialPrints = Prints();
            float liftL = 0f, liftR = 0f;
            float deadline = Time.time + 12f;
            int samples = 0;
            while (mover.position.z < 465f && Time.time < deadline)
            {
                drive.Invoke(input, forward);
                yield return null;
                SampleStride();
                // Knees may flex, but the hinge axes must stay parallel to the pelvis.
                Assert.Less(Vector3.Angle(mount.up, rig.up), .1f);
                maxHipError = Mathf.Max(maxHipError, Vector3.Angle(left.TransformDirection(leftAxis), rig.right));
                maxHipError = Mathf.Max(maxHipError, Vector3.Angle(right.TransformDirection(rightAxis), rig.right));
                maxBank = Mathf.Max(maxBank, Vector3.Angle(rig.up, Vector3.up));
                maxTurret = Mathf.Max(maxTurret, Vector3.Angle(turret.up, Vector3.up));
                if (mover.position.z < 395f || mover.position.z > 428f) continue;
                liftL = Mathf.Max(liftL, Clearance(leftBox));
                liftR = Mathf.Max(liftR, Clearance(rightBox));
                Vector3 ground = Ground(mover.position);
                if (ground.y > surface - 1f) continue;
                Assert.That(capsule.bounds.min.y - ground.y, Is.InRange(-.1f, .55f), mover.position.ToString());
                Assert.Less(turret.position.y, bankHeight - 3f, "Only the legs descended");
                samples++;
            }
            drive.Invoke(input, new object[] { 0f, 0f });
            Assert.Greater(samples, 3);
            Assert.GreaterOrEqual(mover.position.z, 465f, "Scout did not leave the river");
            Assert.Greater(capsule.bounds.min.y, surface);
            CaptureWreck("N-17", "bank", turret.position);
            Debug.Log($"StepBank peakY={peakUp:F2} speed={peakMove:F2} knee={peakKnee:F1}");
            Debug.Log($"River crossing: bank={maxBank:F2} turret={maxTurret:F2} hinge error={maxHipError:F2}");
            Assert.Greater(maxBank, 8f);
            Assert.Less(maxHipError, .5f);
            Assert.That(maxTurret, Is.EqualTo(maxBank * .5f).Within(.3f));

            // A 98 m crossing with the scout's 6.6 m step has about 15 landings.
            int prints = Prints() - initialPrints;
            Debug.Log($"N-17 stride lift={liftL:F2}/{liftR:F2} prints={prints}");
            Assert.Greater(Mathf.Min(liftL, liftR), .7f, "Leg dragged during forward swing");
            Assert.That(prints, Is.InRange(11, 16));

            yield return new WaitForSeconds(.6f);
            int start = Prints();
            until = Time.time + 2f;
            object[] turn = { 0f, .8f };
            liftL = liftR = 0f;
            while (Time.time < until)
            {
                drive.Invoke(input, turn);
                yield return null;
                liftL = Mathf.Max(liftL, Clearance(leftBox));
                liftR = Mathf.Max(liftR, Clearance(rightBox));
            }
            drive.Invoke(input, new object[] { 0f, 0f });
            yield return new WaitForSeconds(.6f);
            int afterTurn = Prints();
            Debug.Log($"N-17 pivot lift={liftL:F2}/{liftR:F2} prints={afterTurn - start}");
            Assert.Greater(Mathf.Min(liftL, liftR), .7f);
            Assert.That(afterTurn - start, Is.InRange(1, 9), "Duplicate pivot contacts");
            yield return new WaitForSeconds(.5f);
            Assert.AreEqual(afterTurn, Prints(), "Idle marks");

            until = Time.time + 1.6f;
            object[] reverse = { -.55f, 0f };
            liftL = liftR = 0f;
            while (Time.time < until)
            {
                drive.Invoke(input, reverse);
                yield return null;
                liftL = Mathf.Max(liftL, Clearance(leftBox));
                liftR = Mathf.Max(liftR, Clearance(rightBox));
            }
            drive.Invoke(input, new object[] { 0f, 0f });
            Debug.Log($"N-17 reverse lift={liftL:F2}/{liftR:F2} prints={Prints() - afterTurn}");
            Assert.Greater(Mathf.Min(liftL, liftR), .7f, "Leg dragged in reverse");
            Assert.Greater(Prints(), afterTurn);
        }


        [UnityTest, Category("Integration"), Timeout(160000)]
        public IEnumerator AllyClearsBlockedFireLaneBySouthHangar()
        {
            yield return StartMapBattle(duel: true);
            var room = GetPrivateField<object>(_battleController, "_testRoom");
            var player = GetPrivateField<Component>(_battleController, "_spawnedVehicle");
            Component shooter = null, enemy = null;
            foreach (var participant in GetPlayers(room))
            {
                var root = GetPlayerField<Component>(participant, "playerRoot");
                if (root == player) continue;
                if (GetPlayerField<object>(participant, "team").ToString() == "TeamA") shooter = root;
                else enemy = root;
            }
            Assert.IsNotNull(shooter);
            Assert.IsNotNull(enemy);
            ((Behaviour)GetComponentField(enemy, "botBrain")).enabled = false;

            Transform Place(Component robot, float z, float yaw)
            {
                var mover = GetComponentField(robot, "objectMover").transform;
                var body = mover.GetComponent<CharacterController>();
                float offset = mover.position.y - body.bounds.min.y;
                Assert.IsTrue(Physics.Raycast(new Vector3(-379, 100, z), Vector3.down, out var hit,
                    180f, 1 << 3, QueryTriggerInteraction.Ignore));
                body.enabled = false;
                mover.SetPositionAndRotation(hit.point + Vector3.up * (offset + .08f), Quaternion.Euler(0, yaw, 0));
                body.enabled = true;
                return mover;
            }

            var ally = Place(shooter, 78, 0);
            var blocker = Place(player, 94, 0);
            var target = Place(enemy, 138, 180);
            Physics.SyncTransforms();
            var weapon = GetComponentField(shooter, "weaponReloadController");
            int ammo = GetIntProperty(weapon, "ServerAmmoLeft");
            float radius = blocker.GetComponent<CharacterController>().bounds.extents.x;
            float start = Time.time;
            while (Time.time - start < 28f)
            {
                yield return null;
                if (GetIntProperty(weapon, "ServerAmmoLeft") >= ammo) continue;
                Vector3 lane = Vector3.ProjectOnPlane(target.position - ally.position, Vector3.up);
                float gap = Mathf.Abs(Vector3.Cross(lane.normalized, blocker.position - ally.position).y);
                Debug.Log($"South hangar first shot at {Time.time - start:F2}s, lane offset {gap:F2}m, blocker radius {radius:F2}m");
                Assert.Greater(gap, radius, "The ally fired through the player.");
                Assert.Greater(Mathf.Abs(ally.position.x - blocker.position.x), radius);
                yield break;
            }
            Assert.Fail("The ally failed to move out from behind the player and fire.");
        }

        [UnityTest, Category("Integration"), Timeout(120000)]
        public IEnumerator MapScopeHidesBarrelAndShotFollowsMovingMuzzle()
        {
            yield return StartMapBattle(duel: true);
            var viewer = GetPrivateField<Component>(_battleController, "_spawnedVehicle");
            var camera = (Camera)_battleController.GetType().GetField("testCamera").GetValue(_battleController);
            var controller = (Behaviour)GetComponentField(viewer, "cameraController");
            var shooter = GetComponentField(viewer, "shooterNet");
            var muzzle = GetComponentField(shooter, "muzzleTransform").transform;
            var gun = GetComponentField(GetComponentField(viewer, "weaponAimAtCamera"), "gun").transform;
            var mover = GetComponentField(viewer, "objectMover").transform;
            var mesh = Array.Find(gun.GetComponentsInChildren<MeshRenderer>(), m => m.enabled);
            Assert.IsNotNull(mesh);
            var original = mesh.shadowCastingMode;
            var input = GetComponentField(viewer, "inputManager");
            var drive = input.GetType().GetMethod("ApplyBotInput");
            var previous = camera.targetTexture;
            var output = new RenderTexture(960, 540, 24);
            var fxType = Type.GetType("PooledImpactFx, Assembly-CSharp", true);
            Component Flash() => muzzle.GetComponentInChildren(fxType);
            void Fire() => InvokePrivate(shooter, "SpawnMuzzleFx",
                muzzle.position - Vector3.right * 15f, muzzle.position + Vector3.forward * 120f);
            void CheckPose(Component fx)
            {
                Assert.Less(Vector3.Distance(muzzle.position + muzzle.forward * .25f, fx.transform.position), .002f);
                Assert.Less(Vector3.Angle(muzzle.forward, fx.transform.forward), .05f);
                Assert.AreEqual(7.2f * .55f, fx.transform.lossyScale.x, .001f);
            }
            void Capture(string label)
            {
                var saved = RenderTexture.active;
                var image = new Texture2D(output.width, output.height, TextureFormat.RGB24, false);
                try
                {
                    RenderTexture.active = output;
                    image.ReadPixels(new Rect(0, 0, output.width, output.height), 0, 0);
                    System.IO.Directory.CreateDirectory("Logs/MapQuality");
                    System.IO.File.WriteAllBytes("Logs/MapQuality/scope-" + label + ".png", image.EncodeToPNG());
                }
                finally
                {
                    RenderTexture.active = saved;
                    UnityEngine.Object.Destroy(image);
                }
            }
            var localInput = (Behaviour)input;
            bool wasEnabled = localInput.enabled;
            try
            {
                // Test a moving muzzle, independent of spawn traffic and the owner's
                // keyboard RPCs racing the injected server input.
                localInput.enabled = false;
                var capsule = mover.GetComponent<CharacterController>();
                float offset = mover.position.y - capsule.bounds.min.y;
                Assert.IsTrue(Physics.Raycast(new Vector3(-379, 100, 78), Vector3.down, out var hit,
                    180f, 1 << 3, QueryTriggerInteraction.Ignore));
                capsule.enabled = false;
                mover.SetPositionAndRotation(hit.point + Vector3.up * (offset + .08f), Quaternion.identity);
                capsule.enabled = true;
                Physics.SyncTransforms();
                camera.targetTexture = output;
                yield return new WaitForSeconds(.6f);
                float start = Time.time;
                var origin = mover.position;
                while (Time.time - start < .6f)
                {
                    drive.Invoke(input, new object[]{.7f, 0f});
                    yield return null;
                }
                Debug.Log($"Scope drive {origin} -> {mover.position} grounded={capsule.isGrounded}");
                Assert.IsTrue(GetBoolProperty(shooter, "IsOwner"));
                shooter.GetType().GetMethod("ServerFireAuthoritative").Invoke(shooter, null);
                yield return WaitUntil(() => Flash() != null, 1f, "No owner autopilot muzzle flash");
                var observed = GetPrivateField<System.Collections.IDictionary>(shooter, "_observedProjectiles");
                Assert.IsTrue(observed.Contains(-1), "No server-originated owner tracer");
                var fx = Flash();
                Assert.IsNotNull(fx);
                CheckPose(fx);
                var particles = fx.GetComponentsInChildren<ParticleSystem>();
                Assert.IsNotEmpty(particles);
                int live = 0;
                foreach (var system in particles)
                {
                    Assert.AreEqual(ParticleSystemSimulationSpace.Local, system.main.simulationSpace, system.name);
                    system.Simulate(.04f, false, true, false);
                    live += system.particleCount;
                }
                Assert.Positive(live);
                var initial = fx.transform.position;
                // The visible turret follows the chassis during LateUpdate.
                start = Time.time;
                while (Time.time - start < .16f)
                {
                    drive.Invoke(input, new object[]{.7f, 0f});
                    yield return null;
                    CheckPose(fx);
                }
                drive.Invoke(input, new object[]{0f, 0f});
                float travel = Vector3.Distance(initial, fx.transform.position);
                Debug.Log($"MuzzleFx chassis={Vector3.Distance(origin,mover.position):F2} flash={travel:F2}");
                Assert.Greater(travel, .1f);
                Assert.Greater(Vector3.Distance(origin, mover.position), .1f);
                Vector3 beforeTurn = fx.transform.forward;
                gun.localRotation *= Quaternion.Euler(7, 19, 0);
                CheckPose(fx);
                Assert.Greater(Vector3.Angle(beforeTurn, fx.transform.forward), 15f);
                Debug.Log($"MuzzleFx systems={particles.Length} live={live} translation={travel:F2}m angle={Vector3.Angle(beforeTurn, fx.transform.forward):F2}");
                yield return null;
                Capture("shot");
                for (int step = 4; step <= 7; step++)
                {
                    InvokePrivate(controller, "ApplyZoomStep", step, true);
                    Assert.AreEqual(UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly, mesh.shadowCastingMode);
                    Assert.IsTrue(muzzle.gameObject.activeInHierarchy);
                    Assert.IsFalse(Flash(), "An existing flash survived entry into a clean scope");
                    Fire();
                    Assert.IsFalse(Flash(), "Local sniper flash should stay suppressed");
                    yield return null;
                    yield return null;
                    Capture("zoom" + step);
                }
                controller.enabled = false;
                Assert.AreEqual(original, mesh.shadowCastingMode);
                controller.enabled = true;
                Assert.AreEqual(UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly, mesh.shadowCastingMode);
                InvokePrivate(controller, "ApplyZoomStep", 0, true);
                Assert.AreEqual(original, mesh.shadowCastingMode);
                var gunRest = gun.localPosition;
                shooter.GetType().GetMethod("PredictAndRequest").Invoke(shooter, null);
                Assert.IsNotNull(Flash());
                CheckPose(Flash());
                yield return null;
                yield return null;
                CheckPose(Flash());
                Assert.Greater(Vector3.Distance(gunRest, gun.localPosition), .0001f, "Expected live recoil");
                Capture("return");
                InvokePrivate(controller, "ApplyZoomStep", 4, false);
                Assert.IsFalse(Flash());
                GetComponentField(viewer, "clientVisibility").GetType().GetMethod("ReleaseRenderersForDeath")
                    .Invoke(GetComponentField(viewer, "clientVisibility"), null);
                Assert.AreEqual(original, mesh.shadowCastingMode);
            }
            finally
            {
                if (input)
                {
                    drive.Invoke(input, new object[]{0f, 0f});
                }
                if (localInput) localInput.enabled = wasEnabled;
                camera.targetTexture = previous;
                UnityEngine.Object.Destroy(output);
            }
        }

        [UnityTest, Category("Integration"), Timeout(120000)]
        public IEnumerator MapClientReceivesProximityThroughWallAndLosesItAfterRetention()
        {
            yield return StartMapBattle(duel: true);
            var room = GetPrivateField<object>(_battleController, "_testRoom");
            var viewer = GetPrivateField<Component>(_battleController, "_spawnedVehicle");
            Component enemy = null;
            Component ally = null;
            foreach (var item in GetPlayers(room))
            {
                if (!GetPlayerField<bool>(item, "isBot"))
                {
                    continue;
                }
                var robot = GetPlayerField<Component>(item, "playerRoot");
                var brain = GetComponentField(robot, "botBrain");
                brain.GetType().GetMethod("StopBrain").Invoke(brain, null);
                if (GetPlayerField<object>(item, "team").ToString() == "TeamB")
                {
                    enemy = robot;
                }
                else
                {
                    ally = robot;
                }
            }
            Assert.IsNotNull(ally);
            Assert.IsNotNull(enemy);
            var client = GetComponentField(enemy, "clientVisibility");
            client.GetType().GetMethod("SetVisibilityOverride").Invoke(client, new object[]{false, false});
            var origin = GetComponentField(viewer, "objectMover").transform;
            var target = GetComponentField(enemy, "objectMover").transform;
            var server = room.GetType().GetProperty("Visibility").GetValue(room);
            var query = server.GetType().GetMethod("TryGetVisibleEnemyFor");
            bool Direct(Component from, Component to)
            {
                object[] args = {from, to, null};
                return (bool)query.Invoke(server, args) && (bool)args[2].GetType().GetField("IsDirectlySpotted").GetValue(args[2]);
            }
            void Place(float distance, Transform mover = null)
            {
                mover = mover ? mover : target;
                var controller = mover.GetComponent<CharacterController>();
                controller.enabled = false;
                mover.position = origin.position + origin.forward * distance + Vector3.up;
                controller.enabled = true;
                Physics.SyncTransforms();
            }
            void VerifySharedContact(string expected)
            {
                Assert.IsFalse(Direct(viewer, enemy), "Player behind cover must not become a spotter");
                Assert.IsFalse(Direct(enemy, viewer), "Sharing contact must not reveal the hidden player");
                Assert.AreEqual(expected == "Enemy", Direct(ally, enemy));
                Assert.AreEqual(Direct(ally, enemy), Direct(enemy, ally));
                var lookup = Type.GetType("RAV.Scripts.UI.HUD.GameplayMapVisibilityState, Assembly-CSharp", true)
                    .GetMethod("TryGetRelation");
                object[] args = {GetIntProperty(GetComponentField(enemy, "networkObject"), "ObjectId"), null};
                lookup.Invoke(null, args);
                Assert.AreEqual(expected, args[1].ToString(), "Team contact received on the living client");
                var meshes = (Renderer[])client.GetType().GetField("visualRenderers").GetValue(client);
                bool visible = expected == "Enemy";
                Assert.AreEqual(visible, GetBoolProperty(client, "IsVisible"));
                Assert.AreEqual(visible, GetBoolProperty(client, "CanShowGroundEffects"));
                Assert.AreEqual(visible, Array.Exists(meshes, r => r && r.enabled && !r.forceRenderingOff
                    && r.gameObject.activeInHierarchy));
                Debug.Log($"Team sight behind cover: {expected}, model={visible}");
            }
            bool SnapshotShows(Component opponent, string teamField)
            {
                var team = GetPrivateField<object>(server, teamField);
                var message = server.GetType().GetMethod("CreateSnapshot", BindingFlags.NonPublic | BindingFlags.Static)
                    .Invoke(null, new[]{team});
                var ids = (int[])message.GetType().GetField("ObjectIds").GetValue(message);
                var relations = (byte[])message.GetType().GetField("Relations").GetValue(message);
                int count = (int)message.GetType().GetField("Count").GetValue(message);
                int id = GetIntProperty(GetComponentField(opponent, "networkObject"), "ObjectId");
                int index = Array.IndexOf(ids, id, 0, count);
                var relation = Type.GetType("RAV.Scripts.Networking.Lobby.MapVehicleVisibilityRelation, Assembly-CSharp", true);
                return index >= 0 && Enum.GetName(relation, relations[index]) == "Enemy";
            }
            void Verify(bool visible)
            {
                Assert.AreEqual(visible, SnapshotShows(enemy, "_teamA"), "pilot snapshot");
                Assert.AreEqual(visible, SnapshotShows(viewer, "_teamB"), "opponent snapshot");
                Assert.AreEqual(visible, Direct(viewer, enemy), "pilot contact");
                Assert.AreEqual(visible, Direct(enemy, viewer), "opponent contact");
                Assert.AreEqual(visible, GetBoolProperty(client, "IsVisible"), "client presentation");
            }
            var wall = new GameObject("Map proximity test cover");
            try
            {
                wall.layer = 8;
                wall.transform.SetPositionAndRotation(origin.position + origin.forward * 15f, origin.rotation);
                wall.AddComponent<BoxCollider>().size = new Vector3(80f, 100f, 1f);
                var scout = GetComponentField(ally, "objectMover").transform;
                Place(-8f, scout);
                Place(70f);
                yield return new WaitForSeconds(1f);
                Verify(false);
                Place(60f, scout);
                yield return new WaitForSeconds(1f);
                VerifySharedContact("Enemy");
                Place(-8f, scout);
                yield return new WaitForSeconds(4f);
                VerifySharedContact("Enemy");
                yield return new WaitForSeconds(2f);
                VerifySharedContact("EnemyLastKnown");
                yield return new WaitForSeconds(3f);
                VerifySharedContact("Hidden");
                Place(35f);
                yield return new WaitForSeconds(1f);
                Assert.IsTrue(Physics.Linecast(origin.position, target.position, 1 << 8));
                Verify(true);
                Place(70f);
                yield return new WaitForSeconds(4f);
                Verify(true);
                yield return new WaitForSeconds(2f);
                Verify(false);
                Place(35f);
                yield return new WaitForSeconds(1f);
                Verify(true);
                Debug.Log("Map proximity through cover passed in both directions and on client, retention and reentry verified");
            }
            finally
            {
                UnityEngine.Object.Destroy(wall);
            }
        }

        [UnityTest, Category("Integration"), Timeout(180000)]
        public IEnumerator SpectatorSeesAlliedContactsAfterDeathOnMap()
        {
            yield return VerifySpectatorFight(false);
        }

        [UnityTest, Category("Integration"), Timeout(120000)]
        public IEnumerator CloseDuelAfterPlayerDeathOnMap()
        {
            yield return VerifySpectatorFight(true);
        }

        private IEnumerator VerifySpectatorFight(bool duel)
        {
            yield return StartMapBattle(duel: duel);
            object room = GetPrivateField<object>(_battleController, "_testRoom");
            var viewer = GetPrivateField<Component>(_battleController, "_spawnedVehicle");
            var server = room.GetType().GetProperty("Visibility").GetValue(room);
            var query = server.GetType().GetMethod("TryGetVisibleEnemyFor");
            var lookup = Type.GetType("RAV.Scripts.UI.HUD.GameplayMapVisibilityState, Assembly-CSharp", true)
                .GetMethod("TryGetRelation");
            var friends = new List<Component>();
            var enemies = new List<Component>();
            foreach (var player in GetPlayers(room))
            {
                var root = GetPlayerField<Component>(player, "playerRoot");
                var visibility = GetComponentField(root, "clientVisibility");
                visibility.GetType().GetMethod("SetVisibilityOverride").Invoke(visibility, new object[]{false, false});
                if (root == viewer)
                {
                    continue;
                }
                var team = GetPlayerField<object>(player, "team").ToString();
                (team == "TeamA" ? friends : enemies).Add(root);
            }
            Assert.AreEqual(duel ? 1 : AllyBotCount, friends.Count);
            Assert.AreEqual(duel ? 1 : EnemyBotCount, enemies.Count);

            // Exercise the normal death / despawn path and keep the same host connection.
            var health = GetComponentField(viewer, "health");
            health.GetType().GetMethod("ServerKill").Invoke(health, new object[]{true});
            yield return null;
            Assert.IsTrue(!viewer || IsDead(viewer) || !viewer.gameObject.activeInHierarchy);

            // Introduce a close encounter in the spawn clearing with both vehicles facing each other.
            var ally = GetComponentField(friends[0], "objectMover").transform;
            var enemy = GetComponentField(enemies[0], "objectMover").transform;
            var driver = enemy.GetComponent<CharacterController>();
            if (driver)
            {
                driver.enabled = false;
            }
            enemy.SetPositionAndRotation(ally.position + ally.forward * 18f + Vector3.up,
                Quaternion.LookRotation(-ally.forward, Vector3.up));
            if (driver)
            {
                driver.enabled = true;
            }
            Physics.SyncTransforms();

            bool Direct(Component a, Component b)
            {
                object[] args = {a, b, null};
                return (bool)query.Invoke(server, args)
                       && (bool)args[2].GetType().GetField("IsDirectlySpotted").GetValue(args[2]);
            }
            int alliedShots = 0, hostileShots = 0, shown = 0, closeShots = 0;
            float firstShot = -1f, start = Time.time;
            var shot = Type.GetType("RAV.Scripts.AI.WaypointGraph.BotCombatController, Assembly-CSharp", true)
                .GetEvent("TestTargetShot", BindingFlags.Static | BindingFlags.NonPublic);
            Action<Component, Component, float> record = (self, target, spread) =>
            {
                if (friends.Contains(self) && enemies.Contains(target))
                {
                    alliedShots++;
                }
                if (enemies.Contains(self) && friends.Contains(target))
                {
                    hostileShots++;
                }
                if (Vector3.Distance(GetComponentField(self, "objectMover").transform.position,
                    GetComponentField(target, "objectMover").transform.position) <= 28f)
                {
                    closeShots++;
                    if (firstShot < 0f)
                    {
                        firstShot = Time.time - start;
                    }
                }
            };
            var missed = new HashSet<int>();
            shot.GetAddMethod(true).Invoke(null, new object[] {record});
            try
            {
                while (Time.time - start < (duel ? 15f : 45f))
                {
                    yield return new WaitForSeconds(.5f);
                    foreach (var foe in enemies)
                    {
                        if (!foe || IsDead(foe))
                        {
                            continue;
                        }
                        bool spotted = false;
                        foreach (var friend in friends)
                        {
                            if (!friend || IsDead(friend))
                            {
                                continue;
                            }
                            bool contact = Direct(friend, foe);
                            Assert.AreEqual(contact, Direct(foe, friend));
                            spotted |= contact;
                        }
                        int id = GetIntProperty(GetComponentField(foe, "networkObject"), "ObjectId");
                        object[] args = {id, null};
                        lookup.Invoke(null, args);
                        if (spotted && args[1].ToString() != "Enemy")
                        {
                            Assert.IsTrue(missed.Add(id), $"Spectator lost allied contact {id} across updates");
                            continue;
                        }
                        missed.Remove(id);
                        if (spotted)
                        {
                            Assert.IsTrue(GetBoolProperty(GetComponentField(foe, "clientVisibility"), "IsVisible"));
                            shown++;
                        }
                    }
                    if (duel)
                    {
                        if (alliedShots > 0 && hostileShots > 0 && shown > 0)
                        {
                            break;
                        }
                        foreach (var tank in new[] {friends[0], enemies[0]})
                        {
                            if (!tank || !ally || !enemy)
                            {
                                break;
                            }
                            var brain = GetComponentField(tank, "botBrain");
                            var combat = GetPrivateField<object>(brain, "_combatController");
                            var engagement = GetPrivateField<object>(combat, "_engagementController");
                            var phase = GetPrivateField<object>(engagement, "_phase");
                            var mover = GetComponentField(tank, "objectMover");
                            var gun = GetComponentField(tank, "shooterNet");
                            Debug.Log($"Duel t={Time.time-start:F1} tank={tank.name} dist={Vector3.Distance(ally.position, enemy.position):F1} " +
                                $"speed={GetFloatProperty(mover, "CurrentForwardSpeed"):F1} phase={phase} " +
                                $"spread={GetFloatProperty(gun, "ServerCurrentDispersionDeg"):F2} shots={alliedShots}/{hostileShots}");
                        }
                    }
                    else if (shown >= 10 && alliedShots >= 3 && hostileShots >= 3)
                    {
                        break;
                    }
                }
            }
            finally
            {
                shot.GetRemoveMethod(true).Invoke(null, new object[] {record});
            }
            Debug.Log($"SpectatorCombat shown={shown} allies={alliedShots} enemies={hostileShots} close={closeShots} firstClose={firstShot:F2}");
            Assert.Positive(shown);
            Assert.Positive(alliedShots);
            Assert.Positive(hostileShots);
            if (duel)
            {
                Assert.Positive(closeShots);
                Assert.Less(firstShot, 6f);
            }
        }

        [UnityTest, Category("Integration"), Timeout(240000)]
        public IEnumerator MapClientRendersSpottedVehicles()
        {
            yield return StartMapBattle();
            object room = GetPrivateField<object>(_battleController, "_testRoom");
            var state = Type.GetType("RAV.Scripts.UI.HUD.GameplayMapVisibilityState, Assembly-CSharp", true);
            var lookup = state.GetMethod("TryGetRelation");
            foreach (var player in GetPlayers(room))
            {
                var root = GetPlayerField<Component>(player, "playerRoot");
                var visibility = GetComponentField(root, "clientVisibility");
                visibility.GetType().GetMethod("SetVisibilityOverride").Invoke(visibility, new object[]{false,false});
            }

            int allies = 0, visible = 0, hidden = 0, delayed = 0;
            var delayedIds = new HashSet<int>();
            var hiddenMarkCounts = new Dictionary<int, int>();
            var server = room.GetType().GetProperty("Visibility").GetValue(room);
            var viewer = GetPrivateField<Component>(_battleController, "_spawnedVehicle");
            var query = server.GetType().GetMethod("TryGetVisibleEnemyFor");
            int contacts = 0, pairChecks = 0, reports = 0, shared = 0;
            var teamContacts = new HashSet<Component>();
            bool Direct(Component from, Component to)
            {
                object[] request = { from, to, null };
                return (bool)query.Invoke(server, request)
                       && (bool)request[2].GetType().GetField("IsDirectlySpotted").GetValue(request[2]);
            }
            for (int tick = 0; tick < 180; tick++)
            {
                if (tick == 9)
                {
                    // Ensure a close encounter even when the stationary player is far from the front.
                    var origin = GetComponentField(viewer, "objectMover").transform;
                    foreach (var player in GetPlayers(room))
                    {
                        if (GetPlayerField<object>(player, "team").ToString() != "TeamB") continue;
                        var enemy = GetPlayerField<Component>(player, "playerRoot");
                        var mover = GetComponentField(enemy, "objectMover");
                        var controller = mover.GetComponent<CharacterController>();
                        if (controller) controller.enabled = false;
                        mover.transform.position = origin.position + origin.forward * 14f + Vector3.up;
                        if (controller) controller.enabled = true;
                        Physics.SyncTransforms();
                        break;
                    }
                }
                yield return new WaitForSecondsRealtime(.5f);
                teamContacts.Clear();
                foreach (var a in GetPlayers(room))
                {
                    if (GetPlayerField<object>(a, "team").ToString() != "TeamA") continue;
                    var first = GetPlayerField<Component>(a, "playerRoot");
                    if (!first || IsDead(first)) continue;
                    foreach (var b in GetPlayers(room))
                    {
                        if (GetPlayerField<object>(b, "team").ToString() != "TeamB") continue;
                        var second = GetPlayerField<Component>(b, "playerRoot");
                        if (!second || IsDead(second)) continue;
                        bool forward = Direct(first, second);
                        Assert.AreEqual(forward, Direct(second, first), $"One-sided contact at tick {tick}");
                        pairChecks++;
                        if (forward)
                        {
                            contacts++;
                            teamContacts.Add(second);
                        }
                    }
                }
                if (!viewer || IsDead(viewer)) break;
                foreach (var player in GetPlayers(room))
                {
                    if (!GetPlayerField<bool>(player,"isBot")) continue;
                    var root = GetPlayerField<Component>(player,"playerRoot");
                    if (!root || IsDead(root)) continue;
                    var visibility = GetComponentField(root, "clientVisibility");
                    int id = GetIntProperty(GetComponentField(root,"networkObject"), "ObjectId");
                    object[] args = { id, null };
                    lookup.Invoke(null,args);
                    string relation = args[1].ToString();
                    bool shown = GetBoolProperty(visibility,"IsVisible");
                    var renderers = (Renderer[])visibility.GetType().GetField("visualRenderers").GetValue(visibility);
                    int active = Array.FindAll(renderers, r => r && r.enabled && !r.forceRenderingOff && r.gameObject.activeInHierarchy).Length;
                    bool direct = Direct(viewer, root);
                    if (relation == "EnemyLastKnown") reports++;
                    bool expected = relation == "Ally" || relation == "Enemy";
                    Assert.AreEqual(expected, shown, $"{id} {root.name} {relation}");
                    Assert.AreEqual(expected, active > 0, $"{id} {root.name} renderers");
                    Assert.AreEqual(expected, GetBoolProperty(visibility, "CanShowGroundEffects"));
                    if (tick < 8 && !shown)
                    {
                        Component tracks = root.GetComponent("TrackedTrackMarks");
                        Component marks = tracks ? tracks : root.GetComponent("WalkerFootMarks");
                        if (marks)
                        {
                            int count = GetPrivateField<int>(marks, tracks ? "_sampleCount" : "_markCount");
                            if (hiddenMarkCounts.TryGetValue(id, out int previous))
                                Assert.LessOrEqual(count, previous, $"Hidden {id} left new marks");
                            hiddenMarkCounts[id] = count;
                        }
                    }
                    else hiddenMarkCounts.Remove(id);
                    if (teamContacts.Contains(root) && !direct && shown) shared++;
                    if (teamContacts.Contains(root) && !shown)
                    {
                        delayed++;
                        Assert.IsTrue(delayedIds.Add(id), $"Team spots {id} but client still hides it after two samples");
                    }
                    else delayedIds.Remove(id);

                    if ((relation == "Ally" && allies == 0) || (relation == "Enemy" && visible == 0))
                    {
                        // A recipient snapshot must work even before the team component is ready.
                        var field = root.GetType().GetField("characterInit");
                        object original = field.GetValue(root);
                        try
                        {
                            field.SetValue(root, null);
                            InvokePrivate(visibility, "RefreshVisibility");
                            Assert.IsTrue(GetBoolProperty(visibility, "IsVisible"), relation);
                        }
                        finally
                        {
                            field.SetValue(root, original);
                            InvokePrivate(visibility, "RefreshVisibility");
                        }
                    }
                    if (relation == "Ally") allies++;
                    else if (relation == "Enemy") visible++;
                    else hidden++;
                }
            }
            Debug.Log($"RobotCheck allies={allies} spotted={visible} hidden={hidden} delayed={delayed}");
            Debug.Log($"Reciprocal pairs={pairChecks} contacts={contacts} shared={shared} mapOnly={reports}");
            Assert.Positive(contacts);
            Assert.Positive(hidden);
            Assert.Positive(allies);
            Assert.Positive(visible);
        }

        [UnityTest, Category("Integration"), Timeout(210000)]
        public IEnumerator BotsFightWithoutPlayerOnMap()
        {
            yield return StartMapBattle();
            object room = GetPrivateField<object>(_battleController, "_testRoom");
            var players = GetPlayers(room);
            InvokePrivate(_battleController, "DespawnCurrent");
            var teams = new Dictionary<Component, string>();
            for (int i = players.Count - 1; i >= 0; i--)
            {
                var p = players[i];
                if (!GetPlayerField<bool>(p, "isBot"))
                {
                    players.RemoveAt(i);
                    continue;
                }
                teams.Add(GetPlayerField<Component>(p, "playerRoot"), GetPlayerField<object>(p, "team").ToString());
            }
            Assert.AreEqual(19, players.Count);
            var combat = Type.GetType("RAV.Scripts.AI.WaypointGraph.BotCombatController, Assembly-CSharp", true);
            var shot = combat.GetEvent("TestTargetShot", BindingFlags.Static | BindingFlags.NonPublic);
            var shooters = new HashSet<Component>();
            var sides = new HashSet<string>();
            var acquisitions = new HashSet<Component>();
            int shots = 0, invalid = 0, moving = 0, contactShots = 0;
            float closestShot = float.PositiveInfinity;
            Action<Component, Component, float> record = (self, target, spread) =>
            {
                if (!teams.ContainsKey(self) || !teams.ContainsKey(target) || teams[self] == teams[target])
                {
                    invalid++;
                    return;
                }
                shooters.Add(self);
                sides.Add(teams[self]);
                float distance = Vector3.Distance(GetComponentField(self, "objectMover").transform.position,
                    GetComponentField(target, "objectMover").transform.position);
                closestShot = Mathf.Min(closestShot, distance);
                if (distance < 10f)
                {
                    contactShots++;
                }
                shots++;
                var mover = GetComponentField(target, "objectMover");
                if (Mathf.Abs((float)mover.GetType().GetProperty("CurrentForwardSpeed").GetValue(mover)) > 1f)
                {
                    moving++;
                }
            };
            shot.GetAddMethod(true).Invoke(null, new object[] {record});
            try
            {
                float start = Time.time;
                while (Time.time - start < 90f && HasLiveBotsOnBothTeams(room))
                {
                    yield return new WaitForSeconds(.2f);
                    foreach (var self in teams.Keys)
                    {
                        if (!self || IsDead(self)) { continue; }
                        var target = GetCurrentTargetRoot(GetComponentField(self, "botBrain"));
                        if (target && teams.TryGetValue(target, out string team) && team != teams[self])
                        {
                            acquisitions.Add(self);
                        }
                    }
                    if (shots >= 20 && moving >= 3 && sides.Count == 2 && shooters.Count >= 8) { break; }
                }
            }
            finally
            {
                shot.GetRemoveMethod(true).Invoke(null, new object[] {record});
            }
            Debug.Log($"BotOnly acquired={acquisitions.Count} shooters={shooters.Count} teams={sides.Count} shots={shots} moving={moving} invalid={invalid} under10m={contactShots} closest={closestShot:F1}");
            Assert.Zero(invalid);
            Assert.AreEqual(2, sides.Count);
            Assert.GreaterOrEqual(shooters.Count, 5);
            Assert.GreaterOrEqual(moving, 3);
        }

        [UnityTest, Category("Integration"), Timeout(210000)]
        public IEnumerator BotsFireAtMovingPlayerOnMap()
        {
            yield return StartMapBattle(includeAllies: false);
            var player = GetPrivateField<Component>(_battleController, "_spawnedVehicle");
            var mover = GetComponentField(player, "objectMover");
            var input = GetComponentField(player, "inputManager");
            var drive = input.GetType().GetMethod("ApplyBotInput");
            var combat = Type.GetType("RAV.Scripts.AI.WaypointGraph.BotCombatController, Assembly-CSharp", true);
            var shot = combat.GetEvent("TestTargetShot", BindingFlags.Static | BindingFlags.NonPublic);
            int shots = 0, moving = 0, crossing = 0;
            var shooters = new HashSet<Component>();
            float start = Time.time;
            Vector3 previous = mover.transform.position;
            float lastSample = start;
            Vector3 velocity = Vector3.zero;
            float travel = 0f;
            float direction = 1f, lastProgress = start, nextTrace = start, nextTurn = start + 14f;
            var room = GetPrivateField<object>(_battleController, "_testRoom");
            Action<Component, Component, float> record = (self, target, spread) =>
            {
                if (target != player || !player) { return; }
                shots++;
                if (velocity.sqrMagnitude < 1f) { return; }
                shooters.Add(self);
                moving++;
                Vector3 sight = mover.transform.position - GetComponentField(self, "objectMover").transform.position;
                sight.y = 0f;
                float lateralSpeed = Vector3.Cross(sight.normalized, velocity).magnitude;
                if (lateralSpeed > 1f) { crossing++; }
                Debug.Log($"MovingShot speed={velocity.magnitude:F2} lateral={lateralSpeed:F2} range={sight.magnitude:F1} spread={spread:F3}");
            };
            shot.GetAddMethod(true).Invoke(null, new object[] {record});
            try
            {
                while (player && !IsDead(player) && Time.time - start < 90f)
                {
                    float elapsed = Time.time - start;
                    // Server movement input only. Keep the pilot player-owned and fire disabled.
                    if (Time.time - lastProgress > 1f || Time.time > nextTurn)
                    {
                        direction = -direction;
                        lastProgress = Time.time;
                        nextTurn = Time.time + 5f;
                    }
                    float turn = elapsed < 6f ? 0f : .24f * Mathf.Sin((elapsed - 6f) * .8f);
                    drive.Invoke(input, new object[] {direction * .72f, turn});
                    if (Time.time - lastSample >= .12f)
                    {
                        Vector3 delta = mover.transform.position - previous;
                        delta.y = 0f;
                        velocity = delta / (Time.time - lastSample);
                        travel += delta.magnitude;
                        if (velocity.sqrMagnitude > 1f) { lastProgress = Time.time; }
                        if (Time.time >= nextTrace)
                        {
                            int contacts = 0, settling = 0, ready = 0;
                            float nearest = float.PositiveInfinity;
                            foreach (object item in GetPlayers(room))
                            {
                                if (!GetPlayerField<bool>(item, "isBot")) { continue; }
                                var self = GetPlayerField<Component>(item, "playerRoot");
                                if (!self || IsDead(self)) { continue; }
                                nearest = Mathf.Min(nearest, Vector3.Distance(GetComponentField(self,"objectMover").transform.position, mover.transform.position));
                                var brain = GetComponentField(self,"botBrain");
                                if (GetCurrentTargetRoot(brain) != player) { continue; }
                                contacts++;
                                var controller = GetPrivateField<object>(brain,"_combatController");
                                var engagement = GetPrivateField<object>(controller,"_engagementController");
                                string phase = GetPrivateField<object>(engagement,"_phase").ToString();
                                if (phase == "Settle") { settling++; }
                                if (phase == "ReadyToFire") { ready++; }
                            }
                            Debug.Log($"PilotTrace t={elapsed:F1} v={velocity.magnitude:F1} nearest={nearest:F1} tracking={contacts} settling={settling} ready={ready}");
                            nextTrace = Time.time + 2f;
                        }
                        previous = mover.transform.position;
                        lastSample = Time.time;
                    }
                    if (moving >= 5 && crossing >= 2 && shooters.Count >= 2) { break; }
                    yield return null;
                }
            }
            finally
            {
                shot.GetRemoveMethod(true).Invoke(null, new object[] {record});
                if (input) { drive.Invoke(input, new object[] {0f, 0f}); }
            }
            Debug.Log($"PilotMetrics travel={travel:F1} shooters={shooters.Count} shots={shots} moving={moving} crossing={crossing}");
            Assert.Greater(travel, 10f);
            Assert.Positive(moving);
            Assert.Positive(crossing);
        }

        [UnityTest, Category("Integration"), Timeout(260000)]
        public IEnumerator MeasureBotDecisionsOnMap()
        {
            yield return StartMapBattle();
            object room = GetPrivateField<object>(_battleController, "_testRoom");
            var combatType = Type.GetType("RAV.Scripts.AI.WaypointGraph.BotCombatController, Assembly-CSharp", true);
            var shot = combatType.GetEvent("TestShot", BindingFlags.Static | BindingFlags.NonPublic);
            int shots = 0, early = 0, changes = 0, pivots = 0, samples = 0, travelling = 0, facingAway = 0;
            int tracking = 0, ready = 0, tacticalMoves = 0;
            var repositioned = new HashSet<int>();
            float worst = 0;
            Action<float,float,float,bool,float,float> observe = (spread, min, max, moving, seconds, range) =>
            {
                shots++;
                worst = Mathf.Max(worst, spread - min);
                float cap = moving && seconds >= .45f ? .51f : .005f;
                if (!moving && seconds >= .6f && range > 0 && range <= 28f &&
                    Mathf.Tan(spread * Mathf.Deg2Rad) * range <= .35001f)
                {
                    cap = .22f;
                }
                if (spread > min + (max - min) * cap + .00001f) { early++; }
            };
            var turns = new Dictionary<int, (float time, float sign)>();
            var moved = new HashSet<int>();
            var startPositions = new Dictionary<int, Vector3>();
            shot.GetAddMethod(true).Invoke(null, new object[]{observe});
            try
            {
                float start = Time.time;
                float nextSummary = start;
                while (Time.time - start < 100f && HasLiveBotsOnBothTeams(room))
                {
                    yield return new WaitForSeconds(.1f);
                    if (Time.time >= nextSummary)
                    {
                        Debug.Log($"BotProgress t={Time.time-start:F1} tracking={tracking} shots={shots} " +
                            BuildDetailedBotTelemetry(room));
                        nextSummary += 20f;
                    }
                    foreach (var p in GetPlayers(room))
                    {
                        if (!GetPlayerField<bool>(p,"isBot")) continue;
                        var root = GetPlayerField<Component>(p, "playerRoot");
                        if (!root || IsDead(root)) continue;
                        var brain = GetComponentField(root, "botBrain");
                        var nav = GetComponentField(brain, "navigator");
                        var mover = GetComponentField(root,"objectMover");
                        var input = (Vector2)nav.GetType().GetProperty("CurrentMovementInput").GetValue(nav);
                        int id = root.GetInstanceID();
                        var combat = GetPrivateField<object>(brain, "_combatController");
                        var state = GetPrivateField<object>(combat, "_state");
                        if (GetBoolProperty(state, "TargetIsDirectlySpotted"))
                        {
                            tracking++;
                            var engagement = GetPrivateField<object>(combat, "_engagementController");
                            if (GetPrivateField<object>(engagement, "_phase").ToString() == "ReadyToFire") ready++;
                            var selector = GetPrivateField<object>(combat, "_tacticSelector");
                            var positions = GetPrivateField<object>(selector, "_firingPositions");
                            if (GetPrivateField<bool>(positions, "_hasGoal"))
                            {
                                tacticalMoves++;
                                repositioned.Add(id);
                            }
                        }
                        Vector3 pos = mover.transform.position;
                        if (!startPositions.TryGetValue(id,out var initial)) startPositions.Add(id,pos);
                        else if (Vector3.Distance(initial,pos) > 15) moved.Add(id);
                        samples++;
                        if (Mathf.Abs(input.x) > .2f)
                        {
                            if (turns.TryGetValue(id, out var previous) && previous.sign * input.x < 0 && Time.time - previous.time < .8f)
                            {
                                changes++;
                                if (Mathf.Abs(input.y) < .1f) pivots++;
                            }
                            turns[id] = (Time.time,input.x);
                        }
                        if (!GetCurrentTargetRoot(brain) && input.y > .2f && GetDesiredTravelDirection(nav, out var travel))
                        {
                            travelling++;
                            var turret = GetComponentField(root,"robotHullRotation");
                            if (Vector3.Angle(turret.transform.forward, travel) > 55f) facingAway++;
                        }
                    }
                }
            }
            finally
            {
                shot.GetRemoveMethod(true).Invoke(null, new object[]{observe});
            }
            Debug.Log($"BotMetrics samples={samples} moved={moved.Count} turns={changes} pivotReversals={pivots} idleAway={facingAway}/{travelling} shots={shots} early={early} worstExcess={worst:F5}");
            Debug.Log($"BotDecisions tracking={tracking} settled={ready} seekingLane={tacticalMoves} repositioned={repositioned.Count}");
            Assert.GreaterOrEqual(moved.Count, 10);
            Assert.Positive(shots);
            Assert.Zero(early, "A bot exceeded the stationary or tracking dispersion bound");
        }

        private IEnumerator MeasureBattle(Component controller, Type type, object room, int quality)
        {

            int previousQuality=QualitySettings.GetQualityLevel();
            int previousSync=QualitySettings.vSyncCount;
            int previousLimit=Application.targetFrameRate;
            var camera=type.GetField("testCamera").GetValue(controller) as Camera;
            Assert.IsNotNull(camera);
            Assert.IsTrue(camera.isActiveAndEnabled);
            var target=new RenderTexture(1920,1080,24);
            var previousTarget=camera.targetTexture;
            var times=new List<double>(6000);
            var positions=new Dictionary<int,Vector3>();
            var ammo=new Dictionary<int,int>();
            int moved=0,shotsObserved=0;
            var movedSet=new HashSet<int>();
            System.IO.Directory.CreateDirectory("Logs/MapQuality");
            try
            {
                QualitySettings.SetQualityLevel(quality,true);
                QualitySettings.vSyncCount=0;
                Application.targetFrameRate=-1;
                camera.targetTexture=target;
                yield return new WaitForSecondsRealtime(4);
                // The local host uses a separate camera. Use the Map preset including
                // temporal history and sharpening, then warm up before sampling.
                var graphics = GameObject.Find("PostProcess").GetComponent("MapGraphicsQuality");
                var destination = camera.GetComponent("UniversalAdditionalCameraData");
                Assert.IsNotNull(graphics);
                Assert.IsNotNull(destination);
                InvokePrivate(graphics, "ApplyCameraQuality", destination);
                Assert.AreEqual("TemporalAntiAliasing", destination.GetType().GetProperty("antialiasing").GetValue(destination).ToString());
                yield return new WaitForSecondsRealtime(2);
                Debug.Log("MapBattle active scene="+SceneManager.GetActiveScene().name+" camera="+camera.name);
                double start=Time.realtimeSinceStartupAsDouble, last=start, nextSample=start;
                while(Time.realtimeSinceStartupAsDouble-start<90 && HasLiveBotsOnBothTeams(room))
                {
                    yield return null;
                    double now=Time.realtimeSinceStartupAsDouble;
                    double frameMs = (now - last) * 1000;
                    times.Add(frameMs);
                    if (frameMs >= 150)
                        Debug.Log($"MapBattleSlowFrame {QualitySettings.names[quality]} t={now-start:F2}s frame={frameMs:F2}ms");
                    last=now;
                    if(now<nextSample)continue;
                    nextSample=now+1;
                    foreach(var item in GetPlayers(room))
                    {
                        if(!GetPlayerField<bool>(item,"isBot"))continue;
                        var root=GetPlayerField<Component>(item,"playerRoot");
                        if(!root || IsDead(root))continue;
                        int id=root.GetInstanceID();
                        var mover=GetComponentField(root,"objectMover");
                        var pos=mover?mover.transform.position:root.transform.position;
                        if(positions.TryGetValue(id,out var lastPos) && Vector3.Distance(lastPos,pos)>.1f)
                            movedSet.Add(id);
                        positions[id]=pos;
                        int rounds=GetIntProperty(GetComponentField(root,"weaponReloadController"),"ServerAmmoLeft");
                        if(ammo.TryGetValue(id,out int before) && rounds<before)
                            shotsObserved+=before-rounds;
                        ammo[id]=rounds;
                    }
                    moved=movedSet.Count;
                    if((int)(now-start)%15==0)
                        Debug.Log(BuildDetailedBotTelemetry(room));
                }
                Assert.Greater(times.Count,60);
                times.Sort();
                double elapsed=last-start;
                Debug.Log($"MapBattleBench {QualitySettings.names[quality]} {SystemInfo.graphicsDeviceName} 1920x1080 robots=20 moved={moved} shots={shotsObserved} frames={times.Count} fps={times.Count/elapsed:F1} p95ms={times[(int)(times.Count*.95)]:F2} p99ms={times[(int)(times.Count*.99)]:F2} maxms={times[times.Count-1]:F2}");
                var prev=RenderTexture.active;
                var tex=new Texture2D(1920,1080,TextureFormat.RGB24,false);
                RenderTexture.active=target;
                tex.ReadPixels(new Rect(0,0,1920,1080),0,0);
                RenderTexture.active=prev;
                string fileName = quality == 3 ? "very-high-live-battle.png" : "high-live-battle.png";
                System.IO.File.WriteAllBytes("Logs/MapQuality/" + fileName,tex.EncodeToPNG());
                UnityEngine.Object.Destroy(tex);
                Assert.Greater(moved,0,"No bot movement observed");
                Assert.Greater(shotsObserved,0,"No ammunition use observed during live battle");
            }
            finally
            {
                camera.targetTexture=previousTarget;
                UnityEngine.Object.Destroy(target);
                QualitySettings.SetQualityLevel(previousQuality,true);
                QualitySettings.vSyncCount=previousSync;
                Application.targetFrameRate=previousLimit;
            }
        }

        [UnityTearDown]
        public IEnumerator CleanupBenchmarkScene()
        {
            if(!_benchmarkSceneCreated)yield break;
            var emptyScene = SceneManager.CreateScene("MapBenchmarkCleanup");
            var benchmarkScene = SceneManager.GetSceneByPath(BenchmarkScene);
            SceneManager.SetActiveScene(emptyScene);
            // The test host is persistent. Let the scene controller stop its two
            // transports before releasing this fixture's FishNet instance.
            Component host = GetComponentField(_battleController, "networkManager");
            if (benchmarkScene.isLoaded)
            {
                var kill = Type.GetType("DG.Tweening.DOTween, DOTween")?.GetMethod("Kill",
                    new[] {typeof(object), typeof(bool)});
                if (kill != null)
                {
                    foreach (var root in benchmarkScene.GetRootGameObjects())
                    {
                        foreach (var group in root.GetComponentsInChildren<CanvasGroup>(true))
                        {
                            kill.Invoke(null, new object[] {group, false});
                        }
                    }
                }
                yield return SceneManager.UnloadSceneAsync(benchmarkScene);
            }
            yield return null;
            if (host && host.gameObject.scene.name == "DontDestroyOnLoad")
            {
                UnityEngine.Object.Destroy(host.gameObject);
                yield return null;
            }
            _battleController = null;
            UnityEditor.AssetDatabase.DeleteAsset(BenchmarkScene);
            UnityEditor.AssetDatabase.DeleteAsset(BenchmarkDirectory);
            _benchmarkSceneCreated=false;
        }
#endif

        [UnityTest]
        [Category("Integration")]
        [Timeout(360000)]
        public IEnumerator TenEnemyBotsAndNineAllyBotsRunUntilOneTeamFalls()
        {
            SceneManager.LoadScene("Client", LoadSceneMode.Single);
            yield return null;

            Component controller = null;
            yield return WaitUntil(
                () =>
                {
                    Type controllerType = Type.GetType("RAV.Scripts.Testing.VehicleTestSceneController, Assembly-CSharp");
                    controller = controllerType != null
                        ? UnityEngine.Object.FindFirstObjectByType(controllerType, FindObjectsInactive.Include) as Component
                        : null;
                    return controller != null;
                },
                SetupTimeoutSeconds,
                "VehicleTestSceneController was not activated in Client scene.");

            yield return WaitUntil(
                () => InvokePrivate<bool>(controller, "IsNetworkReady"),
                SetupTimeoutSeconds,
                "Vehicle test host/client did not become ready.");

            yield return WaitUntil(
                () => GetPrivateArrayLength(controller, "_vehicles") > 0,
                SetupTimeoutSeconds,
                "Vehicle catalog did not load. status=" + GetPrivateField<string>(controller, "_status"));

            SetPrivateField(controller, "_selectedIndex", 0);
            InvokePrivate(controller, "SpawnSelectedAsync");
            yield return WaitUntil(
                () => GetPrivateField<Component>(controller, "_spawnedVehicle") != null,
                SetupTimeoutSeconds,
                "Vehicle test player did not spawn. status=" + GetPrivateField<string>(controller, "_status"));

            for (int enemyIndex = 0; enemyIndex < EnemyBotCount; enemyIndex++)
            {
                yield return SpawnBot(controller, ally: false, enemyIndex + 1);
            }

            for (int allyIndex = 0; allyIndex < AllyBotCount; allyIndex++)
            {
                yield return SpawnBot(controller, ally: true, allyIndex + 1);
            }

            object room = GetPrivateField<object>(controller, "_testRoom");
            Assert.IsNotNull(room);
            Assert.That(CountBots(room), Is.EqualTo(EnemyBotCount + AllyBotCount));

            Dictionary<int, float> previousHullYaw = new Dictionary<int, float>();
            Dictionary<int, int> previousHullDirections = new Dictionary<int, int>();
            Dictionary<int, int> hullDirectionFlips = new Dictionary<int, int>();
            Dictionary<int, float> previousTurretYaw = new Dictionary<int, float>();
            Dictionary<int, int> previousTurretDirections = new Dictionary<int, int>();
            Dictionary<int, int> turretDirectionFlips = new Dictionary<int, int>();
            float nextTelemetryTime = Time.realtimeSinceStartup;
            float nextDetailedTelemetryTime = nextTelemetryTime + 5f;
            float battleEndTime = Time.realtimeSinceStartup + BattleTimeoutSeconds;
            int maximumHullDirectionFlips = 0;
            int maximumTurretDirectionFlips = 0;

            while (Time.realtimeSinceStartup < battleEndTime && HasLiveBotsOnBothTeams(room))
            {
                if (Time.realtimeSinceStartup >= nextTelemetryTime)
                {
                    nextTelemetryTime += 1f;
                    CollectTelemetry(
                        room,
                        previousHullYaw,
                        previousHullDirections,
                        hullDirectionFlips,
                        previousTurretYaw,
                        previousTurretDirections,
                        turretDirectionFlips,
                        ref maximumHullDirectionFlips,
                        ref maximumTurretDirectionFlips);
                    Debug.Log(
                        "[BotBattle10v9] alive enemy=" + CountAliveBots(room, false)
                        + " ally=" + CountAliveBots(room, true)
                        + " maxHullDirectionFlips=" + maximumHullDirectionFlips
                        + " maxTurretDirectionFlips=" + maximumTurretDirectionFlips);

                    if (Time.realtimeSinceStartup >= nextDetailedTelemetryTime)
                    {
                        nextDetailedTelemetryTime += 5f;
                        Debug.Log(BuildDetailedBotTelemetry(room));
                    }
                }

                yield return null;
            }

            Assert.IsFalse(
                HasLiveBotsOnBothTeams(room),
                "10v9 battle did not finish before timeout. alive enemy="
                + CountAliveBots(room, false)
                + ", alive ally="
                + CountAliveBots(room, true)
                + ", maxHullDirectionFlips="
                + maximumHullDirectionFlips
                + ", maxTurretDirectionFlips="
                + maximumTurretDirectionFlips);
        }

        private static IEnumerator SpawnBot(Component controller, bool ally, int index)
        {
            InvokePrivate(controller, "SpawnRandomBotAsync", ally);
            yield return WaitUntil(
                () =>
                {
                    object room = GetPrivateField<object>(controller, "_testRoom");
                    return CountBots(room) >= index;
                },
                SetupTimeoutSeconds,
                "Timed out spawning " + (ally ? "ally" : "enemy") + " bot " + index + ".");

            yield return WaitUntil(
                () => !GetPrivateField<bool>(controller, "_botSpawnInProgress"),
                SetupTimeoutSeconds,
                "Bot spawn flag did not clear for " + (ally ? "ally" : "enemy") + " bot " + index + ".");
        }

        private static void CollectTelemetry(
            object room,
            Dictionary<int, float> previousHullYaw,
            Dictionary<int, int> previousHullDirections,
            Dictionary<int, int> hullDirectionFlips,
            Dictionary<int, float> previousTurretYaw,
            Dictionary<int, int> previousTurretDirections,
            Dictionary<int, int> turretDirectionFlips,
            ref int maximumHullDirectionFlips,
            ref int maximumTurretDirectionFlips)
        {
            IList players = GetPlayers(room);
            for (int playerIndex = 0; playerIndex < players.Count; playerIndex++)
            {
                object player = players[playerIndex];
                Component root = GetPlayerField<Component>(player, "playerRoot");
                if (player == null || !GetPlayerField<bool>(player, "isBot") || root == null || IsDead(root))
                {
                    continue;
                }

                Component objectMover = GetComponentField(root, "objectMover");
                Component turret = GetComponentField(root, "robotHullRotation");
                float hullYaw = objectMover != null ? objectMover.transform.eulerAngles.y : 0f;
                float turretYaw = GetFloatProperty(turret, "CurrentLocalYaw");
                int playerId = playerIndex;
                UpdateDirectionFlip(
                    previousHullYaw,
                    previousHullDirections,
                    hullDirectionFlips,
                    playerId,
                    hullYaw,
                    out int hullFlips);
                UpdateDirectionFlip(
                    previousTurretYaw,
                    previousTurretDirections,
                    turretDirectionFlips,
                    playerId,
                    turretYaw,
                    out int turretFlips);
                maximumHullDirectionFlips = Mathf.Max(maximumHullDirectionFlips, hullFlips);
                maximumTurretDirectionFlips = Mathf.Max(maximumTurretDirectionFlips, turretFlips);
            }
        }

        private static void UpdateDirectionFlip(
            Dictionary<int, float> previousAngles,
            Dictionary<int, int> previousDirections,
            Dictionary<int, int> directionFlips,
            int playerId,
            float currentAngle,
            out int flipCount)
        {
            flipCount = directionFlips.TryGetValue(playerId, out int existingFlips) ? existingFlips : 0;
            if (previousAngles.TryGetValue(playerId, out float previousAngle))
            {
                float delta = Mathf.DeltaAngle(previousAngle, currentAngle);
                if (Mathf.Abs(delta) > 0.5f)
                {
                    int direction = delta > 0f ? 1 : -1;
                    if (previousDirections.TryGetValue(playerId, out int previousDirection)
                        && previousDirection != direction)
                    {
                        flipCount++;
                    }

                    directionFlips[playerId] = flipCount;
                    previousDirections[playerId] = direction;
                }
            }

            previousAngles[playerId] = currentAngle;
        }

        private static string BuildDetailedBotTelemetry(object room)
        {
            IList players = GetPlayers(room);
            StringBuilder telemetry = new StringBuilder("[BotBattle10v9Detail]");
            for (int playerIndex = 0; playerIndex < players.Count; playerIndex++)
            {
                object player = players[playerIndex];
                Component root = GetPlayerField<Component>(player, "playerRoot");
                if (player == null || !GetPlayerField<bool>(player, "isBot") || root == null || IsDead(root))
                {
                    continue;
                }

                Component objectMover = GetComponentField(root, "objectMover");
                Component botBrain = GetComponentField(root, "botBrain");
                Component navigator = GetComponentField(botBrain, "navigator");
                Component health = GetComponentField(root, "health");
                Component weapon = GetComponentField(root, "weaponReloadController");
                Component targetRoot = GetCurrentTargetRoot(botBrain);
                bool hasDesiredDirection = GetDesiredTravelDirection(navigator, out Vector3 desiredDirection);
                telemetry.Append(" ")
                    .Append(GetPlayerField<string>(player, "loginName"))
                    .Append(" pos=")
                    .Append(objectMover != null ? objectMover.transform.position.ToString("F1") : "none")
                    .Append(" target=")
                    .Append(FindPlayerName(players, targetRoot))
                    .Append(" desired=")
                    .Append(hasDesiredDirection ? desiredDirection.ToString("F1") : "none")
                    .Append(" hp=")
                    .Append(GetFloatProperty(health, "Current").ToString("F0"))
                    .Append(" ammo=")
                    .Append(GetIntProperty(weapon, "ServerAmmoLeft"));
            }

            return telemetry.ToString();
        }

        private static Component GetCurrentTargetRoot(Component botBrain)
        {
            if (botBrain == null)
            {
                return null;
            }

            PropertyInfo property = botBrain.GetType().GetProperty(
                "CurrentTargetRoot",
                BindingFlags.Public | BindingFlags.Instance);
            return property != null ? property.GetValue(botBrain) as Component : null;
        }

        private static bool GetDesiredTravelDirection(
            Component navigator,
            out Vector3 desiredDirection)
        {
            desiredDirection = Vector3.zero;
            if (navigator == null)
            {
                return false;
            }

            MethodInfo method = navigator.GetType().GetMethod(
                "TryGetDesiredTravelDirection",
                BindingFlags.Public | BindingFlags.Instance);
            if (method == null)
            {
                return false;
            }

            object[] arguments = { Vector3.zero, 10f };
            bool hasDirection = (bool)method.Invoke(navigator, arguments);
            if (hasDirection && arguments[0] is Vector3 direction)
            {
                desiredDirection = direction;
            }

            return hasDirection;
        }

        private static string FindPlayerName(IList players, Component targetRoot)
        {
            if (targetRoot == null)
            {
                return "none";
            }

            for (int playerIndex = 0; playerIndex < players.Count; playerIndex++)
            {
                object player = players[playerIndex];
                if (GetPlayerField<Component>(player, "playerRoot") == targetRoot)
                {
                    return GetPlayerField<string>(player, "loginName") ?? "unnamed";
                }
            }

            return "external";
        }

        private static bool HasLiveBotsOnBothTeams(object room)
        {
            return CountAliveBots(room, false) > 0 && CountAliveBots(room, true) > 0;
        }

        private static int CountBots(object room)
        {
            IList players = GetPlayers(room);
            int count = 0;
            for (int playerIndex = 0; playerIndex < players.Count; playerIndex++)
            {
                object player = players[playerIndex];
                if (player != null && GetPlayerField<bool>(player, "isBot") && GetPlayerField<Component>(player, "playerRoot") != null)
                {
                    count++;
                }
            }

            return count;
        }

        private static int CountAliveBots(object room, bool ally)
        {
            IList players = GetPlayers(room);
            int count = 0;
            for (int playerIndex = 0; playerIndex < players.Count; playerIndex++)
            {
                object player = players[playerIndex];
                if (player == null || !GetPlayerField<bool>(player, "isBot"))
                {
                    continue;
                }

                Component root = GetPlayerField<Component>(player, "playerRoot");
                if (root == null || IsDead(root))
                {
                    continue;
                }

                string playerName = GetPlayerField<string>(player, "loginName");
                if ((playerName != null && playerName.StartsWith("Ally ")) == ally)
                {
                    count++;
                }
            }

            return count;
        }

        private static bool IsDead(Component root)
        {
            Component health = GetComponentField(root, "health");
            return GetBoolProperty(health, "IsDead");
        }

        private static Component GetComponentField(Component target, string fieldName)
        {
            if (target == null)
            {
                return null;
            }

            FieldInfo field = target.GetType().GetField(fieldName, BindingFlags.Public | BindingFlags.Instance);
            return field != null ? field.GetValue(target) as Component : null;
        }

        private static float GetFloatProperty(object target, string propertyName)
        {
            if (target == null)
            {
                return 0f;
            }

            PropertyInfo property = target.GetType().GetProperty(propertyName, BindingFlags.Public | BindingFlags.Instance);
            return property != null && property.GetValue(target) is float value ? value : 0f;
        }

        private static int GetIntProperty(object target, string propertyName)
        {
            if (target == null)
            {
                return 0;
            }

            PropertyInfo property = target.GetType().GetProperty(propertyName, BindingFlags.Public | BindingFlags.Instance);
            return property != null && property.GetValue(target) is int value ? value : 0;
        }

        private static bool GetBoolProperty(object target, string propertyName)
        {
            if (target == null)
            {
                return false;
            }

            PropertyInfo property = target.GetType().GetProperty(propertyName, BindingFlags.Public | BindingFlags.Instance);
            return property != null && property.GetValue(target) is bool value && value;
        }

        private static IList GetPlayers(object room)
        {
            if (room == null)
            {
                return Array.Empty<object>();
            }

            FieldInfo playersField = room.GetType().GetField("players", BindingFlags.Public | BindingFlags.Instance);
            return playersField != null && playersField.GetValue(room) is IList players
                ? players
                : Array.Empty<object>();
        }

        private static T GetPlayerField<T>(object player, string fieldName)
        {
            if (player == null)
            {
                return default;
            }

            FieldInfo field = player.GetType().GetField(fieldName, BindingFlags.Public | BindingFlags.Instance);
            return field != null && field.GetValue(player) is T value ? value : default;
        }

        private static T GetPrivateField<T>(object target, string fieldName)
        {
            if (target == null)
            {
                return default;
            }

            FieldInfo field = target.GetType().GetField(fieldName, BindingFlags.NonPublic | BindingFlags.Instance);
            return field != null && field.GetValue(target) is T value ? value : default;
        }

        private static int GetPrivateArrayLength(object target, string fieldName)
        {
            object value = GetPrivateField<object>(target, fieldName);
            return value is Array array ? array.Length : 0;
        }

        private static void SetPrivateField(object target, string fieldName, object value)
        {
            FieldInfo field = target.GetType().GetField(fieldName, BindingFlags.NonPublic | BindingFlags.Instance);
            Assert.IsNotNull(field, "Missing private field " + fieldName + ".");
            field.SetValue(target, value);
        }

        private static T InvokePrivate<T>(object target, string methodName, params object[] arguments)
        {
            object result = InvokePrivate(target, methodName, arguments);
            return result is T value ? value : default;
        }

        private static object InvokePrivate(object target, string methodName, params object[] arguments)
        {
            MethodInfo method = target.GetType().GetMethod(
                methodName,
                BindingFlags.NonPublic | BindingFlags.Instance);
            Assert.IsNotNull(method, "Missing private test method " + methodName + ".");
            return method.Invoke(target, arguments);
        }

        private static IEnumerator WaitUntil(Func<bool> condition, float timeoutSeconds, string failureMessage)
        {
            float endTime = Time.realtimeSinceStartup + timeoutSeconds;
            while (Time.realtimeSinceStartup < endTime && !condition())
            {
                yield return null;
            }

            Assert.IsTrue(condition(), failureMessage);
        }
    }
}
