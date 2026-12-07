using System.Collections.Generic;
using ChubbyWhale.Config;
using ChubbyWhale.FX;
using ChubbyWhale.Player;
using ChubbyWhale.Services;
using UnityEngine;

namespace ChubbyWhale.Chase
{
    /// <summary>
    /// Left-edge abyss pressure wall that pursues the player continuously during normal play,
    /// parks cleanly during P1 Chaser waves, and bursts backward when P2 Boss phase begins.
    /// Renders with URP-2D-safe SpriteRenderers for the solid + gradient abyss curtain,
    /// 4 overlapping rotated pressure-wave layers, and pooled horizontal surge motes.
    /// </summary>
    public sealed class DeathWallController : MonoBehaviour
    {
        private const float Ppu = GameConfigSO.PixelsPerUnit;
        private const float DrawLeftUnits = 2400f / Ppu;
        private const float FadeLeftUnits = 460f / Ppu;
        private const float FadeRightUnits = 28f / Ppu;
        private const float VertTopUnits = 1200f / Ppu;
        private const float VertBottomUnits = -1400f / Ppu;
        private const int StreamCount = 44;
        private const float RetreatDuration = 0.85f;
        private const float RetreatOffsetSpeedUnits = 460f / Ppu;

        private struct SurgeMote
        {
            public bool active;
            public Vector2 off;
            public float vx;
            public float vy;
            public float len;
            public float size;
            public float t;
            public float life;
            public bool streak;
            public bool interior;
        }

        private sealed class WaveLayer
        {
            public PixelFxPlayer fx;
            public Color baseColor;
        }

        private static readonly float[] GradStops = { 0.0f, 0.44f, 0.74f, 0.90f, 1.0f };
        private static readonly Color[] GradColors =
        {
            new Color(0.008f, 0.022f, 0.052f, 0.88f),
            new Color(0.008f, 0.024f, 0.056f, 0.78f),
            new Color(0.010f, 0.030f, 0.068f, 0.60f),
            new Color(0.014f, 0.038f, 0.082f, 0.30f),
            new Color(0.016f, 0.048f, 0.098f, 0.0f),
        };

        private static readonly float[] RetreatYOffsetsUnits =
        {
            220f / Ppu,
            90f / Ppu,
            -30f / Ppu,
        };

        [Header("Dependencies")]
        [SerializeField] private GameConfigSO gameConfig;
        [SerializeField] private DifficultyConfigSO difficultyConfig;
        [SerializeField] private FxCatalogSO fxCatalog;

        private PlayerController _player;
        private GameStateService _gameState;
        private Camera _mainCamera;

        private bool _active;
        private bool _parked;
        private bool _retreating;
        private float _retreatTimer;
        private float _alpha = 1f;
        private float _spawnAccum;

        private Transform _waveRoot;
        private readonly List<WaveLayer> _waves = new List<WaveLayer>(4);
        private readonly SurgeMote[] _motes = new SurgeMote[StreamCount];

        private SpriteRenderer _solidCurtainRenderer;
        private SpriteRenderer _fadeCurtainRenderer;
        private Texture2D _solidTex;
        private Sprite _solidSprite;
        private Texture2D _fadeTex;
        private Sprite _fadeSprite;

        private Mesh _motesMesh;
        private MeshRenderer _motesRenderer;
        private readonly List<Vector3> _moteVerts = new List<Vector3>(StreamCount * 4);
        private readonly List<Vector2> _moteUvs = new List<Vector2>(StreamCount * 4);
        private readonly List<Color> _moteColors = new List<Color>(StreamCount * 4);
        private readonly List<int> _moteTris = new List<int>(StreamCount * 6);

        private Material _spriteDefaultMat;
        private bool _visualsBuilt;

        public float WallX { get; private set; }
        public bool IsActive => _active;
        public bool IsParked => _parked;
        public bool IsRetreating => _retreating;

