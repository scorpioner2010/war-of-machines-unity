using UnityEngine;
using UnityEngine.UI;

namespace RAV.Scripts.UI.HUD
{
    // Draw behind the markers, with the same local coordinates as their parent.
    public sealed class GameplayMapViewGraphic : MaskableGraphic
    {
        private Vector2 _origin;
        private float _viewYaw;
        private float _halfFov;
        private float _gunYaw;
        private bool _visible;

        public void Hide()
        {
            if (!_visible) return;
            _visible = false;
            SetVerticesDirty();
        }

        public void Show(Vector2 origin, float viewYaw, float horizontalFov, float gunYaw)
        {
            float half = horizontalFov * 0.5f;
            if (_visible && _origin == origin && _viewYaw == viewYaw && _halfFov == half && _gunYaw == gunYaw)
                return;

            _visible = true;
            _origin = origin;
            _viewYaw = viewYaw;
            _halfFov = half;
            _gunYaw = gunYaw;
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            if (!_visible) return;

            Rect area = rectTransform.rect;
            float width = area.width;
            float margin = width * (1f - 1f / GameplayMapProjection.PaddingScale) * 0.5f;
            area.xMin += margin;
            area.xMax -= margin;
            area.yMin += margin;
            area.yMax -= margin;
            if (!area.Contains(_origin)) return;

            float stroke = Mathf.Max(1.2f, width * 0.0035f);
            Color32 gold = new Color32(255, 226, 119, 200);
            mesh.AddVert(_origin, new Color32(255, 227, 112, 112), Vector2.zero);
            const int segments = 32;
            for (int i = 0; i <= segments; i++)
            {
                float angle = Mathf.Lerp(_viewYaw - _halfFov, _viewYaw + _halfFov, i / (float)segments);
                Vector2 end = EndPoint(area, angle, width * 0.27f);
                mesh.AddVert(end, new Color32(255, 236, 147, 12), Vector2.zero);
                if (i > 0) mesh.AddTriangle(0, i, i + 1);
            }

            Line(mesh, EndPoint(area, _viewYaw - _halfFov, width * 0.27f), stroke, gold);
            Line(mesh, EndPoint(area, _viewYaw + _halfFov, width * 0.27f), stroke, gold);
            Vector2 gun = EndPoint(area, _gunYaw, width * 0.34f);
            Line(mesh, gun, stroke * 2f, new Color32(18, 28, 25, 142));
            Line(mesh, gun, stroke, new Color32(255, 255, 244, 245));

            // Dark backing keeps the player arrow readable over roads and roofs.
            int center = mesh.currentVertCount;
            float radius = width < 400f ? 10f : 16f;
            Color32 plate = new Color32(15, 23, 23, 230);
            mesh.AddVert(_origin, plate, Vector2.zero);
            for (int i = 0; i <= segments; i++)
            {
                float angle = 2f * Mathf.PI * i / segments;
                Vector2 p = _origin + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius;
                mesh.AddVert(p, plate, Vector2.zero);
                if (i > 0) mesh.AddTriangle(center, center + i + 1, center + i);
            }
        }

        private Vector2 EndPoint(Rect area, float yaw, float length)
        {
            float angle = yaw * Mathf.Deg2Rad;
            Vector2 direction = new Vector2(Mathf.Sin(angle), Mathf.Cos(angle));
            if (Mathf.Abs(direction.x) > 0.0001f)
                length = Mathf.Min(length, ((direction.x > 0 ? area.xMax : area.xMin) - _origin.x) / direction.x);
            if (Mathf.Abs(direction.y) > 0.0001f)
                length = Mathf.Min(length, ((direction.y > 0 ? area.yMax : area.yMin) - _origin.y) / direction.y);
            return _origin + direction * length;
        }

        private void Line(VertexHelper mesh, Vector2 end, float width, Color32 tint)
        {
            Vector2 delta = end - _origin;
            Vector2 side = new Vector2(-delta.y, delta.x).normalized * (width * 0.5f);
            int start = mesh.currentVertCount;
            mesh.AddVert(_origin - side, tint, Vector2.zero);
            mesh.AddVert(_origin + side, tint, Vector2.zero);
            mesh.AddVert(end + side, tint, Vector2.zero);
            mesh.AddVert(end - side, tint, Vector2.zero);
            mesh.AddTriangle(start, start + 1, start + 2);
            mesh.AddTriangle(start, start + 2, start + 3);
        }
    }
}
