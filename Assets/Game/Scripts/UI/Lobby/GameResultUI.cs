using System;
using System.Collections.Generic;
using Cysharp.Threading.Tasks;
using RAV.Scripts.Audio;
using RAV.Scripts.API.ServerManagers;
using RAV.Scripts.Diagnostics;
using RAV.Scripts.MenuController;
using RAV.Scripts.Networking.Lobby;
using RAV.Scripts.UI.Localization;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace RAV.Scripts.UI.Lobby
{
    public class GameResultUI : MonoBehaviour
    {
        private const int ResultDisplayDelayMilliseconds = 2000;
        private const int QueuedResultDisplayDelayMilliseconds = 350;
        private const string GoldColor = "#D6B56A";
        private const string OliveColor = "#7C8568";
        private const string LabelColor = "#C1C2B4";
        private const string ValueColor = "#F1EEE2";
        private const string MutedColor = "#8E9583";
        private const string PendingColor = "#D7A85C";
        private const string WinColor = "#86BD6A";
        private const string LoseColor = "#C86B5A";
        private const string DrawColor = "#83A7B8";

        private static GameResultUI _in;
        private static readonly Queue<ResultData> PendingResults = new Queue<ResultData>();
        private static ResultData? _current;
        private static bool _waitingForMainMenu;
        private static bool _showNextScheduled;

        [SerializeField] private TMP_Text summaryText;
        [SerializeField] private Button okButton;

        private bool _wired;

        private struct ResultData
        {
            public string RoomId;
            public string Result;
            public int Kills;
            public int Damage;
            public int XpEarned;
            public int Bolts;
            public int FreeXp;
            public int MmrDelta;
            public bool RewardsAvailable;
        }

        private void Awake()
        {
            _in = this;
            ClientLanguageService.LanguageChanged -= OnLanguageChanged;
            ClientLanguageService.LanguageChanged += OnLanguageChanged;
            EnsureWired();
        }

        private void OnDestroy()
        {
            ClientLanguageService.LanguageChanged -= OnLanguageChanged;

            if (_in == this)
            {
                _in = null;
            }

            _showNextScheduled = false;
            _waitingForMainMenu = false;

            if (okButton != null)
            {
                okButton.onClick.RemoveListener(Close);
            }

            MenuManager.OnEnable -= HandleMenuOpened;
        }

        private void OnLanguageChanged(ClientLanguage language)
        {
            if (summaryText != null && _current.HasValue)
            {
                summaryText.text = BuildSummary(_current.Value);
            }
        }

        public static void Enqueue(
            string roomId,
            string result,
            int kills,
            int damage,
            int xpEarned,
            int bolts,
            int freeXp,
            int mmrDelta,
            bool rewardsAvailable)
        {
            PendingResults.Enqueue(new ResultData
            {
                RoomId = roomId,
                Result = result,
                Kills = kills,
                Damage = damage,
                XpEarned = xpEarned,
                Bolts = bolts,
                FreeXp = freeXp,
                MmrDelta = mmrDelta,
                RewardsAvailable = rewardsAvailable
            });

            GameplayRuntimeDiagnostics.RecordClient(
                "game_result_enqueued_client",
                "room_id", roomId,
                "result", result,
                "kills", kills,
                "damage", damage,
                "rewards_available", rewardsAvailable,
                "pending_count", PendingResults.Count,
                "menu", MenuManager.CurrentType);

            if (MenuManager.CurrentType != MenuType.MainMenu && MenuManager.CurrentType != MenuType.GameResult)
            {
                GameplayRuntimeDiagnostics.RecordClient(
                    "game_result_waiting_for_main_menu_client",
                    "room_id", roomId,
                    "menu", MenuManager.CurrentType,
                    "pending_count", PendingResults.Count);
                WaitForMainMenu();
                return;
            }

            GameResultUI ui = GetOrCreate();
            if (ui == null)
            {
                return;
            }

            ui.ScheduleShowNext(ResultDisplayDelayMilliseconds);
        }

        private static GameResultUI GetOrCreate()
        {
            if (_in != null)
            {
                return _in;
            }

            if (MenuManager.TryGetMenuPresenter(MenuType.GameResult, out GameResultUI ui))
            {
                _in = ui;
                ui.EnsureWired();
                return ui;
            }

            return null;
        }

        private static void WaitForMainMenu()
        {
            _waitingForMainMenu = true;
            MenuManager.OnEnable -= HandleMenuOpened;
            MenuManager.OnEnable += HandleMenuOpened;
        }

        private void EnsureWired()
        {
            if (_wired)
            {
                return;
            }

            if (okButton != null)
            {
                okButton.onClick.RemoveListener(Close);
                okButton.onClick.AddListener(Close);
            }

            _wired = true;
        }

        private static void HandleMenuOpened(MenuType type)
        {
            if (type != MenuType.MainMenu || !_waitingForMainMenu)
            {
                return;
            }

            _waitingForMainMenu = false;
            MenuManager.OnEnable -= HandleMenuOpened;

            GameResultUI ui = GetOrCreate();
            if (ui != null)
            {
                GameplayRuntimeDiagnostics.RecordClient(
                    "game_result_main_menu_ready_client",
                    "pending_count", PendingResults.Count,
                    "menu", MenuManager.CurrentType);
                ui.ScheduleShowNext(ResultDisplayDelayMilliseconds);
            }
        }

        private void TryShowNext()
        {
            if (_current.HasValue)
            {
                return;
            }

            if (PendingResults.Count == 0)
            {
                return;
            }

            if (MenuManager.CurrentType != MenuType.MainMenu && MenuManager.CurrentType != MenuType.GameResult)
            {
                WaitForMainMenu();
                return;
            }

            EnsureWired();
            ResultData data = PendingResults.Dequeue();
            _current = data;

            GameplayRuntimeDiagnostics.RecordClient(
                "game_result_display_started_client",
                "room_id", data.RoomId,
                "result", data.Result,
                "pending_count_after_dequeue", PendingResults.Count,
                "menu_before", MenuManager.CurrentType);

            if (summaryText != null)
            {
                summaryText.text = BuildSummary(data);
            }

            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            MenuManager.OpenMenu(MenuType.GameResult);
        }

        private void Close()
        {
            ResultData? closed = _current;
            _current = null;
            string profileFlowId = closed.HasValue ? Guid.NewGuid().ToString("N") : null;

            if (closed.HasValue)
            {
                GameplayRuntimeDiagnostics.RecordClient(
                    "game_result_closed_client",
                    "flow_id", profileFlowId,
                    "room_id", closed.Value.RoomId,
                    "result", closed.Value.Result,
                    "rewards_available", closed.Value.RewardsAvailable);
            }

            GameplayRuntimeDiagnostics.RecordClient(
                "game_result_close_flow_client",
                "had_result", closed.HasValue,
                "pending_count", PendingResults.Count,
                "menu_before", MenuManager.CurrentType);

            if (closed.HasValue && GameplaySpawner.In != null)
            {
                GameplaySpawner.In.ConfirmGameResultReceivedServerRpc(closed.Value.RoomId);
            }

            if (closed.HasValue && closed.Value.RewardsAvailable)
            {
                SoundCaller.PlayUi(AudioEventNames.UiRewardsReceived);
            }

            ProfileServer.UpdateProfile(profileFlowId);

            if (PendingResults.Count > 0)
            {
                MenuManager.CloseMenu(MenuType.GameResult);
                ScheduleShowNext(QueuedResultDisplayDelayMilliseconds);
                return;
            }

            MenuManager.OpenMenu(MenuType.MainMenu);
        }

        private void ScheduleShowNext(int delayMilliseconds)
        {
            if (_showNextScheduled)
            {
                return;
            }

            _showNextScheduled = true;
            ShowNextDelayed(delayMilliseconds).Forget();
        }

        private async UniTaskVoid ShowNextDelayed(int delayMilliseconds)
        {
            await UniTask.Delay(
                delayMilliseconds,
                DelayType.UnscaledDeltaTime,
                cancellationToken: this.GetCancellationTokenOnDestroy());

            _showNextScheduled = false;
            TryShowNext();
        }

        private void Hide()
        {
            gameObject.SetActive(false);
        }

        private static string FormatResult(string result)
        {
            if (result == "win")
            {
                return ClientLocalizationRuntime.Translate("VICTORY");
            }

            if (result == "draw")
            {
                return ClientLocalizationRuntime.Translate("DRAW");
            }

            return ClientLocalizationRuntime.Translate("DEFEAT");
        }

        private static string BuildSummary(ResultData data)
        {
            string result = FormatResult(data.Result);
            string resultColor = GetResultColor(data.Result);
            string rewardLines;

            if (data.RewardsAvailable)
            {
                rewardLines =
                    BuildValueLine("XP EARNED", data.XpEarned.ToString(), GoldColor) + "\n" +
                    BuildValueLine("BOLTS", data.Bolts.ToString(), GoldColor) + "\n" +
                    BuildValueLine("FREE XP", data.FreeXp.ToString(), GoldColor) + "\n" +
                    BuildValueLine("MMR", FormatSigned(data.MmrDelta), GetMmrColor(data.MmrDelta));
            }
            else
            {
                rewardLines =
                    $"<size=12><color={PendingColor}><b>{ClientLocalizationRuntime.Translate("REWARDS / SYNCHRONIZING")}</b></color></size>\n" +
                    $"<size=11><color={MutedColor}>{ClientLocalizationRuntime.Translate("Close to refresh your profile")}</color></size>\n" +
                    BuildValueLine("XP", "PENDING", PendingColor) + "\n" +
                    BuildValueLine("BOLTS", "PENDING", PendingColor) + "\n" +
                    BuildValueLine("FREE XP", "PENDING", PendingColor) + "\n" +
                    BuildValueLine("MMR", "PENDING", PendingColor);
            }

            return
                $"<align=center><size=24><color={GoldColor}><b>{ClientLocalizationRuntime.Translate("MISSION DEBRIEF")}</b></color></size>\n" +
                $"<size=11><color={OliveColor}>------------------------------</color></size>\n" +
                $"<size=27><color={resultColor}><b>{result}</b></color></size>\n" +
                $"<size=11><color={MutedColor}>{ClientLocalizationRuntime.Translate("BATTLE RESULT")}</color></size>\n\n" +
                $"<size=15><color={GoldColor}><b>{ClientLocalizationRuntime.Translate("REWARDS")}</b></color></size>\n" +
                rewardLines + "\n\n" +
                $"<size=15><color={GoldColor}><b>{ClientLocalizationRuntime.Translate("COMBAT PERFORMANCE")}</b></color></size>\n" +
                BuildValueLine("KILLS", data.Kills.ToString(), ValueColor) + "\n" +
                BuildValueLine("DAMAGE", data.Damage.ToString(), ValueColor) +
                "</align>";
        }

        private static string BuildValueLine(string label, string value, string valueColor)
        {
            string translatedValue = value == "PENDING"
                ? ClientLocalizationRuntime.Translate(value)
                : value;
            return $"<size=14><color={LabelColor}>{ClientLocalizationRuntime.Translate(label)}</color> <color={OliveColor}>:</color> <color={valueColor}><b>{translatedValue}</b></color></size>";
        }

        private static string GetResultColor(string result)
        {
            if (result == "win")
            {
                return WinColor;
            }

            if (result == "draw")
            {
                return DrawColor;
            }

            return LoseColor;
        }

        private static string GetMmrColor(int value)
        {
            if (value > 0)
            {
                return WinColor;
            }

            if (value < 0)
            {
                return LoseColor;
            }

            return ValueColor;
        }

        private static string FormatSigned(int value)
        {
            if (value > 0)
            {
                return "+" + value;
            }

            return value.ToString();
        }
    }
}
