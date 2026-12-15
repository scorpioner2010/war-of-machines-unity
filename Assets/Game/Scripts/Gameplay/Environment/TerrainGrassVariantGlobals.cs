using UnityEngine;

namespace RAV.Scripts.Gameplay.Grass
{
    internal static class TerrainGrassVariantGlobals
    {
        internal const float GrassHeight = 1.9f;
        internal const float BendDistance = 0.95f;
        internal const float BendStrength = 0.85f;
        internal const float FlattenAmount = 0.95f;
        internal const float DefaultBendDuration = 0.4f;
        internal const float DefaultRecoveryDuration = 2f;

        internal static void Activate(int mode)
        {
            Shader.SetGlobalFloat("_RAV_GrassVariantMode", mode);
            Shader.SetGlobalFloat("_RAV_GrassInteractionBendDistance", BendDistance);
            Shader.SetGlobalFloat("_RAV_GrassInteractionBendStrength", BendStrength);
            Shader.SetGlobalFloat("_RAV_GrassInteractionFlattenAmount", FlattenAmount);
            Shader.SetGlobalFloat("_RAV_GrassInteractionGrassHeight", GrassHeight);
            Shader.SetGlobalFloat("_RAV_GrassInteractionCount", 0f);
        }

        internal static void Clear()
        {
            Shader.SetGlobalFloat("_RAV_GrassVariantMode", 0f);
            Shader.SetGlobalFloat("_RAV_GrassInteractionCount", 0f);
            Shader.SetGlobalFloat("_RAV_RT_Count", 0f);
            Shader.SetGlobalFloat("_RAV_CS_Count", 0f);
            Shader.SetGlobalFloat("_RAV_SB_Count", 0f);
            Shader.SetGlobalFloat("_RAV_RT_DebugPressure", 0f);
            Shader.SetGlobalFloat("_RAV_CS_DebugPressure", 0f);
            Shader.SetGlobalFloat("_RAV_SB_DebugPressure", 0f);
            Shader.SetGlobalFloat("_RAV_CPU_DebugPressure", 0f);
            Shader.SetGlobalFloat("_RAV_BLADE_DebugPressure", 0f);
            Shader.SetGlobalTexture("_RAV_RT_Field", Texture2D.blackTexture);
            Shader.SetGlobalTexture("_RAV_CS_Field", Texture2D.blackTexture);
            Shader.SetGlobalTexture("_RAV_CPU_Field", Texture2D.blackTexture);
        }
    }
}
