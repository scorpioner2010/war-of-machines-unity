using FishNet;
using RAV.Scripts.MenuController;
using UnityEngine;

namespace RAV.Scripts.Audio
{
    public class SoundCaller : MonoBehaviour
    {
        public float volumeDefaultParameter = 1;
        public AudioResources resources;
        private static SoundCaller _in;
        public AudioPreset prefab;
        public AudioManager Manager;

        [Header("Runtime SFX Spatial Settings")]
        [Min(AudioManager.DefaultSfxMinDistance)]
        public float sfxMinDistance = AudioManager.DefaultSfxMinDistance;
        [Min(AudioManager.DefaultSfxMinDistance)]
        public float sfxMaxDistance = AudioManager.DefaultSfxMaxDistance;
        public AudioRolloffMode sfxRolloffMode = AudioRolloffMode.Logarithmic;

        [Min(1f)] public float distantShotMeters = 155f;
        private AudioPreset _battleAir;
        private static bool _battleAudioActive;
        private float _appliedSfxMinDistance = float.NaN;
        private float _appliedSfxMaxDistance = float.NaN;
        private AudioRolloffMode _appliedSfxRolloffMode;

        private bool StopPlay => InstanceFinder.IsServerStarted && InstanceFinder.IsClientStarted == false;
        
        private void Awake()
        {
            if (_in != null && _in != this)
            {
                Destroy(gameObject);
                return;
            }

            _in = this;
            _battleAudioActive = false;
            Manager = new AudioManager(prefab, transform, volumeDefaultParameter);
            SyncRuntimeSfxSpatialSettings(true);
        }

        private void OnEnable()
        {
            MenuManager.OnEnable += HandleMenuOpened;
            if (MenuManager.IsReady)
            {
                HandleMenuOpened(MenuManager.CurrentType);
            }
        }

        private void Update()
        {
            if (!StopPlay)
            {
                SyncRuntimeSfxSpatialSettings();
                Manager?.UpdateVolume();
            }
        }

        private void OnDestroy()
        {
            MenuManager.OnEnable -= HandleMenuOpened;
            if (_in == this)
            {
                _battleAudioActive = false;
                _in = null;
            }
        }
        
        public static AudioManager GetAudioManager() => _in?.Manager;

        public static AudioPreset GetAudioPreset()
        {
            if (_in == null)
            {
                return null;
            }

            if (_in.prefab == null)
            {
                return null;
            }

            return Instantiate(_in.prefab);
        }

        public static Transform GetTransform() => _in != null ? _in.transform : null;

        public static AudioEngineProfile GetEngineProfile(string robotCode)
        {
            return _in != null && _in.resources != null
                ? _in.resources.GetEngineProfile(robotCode)
                : null;
        }

        public static float GetEngineMasterVolume()
        {
            return _in != null && _in.resources != null
                ? Mathf.Clamp01(_in.resources.engineMasterVolume)
                : 1f;
        }

        private static bool CanPlay()
        {
            return _in != null
                && _in.Manager != null
                && _in.resources != null
                && !_in.StopPlay;
        }

        public static AudioPreset PlayOneShot(string eventName, Transform parent)
        {
            return PlaySfx(eventName, parent);
        }

        public static AudioPreset PlaySfx(string eventName, Transform parent, Vector3 localPosition = default)
        {
            if (!CanPlay())
            {
                return null;
            }
            
            AudionElement element = _in.resources.GetResource(eventName, SoundType.Sfx);
            return _in.Manager.PlaySfx(element, localPosition, parent);
        }

        public static AudioPreset PlaySfx(
            AudionElement element,
            Transform parent,
            Vector3 localPosition = default)
        {
            if (!CanPlay())
            {
                return null;
            }

            return _in.Manager.PlaySfx(element, localPosition, parent);
        }

        public static AudioPreset PlaySfxForRobot(
            string eventName,
            Transform parent,
            Vector3 localPosition,
            string robotCode)
        {
            if (!CanPlay())
            {
                return null;
            }

            AudionElement element = _in.resources.GetResource(
                eventName,
                SoundType.Sfx,
                robotCode);
            return _in.Manager.PlaySfx(element, localPosition, parent);
        }

        public static AudioPreset PlayLoopedSfx(
            string eventName,
            Transform parent,
            Vector3 localPosition = default)
        {
            if (!CanPlay())
            {
                return null;
            }

            AudionElement element = _in.resources.GetResource(eventName, SoundType.Sfx);
            return _in.Manager.PlaySfx(element, localPosition, parent, true);
        }

        public static AudioPreset PlayLoopedSfx(
            AudionElement element,
            Transform parent,
            Vector3 localPosition = default)
        {
            if (!CanPlay())
            {
                return null;
            }

            return _in.Manager.PlaySfx(element, localPosition, parent, true);
        }

        public static AudioPreset PlayLoopedSfxForRobot(
            string eventName,
            Transform parent,
            Vector3 localPosition,
            string robotCode)
        {
            if (!CanPlay())
            {
                return null;
            }

            AudionElement element = _in.resources.GetResource(
                eventName,
                SoundType.Sfx,
                robotCode);
            return _in.Manager.PlaySfx(element, localPosition, parent, true);
        }

        public static void StopMusic()
        {
            if (!CanPlay())
            {
                return;
            }

            _in.Manager.Stop(SoundType.Music);
        }
        
        public static AudioPreset PlayOneShot(string eventName, Vector3 position)
        {
            return PlaySfx(eventName, position);
        }

        internal static AudioPreset PlayCommander(string eventName)
        {
            if (!CanPlay()) return null;
            var clip = _in.resources.GetResource(eventName, SoundType.Sfx);
            return _in.Manager.Play(clip, SoundType.Commander);
        }

