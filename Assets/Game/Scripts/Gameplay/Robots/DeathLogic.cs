using System.Collections.Generic;
using RAV.Scripts.Audio;
using RAV.Scripts.Gameplay.Robots;
using RAV.Scripts.World.Maps;
using NaughtyAttributes;
using UnityEngine;

public class DeathLogic : MonoBehaviour, IVehicleRootAware
{
    [System.Serializable]
    public sealed class DetachableVisual
    {
        public GameObject root;
        public Collider collider;
        public Rigidbody rigidbody;
        public Renderer renderer;
        public MeshCollider meshCollider;
        public Behaviour[] behavioursToDisable = System.Array.Empty<Behaviour>();
    }

    [Header("Mechanical wreck")]
    [Range(.32f, .65f)] public float foldedHeight = .39f;
    [Range(0f, 40f)] public float gunDepression = 18f;
    public MechanicalWreck.Leg[] wreckLegs = System.Array.Empty<MechanicalWreck.Leg>();
    private WreckObstacle _wreck;

    public DetachableVisual[] detachableVisuals = System.Array.Empty<DetachableVisual>();
    public Collider[] colliders;
    public Collider[] collidersToDisableOnDeath;
    public Rigidbody[] debrisRigidbodies;
    public Renderer[] debrisRenderers;
    public MeshCollider[] debrisMeshColliders;
    public VehicleRoot vehicleRoot;
    [SerializeField] private RobotDestructionParticleController destructionParticleController;
    public GameObject[] forTurnOff;

    private readonly List<Renderer> _impactRenderers = new List<Renderer>(32);
    private readonly List<MeshCollider> _impactMeshColliders = new List<MeshCollider>(32);
    private bool _deathHandled;
    private void Awake()
    {
        RegisterImpactMeshColliders();
    }

    private void OnEnable()
    {
        RegisterImpactMeshColliders();
    }

    public void SetVehicleRoot(VehicleRoot root)
    {
        if (vehicleRoot != null && vehicleRoot != root)
        {
            VehicleColliderRegistry.UnregisterImpactMeshColliders(vehicleRoot);
        }

        vehicleRoot = root;
        destructionParticleController?.SetVehicleRoot(root);
        RegisterImpactMeshColliders();
    }

    internal void PresentDeath(WreckPose pose)
    {
        InstallWreck(pose);
        Death();
    }

    // The server installs the solid before despawn. A host shares that same solid
    // with the local observer. Remote observers use the server pose, not interpolated bounds.
    internal void InstallWreck(WreckPose pose)
    {
        if (_wreck || pose.Radius <= 0f) return;
        var scene = MapScopedObjectRegistry.ResolveMapScene(gameObject.scene);
        _wreck = WreckObstacle.Create(scene, pose, wreckLegs.Length != 0);
    }

    private void OnDestroy()
    {
        VehicleColliderRegistry.UnregisterImpactMeshColliders(vehicleRoot);
    }

    private void RegisterImpactMeshColliders()
    {
        if (vehicleRoot == null)
        {
            return;
        }

        _impactRenderers.Clear();
        _impactMeshColliders.Clear();
        if (detachableVisuals != null)
        {
            for (int i = 0; i < detachableVisuals.Length; i++)
            {
                DetachableVisual visual = detachableVisuals[i];
                if (visual == null)
                {
                    continue;
                }

                if (visual.renderer != null && !_impactRenderers.Contains(visual.renderer))
                {
                    _impactRenderers.Add(visual.renderer);
                }

                MeshCollider meshCollider = visual.meshCollider != null
                    ? visual.meshCollider
                    : visual.collider as MeshCollider;
                if (meshCollider != null && !_impactMeshColliders.Contains(meshCollider))
                {
                    _impactMeshColliders.Add(meshCollider);
                }

                VehicleColliderRegistry.RegisterImpactVisualPart(
                    vehicleRoot,
                    meshCollider,
                    visual.renderer);
            }
        }

        VehicleColliderRegistry.RegisterRenderers(vehicleRoot, _impactRenderers);
        VehicleColliderRegistry.RegisterImpactMeshColliders(vehicleRoot, _impactMeshColliders);
    }

    [Button]
    private void TurnOffConvex()
    {
        foreach (Collider col in colliders)
        {
            if (col != null)
            {
                col.enabled = false;
            }
        }
    }

