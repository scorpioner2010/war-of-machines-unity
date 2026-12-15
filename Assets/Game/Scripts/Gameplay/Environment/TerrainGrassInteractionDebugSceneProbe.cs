using System.Collections;
using System.IO;
using UnityEngine;

namespace RAV.Scripts.Gameplay.Grass
{
    public sealed class TerrainGrassInteractionDebugSceneProbe : MonoBehaviour
    {
        private const int RenderWidth = 640;
        private const int RenderHeight = 480;
        private const float EarlyPressObservationDelay = 0.08f;
        private const float PressObservationDelay = TerrainGrassInteractionEmitter.PressDuration + 0.1f;
        private const float RecoveryMoveDistance = 1.5f;
        private static readonly float[] RecoveryObservationDelays = { 0.5f, 5f, 30f, 60f };
        private static string OutputFolder => Path.GetFullPath(
            Path.Combine(Application.dataPath, "..", "Temp", "TerrainGrassInteractionDebug"));

        [SerializeField] private GroundContactGrassInteraction interaction;
        [SerializeField] private Camera debugCamera;
        [SerializeField] private bool runOnStart;
        [SerializeField] private bool showRuntimeState;

        private float _nextRuntimeStateLogTime;

        public void Configure(GroundContactGrassInteraction configuredInteraction, Camera configuredCamera)
        {
            interaction = configuredInteraction;
            debugCamera = configuredCamera;
        }

        public void RunProbe()
        {
            if (isActiveAndEnabled)
            {
                StartCoroutine(RunProbeRoutine());
            }
        }

        private IEnumerator Start()
        {
            if (!runOnStart)
            {
                yield break;
            }

            yield return RunProbeRoutine();
        }

        private void OnGUI()
        {
            if (!showRuntimeState || !Application.isPlaying)
            {
                return;
            }

            Vector4[] points = Shader.GetGlobalVectorArray("_RAV_GrassInteractionPoints");
            Vector4[] data = Shader.GetGlobalVectorArray("_RAV_GrassInteractionData");
            int count = Mathf.Clamp(
                Mathf.RoundToInt(Shader.GetGlobalFloat("_RAV_GrassInteractionCount")),
                0,
                Mathf.Min(points.Length, data.Length));
            string state = $"Grass interactions: {count}";
            for (int index = 0; index < count; index++)
            {
                state += $"\n{index}: ({points[index].x:0.00}, {points[index].z:0.00}) r={points[index].w:0.00} p={data[index].w:0.000}";
            }

            GUIStyle style = new GUIStyle(GUI.skin.label)
            {
                fontSize = 28,
                normal = { textColor = Color.white }
            };
            GUI.Box(new Rect(8f, 8f, 640f, 52f + count * 38f), GUIContent.none);
            GUI.Label(new Rect(16f, 14f, 620f, 42f + count * 38f), state, style);

            if (Time.unscaledTime >= _nextRuntimeStateLogTime)
            {
                _nextRuntimeStateLogTime = Time.unscaledTime + 1f;
                Debug.Log($"[TerrainGrassRuntimeState] {state.Replace("\n", " | ")}");
            }
        }