        public float GapUnits => _player != null ? (_player.transform.position.x - WallX) : 0f;

        public void Initialize(
            GameConfigSO config,
            DifficultyConfigSO difficulty,
            FxCatalogSO fx,
            PlayerController player,
            GameStateService gameState,
            Camera cam = null)
        {
            gameConfig = config;
            difficultyConfig = difficulty;
            fxCatalog = fx;
            _player = player;
            _gameState = gameState;
            _mainCamera = cam != null ? cam : Camera.main;

            EnsureVisualsBuilt();
            SetVisible(false);
        }

        public void ResetWall(float playerXUnits)
        {
            EnsureVisualsBuilt();

            float startGap = gameConfig != null ? gameConfig.wallStartGap : 620f / Ppu;
            WallX = playerXUnits - startGap;
            _parked = false;
            _retreating = false;
            _retreatTimer = 0f;
            _alpha = 1f;
            _spawnAccum = 0f;

            for (int i = 0; i < _motes.Length; i++)
            {
                _motes[i] = i < 24 ? MakeMote(true, true) : default;
            }

            _active = true;
            SetVisible(true);
            SyncVisualTransforms();
            ApplyAlphaToSpritesAndWaves();
            RebuildMotesMesh();
        }

        public void DisableWall()
        {
            _active = false;
            _parked = false;
            _retreating = false;
            SetVisible(false);
        }

        public void SetParked(bool parked)
        {
            _parked = parked;
        }

        public void RetreatForBoss()
        {
            if (_retreating)
            {
                return;
            }

            EnsureVisualsBuilt();
            _active = true;
            _retreating = true;
            _retreatTimer = 0f;
            _parked = false;
            _alpha = 1f;
            SetVisible(true);

            // Pull wall into visible left screen edge so Boss P2 retreat burst is always visible (matching Godot DeathWall.gd)
            if (_player != null)
            {
                float ratio = gameConfig != null ? gameConfig.cameraPlayerScreenRatio : 0.30f;
                float leftVis = _player.transform.position.x - GetViewWidthUnits() * ratio;
                WallX = Mathf.Max(WallX, leftVis + 88f / Ppu);
            }

            if (fxCatalog != null)
            {
                Transform host = transform.parent != null ? transform.parent : transform;
                float baseY = _player != null ? _player.transform.position.y : 0f;
                for (int i = 0; i < RetreatYOffsetsUnits.Length; i++)
                {
                    var go = new GameObject("WallRetreatFx");
                    go.transform.SetParent(host, false);
                    go.transform.position = new Vector3(WallX + 16f / Ppu, baseY + RetreatYOffsetsUnits[i], 0f);
                    go.transform.localScale = new Vector3(1.70f, 1.70f, 1f);
                    var fx = go.AddComponent<PixelFxPlayer>();
                    if (fx.Play(fxCatalog, "chase/wall_retreat", oneShot: true, speedScale: 1.35f, normalizedPhase: i * 0.14f, autoDestroy: true, sortingLayer: "ChaseBoss", sortingOrder: 3))
                    {
                        fx.Renderer.color = new Color(0.75f, 0.94f, 1.0f, 0.94f);
                    }
                    else
                    {
                        SafeDestroy(go);
                    }
                }
            }

            SyncVisualTransforms();
            ApplyAlphaToSpritesAndWaves();
            RebuildMotesMesh();
        }

