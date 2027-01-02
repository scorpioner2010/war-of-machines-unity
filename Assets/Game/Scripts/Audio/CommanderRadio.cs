using RAV.Scripts.UI.Localization;
using UnityEngine;

namespace RAV.Scripts.Audio
{
    internal enum RadioCue { Pierce, Hit, Block, Kill, Damage, Offline, Ready }

    internal static class CommanderRadio
    {
        private static AudioPreset voice;
        private static string current;
        private static int priority;
        private static float nextSpeech, nextReady;
        private static bool offline, alternate;

        public static void Reset()
        {
            if (voice != null && voice.EventName == current) voice.Stop();
            voice = null;
            current = null;
            nextSpeech = nextReady = 0;
            offline = alternate = false;
        }

        public static void Penetrated()
        {
            Speak(alternate ? RadioCue.Hit : RadioCue.Pierce);
            alternate = !alternate;
        }

        public static void Speak(RadioCue cue)
        {
            if (offline) return;
            float now = Time.unscaledTime;
            int rank = cue == RadioCue.Offline ? 4 : cue == RadioCue.Kill ? 3 :
                cue == RadioCue.Ready ? 0 : 1;
            if (cue == RadioCue.Ready && now < nextReady) return;
            if (now < nextSpeech && rank <= priority) return;
            if (voice != null && voice.IsPlaying && voice.EventName == current)
            {
                if (rank <= priority) return;
                voice.Stop();
            }
            offline = cue == RadioCue.Offline;
            string prefix = ClientLanguageService.Current switch
            {
                ClientLanguage.Ukrainian => "RAV_UA_",
                ClientLanguage.Russian => "RAV_RU_",
                _ => "RAV_EN_"
            };
            current = prefix + cue;
            voice = SoundCaller.PlayCommander(current);
            if (voice == null) return;
            voice.ConfigureForeground(8);
            priority = rank;
            nextSpeech = now + (rank == 0 ? 0.5f : 2f);
            nextReady = Mathf.Max(nextReady, now + (rank == 0 ? 18f : 5f));
        }
    }
}
