using System.Collections.Generic;
using FishNet;
using RAV.Scripts.Client;
using RAV.Scripts.Gameplay.Robots;
using UnityEngine;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
using Unity.Profiling;
#endif

public static class ProjectileRuntimePool
{
    private const int DefaultProjectileMaxInactive = 64;
    private const int DefaultImpactFxMaxInactive = 64;
    private const float DefaultImpactFxFallbackLifetime = 2f;

#if UNITY_EDITOR || DEVELOPMENT_BUILD
    private static readonly ProfilerMarker RentProjectileMarker = new ProfilerMarker("ProjectilePool.Rent");
    private static readonly ProfilerMarker ReleaseProjectileMarker = new ProfilerMarker("ProjectilePool.Release");
    private static readonly ProfilerMarker SpawnImpactFxMarker = new ProfilerMarker("ProjectilePool.SpawnImpactFx");
#endif

    private static readonly Dictionary<int, ProjectilePool> ProjectilePools = new Dictionary<int, ProjectilePool>(16);
    private static readonly Dictionary<int, ProjectilePool> ProjectileOwners = new Dictionary<int, ProjectilePool>(128);
    private static readonly Dictionary<int, ImpactFxPool> ImpactFxPools = new Dictionary<int, ImpactFxPool>(16);
    private static readonly Dictionary<int, ImpactFxPool> ImpactFxOwners = new Dictionary<int, ImpactFxPool>(128);

    public static int ProjectileOverflowInstantiates { get; private set; }
    public static int ImpactFxOverflowInstantiates { get; private set; }

    public static void ConfigureProjectilePool(Projectile prefab, int maxInactive)
    {
        if (prefab == null)
        {
            return;
        }

        ProjectilePool pool = GetProjectilePool(prefab);
        pool.MaxInactive = Mathf.Max(1, maxInactive);
    }

    public static void ConfigureImpactFxPool(PooledImpactFx prefab, int maxInactive)
    {
        if (prefab == null || IsServerOnlyProcess())
        {
            return;
        }

        ImpactFxPool pool = GetImpactFxPool(prefab);
        pool.MaxInactive = Mathf.Max(1, maxInactive);
    }

    public static void ConfigureVisualFxPool(PooledImpactFx prefab, int maxInactive)
    {
        ConfigureImpactFxPool(prefab, maxInactive);
    }

    public static void PrewarmProjectile(Projectile prefab, int count, int maxInactive)
    {
        if (prefab == null || count <= 0)
        {
            return;
        }

        ProjectilePool pool = GetProjectilePool(prefab);
        pool.MaxInactive = Mathf.Max(1, maxInactive);
        int targetInactive = Mathf.Min(count, pool.MaxInactive);
        while (pool.Inactive.Count < targetInactive)
        {
            Projectile projectile = Object.Instantiate(prefab, pool.Root);
            RegisterProjectileOwner(projectile, pool);
            projectile.PrepareForPoolRelease();
            pool.Inactive.Push(projectile);
        }
    }

    public static void PrewarmImpactFx(PooledImpactFx prefab, int count, int maxInactive)
    {
        if (prefab == null || count <= 0 || IsServerOnlyProcess())
        {
            return;
        }

        ImpactFxPool pool = GetImpactFxPool(prefab);
        pool.MaxInactive = Mathf.Max(1, maxInactive);
        int targetInactive = Mathf.Min(count, pool.MaxInactive);
        while (pool.Inactive.Count < targetInactive)
        {
            PooledImpactFx fx = CreateImpactFxInstance(pool);
            fx.PrepareForPoolRelease();
            pool.Inactive.Push(fx);
        }
    }

    public static void PrewarmVisualFx(PooledImpactFx prefab, int count, int maxInactive)
    {
        PrewarmImpactFx(prefab, count, maxInactive);
    }

