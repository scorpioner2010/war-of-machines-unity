using RAV.Scripts.Gameplay.MapBoundary;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace RAV.Scripts.UI.HUD
{
    // North is +Z. Bake and project the playable square, not the surrounding landscape.
    public sealed class GameplayMapProjection
    {
        public const float PaddingScale = 1.08f;
        private readonly Transform _anchor;
        private readonly Vector2 _centerOffset;
        private readonly Vector2 _extent;

        public bool IsValid => _anchor != null;
        public Vector2 Min => Center - _extent;
        public Vector2 Max => Center + _extent;
        private Vector2 Center => XZ(_anchor.position) + _centerOffset;

        private GameplayMapProjection(Transform anchor, Vector2 min, Vector2 max)
        {
            _anchor = anchor;
            _centerOffset = (min + max) * 0.5f - XZ(anchor.position);
            _extent = Vector2.one * (Mathf.Max(max.x - min.x, max.y - min.y) * PaddingScale * 0.5f);
        }

        public static GameplayMapProjection FromScene(Scene scene)
        {
            if (!scene.IsValid() || !scene.isLoaded)
                return null;

            foreach (GameObject root in scene.GetRootGameObjects())
            {
                MapBorderVisual border = root.GetComponentInChildren<MapBorderVisual>(true);
                if (border == null)
                    continue;

                BoxCollider[] walls = border.GetComponentsInChildren<BoxCollider>(true);
                if (walls.Length != 4)
                    continue;

                Vector2 min = Vector2.positiveInfinity;
                Vector2 max = Vector2.negativeInfinity;
                foreach (BoxCollider wall in walls)
                {
                    Vector2 center = XZ(wall.transform.TransformPoint(wall.center));
                    min = Vector2.Min(min, center);
                    max = Vector2.Max(max, center);
                }

                if (max.x > min.x && max.y > min.y)
                    return new GameplayMapProjection(border.transform, min, max);
            }

            return null;
        }

        private static Vector2 XZ(Vector3 point) => new Vector2(point.x, point.z);
    }
}
