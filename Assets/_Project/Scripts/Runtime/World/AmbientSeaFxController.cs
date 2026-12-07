using System.Collections.Generic;
using ChubbyWhale.Config;
using ChubbyWhale.FX;
using UnityEngine;

namespace ChubbyWhale.World
{
    /// <summary>
    /// Slow-parallax ambient deep-sea life (fish schools, jellyfish, rock bubbles) and 26 biome-styled
    /// pixel motes with 3.0s smooth color tinting matching Godot AmbientSeaFx.gd.
    /// </summary>
    public sealed class AmbientSeaFxController : MonoBehaviour
    {
        private const float SpanUnits = 2400f / GameConfigSO.PixelsPerUnit;
        private const int MoteCount = 26;

        private sealed class Slot
        {
            public PixelFxPlayer fx;
            public string kind;
            public float parallax;
            public float baseU;
            public float baseY;
            public float driftVx;
            public float bobAmp;
            public float bobFreq;
            public float bobPhase;
            public float baseAlpha;
        }

        private sealed class Mote
        {
            public SpriteRenderer mainSr;
            public SpriteRenderer glowSr;
            public float baseU;
            public float baseY;
            public float parallax;
            public float vx;
            public float vy;
            public float sizePx;
            public float phase;
            public float freq;
        }

        [SerializeField] private BiomeCatalogSO biomeCatalog;
        [SerializeField] private FxCatalogSO fxCatalog;

        private readonly List<Slot> _slots = new List<Slot>(8);
        private readonly List<Mote> _motes = new List<Mote>(MoteCount);

        private Sprite _pixelSprite;
        private Texture2D _pixelTex;
        private float _camX;
        private float _time;

        private string _currId = BiomeIds.Classic;
        private string _fromId = BiomeIds.Classic;
        private float _blend = 1f;
        private float _blendDur = 3.0f;

        public void Initialize(BiomeCatalogSO biomes, FxCatalogSO fx)
        {
            biomeCatalog = biomes;
            fxCatalog = fx;
            EnsureBuilt();
            SnapBiome(_currId);
        }

        public void SnapBiome(string biomeId)
        {
            EnsureBuilt();
            string bid = BiomeIds.ResolveId(biomeId);
            _fromId = bid;
            _currId = bid;
            _blend = 1f;
            ApplyBiomeColors();
        }

        public void TransitionToBiome(string biomeId, float duration = 3.0f)
        {
            EnsureBuilt();
            string bid = BiomeIds.ResolveId(biomeId);
            if (bid == _currId && _blend >= 1f) return;
            if (duration <= 0.05f)
            {
                SnapBiome(bid);
                return;
            }

            _fromId = _currId;
            _currId = bid;
            _blend = 0f;
            _blendDur = duration;
        }

        public void Follow(float cameraX)
        {
            _camX = cameraX;
            LayoutSlots();
        }

        private void Awake()
        {
            EnsureBuilt();
        }

        private void OnDestroy()
        {
            if (_pixelSprite != null) Destroy(_pixelSprite);
            if (_pixelTex != null) Destroy(_pixelTex);
        }

        private void Update()
        {
            if (_slots.Count == 0 && biomeCatalog == null) return;

            float dt = Time.deltaTime;
            _time += dt;

            if (_blend < 1f)
            {
                _blend = Mathf.Min(1f, _blend + dt / Mathf.Max(0.1f, _blendDur));
                ApplyBiomeColors();
            }

            LayoutSlots();
            UpdateMotes();
        }

        private void EnsureBuilt()
        {
            if (_motes.Count > 0) return;

            _pixelTex = new Texture2D(1, 1, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point };
            _pixelTex.SetPixel(0, 0, Color.white);
            _pixelTex.Apply();
            _pixelSprite = Sprite.Create(_pixelTex, new Rect(0, 0, 1, 1), new Vector2(0.5f, 0.5f), GameConfigSO.PixelsPerUnit);

            BuildSlots();
            BuildMotes();
            ApplyBiomeColors();
            LayoutSlots();
        }

