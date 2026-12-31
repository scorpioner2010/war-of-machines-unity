using System.Collections.Generic;
using UnityEngine;

namespace RAV.Scripts.Gameplay.Robots
{
    // Reduced-coordinate ragdoll. The hull can sink to its stops, the turret can
    // rock on its bearing, and the barrel can only turn about its trunnion.
    public sealed class MechanicalWreck : MonoBehaviour
    {
        [System.Serializable]
        public sealed class Leg
        {
            public Transform hip, knee, ankle;
            public BoxCollider sole;
        }

        private sealed class HingeLeg
        {
            private readonly Transform _hip, _knee, _ankle;
            private readonly Vector3 _start, _support, _axis;
            private readonly Quaternion _footRotation;
            private readonly float _upper, _lower, _bend, _minReach;
            public float DropLimit { get; }

            public HingeLeg(Leg source, Transform hip, Transform knee, Transform ankle, WreckPose pose)
            {
                _hip = hip;
                _knee = knee;
                _ankle = ankle;
                _axis = pose.Heading * Vector3.right;
                _start = ankle.position;
                _footRotation = ankle.rotation;
                Vector3 upper = knee.position - hip.position;
                Vector3 lower = ankle.position - knee.position;
                _upper = Vector3.ProjectOnPlane(upper, _axis).magnitude;
                _lower = Vector3.ProjectOnPlane(lower, _axis).magnitude;
                float bend = Vector3.Dot(Vector3.Cross(upper, lower), _axis);
                _bend = Mathf.Abs(bend) > .001f ? Mathf.Sign(bend) : -1f;
                var sole = source.sole;
                float soleHeight = Mathf.Clamp(source.ankle.position.y - sole.transform.TransformPoint(sole.center).y,
                    pose.Radius * .12f, pose.Radius * .52f);
                // A lifted leg loses drive and lands close to the hip. The support
                // stays fixed for the rest of the fall, including on slopes.
                Vector3 relative = _start - hip.position;
                Vector3 reach = pose.Heading * Vector3.forward;
                float shift = Vector3.Dot(relative, reach);
                _support = _start + reach * (Mathf.Clamp(shift, -_upper * .48f, _upper * .08f) - shift);
                _support.y = pose.Ground.y + soleHeight;
                if (Physics.Raycast(_support + Vector3.up * pose.Radius, Vector3.down, out var ground,
                        pose.Radius * 3f, 1 << 3, QueryTriggerInteraction.Ignore))
                    _support.y = ground.point.y + soleHeight;
                _minReach = Mathf.Sqrt(_upper * _upper + _lower * _lower +
                    2f * _upper * _lower * Mathf.Cos(123f * Mathf.Deg2Rad));
                DropLimit = Mathf.Max(0f, hip.position.y - _support.y - _minReach);
            }

            public void Solve(float landing)
            {
                Vector3 line = Vector3.ProjectOnPlane(Vector3.Lerp(_start, _support, landing) - _hip.position, _axis);
                if (line.sqrMagnitude < .00001f) line = Vector3.down;
                // Cosine rule with a hard 123 degree knee stop. Never flip through straight.
                float distance = Mathf.Clamp(line.magnitude, _minReach, _upper + _lower - .0001f);
                Vector3 along = line.normalized;
                float projected = (_upper * _upper - _lower * _lower + distance * distance) / (2f * distance);
                float side = Mathf.Sqrt(Mathf.Max(0f, _upper * _upper - projected * projected));
                Vector3 thigh = projected * along - _bend * side * Vector3.Cross(_axis, along);
                Rotate(_hip, _knee, thigh);
                Rotate(_knee, _ankle, along * distance - thigh);
                _ankle.rotation = _footRotation;
            }

            private void Rotate(Transform joint, Transform end, Vector3 goal)
            {
                var current = Vector3.ProjectOnPlane(end.position - joint.position, _axis);
                joint.rotation = Quaternion.AngleAxis(Vector3.SignedAngle(current, goal, _axis), _axis) * joint.rotation;
            }
        }

