using UnityEngine;

namespace RAV.Scripts.Gameplay.Robots
{
    public static class VehicleScaleUtility
    {
        private const float MinimumScale = 0.0001f;

        public static float GetUniformScale(Transform vehicleTransform)
        {
            if (vehicleTransform == null)
            {
                return 1f;
            }

            float scale = Mathf.Abs(vehicleTransform.lossyScale.x);
            return IsFinite(scale) && scale > MinimumScale ? scale : 1f;
        }

        public static float ScaleWorldLength(Transform vehicleTransform, float value)
        {
            return value * GetUniformScale(vehicleTransform);
        }

        public static Vector3 ScaleWorldVector(Transform vehicleTransform, Vector3 value)
        {
            return value * GetUniformScale(vehicleTransform);
        }

        private static bool IsFinite(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value);
        }
    }
}
