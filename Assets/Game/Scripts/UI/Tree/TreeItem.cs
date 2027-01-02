using System.Globalization;
using RAV.Scripts.Networking.Lobby;
using RAV.Scripts.UI.Localization;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace RAV.Scripts.UI.Tree
{
    public class TreeItem : MonoBehaviour
    {
        public Button button;
        public TMP_Text vehicleName;
        public TMP_Text level;
        public TMP_Text priceValue;
        public GameObject priceText;
        public CanvasGroup priceValueCanvasGroup;
        public CanvasGroup priceTextCanvasGroup;
        public TMP_Text expValue;
        public GameObject expText;
        public CanvasGroup expValueCanvasGroup;
        public CanvasGroup expTextCanvasGroup;
        public Image image;
        public VehicleClass vehicleType;
        public GameObject isClose;
        public CanvasGroup isCloseCanvasGroup;
        public GameObject isHave;
        public CanvasGroup isHaveCanvasGroup;
        public GameObject isSelect;
        public CanvasGroup canvasGroup;
        public RectTransform rectTransform;

        [SerializeField] private TMP_Text status;
        [SerializeField] private Image stateIcon;
        [SerializeField] private Sprite hangar, combat, researched, research, locked;
        [SerializeField] private Image statusBand;

        [SerializeField] private Image currencyIcon, xpIcon;
        [SerializeField] private Sprite adamantIcon, boltIcon;
        public bool IsPremium { get; private set; }
        public VehicleResearchStatus Status { get; private set; }

        public void ApplyVisualState(VehicleResearchProgress progress)
        {
            Status = progress.Status;
            IsPremium = progress.Premium;
            if (currencyIcon != null) currencyIcon.sprite = IsPremium ? adamantIcon : boltIcon;
            if (xpIcon != null) xpIcon.enabled = !IsPremium;
            var info = new VehicleCardInfo(progress);
            image.color = info.Hidden ? Color.black :
                progress.Status == VehicleResearchStatus.LockedByResearch
                    ? new Color32(161, 171, 177, 255) : Color.white;
            priceValue.text = info.Bolts;
            expValue.text = info.Xp;
            status.text = info.Label;
            status.color = info.Tint;
            statusBand.color = new Color(info.Tint.r, info.Tint.g, info.Tint.b, 0.11f);
            stateIcon.sprite = progress.Status switch
            {
                VehicleResearchStatus.Owned => info.InBattle ? combat : hangar,
                VehicleResearchStatus.AvailableToBuy => researched,
                VehicleResearchStatus.AvailableToResearch => research,
                _ => locked
            };
        }

        public void SetSelected(bool selected)
        {
            if (isSelect != null) isSelect.SetActive(selected);
        }
    }

    internal readonly struct VehicleCardInfo
    {
        public readonly bool Hidden, InBattle;
        public readonly string Label, Xp, Bolts;
        public readonly Color Tint;

        internal static string PremiumText(string en, string ua, string ru) => ClientLanguageService.Current switch
        {
            ClientLanguage.Ukrainian => ua,
            ClientLanguage.Russian => ru,
            _ => en
        };

        public VehicleCardInfo(VehicleResearchProgress p)
        {
            Hidden = p.Status == VehicleResearchStatus.Hidden;
            InBattle = p.Status == VehicleResearchStatus.Owned && p.Node != null
                && BattleSessionClientState.IsLocked(p.Node.id);
            Xp = Hidden ? "-" : p.HasVariableResearchPrice
                ? Format("from {0}", Number(p.RequiredXp)) : Number(p.RequiredXp);
            Bolts = Hidden || p.Vehicle == null ? "-" : Number(p.PurchaseCost);
            if (p.Premium && !Hidden)
            {
                Xp = "PREMIUM";
                Bolts = Number(VehicleResearchProgress.PremiumPrice);
                if (!p.IsOwned)
                {
                    Label = PremiumText("Adamant", "Адамант", "Адамант");
                    Tint = new Color32(255, 198, 83, 255);
                    return;
                }
            }
            (string key, Color32 tint) = p.Status switch
            {
                VehicleResearchStatus.Owned when InBattle => ("In combat", new Color32(255, 157, 112, 255)),
                VehicleResearchStatus.Owned => ("In hangar", new Color32(130, 231, 183, 255)),
                VehicleResearchStatus.AvailableToBuy => ("Researched", new Color32(135, 207, 252, 255)),
                VehicleResearchStatus.AvailableToResearch => ("Ready to research", new Color32(255, 198, 106, 255)),
                VehicleResearchStatus.LockedByResearch => ("Not researched", new Color32(208, 215, 218, 255)),
                _ => ("Unavailable", new Color32(168, 176, 180, 255))
            };
            Label = ClientLocalizationRuntime.Translate(key);
            Tint = tint;
        }

        public string Hint(VehicleResearchProgress p)
        {
            if (p.Premium && !p.IsOwned)
                return p.MissingAdamant > 0
                    ? PremiumText("Adamant needed", "Бракує адаманту", "Не хватает адаманта") + "  " + Number(p.MissingAdamant)
                    : PremiumText("Adamant only", "Лише за адамант", "Только за адамант");
            var source = p.PredecessorName == "previous vehicle" || string.IsNullOrEmpty(p.PredecessorName)
                ? ClientLocalizationRuntime.Translate("previous vehicle") : p.PredecessorName;
            switch (p.Status)
            {
                case VehicleResearchStatus.Owned:
                    return ClientLocalizationRuntime.Translate(InBattle
                        ? "Purchased. Available after battle" : "Purchased and in your hangar");
                case VehicleResearchStatus.AvailableToBuy:
                    if (p.Vehicle == null) return ClientLocalizationRuntime.Translate("Price unavailable");
                    return p.MissingBolts > 0 ? Format("Short by {0} bolts", Number(p.MissingBolts))
                        : ClientLocalizationRuntime.Translate("Not in hangar");
                case VehicleResearchStatus.LockedByResearch:
                    return p.PredecessorVehicleId <= 0 ? Format("First acquire {0}", source)
                        : Format("Need {0} XP on {1}", Number(p.MissingXp), source);
                case VehicleResearchStatus.AvailableToResearch:
                    return Format("Spend {0} XP from {1}", Number(p.RequiredXp), source);
                default:
                    return string.Empty;
            }
        }

        internal static string Number(int n) => n.ToString("N0", CultureInfo.InvariantCulture).Replace(",", " ");
        private static string Format(string key, params object[] args) =>
            string.Format(ClientLocalizationRuntime.Translate(key), args);
    }
}
