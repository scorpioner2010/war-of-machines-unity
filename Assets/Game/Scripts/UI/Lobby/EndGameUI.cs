using RAV.Scripts.Audio;
using RAV.Scripts.Diagnostics;
using RAV.Scripts.MenuController;
using RAV.Scripts.Networking.Lobby;
using RAV.Scripts.UI.Localization;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace RAV.Scripts.UI.Lobby
{
    public class EndGameUI : MonoBehaviour
    {
        private const string ModeText = "TEAM BATTLE";
        private const string GoldColor = "#D6B56A";
        private const string OliveColor = "#7C8568";
        private const string LabelColor = "#C1C2B4";
        private const string ValueColor = "#F1EEE2";
        private const string MutedColor = "#8E9583";
        private const string WinColor = "#86BD6A";
        private const string LoseColor = "#C86B5A";
        private const string DrawColor = "#83A7B8";
        private const string UnknownMapText = "UNKNOWN MAP";
        private const string VictoryText = "VICTORY";
        private const string DefeatText = "DEFEAT";
        private const string DrawText = "DRAW";

        private static EndGameUI _in;
        private static EndGameResult? _pendingResult;
        private static EndGameSnapshot? _pendingSnapshot;

        [SerializeField] private TMP_Text status;
        [SerializeField] private Button okButton;

        private struct EndGameSnapshot
        {
            public string MapName;
            public int DurationSeconds;
            public int TeamAScore;
            public int TeamBScore;
        }

        private void Awake()
        {
            _in = this;
            ClientLanguageService.LanguageChanged -= OnLanguageChanged;
            ClientLanguageService.LanguageChanged += OnLanguageChanged;

            if (_pendingResult.HasValue)
            {
                SetResult(_pendingResult.Value, _pendingSnapshot ?? default(EndGameSnapshot));
            }

            if (okButton != null)
            {
                okButton.onClick.AddListener(ReturnToMainMenu);
            }
        }

        private void OnDestroy()
        {
            ClientLanguageService.LanguageChanged -= OnLanguageChanged;

            if (okButton != null)
            {
                okButton.onClick.RemoveListener(ReturnToMainMenu);
            }
        }

        private void OnLanguageChanged(ClientLanguage language)
        {
            if (status != null && _pendingResult.HasValue)
            {
                status.text = BuildSummary(_pendingResult.Value, _pendingSnapshot ?? default(EndGameSnapshot));
            }
        }

        public static void Show(
            EndGameResult result,
            string mapName,
            int durationSeconds,
            int teamAScore,
            int teamBScore)
        {
            EndGameSnapshot snapshot = new EndGameSnapshot
            {
                MapName = mapName,
                DurationSeconds = durationSeconds,
                TeamAScore = teamAScore,
                TeamBScore = teamBScore
            };

            _pendingResult = result;
            _pendingSnapshot = snapshot;
            GameplayRuntimeDiagnostics.RecordClient(
                "end_game_ui_show_requested_client",
                "result", result,
                "map", mapName,
                "duration_seconds", durationSeconds,
                "team_a_score", teamAScore,
                "team_b_score", teamBScore,
                "menu", MenuManager.CurrentType,
                "presenter_available", _in != null);
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;

            if (_in == null)
            {
                return;
            }

            _in.SetResult(result, snapshot);
        }

        private void SetResult(EndGameResult result, EndGameSnapshot snapshot)
        {
            GameplayRuntimeDiagnostics.RecordClient(
                "end_game_ui_result_applied_client",
                "result", result,
                "map", snapshot.MapName,
                "duration_seconds", snapshot.DurationSeconds,
                "team_a_score", snapshot.TeamAScore,
                "team_b_score", snapshot.TeamBScore,
                "menu", MenuManager.CurrentType);
            if (result == EndGameResult.Win)
            {
                SoundCaller.PlayUi(AudioEventNames.UiVictory);
            }
            else if (result == EndGameResult.Lose)
            {
                SoundCaller.PlayUi(AudioEventNames.UiDefeat);
            }

            if (status != null)
            {
                status.text = BuildSummary(result, snapshot);
                status.color = Color.white;
            }
        }

        private static string BuildSummary(EndGameResult result, EndGameSnapshot snapshot)
        {
            string outcome = FormatResult(result);
            string outcomeColor = GetResultColor(result);
            string mode = ClientLocalizationRuntime.Translate(ModeText);

            return
                $"<align=center><size=30><color={GoldColor}><b>{ClientLocalizationRuntime.Translate("BATTLE COMPLETE")}</b></color></size>\n" +
                $"<size=28><color={outcomeColor}><b>{outcome}</b></color></size>\n" +
                $"<size=10><color={OliveColor}>------------------------------</color></size>\n" +
                $"<size=11><color={MutedColor}>{ClientLocalizationRuntime.Translate("TACTICAL SNAPSHOT")}</color></size>\n" +
                BuildSnapshotLine("MAP", FormatMapName(snapshot.MapName)) + "\n" +
                BuildSnapshotLine("MODE", mode) + "\n" +
                BuildSnapshotLine("DURATION", FormatDuration(snapshot.DurationSeconds)) + "\n" +
                BuildSnapshotLine("TEAM SCORE", FormatTeamScore(snapshot.TeamAScore, snapshot.TeamBScore)) +
                "</align>";
        }

        private static string BuildSnapshotLine(string label, string value)
        {
            return $"<size=14><color={LabelColor}>{ClientLocalizationRuntime.Translate(label)}</color> <color={OliveColor}>:</color> <color={ValueColor}><b>{value}</b></color></size>";
        }

        private static string FormatResult(EndGameResult result)
        {
            if (result == EndGameResult.Win)
            {
                return ClientLocalizationRuntime.Translate(VictoryText);
            }

            if (result == EndGameResult.Lose)
            {
                return ClientLocalizationRuntime.Translate(DefeatText);
            }

            return ClientLocalizationRuntime.Translate(DrawText);
        }

        private static string GetResultColor(EndGameResult result)
        {
            if (result == EndGameResult.Win)
            {
                return WinColor;
            }

            if (result == EndGameResult.Lose)
            {
                return LoseColor;
            }

            return DrawColor;
        }

        private static string FormatMapName(string mapName)
        {
            if (string.IsNullOrWhiteSpace(mapName))
            {
                return ClientLocalizationRuntime.Translate(UnknownMapText);
            }

            return mapName.Replace("_", " ").Replace("-", " ").ToUpperInvariant();
        }

        private static string FormatDuration(int durationSeconds)
        {
            int safeSeconds = Mathf.Max(0, durationSeconds);
            int minutes = safeSeconds / 60;
            int seconds = safeSeconds % 60;
            return $"{minutes:00}:{seconds:00}";
        }

        private static string FormatTeamScore(int teamAScore, int teamBScore)
        {
            return $"{Mathf.Max(0, teamAScore)}  -  {Mathf.Max(0, teamBScore)}";
        }

        private void ReturnToMainMenu()
        {
            GameplayRuntimeDiagnostics.RecordClient(
                "end_game_ui_return_to_main_menu_client",
                "menu", MenuManager.CurrentType,
                "pending_result", _pendingResult.HasValue);
            MenuManager.CloseMenu(MenuType.EndGame);

            if (GameplaySpawner.In != null)
            {
                GameplaySpawner.In.ReturnToMainMenu();
            }
            else
            {
                MenuManager.OpenMenu(MenuType.MainMenu);
            }
        }
    }
}
