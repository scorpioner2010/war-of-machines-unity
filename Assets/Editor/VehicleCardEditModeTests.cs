using NUnit.Framework;
using RAV.Scripts.API;
using RAV.Scripts.API.Models;
using RAV.Scripts.UI.Localization;
using RAV.Scripts.UI.Tree;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace RAV.Editor.Tests
{
    public sealed class VehicleCardEditModeTests
    {
        private const string Prefab = "Assets/Game/Content/UI/Prefabs/Tree/TreeItem.prefab";
        private readonly VehicleNode _node = new VehicleNode { id = 2, isVisible = true };
        private readonly VehicleLite _vehicle = new VehicleLite { id = 2, isVisible = true, purchaseCost = 152000 };
        private readonly VehicleEdge _edge = new VehicleEdge { fromId = 1, toId = 2, requiredXp = 12450 };

        private VehicleResearchProgress Resolve(PlayerProfile profile, params VehicleEdge[] edges)
        {
            return new VehicleResearchProgressResolver(profile, new VehicleGraph { edges = edges },
                new[] { _vehicle }).Resolve(_node);
        }

        [TestCase(499, 1)]
        [TestCase(500, 0)]
        public void PremiumCardUsesOnlyAdamant(int balance, int missing)
        {
            var node = new VehicleNode { id = 50, code = "nv_l2_bastion", level = 2, isVisible = true };
            var profile = new PlayerProfile { adamant = balance, bolts = missing * 100000 };
            var result = new VehicleResearchProgressResolver(profile, new VehicleGraph(),
                new[] { new VehicleLite { id = 50, code = node.code, isVisible = false } }).Resolve(node);
            Assert.AreEqual(VehicleResearchStatus.AvailableToBuy, result.Status);
            Assert.AreEqual(missing, result.MissingAdamant);
            Assert.IsFalse(result.IsResearchUnlocked);
            var instance = Object.Instantiate(AssetDatabase.LoadAssetAtPath<TreeItem>(Prefab));
            try
            {
                instance.ApplyVisualState(result);
                Assert.AreEqual("500", instance.priceValue.text);
                Assert.AreEqual("Adamant", instance.transform.Find("Bolt").GetComponent<Image>().sprite.name);
            }
            finally { Object.DestroyImmediate(instance.gameObject); }
        }

        [Test]
        public void TreeUsesLandscapeNodes()
        {
            var card = AssetDatabase.LoadAssetAtPath<TreeItem>(Prefab);
            Assert.AreEqual(new Vector2(284f, 100f), ((RectTransform)card.transform).sizeDelta);
        }

        [Test]
        public void ResearchPurchaseAndSaleRetainBothPrices()
        {
            var profile = new PlayerProfile { bolts = 151000 };
            var source = new OwnedVehicleDto { vehicleId = 1, name = "N-17", xp = 12449 };
            profile.ownedVehicles = new[] { source };
            TreeItem item = Object.Instantiate(AssetDatabase.LoadAssetAtPath<TreeItem>(Prefab));
            try
            {
                void Check(VehicleResearchStatus status, string label, string sprite)
                {
                    var progress = Resolve(profile, _edge);
                    Assert.AreEqual(status, progress.Status);
                    item.ApplyVisualState(progress);
                    item.SetSelected(false);
                    Assert.AreEqual("12 450", item.expValue.text);
                    Assert.AreEqual("152 000", item.priceValue.text);
                    Assert.IsTrue(item.expValue.gameObject.activeInHierarchy && item.priceValue.gameObject.activeInHierarchy);
                    Assert.AreEqual(ClientLocalizationRuntime.Translate(label),
                        item.transform.Find("Status").GetComponent<TMP_Text>().text);
                    Assert.AreEqual(sprite, item.transform.Find("IsHave").GetComponent<Image>().sprite.name);
                    Assert.IsFalse(item.isSelect.activeSelf);
                    item.SetSelected(true);
                    Assert.IsTrue(item.isSelect.activeSelf);
                }

                Check(VehicleResearchStatus.LockedByResearch, "Not researched", "Lock");
                source.xp++;
                Check(VehicleResearchStatus.AvailableToResearch, "Ready to research", "Inspect");
                source.xp = 0;
                profile.researchedVehicles = new[] { new ResearchedVehicleDto { vehicleId = 2 } };
                Check(VehicleResearchStatus.AvailableToBuy, "Researched", "Tick");
                Assert.AreEqual(1000, Resolve(profile, _edge).MissingBolts);
                profile.bolts = 152000;
                Assert.Zero(Resolve(profile, _edge).MissingBolts);
                profile.ownedVehicles = new[] { new OwnedVehicleDto { vehicleId = 2 } };
                Check(VehicleResearchStatus.Owned, "In hangar", "Hangar");
                profile.ownedVehicles = null;
                Check(VehicleResearchStatus.AvailableToBuy, "Researched", "Tick");
            }
            finally { Object.DestroyImmediate(item.gameObject); }
        }

        [Test]
        public void AlternativeResearchPathsUseOwnedPredecessorThenDisplayCatalogMinimum()
        {
            var other = new VehicleEdge { fromId = 3, toId = 2, requiredXp = 500 };
            var profile = new PlayerProfile { ownedVehicles = new[] { new OwnedVehicleDto { vehicleId = 1, xp = 1000 } } };
            foreach (var edges in new[] { new[] { other, _edge }, new[] { _edge, other } })
            {
                var locked = Resolve(profile, edges);
                Assert.AreEqual(1, locked.PredecessorVehicleId);
                Assert.AreEqual(11450, locked.MissingXp);
            }
            profile.ownedVehicles = new[] { new OwnedVehicleDto { vehicleId = 2 } };
            var owned = Resolve(profile, _edge, other);
            Assert.IsTrue(owned.HasVariableResearchPrice);
            Assert.AreEqual(500, owned.RequiredXp);
        }

        [Test]
        public void MissingCatalogPriceAndHiddenNodesDoNotAdvertiseFreeVehicles()
        {
            var item = Object.Instantiate(AssetDatabase.LoadAssetAtPath<TreeItem>(Prefab));
            try
            {
                item.ApplyVisualState(new VehicleResearchProgressResolver(null, null, null).Resolve(_node));
                Assert.AreEqual("-", item.priceValue.text);
                item.ApplyVisualState(new VehicleResearchProgress { Status = VehicleResearchStatus.Hidden });
                Assert.AreEqual("-", item.expValue.text);
                Assert.AreEqual("-", item.priceValue.text);
                Assert.AreEqual("Lock", item.transform.Find("IsHave").GetComponent<Image>().sprite.name);
            }
            finally { Object.DestroyImmediate(item.gameObject); }
        }
    }
}