        public static AudioPreset PlaySfx(string eventName, Vector3 position)
        {
            if (!CanPlay())
            {
                return null;
            }
            
            AudionElement element = _in.resources.GetResource(eventName, SoundType.Sfx);
            return _in.Manager.PlaySfx(element, position);
        }

        public static AudioPreset PlaySfxForRobot(
            string eventName,
            Vector3 position,
            string robotCode)
        {
            if (!CanPlay())
            {
                return null;
            }

            AudionElement element = _in.resources.GetResource(
                eventName,
                SoundType.Sfx,
                robotCode);
            return _in.Manager.PlaySfx(element, position);
        }

        public static AudioPreset PlayOneShot(string eventName)
        {
            return PlayUi(eventName);
        }

        public static AudioPreset PlayUi(string eventName)
        {
            if (!CanPlay())
            {
                return null;
            }
            
            AudionElement element = _in.resources.GetResource(eventName, SoundType.Ui);
            return _in.Manager.PlayUi(element);
        }
        
        public static void PlayMusic(string eventName)
        {
            if (!CanPlay())
            {
                return;
            }
            
            AudionElement element = _in.resources.GetResource(eventName, SoundType.Music);
            _in.Manager.PlayMusic(element);
        }

        public static AudioPreset PlayCannon(string eventName, Vector3 position, string robotCode, bool local)
        {
            if (!CanPlay()) return null;

            AudionElement sound = null;
            if (!local && AudioListenerRoot.TryGetPosition(out Vector3 listener)
                && (position - listener).sqrMagnitude >= _in.distantShotMeters * _in.distantShotMeters)
            {
                string distant = eventName == AudioEventNames.HeavyShot || eventName == AudioEventNames.TierFourShot
                    ? AudioEventNames.DistantHeavyShot : AudioEventNames.DistantShot;
                sound = _in.resources.GetResource(distant, SoundType.Sfx);
            }

            sound ??= _in.resources.GetResource(eventName, SoundType.Sfx, robotCode);
            var preset = _in.Manager.PlaySfx(sound, position);
            preset?.ConfigureCannon(local);
            return preset;
        }

        public static void StartBattleAudio()
        {
            if (!CanPlay())
            {
                return;
            }

            if (_battleAudioActive)
            {
                return;
            }

            CommanderRadio.StopSelection();
            _battleAudioActive = true;
            PlayMusic(AudioEventNames.BattleMusic);
            var wind = _in.resources.GetResource(AudioEventNames.BattleAir, SoundType.Sfx);
            _in._battleAir = _in.Manager.PlaySfx(wind, Vector3.zero, loop: true);
            _in._battleAir?.ConfigureForeground(105);
        }

        public static void StopBattleAudio()
        {
            CommanderRadio.Reset();
            bool wasActive = _battleAudioActive;
            _battleAudioActive = false;

            if (!CanPlay())
            {
                return;
            }

            if (!wasActive)
            {
                return;
            }

            if (_in._battleAir != null && _in._battleAir.EventName == AudioEventNames.BattleAir)
            {
                _in._battleAir.Stop();
            }
            _in._battleAir = null;
            StopMusic();
            PlayUi(AudioEventNames.UiBattleFinished);
        }

        public void ChangeVolume(float volume, SoundType type)
        {
            Manager?.SetVolume(volume, type);
        }

        public void SetRuntimeSfxSpatialSettings(
            float minDistance,
            float maxDistance,
            AudioRolloffMode rolloffMode = AudioRolloffMode.Logarithmic)
        {
            sfxMinDistance = minDistance;
            sfxMaxDistance = maxDistance;
            sfxRolloffMode = rolloffMode;
            SyncRuntimeSfxSpatialSettings(true);
        }

        private void SyncRuntimeSfxSpatialSettings(bool force = false)
        {
            if (Manager == null)
            {
                return;
            }

            float minDistance = Mathf.Max(AudioManager.DefaultSfxMinDistance, sfxMinDistance);
            float maxDistance = Mathf.Max(minDistance, sfxMaxDistance);
            if (!force
                && Mathf.Approximately(_appliedSfxMinDistance, minDistance)
                && Mathf.Approximately(_appliedSfxMaxDistance, maxDistance)
                && _appliedSfxRolloffMode == sfxRolloffMode)
            {
                return;
            }

            _appliedSfxMinDistance = minDistance;
            _appliedSfxMaxDistance = maxDistance;
            _appliedSfxRolloffMode = sfxRolloffMode;
            Manager.SetSfxSpatialSettings(minDistance, maxDistance, sfxRolloffMode);
        }

        private static void HandleMenuOpened(MenuType type)
        {
            if (!CanPlay())
            {
                return;
            }

            if (type == MenuType.MainMenu)
            {
                if (_battleAudioActive)
                {
                    StopBattleAudio();
                }

                PlayMusic(AudioEventNames.GarageMain);
            }
            else if (type == MenuType.DevelopmentTree)
            {
                PlayMusic(AudioEventNames.GarageDevelopmentTree);
                PlayUi(AudioEventNames.UiDevelopmentTreeOpen);
            }
            else if (type == MenuType.EndGame)
            {
                StopBattleAudio();
                PlayMusic(AudioEventNames.BattleResultMusic);
            }
            else if (type == MenuType.GameplayHUD)
            {
                StartBattleAudio();
            }
            else if (type == MenuType.GameResult)
            {
                StopBattleAudio();
                PlayMusic(AudioEventNames.BattleResultMusic);
            }
        }
    }
}