        public void StepWall(float dt)
        {
            if (!_active || _player == null)
            {
                return;
            }

            if (_gameState != null && !_gameState.IsRunning)
            {
                return;
            }

            if (_retreating)
            {
                _retreatTimer += dt;
                WallX += (_player.SpeedUnits - RetreatOffsetSpeedUnits) * dt;
                _alpha = Mathf.Max(0f, 1f - _retreatTimer / RetreatDuration);
                SyncVisualTransforms();
                ApplyAlphaToSpritesAndWaves();
                RebuildMotesMesh();

                if (_retreatTimer >= RetreatDuration)
                {
                    _active = false;
                    _retreating = false;
                    _alpha = 1f;
                    SetVisible(false);
                }
                return;
            }

            if (_parked)
            {
                WallX += _player.SpeedUnits * dt;
            }
            else
            {
                float dist = _gameState != null ? _gameState.DistanceUnits : Mathf.Max(0f, _player.transform.position.x);
                float wallSpd = difficultyConfig != null && gameConfig != null
                    ? difficultyConfig.GetWallSpeed(gameConfig, dist, GapUnits)
                    : 455f / Ppu;
                WallX += wallSpd * dt;
            }

            StepMotes(dt);
            SyncVisualTransforms();
            ApplyAlphaToSpritesAndWaves();
            RebuildMotesMesh();

            if (_player.Alive && _player.transform.position.x <= WallX)
            {
                _player.Kill("caught_by_wall");
            }
        }

        private void OnDestroy()
        {
            SafeDestroy(_solidSprite);
            SafeDestroy(_solidTex);
            SafeDestroy(_fadeSprite);
            SafeDestroy(_fadeTex);
            SafeDestroy(_motesMesh);
            SafeDestroy(_spriteDefaultMat);
        }

        private static void SafeDestroy(Object obj)
        {
            if (obj == null) return;
            if (Application.isPlaying) Destroy(obj);
            else DestroyImmediate(obj);
        }

        private void EnsureVisualsBuilt()
        {
            if (_visualsBuilt)
            {
                return;
            }

            _visualsBuilt = true;
            _spriteDefaultMat = new Material(Shader.Find("Sprites/Default"));

            // 1. Standard URP-2D-safe SpriteRenderers for left abyss curtain (no Mesh UV artifacts)
            _solidTex = new Texture2D(1, 1, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp
            };
            _solidTex.SetPixel(0, 0, Color.white);
            _solidTex.Apply(false, true);
            _solidSprite = Sprite.Create(_solidTex, new Rect(0, 0, 1, 1), new Vector2(1f, 0.5f), 1f, 0, SpriteMeshType.FullRect);

            var solidGo = new GameObject("AbyssCurtainSolid");
            solidGo.transform.SetParent(transform, false);
            _solidCurtainRenderer = solidGo.AddComponent<SpriteRenderer>();
            _solidCurtainRenderer.sharedMaterial = _spriteDefaultMat;
            _solidCurtainRenderer.sprite = _solidSprite;
            _solidCurtainRenderer.sortingLayerName = "ChaseBoss";
            _solidCurtainRenderer.sortingOrder = 0;

            _fadeTex = BuildGradientTexture(256, 4);
            _fadeSprite = Sprite.Create(_fadeTex, new Rect(0, 0, 256, 4), new Vector2(0f, 0.5f), 1f, 0, SpriteMeshType.FullRect);

            var fadeGo = new GameObject("AbyssCurtainFade");
            fadeGo.transform.SetParent(transform, false);
            _fadeCurtainRenderer = fadeGo.AddComponent<SpriteRenderer>();
            _fadeCurtainRenderer.sharedMaterial = _spriteDefaultMat;
            _fadeCurtainRenderer.sprite = _fadeSprite;
            _fadeCurtainRenderer.sortingLayerName = "ChaseBoss";
            _fadeCurtainRenderer.sortingOrder = 0;

            // 2. Four overlapping rotated pressure wave sprite-sheet layers (+90 deg CW in Godot = -90 deg Z in Unity)
            // Vertical scale 3.25 spans ~1040 px vertically so jumping never clips wave ends inside viewport.
            var waveGo = new GameObject("PressureWave");
            waveGo.transform.SetParent(transform, false);
            _waveRoot = waveGo.transform;

            if (fxCatalog != null)
            {
                float oy = 210f / Ppu;
                AddWaveLayer(-375f / Ppu, oy, -3.25f, 2.55f, 1.15f, 0.72f, new Color(0.24f, 0.46f, 0.68f, 0.50f));
                AddWaveLayer(-255f / Ppu, oy, 3.25f, 2.35f, 1.38f, 0.23f, new Color(0.32f, 0.58f, 0.82f, 0.58f));
                AddWaveLayer(-138f / Ppu, oy, 3.25f, 2.15f, 1.65f, 0.00f, new Color(0.80f, 0.92f, 1.00f, 0.86f));
                AddWaveLayer(-118f / Ppu, oy, -3.25f, 1.80f, 2.25f, 0.47f, new Color(0.88f, 0.97f, 1.00f, 0.58f));
            }

            // 3. Pooled surge motes mesh
            var motesGo = new GameObject("SurgeMotes");
            motesGo.transform.SetParent(transform, false);
            var motesMf = motesGo.AddComponent<MeshFilter>();
            _motesRenderer = motesGo.AddComponent<MeshRenderer>();
            _motesRenderer.sharedMaterial = _spriteDefaultMat;
            _motesRenderer.sortingLayerName = "ChaseBoss";
            _motesRenderer.sortingOrder = 2;
            _motesMesh = new Mesh { name = "DeathWallMotesMesh" };
            _motesMesh.MarkDynamic();
            motesMf.sharedMesh = _motesMesh;
        }

