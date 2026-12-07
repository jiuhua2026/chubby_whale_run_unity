using System;
using ChubbyWhale.Config;
using UnityEngine;

namespace ChubbyWhale.Services
{
    /// <summary>
    /// Dual-track BGM crossfader, underwater low-pass muffle, and 12-voice pooled SFX player.
    /// </summary>
    public sealed class AudioService : MonoBehaviour
    {
        private const int SfxPoolSize = 12;
        private const float LpfClearHz = 20500f;

        [SerializeField] private AudioCatalogSO catalog;

        private AudioSource[] _sfxPool;
        private float[] _sfxBaseVolDb;
        private int _nextSfxIdx;

        private AudioSource _bgmA;
        private AudioSource _bgmB;
        private AudioLowPassFilter _lpfA;
        private AudioLowPassFilter _lpfB;
        private bool _activeIsA = true;
        private string _currentBgmKey = string.Empty;

        private float _bgmUserLinear = 0.8f;
        private float _sfxUserLinear = 0.8f;
        private float _bgmDuckDb;
        private float _bgmFadeATarget;
        private float _bgmFadeBTarget;
        private float _bgmFadeALinear;
        private float _bgmFadeBLinear;
        private float _bgmFadeSpeed;
        private float _bgmBaseGainA = 1f;
        private float _bgmBaseGainB = 1f;

        private bool _muffled;
        private float _muffleTimer;
        private float _muffleDuration;
        private float _muffleStartDuckDb;
        private float _muffleTargetDuckDb;
        private float _muffleStartHz = LpfClearHz;
        private float _muffleTargetHz = LpfClearHz;
        private float _currentLpfHz = LpfClearHz;

        public bool SfxEnabled { get; set; } = true;
        public float SfxVolumeDb { get; set; }
        public string CurrentBgmKey => _currentBgmKey;
        public bool IsBgmMuffled => _muffled;

        public void Initialize(AudioCatalogSO audioCatalog)
        {
            catalog = audioCatalog;
            EnsureInitialized();
        }

        private void Awake()
        {
            EnsureInitialized();
        }

        private void Update()
        {
            float dt = Time.unscaledDeltaTime;
            if (dt <= 0f) return;

            UpdateMuffle(dt);
            UpdateBgmCrossfade(dt);
        }

        public void SetBusVolumes(float bgmLinear, float sfxLinear)
        {
            _bgmUserLinear = Mathf.Clamp01(bgmLinear);
            _sfxUserLinear = Mathf.Clamp01(sfxLinear);
            ApplyBgmSourceVolumes();
            ApplySfxPoolVolumes();
        }

        public void PlayBgm(string key, float fadeSec = 0.7f)
        {
            EnsureInitialized();
            if (catalog == null || !catalog.TryGetBgm(key, out BgmEntry entry))
            {
                return;
            }

            AudioSource cur = _activeIsA ? _bgmA : _bgmB;
            float baseLinear = DbToLinear(entry.baseDb);

            if (_currentBgmKey == key && cur.isPlaying)
            {
                if (_activeIsA) { _bgmBaseGainA = baseLinear; _bgmFadeATarget = 1f; }
                else { _bgmBaseGainB = baseLinear; _bgmFadeBTarget = 1f; }

                if (fadeSec <= 0.01f)
                {
                    if (_activeIsA) _bgmFadeALinear = 1f;
                    else _bgmFadeBLinear = 1f;
                    _bgmFadeSpeed = 0f;
                    ApplyBgmSourceVolumes();
                }
                else
                {
                    _bgmFadeSpeed = 1f / fadeSec;
                }
                return;
            }

            _activeIsA = !_activeIsA;
            _currentBgmKey = key;

            AudioSource next = _activeIsA ? _bgmA : _bgmB;
            next.clip = entry.clip;
            next.loop = true;

            if (_activeIsA)
            {
                _bgmBaseGainA = baseLinear;
                _bgmFadeATarget = 1f;
                _bgmFadeBTarget = 0f;
            }
            else
            {
                _bgmBaseGainB = baseLinear;
                _bgmFadeBTarget = 1f;
                _bgmFadeATarget = 0f;
            }

            if (fadeSec <= 0.01f)
            {
                cur.Stop();
                if (_activeIsA) { _bgmFadeALinear = 1f; _bgmFadeBLinear = 0f; }
                else { _bgmFadeBLinear = 1f; _bgmFadeALinear = 0f; }
                _bgmFadeSpeed = 0f;
                ApplyBgmSourceVolumes();
                next.Play();
                return;
            }

            if (_activeIsA) _bgmFadeALinear = 0f;
            else _bgmFadeBLinear = 0f;
            _bgmFadeSpeed = 1f / fadeSec;
            ApplyBgmSourceVolumes();
            next.Play();
        }

