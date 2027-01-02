using System;
using System.Collections;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace RAV.Tests.PlayMode
{
    public sealed class CloseRangeProjectilePlayModeTests
    {
        [Test]
        public void LethalTrailDoublesOnlyForCurrentFlight()
        {
            var go = new GameObject("Pooled tracer");
            try
            {
                Type type = FindGameType("Projectile");
                var projectile = go.AddComponent(type);
                var trail = go.AddComponent<TrailRenderer>();
                const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
                type.GetField("_trailRenderer", flags).SetValue(projectile, trail);
                type.GetField("_normalTrailTime", flags).SetValue(projectile, 0.425f);
                type.GetField("_tracerConfigured", flags).SetValue(projectile, true);
                type.GetField("_visualsEnabled", flags).SetValue(projectile, true);
                var reset = type.GetMethod("ResetTracerForFlight", flags);
                reset.Invoke(projectile, null);
                Assert.AreEqual(0.425f, trail.time, 0.001f);
                var extend = type.GetMethod("ExtendLethalTracer");
                extend.Invoke(projectile, null);
                extend.Invoke(projectile, null);
                Assert.AreEqual(0.85f, trail.time, 0.001f);
                reset.Invoke(projectile, null);
                Assert.AreEqual(0.425f, trail.time, 0.001f);
            }
            finally { UnityEngine.Object.DestroyImmediate(go); }
        }

        [Test]
        public void ShotHudStatusUsesGlyphOnlyForAutonomousControl()
        {
            Type shooterType = FindGameType("RAV.Scripts.Gameplay.Robots.NetworkWeaponShooter");
            MethodInfo getStatusText = shooterType.GetMethod(
                "GetShotHudStatusText",
                BindingFlags.Static | BindingFlags.NonPublic);
            Assert.IsNotNull(getStatusText);

            Assert.AreEqual("Miss", getStatusText.Invoke(null, new object[] { (byte)0, false }));
            Assert.AreEqual("Penetrated", getStatusText.Invoke(null, new object[] { (byte)1, false }));
            Assert.AreEqual("No penetration", getStatusText.Invoke(null, new object[] { (byte)2, false }));
            Assert.AreEqual("〰〰〰", getStatusText.Invoke(null, new object[] { (byte)1, true }));
            Assert.AreEqual("〰〰〰", getStatusText.Invoke(null, new object[] { (byte)2, true }));
            Assert.AreEqual("Miss", getStatusText.Invoke(null, new object[] { (byte)0, true }));
            Assert.AreEqual("Miss", getStatusText.Invoke(null, new object[] { (byte)255, false }));
        }

        [Test]
        public void BackwardAimPointUsesMuzzleForwardDirection()
        {
            Type shooterType = FindGameType("RAV.Scripts.Gameplay.Robots.NetworkWeaponShooter");
            GameObject shooterObject = new GameObject("CloseRangeShooter");
            GameObject muzzleObject = new GameObject("Muzzle");
            muzzleObject.transform.SetParent(shooterObject.transform);
            Component shooter = shooterObject.AddComponent(shooterType);

            try
            {
                shooterType.GetField("muzzleTransform", BindingFlags.Instance | BindingFlags.Public)
                    .SetValue(shooter, muzzleObject.transform);

                MethodInfo buildRay = shooterType.GetMethod(
                    "BuildDispersedShotRay",
                    BindingFlags.Instance | BindingFlags.NonPublic);
                Assert.IsNotNull(buildRay);

                object result = buildRay.Invoke(
                    shooter,
                    new object[]
                    {
                        Vector3.zero,
                        Vector3.back * 2f,
                        1,
                        0f,
                        null
                    });
                FieldInfo directionField = result.GetType().GetField(
                    "Direction",
                    BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                Vector3 direction = (Vector3)directionField.GetValue(result);

                Assert.That(Vector3.Angle(Vector3.forward, direction), Is.LessThan(0.001f));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(shooterObject);
            }
        }

        [UnityTest]
        public IEnumerator ProjectileStartingInsideArmorResolvesForwardHit()
        {
            Type projectileType = FindGameType("Projectile");
            GameObject shooterObject = new GameObject("CloseRangeShooter");
            GameObject targetObject = new GameObject("EmbeddedTarget");
            GameObject projectileObject = new GameObject("Projectile");
            Collider targetCollider = null;
            bool hitCalled = false;
            Vector3 hitDirection = Vector3.zero;
            Collider resolvedCollider = null;

            try
            {
                shooterObject.transform.position = Vector3.zero;
                targetObject.transform.position = new Vector3(0f, 0f, 1f);
                targetObject.layer = LayerMask.NameToLayer("Armor");
                BoxCollider targetBox = targetObject.AddComponent<BoxCollider>();
                targetBox.size = new Vector3(2f, 2f, 2f);
                targetCollider = targetBox;
                RegisterTestArmor(targetObject, targetBox);

                Component projectile = projectileObject.AddComponent(projectileType);
                MethodInfo init = projectileType.GetMethod("Init", BindingFlags.Instance | BindingFlags.Public);
                Assert.IsNotNull(init);
                init.Invoke(
                    projectile,
                    new object[]
                    {
                        new Vector3(0f, 0f, 1f),
                        Vector3.forward * 100f,
                        Vector3.zero,
                        3f,
                        100f,
                        0.05f,
                        0f,
                        true
                    });

                Action<RaycastHit, Vector3> onHit = (hit, direction) =>
                {
                    hitCalled = true;
                    resolvedCollider = hit.collider;
                    hitDirection = direction;
                };
                MethodInfo configure = projectileType.GetMethod(
                    "ConfigureLiveCollision",
                    BindingFlags.Instance | BindingFlags.Public);
                Assert.IsNotNull(configure);
                configure.Invoke(
                    projectile,
                    new object[]
                    {
                        shooterObject.transform,
                        onHit,
                        new Action(() => { }),
                        100f
                    });

                Physics.SyncTransforms();
                yield return null;

                Assert.IsTrue(hitCalled);
                Assert.AreSame(targetCollider, resolvedCollider);
                Assert.That(Vector3.Dot(Vector3.forward, hitDirection), Is.GreaterThan(0.99f));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(projectileObject);
                UnityEngine.Object.DestroyImmediate(targetObject);
                UnityEngine.Object.DestroyImmediate(shooterObject);
            }
        }

        [UnityTest]
        public IEnumerator ProjectileStartingInsideDefaultWorldGeometryResolvesForwardHit()
        {
            Type projectileType = FindGameType("Projectile");
            GameObject shooterObject = new GameObject("CloseRangeShooter");
            GameObject wallObject = new GameObject("EmbeddedWall");
            GameObject projectileObject = new GameObject("Projectile");
            Collider wallCollider = null;
            bool hitCalled = false;
            Collider resolvedCollider = null;

            try
            {
                wallObject.transform.position = new Vector3(0f, 0f, 1f);
                BoxCollider wallBox = wallObject.AddComponent<BoxCollider>();
                wallBox.size = new Vector3(2f, 2f, 2f);
                wallCollider = wallBox;

                Component projectile = projectileObject.AddComponent(projectileType);
                MethodInfo init = projectileType.GetMethod("Init", BindingFlags.Instance | BindingFlags.Public);
                Assert.IsNotNull(init);
                init.Invoke(
                    projectile,
                    new object[]
                    {
                        new Vector3(0f, 0f, 1f),
                        Vector3.forward * 100f,
                        Vector3.zero,
                        3f,
                        100f,
                        0.05f,
                        0f,
                        true
                    });

                Action<RaycastHit, Vector3> onHit = (hit, direction) =>
                {
                    hitCalled = true;
                    resolvedCollider = hit.collider;
                };
                MethodInfo configure = projectileType.GetMethod(
                    "ConfigureLiveCollision",
                    BindingFlags.Instance | BindingFlags.Public);
                Assert.IsNotNull(configure);
                configure.Invoke(
                    projectile,
                    new object[]
                    {
                        shooterObject.transform,
                        onHit,
                        new Action(() => { }),
                        100f
                    });

                Physics.SyncTransforms();
                yield return null;

                Assert.IsTrue(hitCalled);
                Assert.AreSame(wallCollider, resolvedCollider);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(projectileObject);
                UnityEngine.Object.DestroyImmediate(wallObject);
                UnityEngine.Object.DestroyImmediate(shooterObject);
            }
        }

        [UnityTest]
        public IEnumerator ProjectilePrefersVehicleArmorOverDefaultVehicleCollider()
        {
            Type projectileType = FindGameType("Projectile");
            GameObject shooterObject = new GameObject("CloseRangeShooter");
            GameObject targetObject = new GameObject("VehicleTarget");
            GameObject armorObject = new GameObject("VehicleArmor");
            GameObject projectileObject = new GameObject("Projectile");
            Collider resolvedCollider = null;
            bool hitCalled = false;

            try
            {
                targetObject.transform.position = new Vector3(0f, 0f, 3f);
                targetObject.AddComponent(FindGameType("RAV.Scripts.Gameplay.Robots.VehicleRoot"));
                BoxCollider defaultCollider = targetObject.AddComponent<BoxCollider>();
                defaultCollider.size = new Vector3(3f, 3f, 2f);

                armorObject.transform.SetParent(targetObject.transform);
                armorObject.transform.localPosition = Vector3.zero;
                armorObject.layer = LayerMask.NameToLayer("Armor");
                BoxCollider armorCollider = armorObject.AddComponent<BoxCollider>();
                armorCollider.size = new Vector3(2f, 2f, 1.8f);
                RegisterTestArmor(targetObject, armorCollider);

                Component projectile = projectileObject.AddComponent(projectileType);
                MethodInfo init = projectileType.GetMethod("Init", BindingFlags.Instance | BindingFlags.Public);
                MethodInfo configure = projectileType.GetMethod(
                    "ConfigureLiveCollision",
                    BindingFlags.Instance | BindingFlags.Public);
                Assert.IsNotNull(init);
                Assert.IsNotNull(configure);

                init.Invoke(
                    projectile,
                    new object[]
                    {
                        Vector3.zero,
                        Vector3.forward * 100f,
                        Vector3.zero,
                        3f,
                        100f,
                        0.05f,
                        0f,
                        true
                    });
                configure.Invoke(
                    projectile,
                    new object[]
                    {
                        shooterObject.transform,
                        new Action<RaycastHit, Vector3>((hit, direction) =>
                        {
                            hitCalled = true;
                            resolvedCollider = hit.collider;
                        }),
                        new Action(() => { }),
                        100f
                    });

                Physics.SyncTransforms();
                // The plate starts 2.1 m away. At 100 m/s a single render frame
                // can be shorter than the projectile's flight time.
                float deadline = Time.time + .1f;
                do { yield return null; } while (!hitCalled && Time.time < deadline);

                Assert.IsTrue(hitCalled);
                Assert.AreSame(armorCollider, resolvedCollider);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(projectileObject);
                UnityEngine.Object.DestroyImmediate(armorObject);
                UnityEngine.Object.DestroyImmediate(targetObject);
                UnityEngine.Object.DestroyImmediate(shooterObject);
            }
        }

        [UnityTest]
        public IEnumerator RemoteImpactWaitsForMinimumVisibleFlight()
        {
            Type projectileType = FindGameType("Projectile");
            GameObject projectileObject = new GameObject("RemoteProjectile");

            try
            {
                Component projectile = projectileObject.AddComponent(projectileType);
                MethodInfo init = projectileType.GetMethod("Init", BindingFlags.Instance | BindingFlags.Public);
                MethodInfo resolve = projectileType.GetMethod(
                    "ResolveImpactAfterMinimumFlight",
                    BindingFlags.Instance | BindingFlags.Public);
                Assert.IsNotNull(init);
                Assert.IsNotNull(resolve);

                init.Invoke(
                    projectile,
                    new object[]
                    {
                        Vector3.zero,
                        Vector3.forward * 100f,
                        Vector3.zero,
                        3f,
                        500f,
                        0.05f,
                        0f,
                        false
                    });
                resolve.Invoke(
                    projectile,
                    new object[]
                    {
                        Vector3.forward * 100f,
                        Vector3.back,
                        -1,
                        null,
                        null,
                        0.15f
                    });

                yield return new WaitForSecondsRealtime(0.05f);

                Assert.IsNotNull(projectileObject);
                Assert.IsTrue(projectileObject.activeSelf);

                yield return new WaitForSecondsRealtime(0.2f);

                Assert.IsTrue(projectileObject == null || !projectileObject.activeSelf);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(projectileObject);
            }
        }

        private static void RegisterTestArmor(GameObject target, Collider armor)
        {
            // Real vehicles register armor via the controller, independently of visual meshes.
            var rootType = FindGameType("RAV.Scripts.Gameplay.Robots.VehicleRoot");
            var root = target.GetComponent(rootType) ?? target.AddComponent(rootType);
            var controller = target.AddComponent(FindGameType("RAV.Scripts.Gameplay.Robots.VehicleArmorController"));
            controller.GetType().GetField("turretColliders").SetValue(controller, new Collider[] { armor });
            controller.GetType().GetMethod("SetVehicleRoot").Invoke(controller, new object[] { root });
        }

        private static Type FindGameType(string typeName)
        {
            Type type = Type.GetType(typeName + ", Assembly-CSharp");
            Assert.IsNotNull(type, $"Game type {typeName} is not available in Assembly-CSharp.");
            return type;
        }
    }
}
