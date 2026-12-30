using System.Collections.Generic;
using UnityEngine;

namespace RAV.Scripts.Gameplay.Robots
{
    // Only used during capture. The live robot's authored collision meshes
    // supply convex envelopes for testing candidate poses before the first frame.
    internal sealed class WreckClearance : System.IDisposable
    {
        [System.Flags]
        internal enum Stop { None = 0, Gun = 1, Bearing = 2, Legs = 4 }

        private struct Part
        {
            public MeshCollider Shape;
            public int Link;
        }

        private struct Pair
        {
            public MeshCollider A, B;
            public Stop Stop;
            public float SocketDepth;

            public float Penetration()
            {
                var a = A.transform;
                var b = B.transform;
                return Physics.ComputePenetration(A, a.position, a.rotation, B, b.position, b.rotation,
                    out _, out float depth) ? depth : 0f;
            }
        }

        private readonly List<Part> _parts = new(20);
        private readonly List<Pair> _pairs = new(48);

        public void Add(Transform node, MeshCollider template, Transform turret, Transform gun,
            MechanicalWreck.Leg[] legs, Transform source)
        {
            if (!template || !template.sharedMesh) return;
            int link = node.IsChildOf(gun) ? 2 : node.IsChildOf(turret) ? 1 : 0;
            for (int i = 0; i < legs.Length; i++)
            {
                if (!source.IsChildOf(legs[i].hip)) continue;
                link = 10 * (i + 1) + (source.IsChildOf(legs[i].ankle) ? 2 : source.IsChildOf(legs[i].knee) ? 1 : 0);
                break;
            }
            var shape = node.gameObject.AddComponent<MeshCollider>();
            shape.cookingOptions = template.cookingOptions;
            shape.convex = true;
            shape.sharedMesh = template.sharedMesh;
            shape.isTrigger = true;
            _parts.Add(new Part { Shape = shape, Link = link });
        }

        public void MeasureSockets()
        {
            for (int i = 0; i < _parts.Count; i++)
            for (int j = i + 1; j < _parts.Count; j++)
            {
                Part a = _parts[i], b = _parts[j];
                if (a.Link == b.Link) continue;
                // Pin and socket share the same space by design. Their mechanical
                // limits are enforced by the knee solver and the trunnion stop.
                if ((a.Link == 2 && b.Link == 1) || (a.Link == 1 && b.Link == 2)) continue;
                if (a.Link >= 10 && b.Link / 10 == a.Link / 10 && Mathf.Abs(a.Link - b.Link) == 1) continue;
                if ((a.Link == 0 && b.Link >= 10 && b.Link % 10 == 0) ||
                    (b.Link == 0 && a.Link >= 10 && a.Link % 10 == 0)) continue;
                var pair = new Pair
                {
                    A = a.Shape, B = b.Shape,
                    Stop = a.Link == 2 || b.Link == 2 ? Stop.Gun :
                        a.Link == 1 || b.Link == 1 ? Stop.Bearing : Stop.Legs
                };
                pair.SocketDepth = pair.Penetration();
                _pairs.Add(pair);
            }
        }

        public Stop Check()
        {
            var stop = Stop.None;
            foreach (var pair in _pairs)
                if ((stop & pair.Stop) == 0 && pair.Penetration() > pair.SocketDepth + .001f)
                    stop |= pair.Stop;
            return stop;
        }

        public void Dispose()
        {
            foreach (var part in _parts)
            {
                part.Shape.enabled = false;
                Object.Destroy(part.Shape);
            }
        }
    }
}