        private readonly List<Mesh> _bakedTracks = new(2);
        private Transform _hull, _turret, _gun;
        private Vector3 _hullStart, _turretStart;
        private Quaternion _turretRotation, _gunRotation;
        private HingeLeg[] _legs;
        private float _distance, _drop, _velocity, _angle, _angularVelocity, _limit;
        private float _rock, _rockVelocity, _elapsed, _scale;
        private bool _landed;

        internal void Capture(VehicleRoot source, DeathLogic.DetachableVisual[] parts, Leg[] legs,
            float foldedHeight, float depression, RobotDestructionParticleController effects, bool showBurst)
        {
            WreckPose pose = GetComponent<WreckObstacle>().Pose;
            _scale = VehicleScaleUtility.GetUniformScale(source.transform);
            Transform mover = source.objectMover.transform;
            var rotate = pose.Heading * Quaternion.Inverse(mover.rotation);
            var copies = new Dictionary<Transform, Transform>();
            // Copy only the visible rig, never network components, armor, scripts or live colliders.
            Transform Copy(Transform original)
            {
                if (copies.TryGetValue(original, out var node)) return node;
                node = new GameObject(original.name).transform;
                copies.Add(original, node);
                if (original == source.transform)
                {
                    node.SetParent(transform, false);
                    node.SetPositionAndRotation(pose.Origin + rotate * (original.position - mover.position),
                        rotate * original.rotation);
                    node.localScale = original.lossyScale;
                }
                else
                {
                    node.SetParent(Copy(original.parent), false);
                    node.SetLocalPositionAndRotation(original.localPosition, original.localRotation);
                    node.localScale = original.localScale;
                }
                return node;
            }

            _turret = Copy(source.robotHullRotation.transform);
            _gun = Copy(source.weaponAimAtCamera.gun);
            // Build temporary probes before MeshFilters are attached. Otherwise Unity
            // first creates an unnecessary concave shape from the visual mesh.
            using var clearance = new WreckClearance();
            foreach (var part in parts)
            {
                if (part?.renderer && part.renderer.transform.IsChildOf(source.transform))
                    clearance.Add(Copy(part.renderer.transform), part.meshCollider, _turret, _gun,
                        legs, part.renderer.transform);
            }

            var finish = Resources.Load<Material>("RavWreckFinish");
            var fireParts = new List<GameObject>();
            var centers = new List<Vector3>();
            void Shell(Renderer live, Mesh mesh, bool baked = false)
            {
                if (!mesh || !live.transform.IsChildOf(source.transform)) return;
                var node = Copy(live.transform);
                if (baked)
                {
                    // BakeMesh(false) already includes the skeleton scale.
                    node.SetParent(transform, true);
                    node.localScale = Vector3.one;
                }
                node.gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
                var shell = node.gameObject.AddComponent<MeshRenderer>();
                var materials = live.sharedMaterials;
                if (finish && finish.shader.isSupported)
                    for (int i = 0; i < materials.Length; i++)
                        materials[i] = WreckMaterial(materials[i], finish);
                shell.sharedMaterials = materials;
                shell.renderingLayerMask = live.renderingLayerMask;
                live.forceRenderingOff = true;
                fireParts.Add(node.gameObject);
                centers.Add(shell.bounds.center);
            }
            foreach (var part in parts)
                if (part?.renderer && part.renderer.TryGetComponent(out MeshFilter filter))
                    Shell(part.renderer, filter.sharedMesh);
            if (source.trackedVehicleAnimator)
            {
                foreach (var belt in source.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                {
                    if (!belt.sharedMesh || !belt.enabled) continue;
                    var mesh = new Mesh { name = "Stopped belt" };
                    belt.BakeMesh(mesh, false);
                    _bakedTracks.Add(mesh);
                    Shell(belt, mesh, true);
                }
            }

            _hull = Copy(source.groundAlignmentController.targets[0].transform);
            _hullStart = _hull.position;
            _turretStart = _turret.position;
            _turretRotation = _turret.rotation;
            _gunRotation = _gun.rotation;
            _legs = new HingeLeg[legs.Length];
            for (int i = 0; i < legs.Length; i++)
            {
                var leg = legs[i];
                _legs[i] = new HingeLeg(leg, Copy(leg.hip), Copy(leg.knee), Copy(leg.ankle), pose);
            }

            bool walker = legs.Length != 0;
            _distance = walker ? Mathf.Max(0f, _hullStart.y - pose.Ground.y - foldedHeight * _scale) : 0f;
            foreach (var leg in _legs) _distance = Mathf.Min(_distance, leg.DropLimit);
            // Limit depression by the ground under the muzzle at rest.
            var muzzle = Copy(source.shooterNet.muzzleTransform);
            float length = Vector3.Distance(muzzle.position, _gun.position);
            float floor = pose.Ground.y;
            if (Physics.Raycast(muzzle.position + Vector3.up * _scale, Vector3.down, out var hit,
                    _scale * 4f, 1 << 3, QueryTriggerInteraction.Ignore)) floor = hit.point.y;
            float room = _gun.position.y - _distance - floor - .12f * _scale;
            float down = Mathf.Asin(Mathf.Clamp(room / Mathf.Max(.1f, length), 0f, 1f)) * Mathf.Rad2Deg;
            float initial = Mathf.Asin(Mathf.Clamp(_gun.forward.y, -1f, 1f)) * Mathf.Rad2Deg;
            _limit = Mathf.Max(0f, initial + Mathf.Min(down, depression));
            clearance.MeasureSockets();
            RecordFall(clearance);
            Place(default);
            if (_finishes.Count > 0) StartCoroutine(Scorch());
            if (showBurst && effects) effects.PlayDestruction(_turretStart, fireParts, centers);
        }

        // Solve once at capture. Sampling this short motion is independent of
        // render rate and the convex probes never participate in gameplay.
        private struct Frame
        {
            public float Drop, Landing, Seat, Rock, Angle;
        }

        private const int Frequency = 30;
        private readonly Frame[] _fall = new Frame[51];

        private void RecordFall(WreckClearance clearance)
        {
            // A stopped actuator stays locked. Never jump to the free side of
            // an obstruction when a later sample would clear it again.
            var locked = WreckClearance.Stop.None;
            for (int i = 1; i < _fall.Length; i++)
            {
                var last = _fall[i - 1];
                var frame = Integrate();
                for (int pass = 0; pass < 4; pass++)
                {
                    if ((locked & WreckClearance.Stop.Bearing) != 0)
                    {
                        frame.Seat = last.Seat;
                        frame.Rock = last.Rock;
                    }
                    if ((locked & WreckClearance.Stop.Legs) != 0)
                    {
                        frame.Drop = last.Drop;
                        frame.Landing = last.Landing;
                    }
                    if ((locked & WreckClearance.Stop.Gun) != 0)
                        frame.Angle = last.Angle;
                    Place(Blend(last, frame, .5f));
                    var hits = clearance.Check();
                    Place(frame);
                    hits |= clearance.Check();
                    if (hits == WreckClearance.Stop.None) break;
                    if ((hits & ~locked) == 0 || pass == 3)
                    {
                        // Contact driven by a second link, e.g. the bearing
                        // pushing a stopped gun into the hull.
                        frame = last;
                        break;
                    }
                    locked |= hits;
                }
                _fall[i] = frame;
            }
#if UNITY_EDITOR
            // Also verify between the sampled poses in play-mode tests.
            for (int i = 1; i < _fall.Length; i++)
            {
                for (int step = 1; step <= 4; step++)
                {
                    Place(Blend(_fall[i - 1], _fall[i], step * .25f));
                    Debug.Assert(clearance.Check() == WreckClearance.Stop.None,
                        "Mechanical stop failed between wreck poses");
                }
            }
#endif
            _elapsed = 0f;
        }

        private Frame Integrate()
        {
            float remaining = 1f / Frequency;
            while (remaining > 0f)
            {
                float dt = Mathf.Min(remaining, 1f / 120f);
                remaining -= dt;
                _elapsed += dt;
                if (!_landed)
                {
                    _velocity += (9.81f * _scale - 2.1f * _velocity) * dt;
                    _drop += _velocity * dt;
                    if (_drop >= _distance)
                    {
                        _drop = _distance;
                        _landed = true;
                        _rockVelocity = Mathf.Min(76f, 20f + _velocity * 3f);
                    }
                }
                _rockVelocity += (-125f * _rock - 10f * _rockVelocity) * dt;
                _rock += _rockVelocity * dt;
                _angularVelocity += (190f * Mathf.Cos(_angle * Mathf.Deg2Rad) - 2.7f * _angularVelocity) * dt;
                _angle += _angularVelocity * dt;
                if (_angle >= _limit)
                {
                    _angle = _limit;
                    _angularVelocity = _angularVelocity > 4f ? -.14f * _angularVelocity : 0f;
                }
            }

            float settle = Mathf.SmoothStep(0f, 1f, _elapsed / .55f);
            if (_elapsed >= 1.649f)
            {
                _drop = _distance;
                _rock = 0;
                _angle = _limit;
            }
            return new Frame { Drop = _drop, Landing = Mathf.SmoothStep(0f, 1f, _elapsed / .26f),
                Seat = settle, Rock = _rock, Angle = _angle };
        }

        private void Update()
        {
            _elapsed += Time.deltaTime;
            float tick = Mathf.Min(_elapsed * Frequency, _fall.Length - 1);
            int i = (int)tick;
            if (i == _fall.Length - 1)
            {
                Place(_fall[i]);
                enabled = false;
                return;
            }
            var a = _fall[i];
            var b = _fall[i + 1];
            Place(Blend(a, b, tick - i));
        }

        private static Frame Blend(Frame a, Frame b, float blend)
        {
            return new Frame
            {
                Drop = Mathf.Lerp(a.Drop, b.Drop, blend),
                Landing = Mathf.Lerp(a.Landing, b.Landing, blend),
                Seat = Mathf.Lerp(a.Seat, b.Seat, blend),
                Rock = Mathf.Lerp(a.Rock, b.Rock, blend),
                Angle = Mathf.Lerp(a.Angle, b.Angle, blend)
            };
        }

        private void Place(Frame frame)
        {
            _hull.position = _hullStart - Vector3.up * frame.Drop;
            foreach (var leg in _legs) leg.Solve(frame.Landing);
            _turret.position = _turretStart - Vector3.up * (frame.Drop + .009f * _scale * frame.Seat);
            _turret.rotation = _turretRotation * Quaternion.Euler(2f * frame.Seat + frame.Rock * .4f, 0f, frame.Seat);
            _gun.rotation = _gunRotation * Quaternion.AngleAxis(frame.Angle, Vector3.right);
        }

        // Only the wreck owns these copies. All parts using one armor atlas share
        // a single transition, independent of other vehicles and the hinge solver.
        private readonly Dictionary<Material, Material> _finishes = new();
        private static readonly int Burn = Shader.PropertyToID("_Burn");

        private Material WreckMaterial(Material live, Material template)
        {
            if (!live || !live.HasProperty("_BaseMap") || live.renderQueue > 2500) return live;
            if (_finishes.TryGetValue(live, out var copy)) return copy;
            copy = new Material(template);
            copy.CopyMatchingPropertiesFromMaterial(live);
            copy.SetFloat(Burn, 0f);
            _finishes.Add(live, copy);
            return copy;
        }

        private System.Collections.IEnumerator Scorch()
        {
            // MechanicalWreck disables Update once the pose settles. The coroutine
            // finishes the remaining fraction of the two-second transition.
            float start = Time.time;
            while (true)
            {
                float progress = Mathf.Clamp01((Time.time - start) / 2f);
                foreach (var finish in _finishes.Values) finish.SetFloat(Burn, progress);
                if (progress >= 1f) yield break;
                yield return null;
            }
        }

        private void OnDestroy()
        {
            foreach (var finish in _finishes.Values) if (finish) Destroy(finish);
            foreach (var mesh in _bakedTracks) if (mesh) Destroy(mesh);
        }
    }
}