        private static Texture2D BuildGradientTexture(int width, int height)
        {
            var tex = new Texture2D(width, height, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };

            var row = new Color[width];
            for (int x = 0; x < width; x++)
            {
                float u = (float)x / (width - 1);
                row[x] = SampleGrad(u);
            }

            var pixels = new Color[width * height];
            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    pixels[y * width + x] = row[x];
                }
            }

            tex.SetPixels(pixels);
            tex.Apply(false, true);
            return tex;
        }

        private static Color SampleGrad(float u)
        {
            for (int i = 0; i < GradStops.Length - 1; i++)
            {
                if (u <= GradStops[i + 1])
                {
                    float t = Mathf.InverseLerp(GradStops[i], GradStops[i + 1], u);
                    return Color.Lerp(GradColors[i], GradColors[i + 1], t);
                }
            }
            return GradColors[GradColors.Length - 1];
        }

        private void AddWaveLayer(float ox, float oy, float sx, float sy, float speed, float phase, Color col)
        {
            var go = new GameObject("WaveLayer");
            go.transform.SetParent(_waveRoot, false);
            go.transform.localPosition = new Vector3(ox, oy, 0f);
            go.transform.localEulerAngles = new Vector3(0f, 0f, -90f);
            go.transform.localScale = new Vector3(sx, sy, 1f);

            var fx = go.AddComponent<PixelFxPlayer>();
            if (!fx.Play(fxCatalog, "wall/pressure_wave", oneShot: false, speedScale: speed, normalizedPhase: phase, autoDestroy: false, sortingLayer: "ChaseBoss", sortingOrder: 1))
            {
                SafeDestroy(go);
                return;
            }

            fx.Renderer.color = col;
            _waves.Add(new WaveLayer { fx = fx, baseColor = col });
        }

        private void SetVisible(bool visible)
        {
            if (_solidCurtainRenderer != null) _solidCurtainRenderer.enabled = visible;
            if (_fadeCurtainRenderer != null) _fadeCurtainRenderer.enabled = visible;
            if (_motesRenderer != null) _motesRenderer.enabled = visible;
            if (_waveRoot != null) _waveRoot.gameObject.SetActive(visible);
        }

        private void SyncVisualTransforms()
        {
            transform.position = new Vector3(WallX, 0f, 0f);
            float py = _player != null ? _player.transform.position.y : 0f;
            float spanY = VertTopUnits - VertBottomUnits;
            float midY = py + (VertTopUnits + VertBottomUnits) * 0.5f;

            if (_solidCurtainRenderer != null)
            {
                float solidW = DrawLeftUnits - FadeLeftUnits;
                _solidCurtainRenderer.transform.localPosition = new Vector3(-FadeLeftUnits, midY, 0f);
                _solidCurtainRenderer.transform.localScale = new Vector3(solidW, spanY, 1f);
            }

            if (_fadeCurtainRenderer != null)
            {
                float fadeW = FadeLeftUnits + FadeRightUnits;
                _fadeCurtainRenderer.transform.localPosition = new Vector3(-FadeLeftUnits, midY, 0f);
                _fadeCurtainRenderer.transform.localScale = new Vector3(fadeW / 256f, spanY / 4f, 1f);
            }

            if (_waveRoot != null)
            {
                _waveRoot.position = new Vector3(WallX, py, 0f);
            }
        }

        private void ApplyAlphaToSpritesAndWaves()
        {
            if (_solidCurtainRenderer != null)
            {
                Color sc = GradColors[0];
                sc.a *= _alpha;
                _solidCurtainRenderer.color = sc;
            }

            if (_fadeCurtainRenderer != null)
            {
                _fadeCurtainRenderer.color = new Color(1f, 1f, 1f, _alpha);
            }

            for (int i = 0; i < _waves.Count; i++)
            {
                WaveLayer layer = _waves[i];
                if (layer.fx != null && layer.fx.Renderer != null)
                {
                    Color c = layer.baseColor;
                    c.a *= _alpha;
                    layer.fx.Renderer.color = c;
                }
            }
        }

        private SurgeMote MakeMote(bool interior, bool initialPrewarm = false)
        {
            float baseY = _player != null ? _player.transform.position.y : 0f;
            var m = new SurgeMote
            {
                active = true,
                interior = interior
            };

            if (interior)
            {
                m.streak = Random.value < 0.72f;
                m.off = new Vector2(Random.Range(-430f, -32f) / Ppu, baseY + Random.Range(-140f, 560f) / Ppu);
                m.life = Random.Range(0.55f, 1.05f);
                if (m.streak)
                {
                    m.vx = Random.Range(120f, 230f) / Ppu;
                    m.vy = Random.Range(-8f, 8f) / Ppu;
                    m.len = Random.Range(24f, 58f) / Ppu;
                    m.size = Random.value < 0.66f ? 2f / Ppu : 3f / Ppu;
                }
                else
                {
                    m.vx = Random.Range(55f, 110f) / Ppu;
                    m.vy = Random.Range(12f, 38f) / Ppu;
                    int r = Random.Range(0, 3);
                    m.size = (3 + r) / Ppu;
                }
            }
            else
            {
                m.streak = Random.value < 0.58f;
                m.off = new Vector2(Random.Range(-28f, 8f) / Ppu, baseY + Random.Range(-120f, 540f) / Ppu);
                m.life = Random.Range(0.28f, 0.55f);
                if (m.streak)
                {
                    m.vx = Random.Range(75f, 150f) / Ppu;
                    m.vy = Random.Range(-10f, 10f) / Ppu;
                    m.len = Random.Range(8f, 20f) / Ppu;
                    m.size = 2f / Ppu;
                }
                else
                {
                    m.vx = Random.Range(35f, 80f) / Ppu;
                    m.vy = Random.Range(10f, 34f) / Ppu;
                    float[] sizes = { 2f, 3f, 3f, 4f };
                    m.size = sizes[Random.Range(0, sizes.Length)] / Ppu;
                }
            }

            if (initialPrewarm)
            {
                m.t = Random.Range(0f, m.life * 0.8f);
            }

            return m;
        }

        private void StepMotes(float dt)
        {
            int activeCount = 0;
            for (int i = 0; i < _motes.Length; i++)
            {
                if (!_motes[i].active) continue;
                _motes[i].t += dt;
                if (_motes[i].t >= _motes[i].life)
                {
                    _motes[i].active = false;
                    continue;
                }

                _motes[i].off.x += _motes[i].vx * dt;
                _motes[i].off.y += _motes[i].vy * dt;
                if (!_motes[i].streak)
                {
                    _motes[i].vy += (18f / Ppu) * dt;
                }
                activeCount++;
            }

            _spawnAccum += dt * 54f;
            while (_spawnAccum >= 1f)
            {
                _spawnAccum -= 1f;
                if (activeCount >= StreamCount) break;
                for (int i = 0; i < _motes.Length; i++)
                {
                    if (!_motes[i].active)
                    {
                        _motes[i] = MakeMote(Random.value < 0.62f);
                        activeCount++;
                        break;
                    }
                }
            }
        }

        private void RebuildMotesMesh()
        {
            if (_motesMesh == null) return;
            _moteVerts.Clear();
            _moteUvs.Clear();
            _moteColors.Clear();
            _moteTris.Clear();

            for (int i = 0; i < _motes.Length; i++)
            {
                SurgeMote m = _motes[i];
                if (!m.active) continue;

                float u = Mathf.Clamp01(m.t / Mathf.Max(m.life, 0.001f));
                float k = 1f - u;
                float env = Mathf.Sin(Mathf.PI * u);

                float px = Mathf.Round(m.off.x * Ppu) / Ppu;
                float py = m.off.y;
                float w;
                Color col;

                if (m.interior)
                {
                    float a = (m.streak ? 0.24f : 0.30f) * env * _alpha;
                    if (m.streak)
                    {
                        w = Mathf.Round(m.len * Ppu * (0.6f + 0.4f * k)) / Ppu;
                        col = new Color(0.24f, 0.58f, 0.82f, a);
                    }
                    else
                    {
                        w = m.size;
                        col = new Color(0.30f, 0.66f, 0.88f, a);
                    }
                }
                else
                {
                    float a = (0.55f * env + 0.12f) * k * _alpha;
                    if (m.streak)
                    {
                        w = Mathf.Round(m.len * Ppu * k) / Ppu;
                        col = new Color(0.42f, 0.82f, 0.98f, a);
                    }
                    else
                    {
                        w = m.size;
                        col = new Color(0.56f, 0.88f, 1.0f, a * 0.85f);
                    }
                }

                if (w > 0f && col.a > 0.002f)
                {
                    AddMoteQuad(px, py, px + w, py + m.size, col);
                }
            }

            _motesMesh.Clear();
            _motesMesh.SetVertices(_moteVerts);
            _motesMesh.SetUVs(0, _moteUvs);
            _motesMesh.SetColors(_moteColors);
            _motesMesh.SetTriangles(_moteTris, 0);
            _motesMesh.RecalculateBounds();
        }

        private void AddMoteQuad(float x0, float y0, float x1, float y1, Color col)
        {
            int idx = _moteVerts.Count;
            _moteVerts.Add(new Vector3(x0, y0, 0f));
            _moteVerts.Add(new Vector3(x0, y1, 0f));
            _moteVerts.Add(new Vector3(x1, y1, 0f));
            _moteVerts.Add(new Vector3(x1, y0, 0f));

            _moteUvs.Add(Vector2.zero);
            _moteUvs.Add(Vector2.up);
            _moteUvs.Add(Vector2.one);
            _moteUvs.Add(Vector2.right);

            _moteColors.Add(col);
            _moteColors.Add(col);
            _moteColors.Add(col);
            _moteColors.Add(col);

            _moteTris.Add(idx);
            _moteTris.Add(idx + 1);
            _moteTris.Add(idx + 2);
            _moteTris.Add(idx);
            _moteTris.Add(idx + 2);
            _moteTris.Add(idx + 3);
        }

        private float GetViewWidthUnits()
        {
            Camera cam = _mainCamera != null ? _mainCamera : Camera.main;
            if (cam != null && cam.orthographic)
            {
                return 2f * cam.orthographicSize * cam.aspect;
            }

            return 20f;
        }
    }
}
