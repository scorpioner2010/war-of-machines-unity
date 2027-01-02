using UnityEngine;

namespace RAV.Scripts.Gameplay.Robots.t2
{
    // Each shoe has a rigid bind pose. The authored, equally spaced path is in the
    // track frame's YZ plane. Suspension guides only lift the ground contact run.
    [System.Serializable]
    public sealed class TrackRun
    {
        public float lateralOffset;
        public Vector2[] path;
        public Transform[] guides;
        public Vector2[] rest;
        [System.NonSerialized] private Transform[] _shoes;
        [System.NonSerialized] private float[] _lift, _rawLift;
        [System.NonSerialized] private float _phase;
        [System.NonSerialized] private SkinnedMeshRenderer _skin;

        public void Move(SkinnedMeshRenderer skin, float links)
        {
            if (path == null || path.Length == 0 || !skin.rootBone) return;
            bool suspensionChanged = _skin != skin;
            if (_skin != skin)
            {
                _skin = skin;
                _shoes = skin.bones;
                _lift = new float[guides.Length];
                _rawLift = new float[guides.Length];
                _phase = 0;
            }
            if (_shoes.Length == 0) return;
            _phase = Mathf.Repeat(_phase + links, _shoes.Length);
            var worldToFrame = skin.rootBone.worldToLocalMatrix;
            for (int j = 0; j < guides.Length; j++)
            {
                float rise = worldToFrame.MultiplyPoint3x4(guides[j].position).y - rest[j].y;
                float value = Mathf.Clamp(rise, -.02f, .13f);
                if (Mathf.Abs(value - _rawLift[j]) < .00001f) continue;
                suspensionChanged = true;
                _rawLift[j] = value;
            }
            if (suspensionChanged) UpdateLift();
            else if (links == 0f) return;
            int stride = path.Length / _shoes.Length;
            float start = _phase * stride;
            Vector2 from = Sample(start);
            for (int j = 0; j < _shoes.Length; j++)
            {
                Vector2 to = Sample(start + (j + 1) * stride);
                Vector2 mid = (from + to) * .5f;
                Vector2 direction = to - from;
                var tangent = new Vector3(0, direction.y, direction.x);
                var normal = new Vector3(0, direction.x, -direction.y);
                _shoes[j].SetLocalPositionAndRotation(new Vector3(0, mid.y, mid.x),
                    Quaternion.LookRotation(tangent, normal));
                from = to;
            }
        }

        // Guides are raycast independently. A single high sample must not stretch a
        // chain of rigid shoes apart. Both ends stay tangent to the fixed return arcs.
        private void UpdateLift()
        {
            const float maxSlope = .28f;
            int last = _lift.Length - 1;
            if (last < 2) return;
            for (int j = 1; j < last; j++)
            {
                float height = (_rawLift[j - 1] + 2f * _rawLift[j] + _rawLift[j + 1]) * .25f;
                float limit = maxSlope * (rest[j].x - rest[j - 1].x);
                _lift[j] = Mathf.Clamp(height, _lift[j - 1] - limit, _lift[j - 1] + limit);
            }
            for (int j = last - 1; j > 0; j--)
            {
                float limit = maxSlope * (rest[j + 1].x - rest[j].x);
                _lift[j] = Mathf.Clamp(_lift[j], _lift[j + 1] - limit, _lift[j + 1] + limit);
            }
        }

        private Vector2 Sample(float sample)
        {
            int index = Mathf.FloorToInt(sample);
            int a = index % path.Length;
            Vector2 point = Vector2.LerpUnclamped(path[a], path[(a + 1) % path.Length], sample - index);
            if (point.y >= 0 || rest.Length < 2) return point;
            int last = rest.Length - 1;
            int low = 0, high = last;
            while (high > low + 1)
            {
                int m = (low + high) / 2;
                if (rest[m].x < point.x) low = m;
                else high = m;
            }
            float t = Mathf.InverseLerp(rest[low].x, rest[high].x, point.x);
            float lift = Mathf.Lerp(_lift[low], _lift[high], t);
            point.y += lift;
            return point;
        }
    }
}