    private void Death()
    {
        if (_deathHandled)
        {
            return;
        }

        _deathHandled = true;

        bool hasSpawnedNetworkObject = HasSpawnedNetworkObject();
        bool isClientDeath = ShouldReleaseClientDebris(
            hasSpawnedNetworkObject,
            vehicleRoot != null && vehicleRoot.IsClientInitialized);
        if (!isClientDeath)
        {
            return;
        }

        if (vehicleRoot && vehicleRoot.objectMover && !_wreck)
            InstallWreck(WreckObstacle.Capture(vehicleRoot));

        if (vehicleRoot != null && vehicleRoot.inputManager != null)
        {
            vehicleRoot.inputManager.SetControlsBlocked(true);
        }

        if (vehicleRoot != null && vehicleRoot.IsOwner && vehicleRoot.cameraController != null)
        {
            vehicleRoot.cameraController.DetachFromVehicleForDeath();
        }

        DisableVehicleAnimationControllers();
        ClearEditorSelectionForDyingVehicle();

        bool visibleAtDeath = true;
        if (vehicleRoot != null && vehicleRoot.clientVisibility != null)
        {
            visibleAtDeath = vehicleRoot.clientVisibility.ReleaseRenderersForDeath();
        }

        if (vehicleRoot != null && vehicleRoot.armorController != null)
        {
            vehicleRoot.armorController.SetArmorCollidersEnabled(false);
        }

        DisableVehicleGameplayColliders();
        DisableConfiguredColliders(collidersToDisableOnDeath);
        Vector3 destructionCenter = GetDeathCenter();
        if (vehicleRoot != null && !vehicleRoot.IsOwner)
        {
            // Visibility can change before the destruction RPC arrives. Nearby
            // explosions are still audible without revealing a hidden mesh.
            bool nearby = AudioListenerRoot.TryGetPosition(out Vector3 ear) &&
                          (ear - destructionCenter).sqrMagnitude <= 60f * 60f;
            if (visibleAtDeath || nearby)
                SoundCaller.PlaySfx(AudioEventNames.HullBreak, destructionCenter)?.ConfigureDestruction(nearby);
        }

        // Solids must remain visible even when the *live* enemy was unspotted.
        // Do not reveal that enemy with a distant explosion or sound.
        if (_wreck && !_wreck.GetComponent<MechanicalWreck>())
        {
            _wreck.gameObject.AddComponent<MechanicalWreck>().Capture(vehicleRoot, detachableVisuals,
                wreckLegs, foldedHeight, gunDepression, destructionParticleController, visibleAtDeath);
        }

        if (forTurnOff != null)
        {
            foreach (GameObject obj in forTurnOff)
            {
                if (obj != null)
                {
                    obj.SetActive(false);
                }
            }
        }

    }

    private bool HasSpawnedNetworkObject()
    {
        return vehicleRoot != null
               && vehicleRoot.networkObject != null
               && vehicleRoot.networkObject.IsSpawned;
    }

    internal static bool ShouldReleaseClientDebris(bool hasSpawnedNetworkObject, bool isClientInitialized)
    {
        return !hasSpawnedNetworkObject || isClientInitialized;
    }

    private Vector3 GetDeathCenter()
    {
        bool hasBounds = false;
        Bounds bounds = default;

        if (detachableVisuals != null)
        {
            for (int i = 0; i < detachableVisuals.Length; i++)
            {
                DetachableVisual visual = detachableVisuals[i];
                if (visual == null)
                {
                    continue;
                }

                if (visual.renderer != null)
                {
                    if (!hasBounds)
                    {
                        bounds = visual.renderer.bounds;
                        hasBounds = true;
                    }
                    else
                    {
                        bounds.Encapsulate(visual.renderer.bounds);
                    }
                }
            }
        }

        return hasBounds
            ? bounds.center
            : vehicleRoot != null ? vehicleRoot.transform.position : transform.position;
    }

    private static void DisableConfiguredColliders(Collider[] configuredColliders)
    {
        if (configuredColliders == null)
        {
            return;
        }

        for (int i = 0; i < configuredColliders.Length; i++)
        {
            Collider collider = configuredColliders[i];
            if (collider != null)
            {
                collider.enabled = false;
            }
        }
    }

    private void DisableVehicleGameplayColliders()
    {
        if (vehicleRoot == null || vehicleRoot.objectMover == null)
        {
            return;
        }

        CharacterController movementCollider = vehicleRoot.objectMover.controller;
        if (movementCollider != null)
        {
            movementCollider.enabled = false;
        }
    }

    private void DisableVehicleAnimationControllers()
    {
        if (vehicleRoot == null)
        {
            return;
        }

        DisableBehaviour(vehicleRoot.trackedVehicleAnimator);
        DisableBehaviour(vehicleRoot.suspensionController);
        DisableBehaviour(vehicleRoot.walkerAnimationController);
        DisableBehaviour(vehicleRoot.groundAlignmentController);
        DisableBehaviour(vehicleRoot.bodySwayController);
        DisableBehaviour(vehicleRoot.bodyVerticalSpringController);
        vehicleRoot.gunRecoilController?.StopForDeath();
    }

    private static void DisableBehaviour(Behaviour behaviour)
    {
        if (behaviour != null)
        {
            behaviour.enabled = false;
        }
    }

    [System.Diagnostics.Conditional("UNITY_EDITOR")]
    private void ClearEditorSelectionForDyingVehicle()
    {
#if UNITY_EDITOR
        if (!Application.isPlaying || vehicleRoot == null)
        {
            return;
        }

        GameObject[] selectedObjects = UnityEditor.Selection.gameObjects;
        if (selectedObjects == null || selectedObjects.Length == 0)
        {
            return;
        }

        Transform vehicleTransform = vehicleRoot.transform;
        for (int i = 0; i < selectedObjects.Length; i++)
        {
            GameObject selectedObject = selectedObjects[i];
            if (selectedObject == null)
            {
                continue;
            }

            Transform selectedTransform = selectedObject.transform;
            if (selectedTransform == vehicleTransform || selectedTransform.IsChildOf(vehicleTransform))
            {
                UnityEditor.Selection.objects = System.Array.Empty<UnityEngine.Object>();
                return;
            }
        }
#endif
    }
}
