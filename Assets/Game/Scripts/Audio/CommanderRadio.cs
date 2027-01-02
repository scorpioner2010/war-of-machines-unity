using RAV.Scripts.UI.Localization;
using UnityEngine;

namespace RAV.Scripts.Audio
{
    internal enum RadioCue { Pierce, Block, Kill, Lock, Lost, Cancel, Start }

    internal static class CommanderRadio
    {
        private static AudioPreset voice;
        private static string current;
        private static int priority;
        private static float nextSpeech;
        private static bool offline;

        private static AudioPreset selection;
        private static string selectionName;

        public static void StopSelection()
        {
            if (selection != null && selection.EventName == selectionName) selection.Stop();
            selection = null;
            selectionName = null;
        }

        public static void AnnounceSelection(string code, string name)
        {
            if (string.IsNullOrEmpty(code)) return;
            StopSelection();
            bool alternate = code == "nv_l1_starter" && name != null && name.StartsWith("N-16");
            selectionName = "Hangar_EN_" + code + (alternate ? "_16" : "");
            selection = SoundCaller.PlayCommander(selectionName);
            selection?.ConfigureForeground(8);
        }

        public static void Reset()
        {
            if (voice != null && voice.EventName == current) voice.Stop();
            voice = null;
            current = null;
            nextSpeech = 0;
            offline = false;
        }

        public static void Penetrated() => Speak(RadioCue.Pierce);

        public static void Offline() => offline = true;

        public static void Speak(RadioCue cue)
        {
            if (offline) return;
            float now = Time.unscaledTime;
            int rank = cue == RadioCue.Kill ? 3 :
                cue == RadioCue.Pierce || cue == RadioCue.Block ? 2 : 1;
            if (now < nextSpeech && rank <= priority) return;
            if (voice != null && voice.IsPlaying && voice.EventName == current)
            {
                if (rank <= priority) return;
                voice.Stop();
            }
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
            nextSpeech = now + (rank == 1 ? 0.4f : 1.5f);
        }
    }
}
