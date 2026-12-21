using System;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using System.Collections;

namespace RAV.Tests.PlayMode
{
    public sealed class BotAiRegressionPlayModeTests
    {
        [Test]
        public void TrackingShotWaitsForStableLaneAndKeepsStationaryAndBloomLimits()
        {
            var type = Type.GetType("RAV.Scripts.AI.WaypointGraph.BotFireDecision, Assembly-CSharp", true);
            var gate = type.GetMethod("CanTakeTrackingShot", BindingFlags.Static | BindingFlags.NonPublic);
            bool Ready(bool moving, float seconds, float range, float current) =>
                (bool)gate.Invoke(null, new object[] {moving, seconds, range, .35f, 6f, current, .95f});
            Assert.IsFalse(Ready(false, 8f, 30f, .5f));
            Assert.IsFalse(Ready(true, .4f, 30f, .5f));
            Assert.IsTrue(Ready(true, 1.3f, 20f, 2.9f));
            Assert.IsFalse(Ready(true, 1.3f, 150f, 2.9f));
            Assert.IsTrue(Ready(true, 2.2f, 150f, 3.175f));
            Assert.IsFalse(Ready(true, 9f, 20f, 4f));
        }

        [Test]
        public void BotFireRequiresFullDispersionEvenWithOldLoosePreset()
        {
            var type = Type.GetType("RAV.Scripts.AI.WaypointGraph.BotFireDecision, Assembly-CSharp", true);
            var ready = type.GetMethod("IsFullyAimed", BindingFlags.Static | BindingFlags.NonPublic);
            var settingsType = Type.GetType("RAV.Scripts.Server.BotCombatSettings, Assembly-CSharp", true);
            var settings = Activator.CreateInstance(settingsType);
            settingsType.GetField("maxFireDispersionMultiplier").SetValue(settings, 8f);
            settingsType.GetField("maxFireDispersionAddDeg").SetValue(settings, 2.5f);
            bool Ready(float current) => (bool)ready.Invoke(null, new object[] {0.35f, 6f, current, settings});
            Assert.IsFalse(Ready(0.4f));
            Assert.IsTrue(Ready(0.35f));
            settingsType.GetField("maxFireDispersionMultiplier").SetValue(settings, 1f);
            settingsType.GetField("maxFireDispersionAddDeg").SetValue(settings, 0.001f);
            Assert.IsFalse(Ready(0.36f));
            Assert.IsTrue(Ready(0.3505f));
        }

        [Test]
        public void VisibleNearbyThreatWinsOverDistantLockButNotThroughCover()
        {
            var scanner = Type.GetType("RAV.Scripts.AI.WaypointGraph.BotTargetScanner, Assembly-CSharp", true);
            var compare = scanner.GetMethod("IsBetter", BindingFlags.NonPublic | BindingFlags.Static);
            var type = compare.GetParameters()[0].ParameterType;
            var settings = Activator.CreateInstance(compare.GetParameters()[2].ParameterType);
            settings.GetType().GetField("requireLineOfSightToAcquire").SetValue(settings, true);
            object Candidate(float range, bool current)
            {
                var item = Activator.CreateInstance(type);
                type.GetField("DistanceSqr").SetValue(item, range * range);
                type.GetField("IsCurrentTarget").SetValue(item, current);
                type.GetField("IsDirectlySpotted").SetValue(item, true);
                type.GetField("HasLineOfFire").SetValue(item, true);
                type.GetField("HasAimSolution").SetValue(item, true);
                return item;
            }
            object close = Candidate(20f, false);
            object far = Candidate(90f, true);
            bool Better(object a, object b) => (bool)compare.Invoke(null, new[] {a, b, settings});
            Assert.IsTrue(Better(close, far));
            Assert.IsFalse(Better(far, close));
            type.GetField("HasLineOfFire").SetValue(close, false);
            Assert.IsFalse(Better(close, far));
            type.GetField("HasLineOfFire").SetValue(close, true);
            type.GetField("IsDirectlySpotted").SetValue(close, false);
            Assert.IsFalse(Better(close, far));
        }