        private void BuildSlots()
        {
            if (fxCatalog == null) return;

            // Fish schools
            AddSlot("ambient/fish_school", "fish", 0.35f, -720f, 255f, 1.5f, 0.44f, 16f, 4f, 0.7f, 0.10f, false);
            AddSlot("ambient/fish_school", "fish", 0.42f, 420f, 185f, 1.5f, 0.48f, -14f, 5f, 0.6f, 0.58f, true);

            // Jellyfish
            AddSlot("ambient/jellyfish", "jelly", 0.38f, -260f, 230f, 1.5f, 0.46f, 3f, 9f, 0.9f, 0.25f, false);
            AddSlot("ambient/jellyfish", "jelly", 0.48f, 860f, 175f, 1.75f, 0.50f, -4f, 10f, 0.75f, 0.72f, true);

            // Rising bubbles near rocks
            AddSlot("ambient/bubbles", "bubble", 0.46f, -540f, -46f, 1.5f, 0.42f, 0f, 0f, 0f, 0.15f, false);
            AddSlot("ambient/bubbles", "bubble", 0.52f, 180f, -58f, 1.75f, 0.46f, 0f, 0f, 0f, 0.48f, true);
            AddSlot("ambient/bubbles", "bubble", 0.44f, 960f, -40f, 1.5f, 0.40f, 0f, 0f, 0f, 0.82f, false);
        }

        private void AddSlot(
            string fxKey,
            string kind,
            float parallax,
            float baseUPx,
            float baseYPx,
            float scaleXY,
            float baseAlpha,
            float driftVxPx,
            float bobAmpPx,
            float bobFreq,
            float phase,
            bool flipped)
        {
            var go = new GameObject($"Ambient_{kind}_{_slots.Count}");
            go.transform.SetParent(transform, false);
            var player = go.AddComponent<PixelFxPlayer>();
            if (!player.Play(fxCatalog, fxKey, oneShot: false, speedScale: 1f, normalizedPhase: phase, autoDestroy: false, sortingLayer: "AmbientBg", sortingOrder: 0))
            {
                Destroy(go);
                return;
            }

            go.transform.localScale = new Vector3(scaleXY, scaleXY, 1f);
            player.SetFlippedX(flipped);

            _slots.Add(new Slot
            {
                fx = player,
                kind = kind,
                parallax = parallax,
                baseU = baseUPx / GameConfigSO.PixelsPerUnit,
                baseY = baseYPx / GameConfigSO.PixelsPerUnit,
                driftVx = driftVxPx / GameConfigSO.PixelsPerUnit,
                bobAmp = bobAmpPx / GameConfigSO.PixelsPerUnit,
                bobFreq = bobFreq,
                bobPhase = phase * Mathf.PI * 2f,
                baseAlpha = baseAlpha
            });
        }

        private void BuildMotes()
        {
            var rng = new System.Random(20261203);
            for (int i = 0; i < MoteCount; i++)
            {
                var mainGo = new GameObject($"Mote_{i}");
                mainGo.transform.SetParent(transform, false);
                var mainSr = mainGo.AddComponent<SpriteRenderer>();
                mainSr.sprite = _pixelSprite;
                mainSr.sortingLayerName = "AmbientBg";
                mainSr.sortingOrder = 2;

                var glowGo = new GameObject("Glow");
                glowGo.transform.SetParent(mainGo.transform, false);
                var glowSr = glowGo.AddComponent<SpriteRenderer>();
                glowSr.sprite = _pixelSprite;
                glowSr.sortingLayerName = "AmbientBg";
                glowSr.sortingOrder = 1;

                _motes.Add(new Mote
                {
                    mainSr = mainSr,
                    glowSr = glowSr,
                    baseU = Range(rng, -SpanUnits * 0.5f, SpanUnits * 0.5f),
                    baseY = Range(rng, -90f / 64f, 340f / 64f),
                    parallax = Range(rng, 0.32f, 0.56f),
                    vx = Range(rng, -10f, 14f) / GameConfigSO.PixelsPerUnit,
                    vy = Range(rng, 9f, 24f) / GameConfigSO.PixelsPerUnit, // upward in +Y up
                    sizePx = rng.NextDouble() < 0.72 ? 2f : 3f,
                    phase = Range(rng, 0f, Mathf.PI * 2f),
                    freq = Range(rng, 0.9f, 2.1f)
                });
            }
        }

        private void ApplyBiomeColors()
        {
            if (biomeCatalog == null) return;
            BiomeConfigSO b0 = biomeCatalog.GetBiome(_fromId);
            BiomeConfigSO b1 = biomeCatalog.GetBiome(_currId);
            if (b0 == null || b1 == null) return;

            float t = _blend * _blend * (3f - 2f * _blend);
            for (int i = 0; i < _slots.Count; i++)
            {
                Slot s = _slots[i];
                if (s.fx == null) continue;
                Color c0 = TintFor(b0, s.kind);
                Color c1 = TintFor(b1, s.kind);
                Color c = Color.Lerp(c0, c1, t);
                c.a = s.baseAlpha;
                s.fx.Renderer.color = c;
            }
        }

