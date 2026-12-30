using System.Collections.Generic;
using RAV.Scripts.World.Maps;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace RAV.Scripts.Gameplay.Robots
{
    // World coordinates already include the battle slot offset. Sent with the death event.
    public struct WreckPose
    {
        public Vector3 Origin;
        public Quaternion Heading;
        public Vector3 Ground;
        public Vector3 Normal;
        public float Radius;
    }

    public sealed class WreckObstacle : MonoBehaviour
    {
        private static readonly List<WreckObstacle> Active = new();
        private BoxCollider _body;
        private float _radius;
        private int _scene;
        public WreckPose Pose { get; private set; }
        internal static int Revision { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetRegistry()
        {
            Active.Clear();
            Revision = 0;
        }

        internal static WreckPose Capture(VehicleRoot vehicle)
        {
            var mover = vehicle.objectMover;
            var body = mover.controller;
            float scale = VehicleScaleUtility.GetUniformScale(vehicle.transform);
            var origin = mover.transform.position;
            float radius = body.radius * Mathf.Abs(body.transform.lossyScale.x);
            Vector3 ground = body.transform.TransformPoint(body.center);
            ground.y -= Mathf.Max(radius, body.height * .5f * Mathf.Abs(body.transform.lossyScale.y));
            Vector3 normal = Vector3.up;
            if (Physics.Raycast(origin + Vector3.up * scale * .25f, Vector3.down, out var hit,
                    scale * 4f, 1 << 3, QueryTriggerInteraction.Ignore))
            {
                ground = hit.point;
                normal = Vector3.RotateTowards(Vector3.up, hit.normal, Mathf.PI / 5f, 0f);
            }
            return new WreckPose { Origin = origin, Heading = mover.transform.rotation, Ground = ground,
                Normal = normal, Radius = radius };
        }

        internal static WreckObstacle Create(Scene scene, WreckPose pose, bool walker)
        {
            var go = new GameObject(walker ? "Walker wreck" : "Tracked wreck") { layer = 8 };
            MapScopedObjectRegistry.MoveRootToScene(scene, go);
            MapScopedObjectRegistry.Register(scene, go);
            go.transform.SetPositionAndRotation(pose.Ground,
                Quaternion.FromToRotation(Vector3.up, pose.Normal) * pose.Heading);
            var wreck = go.AddComponent<WreckObstacle>();
            wreck.Pose = pose;
            wreck._scene = go.scene.handle;
            wreck._radius = pose.Radius;
            var body = wreck._body = go.AddComponent<BoxCollider>();
            body.size = new Vector3(1.79f, walker ? .95f : 1.13f, 1.94f) * pose.Radius;
            body.center = Vector3.up * (body.size.y * .5f - pose.Radius * .08f);
            var top = go.AddComponent<BoxCollider>();
            top.size = new Vector3(1.04f, .49f, 1.12f) * pose.Radius;
            top.center = Vector3.up * (body.size.y + top.size.y * .5f - pose.Radius * .1f);
            Active.Add(wreck);
            Revision++;
            return wreck;
        }

        private void OnDestroy()
        {
            if (Active.Remove(this)) Revision++;
        }

        // Route edges are static. Test only the small set of wrecks in this battle,
        // allowing a vehicle already in contact to drive away.
        internal static bool Blocks(int scene, Vector3 from, Vector3 to, float clearance)
        {
            Vector3 segment = to - from;
            segment.y = 0f;
            float lengthSq = segment.sqrMagnitude;
            for (int i = 0; i < Active.Count; i++)
            {
                var item = Active[i];
                if (!item || item._scene != scene || !item._body.enabled) continue;
                Vector3 delta = item.Pose.Ground - from;
                float t = lengthSq > .0001f ? Mathf.Clamp01(Vector3.Dot(delta, segment) / lengthSq) : 0f;
                if (lengthSq > .0001f && t <= 0f) continue;
                if (Mathf.Abs(delta.y - (to.y - from.y) * t) > item._radius * 1.6f + clearance) continue;
                delta.y = 0f;
                float separation = item._radius * 1.23f + clearance;
                if ((delta - segment * t).sqrMagnitude < separation * separation) return true;
            }
            return false;
        }
    }
}
