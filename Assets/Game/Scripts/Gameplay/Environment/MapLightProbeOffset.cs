using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace RAV.Scripts.Gameplay.MapPresentation
{
    // Probe positions are baked in scene coordinates and do not follow root transforms.
    public static class MapLightProbeOffset
    {
        public static void Translate(Scene scene, Vector3 offset)
        {
            if (offset == Vector3.zero || SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
                return;
            var probes = LightProbes.GetInstantiatedLightProbesForScene(scene);
            if (!probes) return;
            Vector3[] positions = probes.GetPositionsSelf();
            if (positions.Length == 0) return;
            for (int i = 0; i < positions.Length; i++)
                positions[i] += offset;
            probes.SetPositionsSelf(positions, true);
            LightProbes.TetrahedralizeAsync();
        }
    }
}
