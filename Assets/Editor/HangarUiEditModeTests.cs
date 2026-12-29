using System.Linq;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine.SceneManagement;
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

    [Test]
    public void ClientCaptionsReserveSpaceForBordersAndHeadingDividers()
    {
        const string path = "Assets/Game/Scenes/Client.unity";
        var scene = SceneManager.GetSceneByPath(path);
        bool opened = !scene.isLoaded;
        if (opened)
            scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Additive);

        try
        {
            var canvas = scene.GetRootGameObjects()
                .SelectMany(root => root.GetComponentsInChildren<Canvas>(true))
                .Single(c => c.transform.Find("Auth/AnimationPanel/ButtonRegister")).transform;
            foreach (string name in new[] { "ButtonLogin", "ButtonRegister" })
            {
                var button = canvas.Find("Auth/AnimationPanel/" + name).GetComponent<Image>();
                Assert.AreEqual(Image.Type.Sliced, button.type, name);
                CheckCaption(button.GetComponentInChildren<TMP_Text>(true), button.rectTransform);
            }

            var password = canvas.Find("Auth/AnimationPanel/InputFieldPassword").GetComponent<TMP_InputField>();
            Assert.AreEqual(TMP_InputField.InputType.Password, password.inputType);

            // Opaque skins must stay behind the scrollable roster, health fill and map.
            void AssertBehind(string parent, string background, string content)
            {
                var host = canvas.Find(parent);
                Assert.Less(host.Find(background).GetSiblingIndex(), host.Find(content).GetSiblingIndex(), parent);
            }

            AssertBehind("ProfileStatisticsPopup/ProfileStatisticsWindow", "StatsB2", "RobotsPlayedPanel");
            const string hud = "GameplayHUD/GameplayHudContent/";
            AssertBehind(hud + "GameplayHudPanels/VehicleStatusPanel/Hp", "backgroundHp2", "barHp");
            AssertBehind(hud + "MiniMapRoot", "BorderImage", "SquareMask");

            var panel = canvas.Find("RightInfoPanel");
            void CheckHeading(string column, string divider)
            {
                var title = panel.Find(column + "/Name/Text").GetComponent<TMP_Text>();
                var line = (RectTransform)panel.Find("Lines/" + divider);
                float right = line.InverseTransformPoint(title.rectTransform.TransformPoint(
                    new Vector3(title.rectTransform.rect.xMax, 0))).x;
                Assert.LessOrEqual(right + 6f, line.rect.xMin, column);
            }

            CheckHeading("LaftUp", "Image");
            CheckHeading("LaftDown", "Image (16)");
            CheckHeading("RightDown", "Image (1)");

            foreach (string reticle in new[] { "CrosshairType1", "CrosshairType2" })
            {
                var scope = canvas.Find("GameplayHUD/GameplayHudContent/" + reticle);
                foreach (string label in new[] { "Back/AimStatus", "Back/ReloadStatusText", "Back2/IsPenetration" })
                {
                    var caption = scope.Find(label).GetComponent<TMP_Text>();
                    CheckCaption(caption, (RectTransform)caption.transform.parent.Find("Back"));
                }
            }
        }
        finally
        {
            if (opened)
                EditorSceneManager.CloseScene(scene, true);
        }
    }

    private static void CheckCaption(TMP_Text caption, RectTransform frame)
    {
        Assert.IsTrue(caption.enableAutoSizing, caption.name);
        Assert.AreEqual(TextWrappingModes.NoWrap, caption.textWrappingMode, caption.name);
        var corners = new Vector3[4];
        caption.rectTransform.GetWorldCorners(corners);
        foreach (var corner in corners)
        {
            Vector3 point = frame.InverseTransformPoint(corner);
            Assert.LessOrEqual(Mathf.Abs(point.x) + 12f, frame.rect.width / 2f, caption.name);
            Assert.LessOrEqual(Mathf.Abs(point.y) + 6f, frame.rect.height / 2f, caption.name);
        }
    }


    [TestCase("IN BATTLE", "У БОЮ", "В БОЮ")]
    [TestCase("High", "Висока", "Высокое")]
    [TestCase("Miss", "Промах", "Промах")]
    [TestCase("No penetration", "Не пробито", "Не пробито")]
    [TestCase("DAMAGE", "ШКОДА", "УРОН")]
    [TestCase("NO BATTLE HISTORY", "БОЇВ ЩЕ НЕ БУЛО", "БОЁВ ПОКА НЕ БЫЛО")]
    [TestCase("Choose vehicle", "Оберіть машину", "Выберите машину")]
    public void DisplayLabelsSwitchLanguages(string key, string ukrainian, string russian)
    {
        Assert.AreEqual(ukrainian, ClientLocalizationRuntime.Translate(key, ClientLanguage.Ukrainian));
        Assert.AreEqual(russian, ClientLocalizationRuntime.Translate(ukrainian, ClientLanguage.Russian));
        Assert.AreEqual(key, ClientLocalizationRuntime.Translate(russian, ClientLanguage.English));
    }
}
