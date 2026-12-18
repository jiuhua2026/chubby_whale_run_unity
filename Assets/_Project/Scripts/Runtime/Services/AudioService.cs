using System;
using ChubbyWhale.Config;
using ChubbyWhale.Chase;
using System.Collections.Generic;
using UnityEngine;

namespace ChubbyWhale.Services
{
    /// <summary>
    /// Per-theme BGM crossfader, underwater low-pass muffle, and 12-voice pooled SFX player.
    /// </summary>
    public sealed class AudioService : MonoBehaviour
    {
        private const int SfxPoolSize = 12;
        private const float LpfClearHz = 20500f;

        [SerializeField] private AudioCatalogSO catalog;

        private AudioSource[] _sfxPool;
        private float[] _sfxBaseVolDb;
        private int _nextSfxIdx;
        private readonly bool[] _pausedVoices = new bool[SfxPoolSize];
        private AudioSource _abyssVoice;
        private bool _abyssPaused;
        private double _nextHarvest, _nextFry, _nextParry;
        private int _counterFrame = -1;
        private int _jumpFrame = -1, _jumpSlot;

        public void PlayHarvest(float pitch)
        {
            if (Time.frameCount != _counterFrame && AllowCue(ref _nextHarvest, .120))
                PlaySfx("harvest", -5f, pitch);
        }

        public void PlayFry()
        {
            if (AllowCue(ref _nextFry, .150)) PlaySfx("shop_fry", -4f);
        }

        public void PlayCounter(bool parry)
        {
            if (parry && !AllowCue(ref _nextParry, .100)) return;
            _counterFrame = Time.frameCount;
            PlaySfx("counter", parry ? -3f : -1f, parry ? 1.22f : 1f);
        }

        private static bool AllowCue(ref double next, double interval)
        {
            double now = Time.unscaledTimeAsDouble;
            if (now < next) return false;
            next = now + interval;
            return true;
        }

        // Keep the 6.5 s transformation out of the recyclable pool.
        public void PlayAbyss()
        {
            if (!SfxEnabled || catalog == null || !catalog.TryGetSfx("abyss", out AudioClip clip)) return;
            EnsureInitialized();
            _abyssPaused = false;
            _abyssVoice.clip = clip;
            _abyssVoice.volume = SfxGain(-1f);
            _abyssVoice.Play();
        }

        public void StopAbyss()
        {
            _abyssPaused = false;
            if (_abyssVoice != null) _abyssVoice.Stop();
        }

        public void PauseGameplaySfx(bool pause)
        {
            if (_sfxPool == null) return;
            void Toggle(AudioSource src, ref bool held)
            {
                if (pause && src.isPlaying)
                {
                    src.Pause();
                    held = true;
                }
                else if (!pause && held)
                {
                    held = false;
                    src.UnPause();
                }
            }
            Toggle(_abyssVoice, ref _abyssPaused);
            for (int i = 0; i < _sfxPool.Length; i++) Toggle(_sfxPool[i], ref _pausedVoices[i]);
        }

        private float SfxGain(float db) => _sfxUserLinear <= .005f ? 0f : _sfxUserLinear * DbToLinear(SfxVolumeDb + db);

        private sealed class MusicTrack
        {
            public AudioSource Source;
            public AudioLowPassFilter Filter;
            public float Gain, Fade, Target;
            public bool Resume, Held;

            public void Reset()
            {
                Source.Stop();
                Source.volume = 0;
                Held = Resume = false;
                Fade = Target = 0;
            }
        }

        private readonly Dictionary<string, MusicTrack> _music = new Dictionary<string, MusicTrack>();
        private string _currentBgmKey = string.Empty;
        private float _bgmUserLinear = 0.8f;
        private float _sfxUserLinear = 0.8f;
        private float _bgmDuckDb;
        private float _bgmFadeSpeed;
        private bool _transition, _transitionPaused;
        private double _dropDsp, _remainingToDrop;
        private MusicTrack _intro, _loop;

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