        public void StopBgm(float fadeSec = 0.35f)
        {
            EnsureInitialized();
            _currentBgmKey = string.Empty;
            _bgmFadeATarget = 0f;
            _bgmFadeBTarget = 0f;

            if (fadeSec <= 0.01f)
            {
                _bgmFadeALinear = 0f;
                _bgmFadeBLinear = 0f;
                _bgmFadeSpeed = 0f;
                _bgmA.Stop();
                _bgmB.Stop();
                return;
            }

            _bgmFadeSpeed = 1f / fadeSec;
        }

        public void SetBgmMuffled(bool on, float duckDb = -6.0f, float cutoffHz = 620.0f, float fadeSec = 0.25f)
        {
            EnsureInitialized();
            _muffled = on;
            float targetDuck = on ? duckDb : 0f;
            float targetHz = on ? Mathf.Clamp(cutoffHz, 200f, LpfClearHz) : LpfClearHz;

            if (fadeSec <= 0.01f)
            {
                _bgmDuckDb = targetDuck;
                _currentLpfHz = targetHz;
                _muffleDuration = 0f;
                ApplyLpf(on, targetHz);
                ApplyBgmSourceVolumes();
                return;
            }

            _muffleStartDuckDb = _bgmDuckDb;
            _muffleTargetDuckDb = targetDuck;
            _muffleStartHz = _currentLpfHz;
            _muffleTargetHz = targetHz;
            _muffleTimer = 0f;
            _muffleDuration = fadeSec;
            ApplyLpf(true, _currentLpfHz);
        }

        public void PlaySfx(string key, float volDb = 0f, float pitch = 1f)
        {
            if (!SfxEnabled || catalog == null) return;
            if (!catalog.TryGetSfx(key, out AudioClip clip)) return;

            EnsureInitialized();
            int idx = GetAvailableSfxSlotIndex();
            AudioSource src = _sfxPool[idx];
            _sfxBaseVolDb[idx] = volDb;
            src.clip = clip;
            src.volume = _sfxUserLinear <= 0.005f ? 0f : _sfxUserLinear * DbToLinear(SfxVolumeDb + volDb);
            src.pitch = Mathf.Clamp(pitch, 0.5f, 2.0f);
            src.Play();
        }

        public void PlaySfxPitched(string key, float volDb = 0f, float pitchVar = 0.06f)
        {
            float p = UnityEngine.Random.Range(1f - pitchVar, 1f + pitchVar);
            PlaySfx(key, volDb, p);
        }

        public void StopSfx()
        {
            if (_sfxPool == null) return;
            for (int i = 0; i < _sfxPool.Length; i++)
            {
                if (_sfxPool[i] != null && _sfxPool[i].isPlaying)
                {
                    _sfxPool[i].Stop();
                }
            }
        }

        public void StopAll()
        {
            StopSfx();
            StopBgm(0f);
        }

        public static float DbToLinear(float db) => db <= -80f ? 0f : Mathf.Pow(10f, db / 20f);

        private void EnsureInitialized()
        {
            if (_sfxPool != null) return;

            _sfxPool = new AudioSource[SfxPoolSize];
            _sfxBaseVolDb = new float[SfxPoolSize];
            for (int i = 0; i < SfxPoolSize; i++)
            {
                var go = new GameObject($"SfxVoice_{i}");
                go.transform.SetParent(transform, false);
                AudioSource src = go.AddComponent<AudioSource>();
                src.playOnAwake = false;
                src.loop = false;
                src.spatialBlend = 0f;
                _sfxPool[i] = src;
            }

            _bgmA = CreateBgmSource("BgmVoiceA", out _lpfA);
            _bgmB = CreateBgmSource("BgmVoiceB", out _lpfB);
        }

