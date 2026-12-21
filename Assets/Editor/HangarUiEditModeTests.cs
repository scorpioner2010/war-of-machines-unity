using NUnit.Framework;
using RAV.Scripts.UI.Localization;
using RAV.Scripts.UI.MainMenu;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

public sealed class HangarUiEditModeTests
{
    private const string Prefabs = "Assets/Game/Content/UI/Prefabs/MainMenu/";

    [TestCase(true)]
    [TestCase(false)]
    public void BattleStatusReplacesSelectionOrSaleUntilUnlocked(bool selected)
    {
        var slot = Object.Instantiate(AssetDatabase.LoadAssetAtPath<VehicleSlotView>(Prefabs + "VehicleSlot.prefab"));
        try
        {
            var item = Object.Instantiate(AssetDatabase.LoadAssetAtPath<VehicleItemView>(Prefabs + "Vehicle.prefab"), slot.transform);
            var data = new VehicleSlotVehicleData { VehicleId = 12, Name = "ARGUS-7B", IsSelected = selected };
            int selections = 0;
            int sales = 0;
            slot.PlaceVehicle(item, data, _ => selections++, _ => sales++);

            var status = item.transform.Find("BattleStatus").GetComponent<TMP_Text>();
            var marker = item.transform.Find("isSelect").gameObject;
            var sale = item.transform.Find("ButtonSell").GetComponent<Button>();
            var button = slot.GetComponent<Button>();
            Assert.IsFalse(status.gameObject.activeSelf);
            slot.SetBattleLocked(true);
            Assert.IsTrue(status.gameObject.activeSelf);
            Assert.AreEqual(ClientLocalizationRuntime.Translate("IN BATTLE"), status.text);
            Assert.IsFalse(marker.activeSelf);
            Assert.IsFalse(sale.gameObject.activeSelf);
            Assert.IsFalse(button.interactable);
            button.onClick.Invoke();
            sale.onClick.Invoke();
            Assert.AreEqual(0, selections);
            Assert.AreEqual(0, sales);

            slot.SetBattleLocked(false);
            Assert.IsFalse(status.gameObject.activeSelf);
            Assert.AreEqual(selected, marker.activeSelf);
            Assert.AreEqual(!selected, sale.gameObject.activeSelf);
            Assert.AreEqual(!selected, button.interactable);
            button.onClick.Invoke();
            sale.onClick.Invoke();
            Assert.AreEqual(selected ? 0 : 1, selections);
            Assert.AreEqual(selected ? 0 : 1, sales);
        }
        finally
        {
            Object.DestroyImmediate(slot.gameObject);
        }
    }

    [TestCase("IN BATTLE", "У БОЮ", "В БОЮ")]
    [TestCase("High", "Висока", "Высокое")]
    [TestCase("Miss", "Промах", "Промах")]
    [TestCase("NoPenetration", "Не пробито", "Не пробито")]
    [TestCase("DAMAGE", "ШКОДА", "УРОН")]
    [TestCase("NO BATTLE HISTORY", "БОЇВ ЩЕ НЕ БУЛО", "БОЁВ ПОКА НЕ БЫЛО")]
    public void DisplayLabelsSwitchLanguages(string key, string ukrainian, string russian)
    {
        Assert.AreEqual(ukrainian, ClientLocalizationRuntime.Translate(key, ClientLanguage.Ukrainian));
        Assert.AreEqual(russian, ClientLocalizationRuntime.Translate(ukrainian, ClientLanguage.Russian));
        Assert.AreEqual(key, ClientLocalizationRuntime.Translate(russian, ClientLanguage.English));
    }
}
