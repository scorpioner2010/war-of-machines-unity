using System;
using RAV.Scripts.Core.Resources;
using RAV.Scripts.Gameplay.Robots;
using UnityEngine;

namespace RAV.Scripts.UI.HUD
{
    public static class VehicleIconResolver
    {
        public static Sprite Resolve(VehicleRoot target)
        {
            return Resolve(target, GameResourceManager.GetIcon);
        }

        public static Sprite Resolve(VehicleRoot target, Func<string, Sprite> iconLookup)
        {
            if (target == null || iconLookup == null)
            {
                return null;
            }

            VehicleRuntimeStats stats = target.RuntimeStats;
            if (stats == null || string.IsNullOrWhiteSpace(stats.Code))
            {
                return null;
            }

            return iconLookup(stats.Code);
        }
    }
}