        private void LayoutSlots()
        {
            float half = SpanUnits * 0.5f;
            for (int i = 0; i < _slots.Count; i++)
            {
                Slot s = _slots[i];
                if (s.fx == null) continue;
                float relX = Wrap(s.baseU + s.driftVx * _time - _camX * s.parallax, -half, half);
                float bob = s.bobAmp > 0f ? Mathf.Sin(_time * s.bobFreq + s.bobPhase) * s.bobAmp : 0f;
                s.fx.transform.position = new Vector3(_camX + relX, s.baseY + bob, 0f);
            }
        }

        private void UpdateMotes()
        {
            if (biomeCatalog == null) return;
            BiomeConfigSO b0 = biomeCatalog.GetBiome(_fromId);
            BiomeConfigSO b1 = biomeCatalog.GetBiome(_currId);
            if (b0 == null || b1 == null) return;

            float t = _blend * _blend * (3f - 2f * _blend);
            Color mCol = Color.Lerp(b0.ambientMoteColor, b1.ambientMoteColor, t);
            bool visible = mCol.a > 0.015f;

            AmbientMoteStyle style = b1.ambientMoteStyle != AmbientMoteStyle.None
                ? b1.ambientMoteStyle
                : b0.ambientMoteStyle;

            float half = SpanUnits * 0.5f;
            float yMin = -110f / GameConfigSO.PixelsPerUnit;
            float yMax = 360f / GameConfigSO.PixelsPerUnit;

            for (int i = 0; i < _motes.Count; i++)
            {
                Mote m = _motes[i];
                m.mainSr.gameObject.SetActive(visible);
                if (!visible) continue;

                float vx = m.vx;
                float vy = m.vy;
                if (style == AmbientMoteStyle.Crystals)
                {
                    vx = (-22f / GameConfigSO.PixelsPerUnit) + m.vx * 0.6f;
                    vy = -Mathf.Abs(m.vy) * 0.45f; // snow/crystals drift downward
                }
                else if (style == AmbientMoteStyle.Embers)
                {
                    vy = m.vy * 1.45f; // embers rise upward
                }

                float mx = _camX + Wrap(m.baseU + vx * _time - _camX * m.parallax, -half, half);
                float my = Wrap(m.baseY + vy * _time, yMin, yMax);
                float pulse = 0.55f + 0.45f * Mathf.Sin(_time * m.freq + m.phase);
                Color col = new Color(mCol.r, mCol.g, mCol.b, mCol.a * pulse);

                m.mainSr.transform.position = new Vector3(mx, my, 0f);
                m.mainSr.transform.localScale = new Vector3(m.sizePx, m.sizePx, 1f);
                m.mainSr.color = col;

                if (style == AmbientMoteStyle.Crystals)
                {
                    m.glowSr.transform.localPosition = Vector3.zero;
                    m.glowSr.transform.localScale = new Vector3(2f, 1f / m.sizePx, 1f);
                    m.glowSr.color = new Color(col.r, col.g, col.b, col.a * 0.55f);
                }
                else if (style == AmbientMoteStyle.Embers)
                {
                    m.glowSr.transform.localPosition = new Vector3(0f, -1f, 0f);
                    m.glowSr.transform.localScale = new Vector3(0.6f, 2f / m.sizePx, 1f);
                    m.glowSr.color = new Color(col.r, col.g, col.b, col.a * 0.35f);
                }
                else
                {
                    m.glowSr.transform.localPosition = Vector3.zero;
                    float gScale = (m.sizePx + 2f) / m.sizePx;
                    m.glowSr.transform.localScale = new Vector3(gScale, gScale, 1f);
                    m.glowSr.color = new Color(col.r, col.g, col.b, col.a * 0.25f);
                }
            }
        }

        private static Color TintFor(BiomeConfigSO biome, string kind)
        {
            return kind switch
            {
                "fish" => biome.ambientFishTint,
                "jelly" => biome.ambientJellyTint,
                _ => biome.ambientBubbleTint
            };
        }

        private static float Wrap(float value, float min, float max)
        {
            float range = max - min;
            if (range <= 0.0001f) return min;
            float r = (value - min) % range;
            if (r < 0f) r += range;
            return min + r;
        }

        private static float Range(System.Random rng, float min, float max)
            => min + (float)rng.NextDouble() * (max - min);
    }
}