    public static Projectile RentProjectile(Projectile prefab, Vector3 position, Quaternion rotation)
    {
        if (prefab == null)
        {
            return null;
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        using (RentProjectileMarker.Auto())
#endif
        {
            ProjectilePool pool = GetProjectilePool(prefab);
            Projectile projectile;
            if (pool.Inactive.Count > 0)
            {
                projectile = pool.Inactive.Pop();
            }
            else
            {
                projectile = Object.Instantiate(prefab);
                ProjectileOverflowInstantiates++;
                RegisterProjectileOwner(projectile, pool);
            }

            Transform projectileTransform = projectile.transform;
            projectileTransform.SetParent(null, false);
            projectileTransform.SetPositionAndRotation(position, rotation);

            GameObject projectileObject = projectile.gameObject;
            if (!projectileObject.activeSelf)
            {
                projectileObject.SetActive(true);
            }

            return projectile;
        }
    }

    public static bool Release(Projectile projectile)
    {
        if (projectile == null)
        {
            return false;
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        using (ReleaseProjectileMarker.Auto())
#endif
        {
            int instanceId = projectile.GetInstanceID();
            if (!ProjectileOwners.TryGetValue(instanceId, out ProjectilePool pool))
            {
                return false;
            }

            if (pool.Inactive.Count >= pool.MaxInactive)
            {
                ProjectileOwners.Remove(instanceId);
                Object.Destroy(projectile.gameObject);
                return true;
            }

            projectile.PrepareForPoolRelease();
            projectile.transform.SetParent(pool.Root, false);
            pool.Inactive.Push(projectile);
            return true;
        }
    }

    public static void SpawnImpactFx(
        PooledImpactFx prefab,
        Vector3 position,
        Quaternion rotation,
        Transform attachmentParent = null,
        VehicleRoot impactTarget = null,
        Collider impactCollider = null)
    {
        if (prefab == null || IsServerOnlyProcess())
        {
            return;
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        using (SpawnImpactFxMarker.Auto())
#endif
        {
            Quaternion visualRotation = prefab.alignRootToImpactNormal
                ? rotation
                : Quaternion.identity;
            Vector3 cameraFacingPosition = GetCameraFacingImpactPosition(
                position,
                visualRotation,
                ClientSettings.GetGameplayRuntime().particleCameraOffset);
            SpawnImpactFxInternal(
                prefab,
                cameraFacingPosition,
                visualRotation,
                position,
                rotation * Vector3.forward,
                attachmentParent,
                impactTarget,
                impactCollider);
        }
    }

    private static Vector3 GetCameraFacingImpactPosition(
        Vector3 impactPosition,
        Quaternion impactRotation,
        float offsetDistance)
    {
        float safeOffsetDistance = GameplayRuntimeSettings.ClampParticleCameraOffset(offsetDistance);
        if (safeOffsetDistance <= 0f)
        {
            return impactPosition;
        }

        CameraSync cameraSync = CameraSync.In;
        Camera gameplayCamera = cameraSync != null ? cameraSync.gameplayCamera : null;
        Vector3 offset = gameplayCamera != null
            ? gameplayCamera.transform.position - impactPosition
            : impactRotation * Vector3.forward;
        if (offset.sqrMagnitude <= 0.000001f)
        {
            offset = impactRotation * Vector3.forward;
        }

        if (offset.sqrMagnitude <= 0.000001f)
        {
            return impactPosition;
        }

        return impactPosition + offset.normalized * safeOffsetDistance;
    }

    public static void SpawnVisualFx(
        PooledImpactFx prefab,
        Vector3 position,
        Quaternion rotation,
        float scaleMultiplier = 1f)
    {
        if (prefab == null || IsServerOnlyProcess())
        {
            return;
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        using (SpawnImpactFxMarker.Auto())
#endif
        {
            Vector3 cameraFacingPosition = GetCameraFacingImpactPosition(
                position,
                rotation,
                ClientSettings.GetGameplayRuntime().particleCameraOffset);
            SpawnVisualFxInternal(prefab, cameraFacingPosition, rotation, scaleMultiplier);
        }
    }

    internal static void ReleaseMuzzleFx(PooledImpactFx prefab, Transform muzzle)
    {
        if (prefab == null || muzzle == null || !ImpactFxPools.TryGetValue(prefab.GetInstanceID(), out var pool))
        {
            return;
        }
        for (int i = pool.Active.Count - 1; i >= 0; i--)
        {
            var fx = pool.Active[i];
            if (fx != null && fx.transform.IsChildOf(muzzle))
            {
                ReleaseImpactFx(fx);
            }
        }
    }

    public static void SpawnMuzzleFx(
        PooledImpactFx prefab,
        Vector3 position,
        Quaternion rotation,
        float scaleMultiplier,
        Transform muzzle = null)
    {
        if (prefab == null || IsServerOnlyProcess())
        {
            return;
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        using (SpawnImpactFxMarker.Auto())
#endif
        {
            SpawnVisualFxInternal(prefab, position, rotation, scaleMultiplier, muzzle);
        }
    }

    internal static bool ReleaseImpactFx(PooledImpactFx fx)
    {
        if (fx == null)
        {
            return false;
        }

        int instanceId = fx.GetInstanceID();
        if (!ImpactFxOwners.TryGetValue(instanceId, out ImpactFxPool pool))
        {
            return false;
        }

        pool.RemoveActive(fx);
        fx.DetachFromImpactTarget(pool.Root);

        if (pool.Inactive.Count >= pool.MaxInactive)
        {
            ImpactFxOwners.Remove(instanceId);
            Object.Destroy(fx.gameObject);
            return true;
        }

        fx.PrepareForPoolRelease();
        fx.transform.SetParent(pool.Root, false);
        pool.Inactive.Push(fx);
        return true;
    }

    private static void SpawnVisualFxInternal(PooledImpactFx prefab, Vector3 position, Quaternion rotation, float scaleMultiplier, Transform attachment = null)
    {
        ImpactFxPool pool = GetImpactFxPool(prefab);
        PooledImpactFx fx = RentImpactFx(pool);

        fx.DetachFromImpactTarget(pool.Root);
        Vector3 scale = ScaleVector(pool.DefaultScale, Mathf.Max(0.01f, scaleMultiplier));
        if (attachment != null)
        {
            fx.AttachToImpactTarget(attachment, position, rotation, scale);
        }
        else
        {
            Transform fxTransform = fx.transform;
            fxTransform.SetParent(null, false);
            fxTransform.SetPositionAndRotation(position, rotation);
            fxTransform.localScale = scale;
        }
        fx.Play();
    }

    private static void SpawnImpactFxInternal(
        PooledImpactFx prefab,
        Vector3 visualPosition,
        Quaternion visualRotation,
        Vector3 impactPosition,
        Vector3 impactNormal,
        Transform attachmentParent,
        VehicleRoot impactTarget,
        Collider impactCollider)
    {
        ImpactFxPool pool = GetImpactFxPool(prefab);
        PooledImpactFx fx = RentImpactFx(pool);

        fx.DetachFromImpactTarget(pool.Root);
        Transform fxTransform = fx.transform;
        if (attachmentParent != null)
        {
            fx.AttachToImpactTarget(
                attachmentParent,
                visualPosition,
                visualRotation,
                pool.DefaultScale);
        }
        else
        {
            fxTransform.SetParent(null, false);
            fxTransform.SetPositionAndRotation(visualPosition, visualRotation);
            fxTransform.localScale = pool.DefaultScale;
        }

        fx.PlayImpact(impactPosition, impactNormal, impactTarget, impactCollider);
    }

    private static PooledImpactFx RentImpactFx(ImpactFxPool pool)
    {
        for (int i = pool.Active.Count - 1; i >= 0; i--)
        {
            if (pool.Active[i] == null)
            {
                pool.Active.RemoveAt(i);
            }
        }

        PooledImpactFx fx = null;
        if (pool.Active.Count >= pool.MaxActive && pool.Active.Count > 0)
        {
            fx = pool.Active[0];
            pool.Active.RemoveAt(0);
            fx.DetachFromImpactTarget(pool.Root);
            fx.PrepareForPoolRelease();
        }

        while (fx == null && pool.Inactive.Count > 0)
        {
            PooledImpactFx candidate = pool.Inactive.Pop();
            if (candidate != null)
            {
                fx = candidate;
            }
        }

        if (fx == null)
        {
            fx = CreateImpactFxInstance(pool);
            ImpactFxOverflowInstantiates++;
        }

        pool.Active.Add(fx);
        return fx;
    }

    internal static void NotifyImpactFxDestroyed(PooledImpactFx fx)
    {
        int instanceId = fx.GetInstanceID();
        if (!ImpactFxOwners.TryGetValue(instanceId, out ImpactFxPool pool))
        {
            return;
        }

        pool.RemoveActive(fx);
        ImpactFxOwners.Remove(instanceId);
    }

    private static Vector3 ScaleVector(Vector3 value, float scale)
    {
        return new Vector3(value.x * scale, value.y * scale, value.z * scale);
    }

    private static ProjectilePool GetProjectilePool(Projectile prefab)
    {
        int prefabId = prefab.GetInstanceID();
        if (ProjectilePools.TryGetValue(prefabId, out ProjectilePool pool))
        {
            return pool;
        }

        pool = new ProjectilePool(prefab, DefaultProjectileMaxInactive);
        ProjectilePools.Add(prefabId, pool);
        return pool;
    }

    private static ImpactFxPool GetImpactFxPool(PooledImpactFx prefab)
    {
        int prefabId = prefab.GetInstanceID();
        if (ImpactFxPools.TryGetValue(prefabId, out ImpactFxPool pool))
        {
            return pool;
        }

        pool = new ImpactFxPool(prefab, DefaultImpactFxMaxInactive);
        ImpactFxPools.Add(prefabId, pool);
        return pool;
    }

    private static void RegisterProjectileOwner(Projectile projectile, ProjectilePool pool)
    {
        if (projectile == null || pool == null)
        {
            return;
        }

        ProjectileOwners[projectile.GetInstanceID()] = pool;
    }

    private static PooledImpactFx CreateImpactFxInstance(ImpactFxPool pool)
    {
        PooledImpactFx fx = Object.Instantiate(pool.Prefab, pool.Root);
        fx.Initialize(DefaultImpactFxFallbackLifetime);
        ImpactFxOwners[fx.GetInstanceID()] = pool;
        return fx;
    }

    private sealed class ProjectilePool
    {
        public readonly Projectile Prefab;
        public readonly Stack<Projectile> Inactive;
        public readonly Transform Root;
        public int MaxInactive;

        public ProjectilePool(Projectile prefab, int maxInactive)
        {
            Prefab = prefab;
            MaxInactive = Mathf.Max(1, maxInactive);
            Inactive = new Stack<Projectile>(MaxInactive);
            Root = CreateRoot("ProjectilePool_" + prefab.name);
        }
    }

    private sealed class ImpactFxPool
    {
        public readonly PooledImpactFx Prefab;
        public readonly Stack<PooledImpactFx> Inactive;
        public readonly List<PooledImpactFx> Active;
        public readonly Transform Root;
        public readonly Vector3 DefaultScale;
        public int MaxInactive;
        public int MaxActive => MaxInactive;

        public ImpactFxPool(PooledImpactFx prefab, int maxInactive)
        {
            Prefab = prefab;
            MaxInactive = Mathf.Max(1, maxInactive);
            Inactive = new Stack<PooledImpactFx>(MaxInactive);
            Active = new List<PooledImpactFx>(MaxInactive);
            Root = CreateRoot("ImpactFxPool_" + prefab.name);
            DefaultScale = prefab.transform.localScale;
        }

        public void RemoveActive(PooledImpactFx fx)
        {
            Active.Remove(fx);
        }
    }

    private static Transform CreateRoot(string name)
    {
        GameObject root = new GameObject(name);
        root.hideFlags = HideFlags.HideInHierarchy;
        Object.DontDestroyOnLoad(root);
        return root.transform;
    }

    private static bool IsServerOnlyProcess()
    {
        return InstanceFinder.IsServerStarted && !InstanceFinder.IsClientStarted;
    }
}
