using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace RAV.Scripts.Gameplay.Grass
{
    [DefaultExecutionOrder(1000)]
    [DisallowMultipleComponent]
    public sealed class TerrainGrassMapComputeFieldInteraction : MonoBehaviour
    {
        // The Map root is translated together with TerrainHigh by MatchSceneOffsetService.
        // Store pages in Map coordinates so an offset never invalidates existing tracks.
        private const int PageMetres = 8;
        private const int InitialPages = 64;
        private const int MapSide = 500;
        private const int Capacity = 2048;
        private static readonly List<TerrainGrassMapComputeFieldInteraction> Owners = new();

        [SerializeField] private Transform terrainRoot;
        [SerializeField] private ComputeShader fieldCompute;
        [Tooltip("Cells per side of an 8 metre page. Applied on enable.")]
        [SerializeField, Range(32, 128)] private int fieldResolution = 128;
        [SerializeField, Min(0.01f)] private float directionSmoothingDuration = 0.18f;
        [SerializeField, Range(0f, 1f)] private float standingPressure = 1f;
        [SerializeField, Min(0.01f)] private float bendDuration = TerrainGrassVariantGlobals.DefaultBendDuration;
        [SerializeField, Min(0.01f)] private float recoveryDuration = 180f;

        [Tooltip("Fraction of grass color removed at full pressure. Set to zero to disable.")]
        [SerializeField, Range(0f, 1f)] private float darkeningStrength = 0.2f;
        [Tooltip("1 is linear. Higher values concentrate darkening on fully pressed grass.")]
        [SerializeField, Range(0.25f, 4f)] private float darkeningPower = 1f;

        private struct Contact
        {
            public Vector4 RowX, RowY, RowZ, CentreAngle;
        }

        private readonly List<Contact> _contacts = new(48);
        private readonly List<Vector4> _jobs = new(128);
        private readonly int[] _pages = new int[MapSide * MapSide]; // zero is unmapped
        private readonly int[] _keys = new int[Capacity];
        private readonly int[] _lastUsed = new int[Capacity];
        private int _allocated;
        private bool _dirty;
        private int _kernel;
        private int _pageSide;
        private static readonly int ResolutionId = Shader.PropertyToID("_RAV_MapGrassResolution");
        private double _clock;
        private Dictionary<BoxCollider, Vector3> _previous = new(), _current = new();
        private ComputeBuffer _field, _lookup, _stamps, _work;
        public int ActiveContactCount => _contacts.Count;

        internal static TerrainGrassMapComputeFieldInteraction Resolve(Scene scene)
        {
            foreach (var owner in Owners)
                if (owner.gameObject.scene == scene)
                    return owner;

            // Client replicas can still belong to the bootstrap scene during additive spawn.
            return Owners.Count == 1 ? Owners[0] : null;
        }

        private void OnEnable()
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null || !SystemInfo.supportsComputeShaders)
            {
                enabled = false;
                return;
            }

            if (!fieldCompute || !terrainRoot)
            {
                Debug.LogError("Missing Map grass compute shader or TerrainHigh reference.", this);
                enabled = false;
                return;
            }

            Owners.Add(this);
            if (Owners.Count == 1)
                RenderPipelineManager.beginCameraRendering += BindCamera;
            if (QualitySettings.GetQualityLevel() > 0)
                AllocateField();
        }

        private void AllocateField()
        {
            _kernel = fieldCompute.FindKernel("CSMain");
            _lookup = new ComputeBuffer(_pages.Length, sizeof(int));
            _lookup.SetData(_pages);
            _pageSide = Mathf.ClosestPowerOfTwo(Mathf.Clamp(fieldResolution, 32, 128));
            _field = new ComputeBuffer(InitialPages * _pageSide * _pageSide, sizeof(float) * 2);
            _work = new ComputeBuffer(Capacity, sizeof(float) * 4);
        }

        private static void BindCamera(ScriptableRenderContext context, Camera camera)
        {
            var owner = Resolve(camera.gameObject.scene);
            if (owner != null)
                owner.Publish();
            else
                Shader.SetGlobalFloat("_RAV_MapGrassFieldEnabled", 0f);
        }

        private void LateUpdate()
        {
            (_previous, _current) = (_current, _previous);
            _current.Clear();
            _contacts.Clear();
            // Remain registered so sensors don't activate the legacy emitter on Low.
            if (QualitySettings.GetQualityLevel() == 0)
            {
                if (_field != null)
                {
                    ReleaseField();
                    Shader.SetGlobalFloat("_RAV_MapGrassFieldEnabled", 0f);
                }
                return;
            }
            if (_field == null)
                AllocateField();
            _jobs.Clear();
            foreach (var source in GroundContactGrassInteraction.ActiveSources)
            {
                if (!source || !source.CanStamp || Resolve(source.gameObject.scene) != this)
                    continue;

                Vector3 direction = source.MapDirection(directionSmoothingDuration);
                foreach (BoxCollider box in source.GroundContacts)
                    if (box && box.enabled && box.gameObject.activeInHierarchy)
                        Stamp(box, direction);
            }

            float dt = Time.unscaledDeltaTime;
            float previousClock = (float)_clock;
            _clock += dt / Mathf.Max(0.01f, recoveryDuration);
            if (_jobs.Count > 0)
            {
                if (_dirty)
                {
                    _lookup.SetData(_pages);
                    _dirty = false;
                }
                if (_stamps == null || _stamps.count < _contacts.Count)
                {
                    _stamps?.Release();
                    _stamps = new ComputeBuffer(Mathf.NextPowerOfTwo(_contacts.Count), sizeof(float) * 16);
                }

                fieldCompute.SetInt(ResolutionId, _pageSide);
                EnsurePageCapacity();
                _stamps.SetData(_contacts);
                _work.SetData(_jobs);
                fieldCompute.SetBuffer(_kernel, "_Contacts", _stamps);
                fieldCompute.SetBuffer(_kernel, "_Pages", _work);
                fieldCompute.SetBuffer(_kernel, "_Field", _field);
                fieldCompute.SetInt("_Count", _contacts.Count);
                fieldCompute.SetFloat("_RampClock", Mathf.Max(0.01f, bendDuration) / Mathf.Max(0.01f, recoveryDuration));
                fieldCompute.SetVector("_Step", new Vector4(previousClock, (float)_clock,
                    dt / Mathf.Max(0.01f, bendDuration), standingPressure));
                fieldCompute.Dispatch(_kernel, _pageSide / 8, _pageSide / 8, _jobs.Count);
            }
            if (Owners.Count == 1)
                Publish();
        }

        // Grow only when a new page needs storage. Copy live trails entirely on the GPU.
        private void EnsurePageCapacity()
        {
            int cells = _pageSide * _pageSide;
            if (_allocated * cells <= _field.count)
                return;

            var expanded = new ComputeBuffer(Mathf.NextPowerOfTwo(_allocated) * cells, _field.stride);
            int copy = fieldCompute.FindKernel("CopyPages");
            fieldCompute.SetBuffer(copy, "_PreviousPages", _field);
            fieldCompute.SetBuffer(copy, "_Field", expanded);
            fieldCompute.Dispatch(copy, cells / 256, _field.count / cells, 1);
            _field.Release();
            _field = expanded;
        }

        private void Stamp(BoxCollider box, Vector3 forward)
        {
            Vector3 origin = terrainRoot.position;
            Vector3 centre = box.transform.TransformPoint(box.center) - origin;
            Vector3 half = box.size * 0.5f;
            if (half.x <= 0 || half.y <= 0 || half.z <= 0)
                return;

            // Slice the oriented box through its centre, including all three axes.
            // Several prefabs have a horizontal local Y axis.
            Matrix4x4 m = box.transform.worldToLocalMatrix;
            // Sweep consecutive samples in terrain space. Ignore teleport-sized jumps.
            _current[box] = centre;
            Vector3 travel = _previous.TryGetValue(box, out var last) ? centre - last : Vector3.zero;
            travel.y = 0;
            if (travel.sqrMagnitude > PageMetres * PageMetres)
                travel = Vector3.zero;
            Vector3 sweep = m.MultiplyVector(travel);
            Matrix4x4 local = box.transform.localToWorldMatrix;
            Vector3 extent = Abs(local.MultiplyVector(Vector3.right * half.x))
                           + Abs(local.MultiplyVector(Vector3.up * half.y))
                           + Abs(local.MultiplyVector(Vector3.forward * half.z));
            Vector3 sweptExtent = extent + Abs(travel);
            float conservativeRadius = Mathf.Max(sweptExtent.x, sweptExtent.z);
            _contacts.Add(new Contact
            {
                RowX = new Vector4(m.m00, 0, m.m02, sweep.x) / half.x,
                RowY = new Vector4(m.m10, 0, m.m12, sweep.y) / half.y,
                RowZ = new Vector4(m.m20, 0, m.m22, sweep.z) / half.z,
                CentreAngle = new Vector4(centre.x, centre.z, Mathf.Atan2(forward.z, forward.x), conservativeRadius)
            });

            centre -= travel * 0.5f;
            extent += Abs(travel) * 0.5f;
            int x0 = Mathf.Max(0, Mathf.FloorToInt((centre.x - extent.x) / PageMetres));
            int z0 = Mathf.Max(0, Mathf.FloorToInt((centre.z - extent.z) / PageMetres));
            int x1 = Mathf.Min(MapSide - 1, Mathf.FloorToInt((centre.x + extent.x) / PageMetres));
            int z1 = Mathf.Min(MapSide - 1, Mathf.FloorToInt((centre.z + extent.z) / PageMetres));
            for (int z = z0; z <= z1; z++)
                for (int x = x0; x <= x1; x++)
                    TouchPage(x, z);
        }

        private static Vector3 Abs(Vector3 v) => new(Mathf.Abs(v.x), Mathf.Abs(v.y), Mathf.Abs(v.z));

        private void TouchPage(int x, int z)
        {
            int key = z * MapSide + x;
            int slot = _pages[key] - 1;
            bool fresh = slot < 0;
            if (fresh)
            {
                if (_allocated < Capacity)
                    slot = _allocated++;
                else
                {
                    slot = 0;
                    for (int i = 1; i < Capacity; i++)
                        if (_lastUsed[i] < _lastUsed[slot])
                            slot = i;
                    if (_lastUsed[slot] == Time.frameCount)
                        return;
                    _pages[_keys[slot]] = 0;
                }
                _keys[slot] = key;
                _pages[key] = slot + 1;
                _dirty = true;
            }
            else if (_lastUsed[slot] == Time.frameCount)
                return;

            _lastUsed[slot] = Time.frameCount;
            _jobs.Add(new Vector4(x * PageMetres, z * PageMetres, slot, fresh ? 1 : 0));
        }

        private void Publish()
        {
            if (_field == null)
            {
                Shader.SetGlobalFloat("_RAV_MapGrassFieldEnabled", 0f);
                return;
            }
            Vector3 origin = terrainRoot.position;
            Shader.SetGlobalFloat(ResolutionId, _pageSide);
            Shader.SetGlobalVector("_RAV_MapGrassRamp", new Vector4(standingPressure, Mathf.Max(0.01f, recoveryDuration) / Mathf.Max(0.01f, bendDuration), 0, 0));
            Shader.SetGlobalVector("_RAV_MapGrassGrid", new Vector4(origin.x, origin.z, MapSide, (float)_clock));
            Shader.SetGlobalVector("_RAV_MapGrassDarkening", new Vector4(darkeningStrength, darkeningPower, 0f, 0f));
            Shader.SetGlobalBuffer("_RAV_MapGrassPages", _lookup);
            Shader.SetGlobalBuffer("_RAV_MapGrassField", _field);
            Shader.SetGlobalFloat("_RAV_MapGrassFieldEnabled", 1f);
        }

        private void OnDisable()
        {
            if (!Owners.Remove(this))
                return;
            if (Owners.Count == 0)
            {
                RenderPipelineManager.beginCameraRendering -= BindCamera;
                Shader.SetGlobalFloat("_RAV_MapGrassFieldEnabled", 0f);
                Shader.SetGlobalVector("_RAV_MapGrassDarkening", Vector4.zero);
                Shader.SetGlobalBuffer("_RAV_MapGrassPages", (ComputeBuffer)null);
                Shader.SetGlobalBuffer("_RAV_MapGrassField", (ComputeBuffer)null);
            }
            else
                Owners[0].Publish();

            ReleaseField();
        }

        private void ReleaseField()
        {
            if (_field == null)
                return;
            _field.Release();
            _field = null;
            _lookup.Release();
            _work.Release();
            _lookup = _work = null;
            _dirty = false;
            System.Array.Clear(_lastUsed, 0, _lastUsed.Length);
            _stamps?.Release();
            _stamps = null;
            _previous.Clear();
            _current.Clear();
            _allocated = 0;
            _clock = 0;
            System.Array.Clear(_pages, 0, _pages.Length);
        }
    }
}