            if (_transition && !_transitionPaused)
            {
                double remaining = _dropDsp - AudioSettings.dspTime;
                if (remaining <= 0)
                {
                    _transition = false;
                    _intro.Reset();
                    _currentBgmKey = "enrage";
                }
                else if (remaining <= IntroSeconds) _currentBgmKey = "enrage_intro";
            }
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

        private MusicTrack Track(string key)
        {
            if (_music.TryGetValue(key, out var existing)) return existing;
            if (catalog == null || !catalog.TryGetBgm(key, out var entry)) return null;
            var source = CreateBgmSource("Bgm_" + key, out var filter);
            source.clip = entry.clip;
            source.loop = key != "enrage_intro";
            if (filter != null)
            {
                filter.enabled = _muffled;
                filter.cutoffFrequency = _currentLpfHz;
            }
            var track = new MusicTrack { Source = source, Filter = filter, Gain = DbToLinear(entry.baseDb) };
            _music.Add(key, track);
            return track;
        }

        public void BeginRunMusic(float fadeSec)
        {
            CancelTransition();
            foreach (var pair in _music)
                if (IsRunTrack(pair.Key)) pair.Value.Reset();
            PlayBgm("run", fadeSec);
        }

        private static bool IsRunTrack(string key) => key == "run" || key == "chase" || key == "enrage";

        public void PlayBgm(string key, float fadeSec = .7f)
        {
            var track = Track(key);
            if (track == null) return;
            if (_transition && key == "enrage") return;
            CancelTransition();
            if (_currentBgmKey == key && track.Target == 1 && track.Source.isPlaying) return;
            _currentBgmKey = key;
            foreach (var other in _music.Values)
            {
                other.Target = 0;
                if (!IsRunTrack(key)) other.Resume = false;
            }
            track.Target = 1;
            track.Resume = IsRunTrack(key);
            if (track.Held)
            {
                track.Source.UnPause();
                track.Held = false;
            }
            else if (!track.Source.isPlaying) track.Source.Play();
            FadeMusic(fadeSec);
        }

        private void FadeMusic(float seconds)
        {
            _bgmFadeSpeed = 1f / Mathf.Max(.001f, seconds);
            if (seconds <= .01f) UpdateBgmCrossfade(1f);
        }

        public void StopBgm(float fadeSec = .35f)
        {
            CancelTransition();
            _currentBgmKey = string.Empty;
            foreach (var track in _music.Values)
            {
                track.Resume = false;
                track.Target = 0;
            }
            FadeMusic(fadeSec);
        }

        private double IntroSeconds => (double)_intro.Source.clip.samples / _intro.Source.clip.frequency;

        public void BeginEnrageMusic()
        {
            if (_transition) return;
            _intro = Track("enrage_intro");
            _loop = Track("enrage");
            if (_intro == null || _loop == null) return;
            // Clear any old sample offset, including an intro interrupted on the previous run.
            _intro.Reset();
            _loop.Reset();

            // Preserve the chase cursor. Both C clips share one DSP boundary.
            foreach (var track in _music.Values) track.Target = 0;
            FadeMusic(EnrageTimeline.Split);
            _currentBgmKey = string.Empty;
            _transition = true;
            ScheduleEnrage(EnrageTimeline.Duration);
        }

        private void ScheduleEnrage(double remaining)
        {
            double now = AudioSettings.dspTime;
            _dropDsp = now + remaining;
            _intro.Fade = _intro.Target = _loop.Fade = _loop.Target = 1;
            _loop.Resume = true;
            ApplyBgmSourceVolumes();
            double lead = remaining - IntroSeconds;
            if (lead > 0)
            {
                _intro.Source.timeSamples = 0;
                _intro.Source.PlayScheduled(now + lead);
            }
            else if (remaining > .01)
            {
                _intro.Source.timeSamples = Mathf.Clamp((int)(-lead * _intro.Source.clip.frequency), 0, _intro.Source.clip.samples - 1);
                _intro.Source.Play();
            }
            _loop.Source.PlayScheduled(_dropDsp);
        }