        [Test]
        public void DepartedPilotRemainsVisibleOnlyWhileServerBotRuns()
        {
            var service = Type.GetType("RAV.Scripts.Networking.Lobby.MatchVisibilityService, Assembly-CSharp", true);
            var eligible = service.GetMethod("ParticipatesInVision", BindingFlags.NonPublic | BindingFlags.Static);
            var type = eligible.GetParameters()[0].ParameterType;
            var player = Activator.CreateInstance(type);
            bool Visible() => (bool)eligible.Invoke(null, new[] {player});
            Assert.IsTrue(Visible());
            type.GetField("leftBattle").SetValue(player, true);
            Assert.IsFalse(Visible());
            var go = new GameObject("Disconnected pilot");
            go.SetActive(false);
            try
            {
                var field = type.GetField("playerRoot");
                var root = go.AddComponent(field.FieldType);
                field.SetValue(player, root);
                var bot = field.FieldType.GetField("botBrain");
                var brain = go.AddComponent(bot.FieldType);
                bot.SetValue(root, brain);
                var running = bot.FieldType.GetField("_isRunning", BindingFlags.Instance | BindingFlags.NonPublic);
                running.SetValue(brain, true);
                Assert.IsTrue(Visible());
                running.SetValue(brain, false);
                Assert.IsFalse(Visible());
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void BotScoresExposedArmorAndRejectsObstructedLanes()
        {
            var shooter = new GameObject("Probe shooter");
            var target = new GameObject("Probe target");
            var wall = new GameObject("Probe cover");
            try
            {
                var rootType = Type.GetType("RAV.Scripts.Gameplay.Robots.VehicleRoot, Assembly-CSharp", true);
                var armorType = Type.GetType("RAV.Scripts.Gameplay.Robots.VehicleArmorController, Assembly-CSharp", true);
                var statsType = Type.GetType("RAV.Scripts.Gameplay.Robots.VehicleRuntimeStats, Assembly-CSharp", true);
                var checkerType = Type.GetType("RAV.Scripts.AI.WaypointGraph.BotLineOfFireChecker, Assembly-CSharp", true);
                var settingsType = Type.GetType("RAV.Scripts.Server.BotCombatSettings, Assembly-CSharp", true);
                var self = shooter.AddComponent(rootType);
                var enemy = target.AddComponent(rootType);
                var armor = target.AddComponent(armorType);
                var settings = Activator.CreateInstance(settingsType);
                settingsType.GetField("preferTurretAimPoint").SetValue(settings, false);
                settingsType.GetField("lineOfSightMask").SetValue(settings, (LayerMask)(1 << 0));
                shooter.transform.position = new Vector3(0f, 500f, 0f);
                target.transform.position = shooter.transform.position + Vector3.forward * 12f;
                var hull = target.AddComponent<BoxCollider>();
                hull.size = new Vector3(4f, 2f, 2f);
                var turret = target.AddComponent<BoxCollider>();
                turret.center = Vector3.up * 2f;
                turret.size = new Vector3(2f, 1f, 2f);
                armorType.GetField("hullColliders").SetValue(armor, new Collider[] {hull});
                armorType.GetField("turretColliders").SetValue(armor, new Collider[] {turret});
                rootType.GetField("armorController").SetValue(enemy, armor);
                armorType.GetMethod("SetVehicleRoot").Invoke(armor, new object[] {enemy});
                void SetArmor(int hullMm, int turretMm)
                {
                    var stats = Activator.CreateInstance(statsType);
                    object Surface(int mm)
                    {
                        var type = statsType.GetField("HullArmor").FieldType;
                        object value = Activator.CreateInstance(type);
                        foreach (var side in new[] {"Front", "Side", "Rear"})
                            type.GetField(side).SetValue(value, mm);
                        return value;
                    }
                    statsType.GetField("HullArmor").SetValue(stats, Surface(hullMm));
                    statsType.GetField("TurretArmor").SetValue(stats, Surface(turretMm));
                    armorType.GetMethod("ApplyVehicleStats").Invoke(armor, new object[] {stats});
                }
                var checker = Activator.CreateInstance(checkerType, true);
                var pick = checkerType.GetMethod("TryGetBestAimPoint");
                object[] args = {self, target.transform.position, enemy, settings, Vector3.zero};
                Physics.SyncTransforms();
                SetArmor(90, 90);
                Assert.AreEqual(true, pick.Invoke(checker, args));
                Assert.Less(((Vector3)args[4]).y, 501f, "Prefer comparable hull armor");
                SetArmor(160, 30);
                Assert.AreEqual(true, pick.Invoke(checker, args));
                Assert.Greater(((Vector3)args[4]).y, 501f, "Use materially weaker exposed turret armor");
                wall.transform.position = shooter.transform.position + Vector3.forward * 6f;
                wall.AddComponent<BoxCollider>().size = new Vector3(5f, 6f, 1f);
                Physics.SyncTransforms();
                Assert.AreEqual(false, pick.Invoke(checker, args), "Cover blocks all current points");
                var lane = checkerType.GetMethod("TryEvaluateLane", BindingFlags.NonPublic | BindingFlags.Instance);
                Assert.AreEqual(true, lane.Invoke(checker, new object[] {
                    shooter.transform.position + Vector3.right * 10f, self, target.transform.position, enemy, settings, false}));
                VerifyConnectedFiringPoint(shooter, self, enemy, settings, checker);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(wall);
                UnityEngine.Object.DestroyImmediate(target);
                UnityEngine.Object.DestroyImmediate(shooter);
            }
        }

        private static void VerifyConnectedFiringPoint(GameObject shooter, Component self, Component enemy,
            object settings, object checker)
        {
            const BindingFlags fields = BindingFlags.Instance | BindingFlags.NonPublic;
            const string ai = "RAV.Scripts.AI.WaypointGraph.";
            var graphType = Type.GetType(ai + "WaypointGraphRuntime, Assembly-CSharp", true);
            var sourceType = graphType.GetField("source", fields).FieldType;
            var data = new GameObject("Test graph data");
            data.SetActive(false);
            data.transform.SetParent(shooter.transform);
            var source = data.AddComponent(sourceType);
            var nodes = (IList)sourceType.GetField("waypointPoints", fields).GetValue(source);
            var edges = (IList)sourceType.GetField("connections", fields).GetValue(source);
            var edge = sourceType.GetNestedType("WaypointConnection");
            Vector3 start = self.transform.position;
            nodes.Add(start);
            nodes.Add(start + Vector3.forward * 4f); // Connected but still behind the wall.
            nodes.Add(start - Vector3.right * 8f); // Clear but disconnected.
            nodes.Add(start + Vector3.right * 10f);
            edges.Add(Activator.CreateInstance(edge, 0, 1, 4f));
            edges.Add(Activator.CreateInstance(edge, 0, 3, 10f));
            var graph = shooter.AddComponent(graphType);
            graphType.GetField("source", fields).SetValue(graph, source);
            graphType.GetMethod("Build").Invoke(graph, null);
            var connected = graphType.GetMethod("AreConnected", fields);
            Assert.AreEqual(false, connected.Invoke(graph, new object[]{0, 2}));
            Assert.AreEqual(true, connected.Invoke(graph, new object[]{1, 3}));
            var nearest = graphType.GetMethod("FindNearestReachableNode", fields);
            Assert.AreNotEqual(2, nearest.Invoke(graph, new object[]{nodes[2], 0}));
            var contextType = Type.GetType(ai + "BotCombatTacticContext, Assembly-CSharp", true);
            var context = Activator.CreateInstance(contextType);
            contextType.GetField("SelfRoot").SetValue(context, self);
            contextType.GetField("SelfPosition").SetValue(context, start);
            contextType.GetField("SelfForward").SetValue(context, Vector3.forward);
            contextType.GetField("TargetRoot").SetValue(context, enemy);
            contextType.GetField("TargetPosition").SetValue(context, enemy.transform.position);
            contextType.GetField("TargetIsDirectlySpotted").SetValue(context, true);
            contextType.GetField("Settings").SetValue(context, settings);
            var selector = Type.GetType(ai + "BotCombatTacticSelector, Assembly-CSharp", true);
            var decision = selector.GetMethod("Tick").Invoke(Activator.CreateInstance(selector, true),
                new object[]{context, enemy.transform.position, checker});
            Assert.AreEqual(nodes[3], decision.GetType().GetField("NavigationPosition").GetValue(decision));
            Assert.AreEqual(false, decision.GetType().GetField("AllowFire").GetValue(decision));
        }



        [Test]
        public void BotHoldsTurnSideAcrossRearSeamAndReleasesBeforeCountersteering()
        {
            var type = Type.GetType("RAV.Scripts.AI.WaypointGraph.BotNavigator, Assembly-CSharp", true);
            var settingsType = Type.GetType("RAV.Scripts.Server.BotWanderSettings, Assembly-CSharp", true);
            object settings = Activator.CreateInstance(settingsType);
            var bot = new GameObject("SteeringRegression");
            try
            {
                var navigator = bot.AddComponent(type);
                var steer = type.GetMethod("StabilizeTurn", BindingFlags.NonPublic | BindingFlags.Instance);
                float Turn(float angle, float yaw, float time) =>
                    (float)steer.Invoke(navigator, new object[] { angle, yaw, settings, time });
                Assert.Positive(Turn(179f, 0f, 1f));
                Assert.Positive(Turn(-179f, 0f, 1.25f), "A rear waypoint jittered across the angle seam");
                Assert.Zero(Turn(-8f, 0f, 1.5f), "Do not alternate keys on consecutive navigation updates");
                Assert.Negative(Turn(-8f, 0f, 1.75f), "A sustained course correction must be allowed");
                Assert.Zero(Turn(-9f, -90f, 2f), "Brake a moving turn before overshooting");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(bot);
            }
        }

        [Test]
        public void BotAvoidancePreservesRouteAndTravelAimIgnoresMicroCorrections()
        {
            const BindingFlags flags = BindingFlags.Static | BindingFlags.NonPublic;
            var navigator = Type.GetType("RAV.Scripts.AI.WaypointGraph.BotNavigator, Assembly-CSharp", true);
            var avoid = navigator.GetMethod("SteerAroundObstacles", flags);
            var route = Vector3.forward;
            var heading = (Vector3)avoid.Invoke(null, new object[] { route, Vector3.back * 2f + Vector3.right });
            Assert.That(Vector3.Angle(route, heading), Is.InRange(1f, 45f));
            var idle = Type.GetType("RAV.Scripts.AI.WaypointGraph.BotIdleAimController, Assembly-CSharp", true);
            var smooth = idle.GetMethod("SmoothTravelAim", flags);
            Vector3 Aim(Vector3 requested, float elapsed) =>
                (Vector3)smooth.Invoke(null, new object[] { route, requested, elapsed });
            Assert.AreEqual(route, Aim(Quaternion.Euler(0f, 2f, 0f) * route, 0.12f));
            Assert.That(Vector3.Angle(route, Aim(Vector3.right, 0.12f)), Is.InRange(1f, 15f));
            Assert.AreEqual(Vector3.left, Aim(Vector3.left, 2f));
        }


        [UnityTest]
        public IEnumerator MovingTargetLeadUsesInterceptTime()
        {
            Type predictionType = Type.GetType("RAV.Scripts.AI.WaypointGraph.BotLeadPrediction, Assembly-CSharp");
            Assert.IsNotNull(predictionType);

            MethodInfo solve = predictionType.GetMethod("Solve", BindingFlags.Public | BindingFlags.Static);
            Assert.IsNotNull(solve);

            object result = solve.Invoke(null, new object[]
            {
                new Vector3(20f, 0f, 0f),
                Vector3.zero,
                new Vector3(10f, 0f, 0f),
                20f,
                3f,
                4,
                1f,
                0f
            });

            Vector3 predicted = (Vector3)result;
            Assert.That(predicted.x, Is.EqualTo(38.75f).Within(0.02f));
            Assert.That(predicted.y, Is.EqualTo(0f).Within(0.001f));
            Assert.That(predicted.z, Is.EqualTo(0f).Within(0.001f));
            yield return null;
        }

        [UnityTest]
        public IEnumerator LineOfFireSelectsAnExposedTargetSide()
        {
            GameObject shooterObject = new GameObject("BotFireRegressionShooter");
            GameObject targetObject = new GameObject("BotFireRegressionTarget");
            GameObject wallObject = GameObject.CreatePrimitive(PrimitiveType.Cube);
            try
            {
                Type vehicleRootType = Type.GetType("RAV.Scripts.Gameplay.Robots.VehicleRoot, Assembly-CSharp");
                Assert.IsNotNull(vehicleRootType);
                Component shooterRoot = shooterObject.AddComponent(vehicleRootType);
                Component targetRoot = targetObject.AddComponent(vehicleRootType);
                shooterObject.transform.position = new Vector3(0f, 1f, 0f);
                targetObject.transform.SetPositionAndRotation(new Vector3(10f, 1f, 0f), Quaternion.Euler(0f, 90f, 0f));
                wallObject.transform.SetPositionAndRotation(new Vector3(5f, 1f, 0f), Quaternion.identity);
                wallObject.transform.localScale = new Vector3(0.4f, 3f, 0.4f);
                Physics.SyncTransforms();

                Type checkerType = Type.GetType("RAV.Scripts.AI.WaypointGraph.BotLineOfFireChecker, Assembly-CSharp");
                Type settingsType = Type.GetType("RAV.Scripts.Server.BotCombatSettings, Assembly-CSharp");
                Assert.IsNotNull(checkerType);
                Assert.IsNotNull(settingsType);

                object checker = Activator.CreateInstance(checkerType, true);
                object settings = Activator.CreateInstance(settingsType);
                MethodInfo method = checkerType.GetMethod("TryGetBestAimPoint", BindingFlags.Public | BindingFlags.Instance);
                Assert.IsNotNull(method);
                object[] arguments =
                {
                    shooterRoot,
                    new Vector3(10f, 1f, 0f),
                    targetRoot,
                    settings,
                    Vector3.zero
                };

                bool hasLineOfFire = (bool)method.Invoke(checker, arguments);
                Assert.IsTrue(hasLineOfFire);
                Vector3 selectedAimPoint = (Vector3)arguments[4];
                Assert.That(Mathf.Abs(selectedAimPoint.z), Is.GreaterThan(0.5f));
            }
            finally
            {
                UnityEngine.Object.Destroy(shooterObject);
                UnityEngine.Object.Destroy(targetObject);
                UnityEngine.Object.Destroy(wallObject);
            }

            yield return null;
        }

        [UnityTest]
        public IEnumerator MatchVisibilitySelectsAVisibleTargetProbeAroundCover()
        {
            GameObject wallObject = GameObject.CreatePrimitive(PrimitiveType.Cube);
            try
            {
                wallObject.name = "BotVisibilityRegressionWall";
                wallObject.layer = 8;
                wallObject.transform.SetPositionAndRotation(new Vector3(0f, 1.4f, 2.5f), Quaternion.identity);
                wallObject.transform.localScale = new Vector3(0.4f, 3f, 0.4f);

                Type serviceType = Type.GetType("RAV.Scripts.Networking.Lobby.MatchVisibilityService, Assembly-CSharp");
                Type settingsType = Type.GetType("RAV.Scripts.Server.MatchVisibilityGlobalSettings, Assembly-CSharp");
                Assert.IsNotNull(serviceType);
                Assert.IsNotNull(settingsType);

                object service = Activator.CreateInstance(serviceType);
                object settings = Activator.CreateInstance(settingsType);
                settingsType.GetField("lineOfSightMask", BindingFlags.Public | BindingFlags.Instance)
                    .SetValue(settings, (LayerMask)(1 << 8));
                settingsType.GetField("targetProbeHeight", BindingFlags.Public | BindingFlags.Instance)
                    .SetValue(settings, 1.4f);
                settingsType.GetField("targetProbeRadius", BindingFlags.Public | BindingFlags.Instance)
                    .SetValue(settings, 0.75f);
                settingsType.GetField("lineOfSightRecheckSeconds", BindingFlags.Public | BindingFlags.Instance)
                    .SetValue(settings, 0.5f);

                settingsType.GetField("requireLineOfSight").SetValue(settings, true);
                settingsType.GetField("spotterEyeHeight").SetValue(settings, 2f);
                settingsType.GetField("guaranteedDetectionRange").SetValue(settings, 0f);
                var type = serviceType.GetNestedType("VisibilityParticipant", BindingFlags.NonPublic);
                object a = Activator.CreateInstance(type), b = Activator.CreateInstance(type);
                type.GetField("ObjectId").SetValue(a, 1);
                type.GetField("ObjectId").SetValue(b, 2);
                type.GetField("Position").SetValue(b, new Vector3(0, 0, 5));
                type.GetField("ViewRange").SetValue(a, 10f);
                type.GetField("ViewRange").SetValue(b, 1f);
                var method = serviceType.GetMethod("CheckContact", BindingFlags.NonPublic | BindingFlags.Instance);
                Physics.SyncTransforms();
                object[] arguments = { a, b, settings, 1f, 16 };
                Assert.AreEqual(true, method.Invoke(service, arguments));
                Assert.AreEqual(14, arguments[4]);
                Assert.AreEqual(true, method.Invoke(service, new object[]{b, a, settings, 1f, 0}));
                type.GetField("ViewRange").SetValue(a, 1f);
                Assert.AreEqual(false, method.Invoke(service, new object[]{a, b, settings, 2f, 16}));
                type.GetField("ViewRange").SetValue(b, 10f);
                Assert.AreEqual(true, method.Invoke(service, new object[]{a, b, settings, 3f, 16}));
            }
            finally
            {
                UnityEngine.Object.Destroy(wallObject);
            }

            yield return null;
        }

        [Test]
        public void ProximityIgnoresCoverAndRayBudgetAndResetsLossOnlyOnReentry()
        {
            const BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Instance;
            var serviceType = Type.GetType("RAV.Scripts.Networking.Lobby.MatchVisibilityService, Assembly-CSharp", true);
            var service = Activator.CreateInstance(serviceType);
            var check = serviceType.GetMethod("CheckContact", flags);
            var participant = serviceType.GetNestedType("VisibilityParticipant", flags);
            var settingsType = check.GetParameters()[2].ParameterType;
            var settings = Activator.CreateInstance(settingsType);
            settingsType.GetField("lineOfSightMask").SetValue(settings, (LayerMask)(1 << 8));
            Assert.AreEqual(50f, settingsType.GetField("guaranteedDetectionRange").GetValue(settings));
            var list = (IList)serviceType.GetField("_participants", flags).GetValue(service);
            var team = participant.GetField("Team");
            object Make(int id, string side)
            {
                var value = Activator.CreateInstance(participant);
                participant.GetField("ObjectId").SetValue(value, id);
                team.SetValue(value, Enum.Parse(team.FieldType, side));
                participant.GetField("ViewRange").SetValue(value, 360f);
                participant.GetField("Position").SetValue(value, Vector3.up * 500f);
                list.Add(value);
                return value;
            }
            var a = Make(1, "TeamA");
            var b = Make(2, "TeamB");
            void Move(float distance)
            {
                participant.GetField("Position").SetValue(b, new Vector3(0f, 500f, distance));
                list[1] = b;
            }
            var left = serviceType.GetField("_teamA", flags).GetValue(service);
            var right = serviceType.GetField("_teamB", flags).GetValue(service);
            var has = left.GetType().GetMethod("HasSpotter");
            var pass = serviceType.GetMethod("UpdateTeamSpottingPass", flags);
            var holds = serviceType.GetMethod("UpdateHeldContacts", flags);
            void Tick(float now, float distance, int budget, bool expected)
            {
                Move(distance);
                pass.Invoke(service, new object[]{now, settings, 3f, true, budget, 0});
                pass.Invoke(service, new object[]{now, settings, 3f, false, budget, 0});
                holds.Invoke(service, new object[]{now, 3f});
                Assert.AreEqual(expected, has.Invoke(left, new object[]{2, 1}), $"forward at {now}");
                Assert.AreEqual(expected, has.Invoke(right, new object[]{1, 2}), $"reverse at {now}");
            }
            var wall = new GameObject("Opaque cover");
            try
            {
                wall.layer = 8;
                wall.transform.position = new Vector3(0f, 500f, 20f);
                wall.AddComponent<BoxCollider>().size = new Vector3(20f, 30f, 1f);
                Physics.SyncTransforms();
                Tick(0f, 50.01f, 6, false);
                Tick(.1f, 50f, 0, true);
                Tick(.2f, 51f, 6, true);
                Tick(5f, 49f, 0, true);
                Tick(5.5f, 51f, 6, true);
                Tick(10.49f, 51f, 6, true);
                Tick(10.5f, 51f, 6, false);
                participant.GetField("ViewRange").SetValue(a, 1f);
                participant.GetField("ViewRange").SetValue(b, 1f);
                Move(50f);
                Assert.AreEqual(true, check.Invoke(service, new object[]{b, a, settings, 11f, 0}));
                Move(50.01f);
                Assert.AreEqual(false, check.Invoke(service, new object[]{a, b, settings, 11f, 0}));
                wall.SetActive(false);
                Physics.SyncTransforms();
                participant.GetField("ViewRange").SetValue(a, 360f);
                Move(360f);
                Assert.AreEqual(true, check.Invoke(service, new object[]{b, a, settings, 12f, 1}));
                Move(360.01f);
                Assert.AreEqual(false, check.Invoke(service, new object[]{a, b, settings, 12f, 0}));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(wall);
            }
        }

        [Test]
        public void VisibilityScalesBothTeamsBeforeCappingRange()
        {
            var type = Type.GetType("RAV.Scripts.Networking.Lobby.MatchVisibilityService, Assembly-CSharp", true);
            var resolve = type.GetMethod("ResolveViewRange", BindingFlags.NonPublic | BindingFlags.Static);
            var settingsType = resolve.GetParameters()[1].ParameterType;
            var source = Activator.CreateInstance(settingsType);
            var settings = Activator.CreateInstance(settingsType);
            settingsType.GetField("fallbackViewRange").SetValue(source, 100f);
            settingsType.GetField("viewRangeScale").SetValue(settings, 1f);
            settingsType.GetMethod("CopyFrom").Invoke(settings, new[] {source});
            Assert.AreEqual(360f, resolve.Invoke(null, new object[]{null, settings}));
            settingsType.GetField("fallbackViewRange").SetValue(settings, 200f);
            Assert.AreEqual(445f, resolve.Invoke(null, new object[]{null, settings}));
            settingsType.GetField("maxViewRange").SetValue(settings, 120f);
            Assert.AreEqual(120f, resolve.Invoke(null, new object[]{null, settings}));
        }

        [Test]
        public void MatchVisibilityReacquiresFromAnotherAllyInSameSnapshot()
        {
            const BindingFlags instance = BindingFlags.Instance | BindingFlags.NonPublic;
            var serviceType = Type.GetType("RAV.Scripts.Networking.Lobby.MatchVisibilityService, Assembly-CSharp", true);
            var service = Activator.CreateInstance(serviceType);
            var settingsType = Type.GetType("RAV.Scripts.Server.MatchVisibilityGlobalSettings, Assembly-CSharp", true);
            var settings = Activator.CreateInstance(settingsType);
            settingsType.GetField("requireLineOfSight").SetValue(settings, true);
            settingsType.GetField("lineOfSightMask").SetValue(settings, (LayerMask)(1 << 8));
            // This case exercises normal ray visibility and cover, outside proximity.
            var proximity = settingsType.GetField("guaranteedDetectionRange");
            proximity.SetValue(settings, 0f);
            var retention = settingsType.GetField("contactRetentionSeconds");
            Assert.AreEqual(5f, retention.GetValue(settings));
            retention.SetValue(settings, 0f);
            var participants = (IList)serviceType.GetField("_participants", instance).GetValue(service);
            var participantType = serviceType.GetNestedType("VisibilityParticipant", BindingFlags.NonPublic);
            void Add(int id, string team, Vector3 position)
            {
                var participant = Activator.CreateInstance(participantType);
                var teamField = participantType.GetField("Team");
                teamField.SetValue(participant, Enum.Parse(teamField.FieldType, team));
                participantType.GetField("Position").SetValue(participant, position);
                participantType.GetField("ObjectId").SetValue(participant, id);
                participantType.GetField("ViewRange").SetValue(participant, 100f);
                participants.Add(participant);
            }
            Vector3 target = new Vector3(0, 500, 10);
            Add(1, "TeamA", new Vector3(0, 500, 0));
            Add(2, "TeamA", new Vector3(10, 500, 10));
            Add(3, "TeamB", target);
            var teamA = serviceType.GetField("_teamA", instance).GetValue(service);
            var teamType = teamA.GetType();
            teamType.GetMethod("SetSpotterVisibility").Invoke(teamA, new object[] {3, 1, true, target, 0f, 0f, 3f});
            var wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            try
            {
                wall.layer = 8;
                wall.transform.position = new Vector3(0, 500, 5);
                wall.transform.localScale = new Vector3(6, 12, 1);
                Physics.SyncTransforms();
                var pass = serviceType.GetMethod("UpdateTeamSpottingPass", instance);
                object[] maintenance = {1f, settings, 3f, true, 3, 0};
                pass.Invoke(service, maintenance);
                Assert.AreEqual(0, maintenance[4]);
                var direct = teamType.GetMethod("IsDirectlySpotted");
                Assert.IsTrue((bool)direct.Invoke(teamA, new object[]{3}), "Partial wall check must preserve contact");
                pass.Invoke(service, new object[]{1.5f, settings, 3f, true, 3, maintenance[5]});
                Assert.IsFalse((bool)direct.Invoke(teamA, new object[]{3}));
                pass.Invoke(service, new object[]{1.5f, settings, 3f, false, 6, maintenance[5]});
                Assert.IsTrue((bool)direct.Invoke(teamA, new object[]{3}));
                var teamB = serviceType.GetField("_teamB", instance).GetValue(service);
                Assert.IsTrue((bool)direct.Invoke(teamB, new object[]{2}));
                Assert.IsFalse((bool)direct.Invoke(teamB, new object[]{1}));

                // Under a tight ray budget a far pair must not delay a nearby opponent.
                object distant = Activator.CreateInstance(participantType);
                participantType.GetField("ObjectId").SetValue(distant, 4);
                participantType.GetField("Team").SetValue(distant, participantType.GetField("Team").GetValue(participants[0]));
                participantType.GetField("Position").SetValue(distant, target + Vector3.right * 80f);
                participantType.GetField("ViewRange").SetValue(distant, 100f);
                participants.Insert(0, distant);
                proximity.SetValue(settings, 50f);
                pass.Invoke(service, new object[]{2.5f, settings, 3f, false, 0, 0});
                proximity.SetValue(settings, 0f);
                Assert.IsTrue((bool)direct.Invoke(teamB, new object[]{1}));
                Assert.IsFalse((bool)direct.Invoke(teamB, new object[]{4}));
                participants.RemoveAt(0);

                // Restore the production delay. A second ally keeps its own contact throughout.
                retention.SetValue(settings, 5f);
                var update = serviceType.GetMethod("UpdateHeldContacts", instance);
                var has = teamType.GetMethod("HasSpotter");
                void Check(float time, bool expected, bool scan = true)
                {
                    Physics.SyncTransforms();
                    if (scan)
                    {
                        pass.Invoke(service, new object[]{time, settings, 3f, true, 16, 0});
                        pass.Invoke(service, new object[]{time, settings, 3f, false, 16, 0});
                    }
                    update.Invoke(service, new object[]{time, 3f});
                    Assert.AreEqual(expected, has.Invoke(teamA, new object[]{3, 1}), $"A to B at {time}");
                    Assert.AreEqual(expected, has.Invoke(teamB, new object[]{1, 3}), $"B to A at {time}");
                    Assert.AreEqual(true, has.Invoke(teamB, new object[]{2, 3}));
                }
                wall.SetActive(false);
                Check(3f, true);
                wall.SetActive(true);
                Check(4f, true);
                Check(8.99f, true);
                Check(9f, false, false);
                Check(10f, false);
                wall.SetActive(false);
                Check(11f, true);
                wall.SetActive(true);
                Check(12f, true);
                wall.SetActive(false);
                Check(15f, true);
                wall.SetActive(true);
                Check(16f, true);
                Check(17f, true);
                Check(20.99f, true);
                Check(21f, false);
                wall.SetActive(false);
                Check(22f, true);
                wall.SetActive(true);
                Check(23f, true);
                serviceType.GetMethod("Stop").Invoke(service, null);
                Assert.AreEqual(0, ((IDictionary)serviceType.GetField("_heldUntil", instance).GetValue(service)).Count);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(wall);
            }
        }

        [UnityTest]
        public IEnumerator MatchVisibilityKeepsDirectSpottingUntilAllSourcesAreLost()
        {
            Type serviceType = Type.GetType(
                "RAV.Scripts.Networking.Lobby.MatchVisibilityService, Assembly-CSharp");
            Type teamStateType = serviceType?.GetNestedType(
                "TeamVisibilityState",
                BindingFlags.NonPublic);
            Type teamType = Type.GetType("RAV.Scripts.Networking.Lobby.MatchTeam, Assembly-CSharp");
            Assert.IsNotNull(serviceType);
            Assert.IsNotNull(teamStateType);
            Assert.IsNotNull(teamType);

            object teamA = Enum.Parse(teamType, "TeamA");
            object teamState = Activator.CreateInstance(
                teamStateType,
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic,
                null,
                new[] { teamA },
                null);
            MethodInfo setSpotterVisibility = teamStateType.GetMethod("SetSpotterVisibility");
            MethodInfo isDirectlySpotted = teamStateType.GetMethod("IsDirectlySpotted");
            MethodInfo tryGetEnemyVisibility = teamStateType.GetMethod("TryGetEnemyVisibility");
            MethodInfo removeExpired = teamStateType.GetMethod("RemoveExpired");
            Assert.IsNotNull(setSpotterVisibility);
            Assert.IsNotNull(isDirectlySpotted);
            Assert.IsNotNull(tryGetEnemyVisibility);
            Assert.IsNotNull(removeExpired);

            Vector3 lastKnownPosition = new Vector3(12f, 0f, 4f);
            object[] firstSpotterVisibleArguments =
            {
                42,
                101,
                true,
                lastKnownPosition,
                90f,
                1f,
                3f
            };
            setSpotterVisibility.Invoke(teamState, firstSpotterVisibleArguments);

            Assert.IsTrue((bool)isDirectlySpotted.Invoke(teamState, new object[] { 42 }));

            object[] secondSpotterVisibleArguments =
            {
                42,
                202,
                true,
                lastKnownPosition,
                90f,
                1f,
                3f
            };
            setSpotterVisibility.Invoke(teamState, secondSpotterVisibleArguments);

            object[] firstSpotterLostArguments =
            {
                42,
                101,
                false,
                lastKnownPosition,
                90f,
                2f,
                3f
            };
            setSpotterVisibility.Invoke(teamState, firstSpotterLostArguments);
            Assert.IsTrue((bool)isDirectlySpotted.Invoke(teamState, new object[] { 42 }));

            object[] secondSpotterLostArguments =
            {
                42,
                202,
                false,
                lastKnownPosition,
                90f,
                2f,
                3f
            };
            setSpotterVisibility.Invoke(teamState, secondSpotterLostArguments);
            Assert.IsFalse((bool)isDirectlySpotted.Invoke(teamState, new object[] { 42 }));

            object[] memoryVisibilityArguments =
            {
                42,
                3f,
                Vector3.zero,
                0f,
                null,
                null
            };
            Assert.IsTrue((bool)tryGetEnemyVisibility.Invoke(teamState, memoryVisibilityArguments));

            removeExpired.Invoke(teamState, new object[] { 6f });
            Assert.IsFalse((bool)tryGetEnemyVisibility.Invoke(teamState, memoryVisibilityArguments));
            yield return null;
        }

        [UnityTest]
        public IEnumerator BotGunPitchUsesSmoothFrameRateIndependentConvergence()
        {
            Type aimType = Type.GetType("RAV.Scripts.Gameplay.Robots.WeaponAimController, Assembly-CSharp");
            Assert.IsNotNull(aimType);

            MethodInfo smoothAngle = aimType.GetMethod(
                "SmoothAngle",
                BindingFlags.NonPublic | BindingFlags.Static);
            Assert.IsNotNull(smoothAngle);

            float frameAt60Fps = (float)smoothAngle.Invoke(null, new object[] { 0f, 90f, 10f, 1f / 60f });
            float frameAt30Fps = (float)smoothAngle.Invoke(null, new object[] { 0f, 90f, 10f, 1f / 30f });
            float twoFramesAt60Fps = (float)smoothAngle.Invoke(
                null,
                new object[] { frameAt60Fps, 90f, 10f, 1f / 60f });

            Assert.That(frameAt60Fps, Is.GreaterThan(0f));
            Assert.That(frameAt60Fps, Is.LessThan(90f));
            Assert.That(twoFramesAt60Fps, Is.EqualTo(frameAt30Fps).Within(0.001f));
            yield return null;
        }

        [UnityTest]
        public IEnumerator BotSteeringSuppressesMicroOscillationAndSmoothsDirectionChanges()
        {
            Type navigatorType = Type.GetType("RAV.Scripts.AI.WaypointGraph.BotNavigator, Assembly-CSharp");
            Assert.IsNotNull(navigatorType);

            MethodInfo resolveTurn = navigatorType.GetMethod(
                "ResolveSteeringTurn",
                BindingFlags.NonPublic | BindingFlags.Static);
            MethodInfo smoothTurn = navigatorType.GetMethod(
                "SmoothSteeringTurn",
                BindingFlags.NonPublic | BindingFlags.Static);
            Assert.IsNotNull(resolveTurn);
            Assert.IsNotNull(smoothTurn);

            float deadZoneTurn = (float)resolveTurn.Invoke(null, new object[] { 2f, 90f, 4f });
            float positiveTurn = (float)resolveTurn.Invoke(null, new object[] { 30f, 90f, 4f });
            float negativeTurn = (float)resolveTurn.Invoke(null, new object[] { -30f, 90f, 4f });
            Assert.That(deadZoneTurn, Is.EqualTo(0f).Within(0.001f));
            Assert.That(positiveTurn, Is.GreaterThan(0f));
            Assert.That(negativeTurn, Is.LessThan(0f));

            float firstTurn = (float)smoothTurn.Invoke(null, new object[] { 0f, 1f, 7f, 0.25f });
            float oppositeTurn = (float)smoothTurn.Invoke(null, new object[] { firstTurn, -1f, 7f, 0.25f });
            Assert.That(firstTurn, Is.GreaterThan(0f));
            Assert.That(firstTurn, Is.LessThan(1f));
            Assert.That(oppositeTurn, Is.GreaterThan(-1f));
            yield return null;
        }

        [UnityTest]
        public IEnumerator BotTurretMovesInsideFormerMicroYawDeadZone()
        {
            Type turretType = Type.GetType(
                "RAV.Scripts.Gameplay.Robots.VehicleTurretRotationController, Assembly-CSharp");
            Assert.IsNotNull(turretType);

            MethodInfo hasTargetYawError = turretType.GetMethod(
                "HasTargetYawError",
                BindingFlags.NonPublic | BindingFlags.Static);
            Assert.IsNotNull(hasTargetYawError);

            bool movesForSmallError = (bool)hasTargetYawError.Invoke(null, new object[] { 0f, 0.2f });
            bool movesForWrappedSmallError = (bool)hasTargetYawError.Invoke(null, new object[] { 179.9f, -179.9f });
            bool staysAtExactTarget = (bool)hasTargetYawError.Invoke(null, new object[] { 0f, 0f });
            Assert.IsTrue(movesForSmallError);
            Assert.IsTrue(movesForWrappedSmallError);
            Assert.IsFalse(staysAtExactTarget);
            yield return null;
        }

        [Test]
        public void BotsHoldClearLanesOnReloadAndOpenSpaceWhenCrowded()
        {
            var selector = Type.GetType("RAV.Scripts.AI.WaypointGraph.BotCombatTacticSelector, Assembly-CSharp", true);
            var apply = selector.GetMethod("ApplySpacing", BindingFlags.NonPublic | BindingFlags.Static);
            var context = Activator.CreateInstance(apply.GetParameters()[0].ParameterType);
            var decision = Activator.CreateInstance(apply.GetParameters()[1].ParameterType);
            var settings = Activator.CreateInstance(context.GetType().GetField("Settings").FieldType);
            void Set(string name, object value) => context.GetType().GetField(name).SetValue(context, value);
            object Evaluate() => apply.Invoke(null, new[] {context, decision});
            bool Holds() => (bool)decision.GetType().GetField("HoldPosition").GetValue(Evaluate());
            Vector3 Goal() => (Vector3)decision.GetType().GetField("NavigationPosition").GetValue(Evaluate());
            Set("Settings", settings);
            Set("TargetIsDirectlySpotted", true);
            Set("HasAimSolution", true);
            Set("HasLineOfFire", true);
            Set("Distance", 42f);
            Set("SelfPosition", Vector3.forward * 42f);
            Assert.IsTrue(Holds());
            Set("FriendlyBlocksFireLane", true);
            Assert.IsFalse(Holds());
            Assert.GreaterOrEqual(Goal().magnitude, 20f);
            Set("FriendlyBlocksFireLane", false);
            Set("Distance", 6f);
            Set("SelfPosition", Vector3.forward * 6f);
            Assert.IsFalse(Holds());
            Assert.Greater(Goal().z, 20f);
            Set("CanFire", true);
            Assert.IsTrue(Holds());
            Assert.IsTrue((bool)decision.GetType().GetField("AllowFire").GetValue(Evaluate()));
            Set("HasLineOfFire", false);
            Assert.IsFalse(Holds());
        }

        [Test]
        public void CloseShotRequiresStableAimAndSmallImpactRadius()
        {
            var type = Type.GetType("RAV.Scripts.AI.WaypointGraph.BotFireDecision, Assembly-CSharp", true);
            var gate = type.GetMethod("CanTakeCloseShot", BindingFlags.NonPublic | BindingFlags.Static);
            bool Ready(float time, float range, float spread) =>
                (bool)gate.Invoke(null, new object[] {time, range, .35f, 6f, spread});
            Assert.IsFalse(Ready(.4f, 10f, 1f));
            Assert.IsTrue(Ready(.7f, 10f, 1f));
            Assert.IsFalse(Ready(.7f, 10f, 2f));
            Assert.IsFalse(Ready(.7f, 25f, 1f));
            Assert.IsFalse(Ready(3f, 30f, .5f));
        }

        [UnityTest]
        public IEnumerator BotCombatRequiresStoppedSettleBeforeFiring()
        {
            Type engagementType = Type.GetType(
                "RAV.Scripts.AI.WaypointGraph.BotCombatEngagementController, Assembly-CSharp");
            Type decisionType = Type.GetType(
                "RAV.Scripts.AI.WaypointGraph.BotCombatEngagementDecision, Assembly-CSharp");
            Type vehicleRootType = Type.GetType(
                "RAV.Scripts.Gameplay.Robots.VehicleRoot, Assembly-CSharp");
            Type movementType = Type.GetType(
                "RAV.Scripts.Gameplay.Robots.VehicleMovementController, Assembly-CSharp");
            Assert.IsNotNull(engagementType);
            Assert.IsNotNull(decisionType);
            Assert.IsNotNull(vehicleRootType);
            Assert.IsNotNull(movementType);

            GameObject selfObject = new GameObject("BotCombatEngagementSelf");
            GameObject targetObject = new GameObject("BotCombatEngagementTarget");
            Component selfRoot = selfObject.AddComponent(vehicleRootType);
            Component targetRoot = targetObject.AddComponent(vehicleRootType);
            Component movement = selfObject.AddComponent(movementType);
            vehicleRootType.GetField("objectMover").SetValue(selfRoot, movement);

            object engagement = Activator.CreateInstance(engagementType, true);
            MethodInfo tick = engagementType.GetMethod("Tick", BindingFlags.Public | BindingFlags.Instance);
            FieldInfo phase = decisionType.GetField("Phase");
            FieldInfo allowFire = decisionType.GetField("AllowFire");
            Assert.IsNotNull(tick);
            Assert.IsNotNull(phase);
            Assert.IsNotNull(allowFire);

            object settling = tick.Invoke(engagement, new object[]
            {
                selfRoot,
                targetRoot,
                true,
                true,
                true,
                true,
                true,
                0f
            });
            Assert.AreEqual("Settle", phase.GetValue(settling).ToString());
            Assert.IsFalse((bool)allowFire.GetValue(settling));

            movementType
                .GetField("_forwardSpeed", BindingFlags.NonPublic | BindingFlags.Instance)
                .SetValue(movement, 4f);
            object moving = tick.Invoke(engagement, new object[]
            {
                selfRoot,
                targetRoot,
                true,
                true,
                true,
                true,
                true,
                0.5f
            });
            Assert.AreEqual("Settle", phase.GetValue(moving).ToString());
            Assert.IsFalse((bool)allowFire.GetValue(moving));

            movementType
                .GetField("_forwardSpeed", BindingFlags.NonPublic | BindingFlags.Instance)
                .SetValue(movement, 0f);
            object ready = tick.Invoke(engagement, new object[]
            {
                selfRoot,
                targetRoot,
                true,
                true,
                true,
                true,
                true,
                0.5f
            });
            Assert.AreEqual("ReadyToFire", phase.GetValue(ready).ToString());
            Assert.IsTrue((bool)allowFire.GetValue(ready));

            UnityEngine.Object.DestroyImmediate(selfObject);
            UnityEngine.Object.DestroyImmediate(targetObject);
            yield return null;
        }

        [UnityTest]
        public IEnumerator AutonomousAimReplicatesServerTargetsToVehiclePresentation()
        {
            Type inputType = Type.GetType(
                "RAV.Scripts.Gameplay.Robots.VehicleInputController, Assembly-CSharp");
            Type turretType = Type.GetType(
                "RAV.Scripts.Gameplay.Robots.VehicleTurretRotationController, Assembly-CSharp");
            Type weaponAimType = Type.GetType(
                "RAV.Scripts.Gameplay.Robots.WeaponAimController, Assembly-CSharp");
            Assert.IsNotNull(inputType);
            Assert.IsNotNull(turretType);
            Assert.IsNotNull(weaponAimType);

            Assert.IsNotNull(inputType.GetProperty(
                "HasReplicatedAim",
                BindingFlags.Public | BindingFlags.Instance));
            Assert.IsNotNull(inputType.GetMethod(
                "ApplyServerAimTargets",
                BindingFlags.NonPublic | BindingFlags.Instance));
            Assert.IsNotNull(inputType.GetMethod(
                "ApplyReplicatedAimPresentation",
                BindingFlags.NonPublic | BindingFlags.Instance));
            Assert.IsNotNull(turretType.GetMethod(
                "ShouldDriveRotation",
                BindingFlags.NonPublic | BindingFlags.Instance));
            Assert.IsNotNull(weaponAimType.GetMethod(
                "ShouldDriveGunPitch",
                BindingFlags.NonPublic | BindingFlags.Instance));
            yield return null;
        }

        [UnityTest]
        public IEnumerator AutonomousOwnerUsesReplicatedMovementForPresentation()
        {
            Type inputType = Type.GetType(
                "RAV.Scripts.Gameplay.Robots.VehicleInputController, Assembly-CSharp");
            Assert.IsNotNull(inputType);

            MethodInfo resolveAnimationMove = inputType.GetMethod(
                "ResolveAnimationMove",
                BindingFlags.NonPublic | BindingFlags.Static);
            Assert.IsNotNull(resolveAnimationMove);

            Vector2 serverMove = new Vector2(-0.2f, 0.4f);
            Vector2 localMove = Vector2.zero;
            Vector2 replicatedMove = new Vector2(0.35f, 0.9f);

            Vector2 autonomousOwnerMove = (Vector2)resolveAnimationMove.Invoke(
                null,
                new object[]
                {
                    false,
                    true,
                    true,
                    true,
                    serverMove,
                    localMove,
                    replicatedMove
                });
            Vector2 remoteObserverMove = (Vector2)resolveAnimationMove.Invoke(
                null,
                new object[]
                {
                    false,
                    false,
                    false,
                    false,
                    serverMove,
                    localMove,
                    replicatedMove
                });
            Vector2 serverMoveResult = (Vector2)resolveAnimationMove.Invoke(
                null,
                new object[]
                {
                    true,
                    false,
                    true,
                    true,
                    serverMove,
                    localMove,
                    replicatedMove
                });

            Assert.That(autonomousOwnerMove, Is.EqualTo(replicatedMove));
            Assert.That(remoteObserverMove, Is.EqualTo(replicatedMove));
            Assert.That(serverMoveResult, Is.EqualTo(serverMove));
            yield return null;
        }

        [UnityTest]
        public IEnumerator BotShotUsesPhysicalGunDirectionWhileGunIsStillRotating()
        {
            GameObject vehicleObject = new GameObject("BotPhysicalAimRegressionVehicle");
            GameObject gunObject = new GameObject("BotPhysicalAimRegressionGun");
            gunObject.transform.SetParent(vehicleObject.transform, false);

            Type weaponAimType = Type.GetType(
                "RAV.Scripts.Gameplay.Robots.WeaponAimController, Assembly-CSharp");
            Assert.IsNotNull(weaponAimType);
            Component weaponAim = vehicleObject.AddComponent(weaponAimType);
            weaponAimType.GetField("gun").SetValue(weaponAim, gunObject.transform);
            weaponAimType.GetField("localForwardAxis").SetValue(
                weaponAim,
                Enum.Parse(weaponAimType.GetNestedType("Axis"), "Z"));
            weaponAimType.GetField("localPitchAxis").SetValue(
                weaponAim,
                Enum.Parse(weaponAimType.GetNestedType("Axis"), "X"));
            weaponAimType.GetMethod("Init").Invoke(weaponAim, new object[] { null });
            weaponAimType.GetMethod("SetTargetPitch").Invoke(weaponAim, new object[] { 30f });

            Vector3 physicalForward = ((Vector3)weaponAimType.GetMethod("GetCurrentAimForwardWorld").Invoke(weaponAim, null)).normalized;
            Vector3 logicalForward = ((Vector3)weaponAimType.GetMethod("GetLogicalAimForwardWorld").Invoke(weaponAim, null)).normalized;
            Vector3 shotAimPoint = (Vector3)weaponAimType.GetMethod("GetCurrentAimPointForOrigin").Invoke(
                weaponAim,
                new object[] { gunObject.transform.position });
            Vector3 shotForward = (shotAimPoint - gunObject.transform.position).normalized;

            Assert.That(Vector3.Angle(physicalForward, logicalForward), Is.GreaterThan(20f));
            Assert.That(Vector3.Angle(shotForward, physicalForward), Is.LessThan(0.01f));
            Assert.That(Vector3.Angle(shotForward, logicalForward), Is.GreaterThan(20f));

            UnityEngine.Object.Destroy(vehicleObject);
            yield return null;
        }

        [UnityTest]
        public IEnumerator BotPivotCountsOnlyRealYawProgressAsMovement()
        {
            Type navigatorType = Type.GetType("RAV.Scripts.AI.WaypointGraph.BotNavigator, Assembly-CSharp");
            Assert.IsNotNull(navigatorType);

            MethodInfo hasTurnProgress = navigatorType.GetMethod(
                "HasTurnProgress",
                BindingFlags.NonPublic | BindingFlags.Static);
            Assert.IsNotNull(hasTurnProgress);

            bool smallYawChange = (bool)hasTurnProgress.Invoke(null, new object[] { 2f, 4f });
            bool wrappedYawChange = (bool)hasTurnProgress.Invoke(null, new object[] { 3f, 4f });
            bool realYawChange = (bool)hasTurnProgress.Invoke(null, new object[] { 6f, 4f });
            Assert.IsFalse(smallYawChange);
            Assert.IsFalse(wrappedYawChange);
            Assert.IsTrue(realYawChange);
            yield return null;
        }

        [UnityTest]
        public IEnumerator ProximityMaskAlwaysIncludesDeathChassisLayer()
        {
            int chassisLayer = LayerMask.NameToLayer("Chassis");
            Assert.That(chassisLayer, Is.GreaterThanOrEqualTo(0));

            Type navigatorType = Type.GetType("RAV.Scripts.AI.WaypointGraph.BotNavigator, Assembly-CSharp");
            Assert.IsNotNull(navigatorType);
            MethodInfo getMask = navigatorType.GetMethod(
                "GetProximityMask",
                BindingFlags.NonPublic | BindingFlags.Static);
            Assert.IsNotNull(getMask);

            LayerMask result = (LayerMask)getMask.Invoke(null, new object[] { (LayerMask)0 });
            Assert.That(result.value & (1 << chassisLayer), Is.Not.EqualTo(0));
            yield return null;
        }

        [UnityTest]
        public IEnumerator DetachedDeathChassisColliderIsAnObstacle()
        {
            int chassisLayer = LayerMask.NameToLayer("Chassis");
            Assert.That(chassisLayer, Is.GreaterThanOrEqualTo(0));

            GameObject debrisObject = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Rigidbody debrisRigidbody = debrisObject.AddComponent<Rigidbody>();
            debrisObject.layer = chassisLayer;
            try
            {
                Type navigatorType = Type.GetType("RAV.Scripts.AI.WaypointGraph.BotNavigator, Assembly-CSharp");
                Assert.IsNotNull(navigatorType);
                MethodInfo isDeathDebris = navigatorType.GetMethod(
                    "IsDeathDebrisCollider",
                    BindingFlags.NonPublic | BindingFlags.Static);
                Assert.IsNotNull(isDeathDebris);

                Collider collider = debrisObject.GetComponent<Collider>();
                bool isObstacle = (bool)isDeathDebris.Invoke(null, new object[] { collider });
                Assert.IsTrue(isObstacle);
            }
            finally
            {
                UnityEngine.Object.Destroy(debrisRigidbody);
                UnityEngine.Object.Destroy(debrisObject);
            }

            yield return null;
        }
    }
}
