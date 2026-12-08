using UnityEngine;

namespace RAV.Scripts.ScriptableObjects
{
    [CreateAssetMenu(fileName = "LocalGameSettings", menuName = "RAV/Configuration/Local Game Settings")]
    public sealed class LocalGameSettings : ScriptableObject
    {
        [Header("Matchmaking")]
        [Tooltip("Target number of participants in a local match.")]
        [Min(1)]
        public int maxPlayers = 20;

        [Tooltip("How many seconds local matchmaking waits before starting the match.")]
        [Min(1)]
        public int matchmakingSearchSeconds = 1;

        [Tooltip("Fill the remaining local match slots with bots after the search timer expires.")]
        public bool botsEnabled = true;

        [Header("Battle Start")]
        [Tooltip("Number shown in the pre-battle countdown.")]
        [Min(1)]
        public int battleStartCountdownSeconds = 1;

        [Tooltip("Delay between hiding the loading screen and showing the first countdown number.")]
        [Min(0f)]
        public float battleStartDelaySeconds = 0.5f;

        [Tooltip("How long each countdown number remains visible.")]
        [Min(0.1f)]
        public float battleCountdownTickIntervalSeconds = 1f;

        [Header("Battle")]
        [Tooltip("Maximum duration of a local battle in seconds.")]
        [Min(1f)]
        public float battleDurationSeconds = 600f;

        private void OnValidate()
        {
            maxPlayers = Mathf.Max(1, maxPlayers);
            matchmakingSearchSeconds = Mathf.Max(1, matchmakingSearchSeconds);
            battleStartCountdownSeconds = Mathf.Max(1, battleStartCountdownSeconds);
            battleStartDelaySeconds = Mathf.Max(0f, battleStartDelaySeconds);
            battleCountdownTickIntervalSeconds = Mathf.Max(0.1f, battleCountdownTickIntervalSeconds);
            battleDurationSeconds = Mathf.Max(1f, battleDurationSeconds);
        }
    }
}