        private IEnumerator RunProbeRoutine()
        {
            if (interaction == null || debugCamera == null)
            {
                Debug.LogError("[TerrainGrassDebug] Probe is missing interaction or camera reference.");
                yield break;
            }

            Directory.CreateDirectory(OutputFolder);
            RenderTexture renderTexture = new RenderTexture(RenderWidth, RenderHeight, 24, RenderTextureFormat.ARGB32);
            renderTexture.Create();
            debugCamera.targetTexture = renderTexture;

            interaction.enabled = false;
            yield return null;
            yield return null;
            Color32[] baseline = Capture(renderTexture, "scene_probe_baseline.png");

            interaction.enabled = true;
            yield return new WaitForSecondsRealtime(EarlyPressObservationDelay);
            Capture(renderTexture, "scene_probe_press_early.png");
            float earlyPressure = LogField("press-early");

            yield return new WaitForSecondsRealtime(
                Mathf.Max(0f, PressObservationDelay - EarlyPressObservationDelay));
            Color32[] contact = Capture(renderTexture, "scene_probe_contact.png");
            int activeInteractionCount = Mathf.RoundToInt(Shader.GetGlobalFloat("_RAV_GrassInteractionCount"));
            Compare("press", baseline, contact, activeInteractionCount);
            float settledPressure = LogField("press-settled");
            if (earlyPressure >= settledPressure)
            {
                Debug.LogError(
                    $"[TerrainGrassDebug] Press response is not monotonic: early={earlyPressure:0.000}, settled={settledPressure:0.000}.");
            }

            Vector3 initialPosition = interaction.transform.position;
            interaction.transform.position = initialPosition + Vector3.right * RecoveryMoveDistance;
            yield return new WaitForSecondsRealtime(0.12f);
            Color32[] moved = Capture(renderTexture, "scene_probe_moved.png");
            LogField("moved");

            BoxCollider[] contacts = interaction.GroundContacts;
            bool[] previousContactStates = new bool[contacts != null ? contacts.Length : 0];
            if (contacts != null)
            {
                for (int contactIndex = 0; contactIndex < contacts.Length; contactIndex++)
                {
                    BoxCollider contactCollider = contacts[contactIndex];
                    if (contactCollider == null)
                    {
                        continue;
                    }

                    previousContactStates[contactIndex] = contactCollider.enabled;
                    contactCollider.enabled = false;
                }
            }

            float previousRecoveryDelay = 0f;
            for (int recoveryIndex = 0; recoveryIndex < RecoveryObservationDelays.Length; recoveryIndex++)
            {
                float recoveryDelay = RecoveryObservationDelays[recoveryIndex];
                yield return new WaitForSecondsRealtime(recoveryDelay - previousRecoveryDelay);
                string recoveryStage = $"recovery-{recoveryDelay:0}s";
                string recoveryFileName = recoveryIndex == 0
                    ? "scene_probe_recovery.png"
                    : $"scene_probe_recovery_{recoveryDelay:0}s.png";
                Color32[] recovery = Capture(renderTexture, recoveryFileName);
                int recoveryInteractionCount = Mathf.RoundToInt(Shader.GetGlobalFloat("_RAV_GrassInteractionCount"));
                Compare(recoveryStage, moved, recovery, recoveryInteractionCount);
                LogField(recoveryStage);
                LogPressureNearPosition(recoveryStage, initialPosition);
                previousRecoveryDelay = recoveryDelay;
            }

            if (contacts != null)
            {
                for (int contactIndex = 0; contactIndex < contacts.Length; contactIndex++)
                {
                    if (contacts[contactIndex] != null)
                    {
                        contacts[contactIndex].enabled = previousContactStates[contactIndex];
                    }
                }
            }

            interaction.transform.position = initialPosition;

            debugCamera.targetTexture = null;
            renderTexture.Release();
            Destroy(renderTexture);
        }

        private Color32[] Capture(RenderTexture renderTexture, string fileName)
        {
            debugCamera.Render();
            RenderTexture previous = RenderTexture.active;
            RenderTexture.active = renderTexture;
            Texture2D image = new Texture2D(RenderWidth, RenderHeight, TextureFormat.RGBA32, false);
            image.ReadPixels(new Rect(0f, 0f, RenderWidth, RenderHeight), 0, 0);
            image.Apply();
            File.WriteAllBytes(Path.Combine(OutputFolder, fileName), image.EncodeToPNG());
            Color32[] pixels = image.GetPixels32();
            Destroy(image);
            RenderTexture.active = previous;
            return pixels;
        }

        private static void Compare(
            string stage,
            Color32[] baseline,
            Color32[] contact,
            int activeInteractionCount)
        {
            int changedPixels = 0;
            long differenceEnergy = 0;
            for (int index = 0; index < baseline.Length; index++)
            {
                int difference = Mathf.Abs(baseline[index].r - contact[index].r)
                                 + Mathf.Abs(baseline[index].g - contact[index].g)
                                 + Mathf.Abs(baseline[index].b - contact[index].b);
                if (difference > 4)
                {
                    changedPixels++;
                    differenceEnergy += difference;
                }
            }

            Debug.Log($"[TerrainGrassDebug] stage={stage}, activeInteractions={activeInteractionCount}, changedPixels={changedPixels}, differenceEnergy={differenceEnergy}, output={OutputFolder}");
        }

        private static float LogField(string stage)
        {
            Vector4[] data = Shader.GetGlobalVectorArray("_RAV_GrassInteractionData");
            int activeInteractionCount = Mathf.RoundToInt(Shader.GetGlobalFloat("_RAV_GrassInteractionCount"));
            float maximumPressure = 0f;
            for (int index = 0; index < activeInteractionCount && index < data.Length; index++)
            {
                maximumPressure = Mathf.Max(maximumPressure, data[index].w);
            }

            Debug.Log($"[TerrainGrassDebug] stage={stage}, activeInteractions={activeInteractionCount}, maximumPressure={maximumPressure:0.000}");
            return maximumPressure;
        }

        private static void LogPressureNearPosition(string stage, Vector3 position)
        {
            Vector4[] points = Shader.GetGlobalVectorArray("_RAV_GrassInteractionPoints");
            Vector4[] data = Shader.GetGlobalVectorArray("_RAV_GrassInteractionData");
            int activeInteractionCount = Mathf.RoundToInt(Shader.GetGlobalFloat("_RAV_GrassInteractionCount"));
            float pressure = 0f;
            for (int index = 0; index < activeInteractionCount && index < points.Length && index < data.Length; index++)
            {
                Vector3 offset = new Vector3(
                    points[index].x - position.x,
                    0f,
                    points[index].z - position.z);
                if (offset.magnitude <= points[index].w)
                {
                    pressure = Mathf.Max(pressure, data[index].w);
                }
            }

            Debug.Log($"[TerrainGrassDebug] stage={stage}, pressureNearOriginalPosition={pressure:0.000}");
        }
    }
}