        private AudioSource CreateBgmSource(string voiceName, out AudioLowPassFilter lpf)
        {
            var go = new GameObject(voiceName);
            go.transform.SetParent(transform, false);
            AudioSource src = go.AddComponent<AudioSource>();
            src.playOnAwake = false;
            src.loop = true;
            src.spatialBlend = 0f;
            src.volume = 0f;
#if !UNITY_WEBGL
            lpf = go.AddComponent<AudioLowPassFilter>();
            lpf.cutoffFrequency = LpfClearHz;
            lpf.lowpassResonanceQ = 1.0f;
            lpf.enabled = false;
#else
            lpf = null;
#endif
            return src;
        }

        private int GetAvailableSfxSlotIndex()
        {
            for (int i = 0; i < _sfxPool.Length; i++)
            {
                if (!_sfxPool[i].isPlaying)
                {
                    return i;
                }
            }

            int chosen = _nextSfxIdx;
            _nextSfxIdx = (_nextSfxIdx + 1) % _sfxPool.Length;
            return chosen;
        }

        private void ApplySfxPoolVolumes()
        {
            if (_sfxPool == null || _sfxBaseVolDb == null) return;
            for (int i = 0; i < _sfxPool.Length; i++)
            {
                if (_sfxPool[i] != null && _sfxPool[i].isPlaying)
                {
                    _sfxPool[i].volume = _sfxUserLinear <= 0.005f
                        ? 0f
                        : _sfxUserLinear * DbToLinear(SfxVolumeDb + _sfxBaseVolDb[i]);
                }
            }
        }

        private void UpdateBgmCrossfade(float dt)
        {
            if (_bgmFadeSpeed <= 0f) return;

            float step = _bgmFadeSpeed * dt;
            _bgmFadeALinear = Mathf.MoveTowards(_bgmFadeALinear, _bgmFadeATarget, step);
            _bgmFadeBLinear = Mathf.MoveTowards(_bgmFadeBLinear, _bgmFadeBTarget, step);
            ApplyBgmSourceVolumes();

            if (_bgmFadeATarget <= 0f && _bgmFadeALinear <= 0.001f && _bgmA.isPlaying) _bgmA.Stop();
            if (_bgmFadeBTarget <= 0f && _bgmFadeBLinear <= 0.001f && _bgmB.isPlaying) _bgmB.Stop();

            if (Mathf.Approximately(_bgmFadeALinear, _bgmFadeATarget)
                && Mathf.Approximately(_bgmFadeBLinear, _bgmFadeBTarget))
            {
                _bgmFadeSpeed = 0f;
            }
        }

        private void UpdateMuffle(float dt)
        {
            if (_muffleDuration <= 0f) return;

            _muffleTimer += dt;
            float t = Mathf.Clamp01(_muffleTimer / _muffleDuration);
            float smooth = Mathf.SmoothStep(0f, 1f, t);

            _bgmDuckDb = Mathf.Lerp(_muffleStartDuckDb, _muffleTargetDuckDb, smooth);
            _currentLpfHz = Mathf.Lerp(_muffleStartHz, _muffleTargetHz, smooth);
            ApplyLpf(true, _currentLpfHz);
            ApplyBgmSourceVolumes();

            if (t >= 1f)
            {
                _muffleDuration = 0f;
                if (!_muffled)
                {
                    ApplyLpf(false, LpfClearHz);
                }
            }
        }

        private void ApplyLpf(bool enabled, float cutoffHz)
        {
            if (_lpfA != null)
            {
                _lpfA.enabled = enabled;
                _lpfA.cutoffFrequency = cutoffHz;
            }
            if (_lpfB != null)
            {
                _lpfB.enabled = enabled;
                _lpfB.cutoffFrequency = cutoffHz;
            }
        }

        private void ApplyBgmSourceVolumes()
        {
            if (_bgmA == null || _bgmB == null) return;

            float busGain = _bgmUserLinear <= 0.005f ? 0f : _bgmUserLinear * DbToLinear(_bgmDuckDb);
            float curveA = Mathf.Sin(Mathf.Clamp01(_bgmFadeALinear) * (Mathf.PI * 0.5f));
            float curveB = Mathf.Sin(Mathf.Clamp01(_bgmFadeBLinear) * (Mathf.PI * 0.5f));
            _bgmA.volume = busGain * _bgmBaseGainA * curveA;
            _bgmB.volume = busGain * _bgmBaseGainB * curveB;
        }
    }
}
