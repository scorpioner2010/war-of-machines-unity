using UnityEngine;

namespace RAV.Scripts.UI.Tree
{
    public sealed class FactionTreeView : MonoBehaviour
    {
        [SerializeField] private RectTransform arrowsLayer;
        [SerializeField] private RectTransform rowsContainer;

        public RectTransform ArrowsLayer => arrowsLayer;
        public RectTransform RowsContainer => rowsContainer;

        private Vector2 _contentSize;

        // The planner centers each row. Scale the whole graph so connectors and cards
        // share one coordinate system, even after a resolution change.
        public void FitGraph(TreeGraphLayout layout, Vector2 nodeSize)
        {
            _contentSize = nodeSize;
            foreach (var placement in layout.Placements.Values)
            {
                Vector2 position = placement.Position;
                _contentSize.x = Mathf.Max(_contentSize.x, 2f * Mathf.Abs(position.x) + nodeSize.x);
                _contentSize.y = Mathf.Max(_contentSize.y, 2f * Mathf.Abs(position.y) + nodeSize.y);
            }

            FitToViewport();
        }

        private void OnRectTransformDimensionsChange() => FitToViewport();

        private void FitToViewport()
        {
            if (_contentSize.x <= 0f || _contentSize.y <= 0f) return;
            var viewport = (RectTransform)transform;
            Rect rect = viewport.rect;
            if (rect.width <= 0f || rect.height <= 0f) return;
            float scale = Mathf.Min(1f, Mathf.Min(rect.width / _contentSize.x, rect.height / _contentSize.y));
            viewport.localScale = new Vector3(scale, scale, 1f);
        }
    }
}
