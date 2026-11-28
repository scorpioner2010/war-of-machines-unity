using RAV.Scripts.Gameplay.Robots;
using RAV.Scripts.UI.HUD;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UI;

namespace RAV.Editor.Tests
{
    public sealed class VehicleStatusIconEditModeTests
    {
        [Test]
        public void ResolverUsesSelectedRuntimeVehicleCode()
        {
            GameObject vehicleObject = new GameObject("VehicleIconResolverVehicle");
            Sprite expectedIcon = Sprite.Create(Texture2D.whiteTexture, new Rect(0f, 0f, 1f, 1f), Vector2.one * 0.5f);
            try
            {
                VehicleRoot vehicleRoot = vehicleObject.AddComponent<VehicleRoot>();
                vehicleRoot.ApplyRuntimeStats(new VehicleRuntimeStats
                {
                    VehicleId = 7,
                    Code = "selected_robot"
                });

                Sprite resolvedIcon = VehicleIconResolver.Resolve(
                    vehicleRoot,
                    code => code == "selected_robot" ? expectedIcon : null);

                Assert.AreSame(expectedIcon, resolvedIcon);
            }
            finally
            {
                Object.DestroyImmediate(expectedIcon);
                Object.DestroyImmediate(vehicleObject);
            }
        }

        [Test]
        public void HealthBarClearsIconWhenSelectionIsUnavailable()
        {
            GameObject panelObject = new GameObject("VehicleStatusPanel");
            GameObject iconObject = new GameObject("iconVehicle");
            iconObject.transform.SetParent(panelObject.transform);
            Sprite icon = Sprite.Create(Texture2D.whiteTexture, new Rect(0f, 0f, 1f, 1f), Vector2.one * 0.5f);
            try
            {
                Image image = iconObject.AddComponent<Image>();
                HealthBar healthBar = panelObject.AddComponent<HealthBar>();
                healthBar.vehicleIcon = image;
                healthBar.SetVehicleIcon(icon);
                healthBar.SetVehicleIcon((VehicleRoot)null);

                Assert.IsNull(image.sprite);
                Assert.IsFalse(image.enabled);
                Assert.IsFalse(iconObject.activeSelf);
            }
            finally
            {
                Object.DestroyImmediate(icon);
                Object.DestroyImmediate(panelObject);
            }
        }
    }
}