        // Pausing a queued AudioSource alone does not shift its absolute DSP start.
        public void PauseEnrageMusic(bool pause)
        {
            if (!_transition || pause == _transitionPaused) return;
            _transitionPaused = pause;
            // The outgoing music can still be fading when the pause menu opens.
            if (_music.TryGetValue("chase", out var chase) && !chase.Held && chase.Fade > 0)
            {
                if (pause) chase.Source.Pause();
                else chase.Source.UnPause();
            }
            if (pause)
            {
                _remainingToDrop = Math.Max(0, _dropDsp - AudioSettings.dspTime);
                _intro.Source.Stop();
                _loop.Source.Stop();
            }
            else ScheduleEnrage(_remainingToDrop);
        }

        public void CancelTransition()
        {
            if (!_transition) return;
            if (_transitionPaused && _music.TryGetValue("chase", out var chase) && !chase.Held)
                chase.Reset();
            _transition = _transitionPaused = false;
            _intro.Reset();
            _loop.Reset();
            _currentBgmKey = string.Empty;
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
            if (key == "dash" && _counterFrame == Time.frameCount) return;
            if (_abyssVoice.isPlaying && (key == "harvest" || key == "near_miss" ||
                key == "chase_heartbeat" || key == "jump" || key == "heavy_land")) volDb -= 6f;
            int idx = GetAvailableSfxSlotIndex();
            // A jump may enter the bubble in the same physics step as the key press.
            if (key == "bubble_spring" && _jumpFrame == Time.frameCount)
                _sfxPool[_jumpSlot].Stop();
            if (key == "jump")
            {
                _jumpFrame = Time.frameCount;
                _jumpSlot = idx;
            }
            else if (idx == _jumpSlot) _jumpFrame = -1;
            _pausedVoices[idx] = false;
            AudioSource src = _sfxPool[idx];
            _sfxBaseVolDb[idx] = volDb;
            src.clip = clip;
            src.volume = SfxGain(volDb);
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
            StopAbyss();
            _nextHarvest = _nextFry = _nextParry = 0;
            _counterFrame = _jumpFrame = -1;
            if (_sfxPool == null) return;
            for (int i = 0; i < _sfxPool.Length; i++)
            {
                _pausedVoices[i] = false;
                if (_sfxPool[i] != null) _sfxPool[i].Stop();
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

            var abyss = new GameObject("SfxAbyss");
            abyss.transform.SetParent(transform, false);
            _abyssVoice = abyss.AddComponent<AudioSource>();
            _abyssVoice.playOnAwake = false;
            _abyssVoice.spatialBlend = 0f;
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
                if (!_pausedVoices[i] && !_sfxPool[i].isPlaying)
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
            _abyssVoice.volume = SfxGain(-1f);
            for (int i = 0; i < _sfxPool.Length; i++)
                if (_sfxPool[i].isPlaying || _pausedVoices[i])
                    _sfxPool[i].volume = SfxGain(_sfxBaseVolDb[i]);
        }

        private void UpdateBgmCrossfade(float dt)
        {
            if (_bgmFadeSpeed <= 0f) return;

            if (_transitionPaused) return;
            bool fading = false;
            foreach (var track in _music.Values)
            {
                track.Fade = Mathf.MoveTowards(track.Fade, track.Target, _bgmFadeSpeed * dt);
                fading |= track.Fade != track.Target;
                if (track.Fade != 0 || track.Target != 0) continue;
                if (!track.Resume)
                {
                    if (track.Held || track.Source.isPlaying) track.Reset();
                }
                else if (!track.Held && track.Source.isPlaying)
                {
                    track.Source.Pause();
                    track.Held = true;
                }
            }
            ApplyBgmSourceVolumes();
            if (!fading) _bgmFadeSpeed = 0;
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
            foreach (var track in _music.Values)
            {
                if (track.Filter == null) continue;
                track.Filter.enabled = enabled;
                track.Filter.cutoffFrequency = cutoffHz;
            }
        }

        private void ApplyBgmSourceVolumes()
        {
            float busGain = _bgmUserLinear <= .005f ? 0 : _bgmUserLinear * DbToLinear(_bgmDuckDb);
            foreach (var track in _music.Values)
                track.Source.volume = busGain * track.Gain * Mathf.Sin(track.Fade * (Mathf.PI * .5f));
        }
    }
}
