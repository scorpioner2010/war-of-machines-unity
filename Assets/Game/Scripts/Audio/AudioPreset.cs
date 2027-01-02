using UnityEngine;

namespace RAV.Scripts.Audio
{
    public class AudioPreset : MonoBehaviour
    {
        [SerializeField] private AudioSource source;

        // Normalized distance. The last part covers the Map diagonal plus camera travel.
        private static readonly AnimationCurve CannonFalloff = new AnimationCurve(
            new Keyframe(0f, 1f), new Keyframe(.02f, .86f), new Keyframe(.06f, .55f),
            new Keyframe(.12f, .36f), new Keyframe(.25f, .22f), new Keyframe(.5f, .13f),
            new Keyframe(.85f, .085f), new Keyframe(1f, .065f));
        // Keep nearby bursts audible even with the listener behind the vehicle at full zoom out.
        private static readonly AnimationCurve GroundImpactFalloff = new AnimationCurve(
            new Keyframe(0f, 1f), new Keyframe(.16f, .9f), new Keyframe(.28f, .58f),
            new Keyframe(.55f, .15f), new Keyframe(1f, 0f));

        private static readonly AnimationCurve EngineFalloff = new AnimationCurve(
            new Keyframe(0f, 1f), new Keyframe(.07f, .76f), new Keyframe(.25f, .32f),
            new Keyframe(.55f, .09f), new Keyframe(1f, 0f));

        private bool _specialized;
        private AudionElement _element;
        private AudioClipEntry _clipEntry;
        private double _scheduledDspTime = -1d;
        private float _playbackVolume = 1f;
        private float _categoryVolume = 1f;

        public SoundType Type { get; private set; }
        public bool IsPlaying => source != null && source.isPlaying;
        public bool IsBusy => source != null
            && (source.isPlaying || (_scheduledDspTime >= 0d && AudioSettings.dspTime < _scheduledDspTime));
        public bool IsAvailable => source != null && !IsBusy;
        public string EventName => _element != null ? _element.name : string.Empty;
        public float PlaybackVolume => _playbackVolume;
        public float Pitch => source != null ? source.pitch : 1f;

        public void Init()
        {
            if (source == null)
            {
                return;
            }

            source.playOnAwake = false;
            source.Stop();
            source.clip = null;
            source.loop = false;
            source.pitch = 1f;
            _element = null;
            _clipEntry = null;
            _scheduledDspTime = -1d;
            _playbackVolume = 1f;
            _categoryVolume = 1f;
        }

        public void SetPitch(float value)
        {
            if (source != null)
            {
                source.pitch = value;
            }
        }

        public void SetLoop(bool value)
        {
            if (source != null)
            {
                source.loop = value;
            }
        }

        public void SetType(SoundType type)
        {
            Type = type;
            _specialized = false;

            if (source != null)
            {
                source.spatialBlend = type == SoundType.Sfx ? 1f : 0f;
                source.priority = type == SoundType.Sfx ? 150 : 30;
            }
        }

        internal void ConfigureCannon(bool local)
        {
            ConfigureMix(local ? 12 : 72, local ? 0f : 1f, 1300f, CannonFalloff);
        }

        internal void ConfigureDestruction(bool nearby)
        {
            ConfigureMix(nearby ? 14 : 40, nearby ? .72f : 1f, 1300f, CannonFalloff);
        }

        internal void ConfigureGroundImpact()
        {
            ConfigureMix(44, 1f, 270f, GroundImpactFalloff);
        }

        internal void ConfigureEngine(bool local)
        {
            ConfigureMix(local ? 35 : 210, local ? .12f : 1f, 200f, EngineFalloff);
        }

        internal void ConfigureForeground(int priority)
        {
            ConfigureMix(priority, 0f, 0f, null);
        }

        private void ConfigureMix(int priority, float spatialBlend, float range, AnimationCurve falloff)
        {
            if (source == null) return;

            _specialized = true;
            source.priority = priority;
            source.spatialBlend = spatialBlend;
            if (falloff == null || spatialBlend == 0f) return;

            source.minDistance = 1f;
            source.maxDistance = range;
            source.rolloffMode = AudioRolloffMode.Custom;
            source.SetCustomCurve(AudioSourceCurveType.CustomRolloff, falloff);
        }

        public void SetSpatialSettings(float minDistance, float maxDistance, AudioRolloffMode rolloffMode)
        {
            if (source == null)
            {
                return;
            }

            // Changes to generic effects must not overwrite specialized spatial curves.
            if (_specialized) return;

            float safeMinDistance = Mathf.Max(0.01f, minDistance);
            source.minDistance = safeMinDistance;
            source.maxDistance = Mathf.Max(safeMinDistance, maxDistance);
            source.rolloffMode = rolloffMode;
        }

        public void Play(AudionElement element)
        {
            Play(element, false);
        }

        public void Play(AudionElement element, bool loop)
        {
            Stop();
            _element = element;

            if (_element == null || _element.clips == null || _element.clips.Length == 0 || source == null)
            {
                return;
            }

            AudioClipEntry clipEntry = GetRandomClip(_element.clips);
            if (clipEntry == null || clipEntry.clip == null)
            {
                return;
            }

            source.clip = clipEntry.clip;
            source.time = 0f;
            source.enabled = true;
            source.loop = loop;
            source.pitch = 1f;
            _clipEntry = clipEntry;
            _playbackVolume = 1f;

            float delay = Mathf.Max(0f, _element.delay);
            if (delay > 0f)
            {
                _scheduledDspTime = AudioSettings.dspTime + delay;
                source.PlayScheduled(_scheduledDspTime);
            }
            else
            {
                source.Play();
            }
        }

        public void Stop()
        {
            if (source != null)
            {
                source.Stop();
                source.loop = false;
            }

            _scheduledDspTime = -1d;
        }

        public void SetVolume(float volume)
        {
            _categoryVolume = Mathf.Clamp01(volume);
            ApplyVolume();
        }

        public void SetPlaybackVolume(float volume)
        {
            _playbackVolume = Mathf.Clamp01(volume);
            ApplyVolume();
        }

        private void ApplyVolume()
        {
            if (source != null && _element != null)
            {
                float clipVolume = _clipEntry != null ? _clipEntry.volume : 1f;
                source.volume = _categoryVolume
                    * Mathf.Clamp01(_element.volume)
                    * Mathf.Clamp01(clipVolume)
                    * _playbackVolume;
            }
        }

        private static AudioClipEntry GetRandomClip(AudioClipEntry[] clips)
        {
            if (clips == null || clips.Length == 0)
            {
                return null;
            }

            int startIndex = Random.Range(0, clips.Length);
            for (int offset = 0; offset < clips.Length; offset++)
            {
                AudioClipEntry clip = clips[(startIndex + offset) % clips.Length];
                if (clip != null && clip.clip != null)
                {
                    return clip;
                }
            }

            return null;
        }
    }
}
