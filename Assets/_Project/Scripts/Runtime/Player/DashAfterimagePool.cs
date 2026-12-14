using System.Collections.Generic;
using ChubbyWhale.Config;
using ChubbyWhale.FX;
using UnityEngine;
using UnityEngine.Pool;

namespace ChubbyWhale.Player
{
    /// <summary>
    /// World-space pooled dash afterimages and pixel-snapped bubble trail/burst particles.
    /// Must NOT be parented under Player so ghosts and particles stay behind in world coordinates.
    /// </summary>
    public sealed class DashAfterimagePool : MonoBehaviour
    {
        private const float GhostInterval = 0.076f;
        private const float GhostLife = 0.27f;
        private const float GhostDriftUnits = 24f / GameConfigSO.PixelsPerUnit;
        private const float GhostAlpha = 0.48f;
        private const float DashFadeLeadSec = 0.25f;
        private const float CoastAfterglowSec = 0.35f;
        private const float CoastBubbleRate = 18f;
        private static readonly Vector4 GhostHdrModulate = new Vector4(0.46f, 1.55f, 2.10f, 1f);
        private static readonly Color GhostColorStart = new Color(0.76f, 0.99f, 1.00f, 1f);
        private static readonly Color GhostColorMid = new Color(0.26f, 0.86f, 1.00f, 1f);
        private static readonly Color GhostColorEnd = new Color(0.14f, 0.50f, 0.96f, 1f);
        private static readonly Color GhostTintFallback = new Color(0.46f, 1.0f, 1.0f, 0.36f);
        private static readonly int ModulatePropId = Shader.PropertyToID("_Modulate");
        private static readonly int SilhouettePropId = Shader.PropertyToID("_Silhouette");

        private const float TrailRate = 32f;
        private const float TrailLife = 0.30f;
        private const float TrailVxMin = -165f / GameConfigSO.PixelsPerUnit;
        private const float TrailVxMax = -70f / GameConfigSO.PixelsPerUnit;
        private const float TrailVyRange = 22f / GameConfigSO.PixelsPerUnit;

        private const int BurstSplashCount = 10;
        private const float BurstSpreadRad = 0.58f;
        private const float BurstSpeedMin = 175f / GameConfigSO.PixelsPerUnit;
        private const float BurstSpeedMax = 350f / GameConfigSO.PixelsPerUnit;
        private const float BurstLife = 0.23f;
        private const float CompactRingLife = 0.16f;
        private const float DoubleJumpRippleLife = 0.22f;
        private const float DoubleJumpGhostLife = 0.18f;

        private const float BubbleRiseAccel = 95f / GameConfigSO.PixelsPerUnit;
        private const float DragPerSec = 3.6f;

        private static readonly Color ColTrail = new Color(0.55f, 0.93f, 1.00f, 0.88f);
        private static readonly Color ColTrailHighlight = new Color(0.92f, 1.00f, 1.00f, 0.92f);
        private static readonly Color ColBurst = new Color(0.76f, 0.97f, 1.00f, 0.90f);
        private static readonly int[] TrailSizesPx = { 3, 3, 4, 4, 5 };
        private static readonly int[] BurstSizesPx = { 3, 3, 4, 5 };

        private sealed class ActiveGhost
        {
            public SpriteRenderer renderer;
            public Vector3 startPos;
            public Vector3 startScale;
            public Quaternion startRot;
            public float initialAlpha;
            public float lifeMax;
            public float age;
        }

        private sealed class ActiveParticle
        {
            public SpriteRenderer renderer;
            public Vector2 pos;
            public Vector2 vel;
            public float life;
            public float lifeMax;
            public Color baseColor;
            public float accelY = BubbleRiseAccel;
            public float dragPerSec = DragPerSec;
            public bool rotateToVel;
            public Vector2 baseScale = Vector2.one;
            public float shrinkEndFactor;
            public float alphaPower = 2.0f;
        }

        private sealed class ActiveShieldRing
        {
            public GameObject go;
            public LineRenderer outer;
            public LineRenderer inner;
            public Vector2 center;
            public float baseRadius;
            public float scaleX;
            public float age;
        }

        private sealed class ActiveCompactRing
        {
            public GameObject go;
            public LineRenderer ring;
            public Vector2 center;
            public float age;
        }

        private sealed class ActiveDoubleJumpRipple
        {
            public GameObject go;
            public LineRenderer ring;
            public Vector2 center;
            public float age;
        }

        private sealed class ActiveDoubleJumpArc
        {
            public GameObject go;
            public LineRenderer arc;
            public float age;
            public float duration;
            public bool droplet1Spawned;
            public bool droplet2Spawned;
        }

        private sealed class ActivePlantDrop
        {
            public GameObject go;
            public SpriteRenderer renderer;
            public Vector2 startPos;
            public float age;
        }

        [SerializeField] private FxCatalogSO fxCatalog;
        [SerializeField] private UiSpriteCatalogSO uiCatalog;

        private readonly List<ActiveGhost> _activeGhosts = new List<ActiveGhost>(16);
        private readonly List<ActiveParticle> _activeParticles = new List<ActiveParticle>(128);
        private readonly List<GameObject> _activeFxObjects = new List<GameObject>(16);
        private readonly List<ActivePlantDrop> _activePlantDrops = new List<ActivePlantDrop>(8);
        private readonly List<ActiveShieldRing> _activeShieldRings = new List<ActiveShieldRing>(4);
        private readonly List<ActiveCompactRing> _activeCompactRings = new List<ActiveCompactRing>(4);
        private readonly List<ActiveDoubleJumpRipple> _activeDoubleJumpRipples = new List<ActiveDoubleJumpRipple>(4);
        private ActiveDoubleJumpArc _activeDoubleJumpArc;
        private readonly Gradient _doubleJumpArcGradient = new Gradient();
        private readonly GradientColorKey[] _doubleJumpArcColorKeys =
        {
            new GradientColorKey(new Color(0.14f, 0.52f, 0.96f), 0f),
            new GradientColorKey(new Color(0.34f, 0.90f, 1.00f), 0.58f),
            new GradientColorKey(new Color(0.94f, 1.00f, 1.00f), 1f)
        };
        private readonly GradientAlphaKey[] _doubleJumpArcAlphaKeys = new GradientAlphaKey[4];
        private TrailRenderer _tailRibbon;
        private float _ribbonTime;

        private ObjectPool<SpriteRenderer> _ghostPool;
        private ObjectPool<SpriteRenderer> _particlePool;
        private Material _ghostHdrMat;
        private Material _ghostGlowMat;
        private Material _additiveMat;
        private Material _ringMat;
        private Sprite _pixelSquareSprite;
        private Texture2D _pixelTex;
        private Sprite _glossyBubbleSprite;
        private Texture2D _glossyBubbleTex;
        private Sprite _waterBladeSprite;
        private Texture2D _waterBladeTex;
        private Sprite _starSparkleSprite;
        private Texture2D _starSparkleTex;

        private Transform _playerTransform;
        private SpriteRenderer _playerSprite;
        private bool _dashing;
        private float _dashIntensity = 1f;
        private float _coastTimer;
        private float _coastEmitAcc;
        private float _ghostTimer;
        private float _emitAcc;

        public int ActiveGhostCount => _activeGhosts.Count;
        public int ActiveParticleCount => _activeParticles.Count;

        public void SetCatalogs(FxCatalogSO fx, UiSpriteCatalogSO ui)
        {
            if (fx != null) fxCatalog = fx;
            if (ui != null) uiCatalog = ui;
        }

        public void Initialize(Transform playerTransform, SpriteRenderer playerSprite)
        {
            _playerTransform = playerTransform;
            _playerSprite = playerSprite;
            EnsurePools();
        }

        public void StartDash()
        {
            EnsurePools();
            _dashing = true;
            _dashIntensity = 1f;
            _coastTimer = 0f;
            _coastEmitAcc = 0f;
            _ghostTimer = 0f;
            _emitAcc = 0f;
            _ribbonTime = 0f;
            SpawnBurst();
            if (_playerTransform != null)
            {
                Vector2 ringCenter = (Vector2)_playerTransform.position + new Vector2(
                    -10f / GameConfigSO.PixelsPerUnit,
                    56f / GameConfigSO.PixelsPerUnit);
                SpawnCompactWaterRing(ringCenter);
                ActivateTailRibbon();
            }
        }

        public void SetDashRemaining(float remainingSec)
        {
            float u = Mathf.Clamp01(remainingSec / DashFadeLeadSec);
            _dashIntensity = u * u * (3f - 2f * u);
            if (_tailRibbon != null && _dashing)
            {
                _tailRibbon.widthMultiplier = Mathf.Lerp(0.28f, 1f, _dashIntensity);
            }
        }

        public void StopDash()
        {
            bool wasDashing = _dashing;
            _dashing = false;
            _dashIntensity = 0f;
            if (_tailRibbon != null) _tailRibbon.emitting = false;
            if (wasDashing && _playerTransform != null)
            {
                _coastTimer = CoastAfterglowSec;
                _coastEmitAcc = 0f;
                SpawnStopBubbles();
            }
        }

        public void ClearAll()
        {
            _dashing = false;
            _dashIntensity = 1f;
            _coastTimer = 0f;
            _coastEmitAcc = 0f;
            _ghostTimer = 0f;
            _emitAcc = 0f;
            _ribbonTime = 0f;

            if (_tailRibbon != null)
            {
                _tailRibbon.emitting = false;
                _tailRibbon.Clear();
            }

            for (int i = _activeGhosts.Count - 1; i >= 0; i--)
            {
                _ghostPool.Release(_activeGhosts[i].renderer);
            }
            _activeGhosts.Clear();

            for (int i = _activeParticles.Count - 1; i >= 0; i--)
            {
                _particlePool.Release(_activeParticles[i].renderer);
            }
            _activeParticles.Clear();

            for (int i = _activeFxObjects.Count - 1; i >= 0; i--)
            {
                if (_activeFxObjects[i] != null) Destroy(_activeFxObjects[i]);
            }
            _activeFxObjects.Clear();

            for (int i = _activePlantDrops.Count - 1; i >= 0; i--)
            {
                if (_activePlantDrops[i].go != null) Destroy(_activePlantDrops[i].go);
            }
            _activePlantDrops.Clear();

            for (int i = _activeShieldRings.Count - 1; i >= 0; i--)
            {
                if (_activeShieldRings[i].go != null) Destroy(_activeShieldRings[i].go);
            }
            _activeShieldRings.Clear();

            for (int i = _activeCompactRings.Count - 1; i >= 0; i--)
            {
                if (_activeCompactRings[i].go != null) Destroy(_activeCompactRings[i].go);
            }
            _activeCompactRings.Clear();

            for (int i = _activeDoubleJumpRipples.Count - 1; i >= 0; i--)
            {
                if (_activeDoubleJumpRipples[i].go != null) Destroy(_activeDoubleJumpRipples[i].go);
            }
            _activeDoubleJumpRipples.Clear();
            CancelDoubleJumpArc();
        }

        public void SpawnDoubleJumpFx(Vector2 footWorldPos, float flipDuration = 0.34f)
        {
            EnsurePools();
            const float ppu = GameConfigSO.PixelsPerUnit;

            // 1) Elliptical ice-white water-kick ripple at takeoff point
            SpawnDoubleJumpRipple(footWorldPos + new Vector2(0f, 4f / ppu));

            // 2) Torso-following clockwise crescent hydro swirl synced to the 360 flip
            StartDoubleJumpArc(Mathf.Max(flipDuration, 0.12f));

            // 3) Centrifugal droplets, rising bubbles, and 2 crisp star sparkles
            Vector2 torsoPos = footWorldPos + new Vector2(0f, 48f / ppu);
            for (int i = 0; i < 6; i++)
            {
                float frac = (i + 0.5f) / 6f;
                float ang = Mathf.Lerp(-2.55f, -0.55f, frac) + UnityEngine.Random.Range(-0.14f, 0.14f);
                Vector2 dir = new Vector2(Mathf.Cos(ang), Mathf.Sin(ang));
                Vector2 pos = footWorldPos + new Vector2(UnityEngine.Random.Range(-14f, 14f) / ppu, UnityEngine.Random.Range(4f, 20f) / ppu);
                float spd = UnityEngine.Random.Range(135f, 245f) / ppu;
                float life = UnityEngine.Random.Range(0.20f, 0.30f);
                float lenSc = UnityEngine.Random.Range(0.36f, 0.58f);
                float thSc = UnityEngine.Random.Range(0.34f, 0.52f);
                Color col = (i % 2 == 0) ? ColTrailHighlight : ColBurst;
                EmitCustomParticle(
                    _waterBladeSprite != null ? _waterBladeSprite : _pixelSquareSprite,
                    pos, dir * spd, life, new Vector2(lenSc, thSc),
                    col, accelY: -135f / ppu, dragPerSec: 4.2f, rotateToVel: true, shrinkEndFactor: 0.52f, useAdditive: true);
            }

            if (_glossyBubbleSprite != null)
            {
                for (int i = 0; i < 4; i++)
                {
                    Vector2 pos = torsoPos + new Vector2(UnityEngine.Random.Range(-24f, 18f) / ppu, UnityEngine.Random.Range(-28f, 12f) / ppu);
                    Vector2 vel = new Vector2(UnityEngine.Random.Range(-95f, 35f) / ppu, UnityEngine.Random.Range(-15f, 42f) / ppu);
                    float diamPx = UnityEngine.Random.Range(4.8f, 9.2f);
                    EmitCustomParticle(
                        _glossyBubbleSprite, pos, vel, UnityEngine.Random.Range(0.28f, 0.44f),
                        new Vector2(diamPx / 24f, diamPx / 24f), new Color(1f, 1f, 1f, 0.88f),
                        accelY: 96f / ppu, dragPerSec: 3.4f, rotateToVel: false, shrinkEndFactor: -0.08f, useAdditive: false);
                }
            }

            if (_starSparkleSprite != null)
            {
                for (int i = 0; i < 2; i++)
                {
                    Vector2 pos = torsoPos + new Vector2(UnityEngine.Random.Range(-26f, 26f) / ppu, UnityEngine.Random.Range(-16f, 28f) / ppu);
                    Vector2 vel = new Vector2(UnityEngine.Random.Range(-65f, 45f) / ppu, UnityEngine.Random.Range(12f, 45f) / ppu);
                    float sc = UnityEngine.Random.Range(0.42f, 0.68f);
                    EmitCustomParticle(
                        _starSparkleSprite, pos, vel, UnityEngine.Random.Range(0.22f, 0.34f),
                        new Vector2(sc, sc), ColTrailHighlight, accelY: 18f / ppu, dragPerSec: 3.4f,
                        rotateToVel: false, shrinkEndFactor: 0.55f, useAdditive: true);
                }
            }
        }

        public void SpawnDoubleJumpGhost(float alpha = 0.28f)
        {
            EnsurePools();
            if (_playerSprite == null || _playerSprite.sprite == null) return;

            SpriteRenderer sr = _ghostPool.Get();
            sr.sprite = _playerSprite.sprite;
            sr.flipX = _playerSprite.flipX;
            if (_ghostGlowMat != null)
            {
                sr.sharedMaterial = _ghostGlowMat;
                Color c = GhostColorStart;
                c.a = alpha;
                sr.color = c;
            }
            else if (_ghostHdrMat != null)
            {
                sr.sharedMaterial = _ghostHdrMat;
                sr.color = new Color(1f, 1f, 1f, alpha);
            }
            else
            {
                Color c = GhostTintFallback;
                c.a = alpha;
                sr.color = c;
            }

            Vector3 worldPos = _playerSprite.transform.position;
            Vector3 worldScale = _playerSprite.transform.lossyScale;
            Quaternion worldRot = _playerSprite.transform.rotation;
            sr.transform.position = worldPos;
            sr.transform.rotation = worldRot;
            sr.transform.localScale = worldScale;

            _activeGhosts.Add(new ActiveGhost
            {
                renderer = sr,
                startPos = worldPos,
                startScale = worldScale,
                startRot = worldRot,
                initialAlpha = alpha,
                lifeMax = DoubleJumpGhostLife,
                age = 0f
            });
        }

        public void CancelDoubleJumpArc()
        {
            if (_activeDoubleJumpArc != null)
            {
                if (_activeDoubleJumpArc.go != null) Destroy(_activeDoubleJumpArc.go);
                _activeDoubleJumpArc = null;
            }
        }

        public void SpawnHitBurst(Vector2 worldPos)
        {
            EnsurePools();
            if (SpawnOneShotFx(
                "action/crit_hit",
                worldPos,
                scale: 1.5f,
                speedScale: 1.25f,
                tint: new Color(1.0f, 0.98f, 0.95f, 0.96f),
                sortingOrder: 4,
                flipX: true))
            {
                return;
            }

            for (int i = 0; i < 10; i++)
            {
                float ang = UnityEngine.Random.Range(0f, Mathf.PI * 2f);
                float spd = UnityEngine.Random.Range(2.2f, 5.2f);
                Color col = i % 2 == 0 ? new Color(1.0f, 0.92f, 0.72f, 1f) : new Color(1.0f, 0.55f, 0.45f, 1f);
                EmitParticle(worldPos, new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * spd, 0.22f, 4, col);
            }
        }

        public void SpawnPlantDrop(Vector2 worldPos, string plantId)
        {
            if (uiCatalog == null || string.IsNullOrEmpty(plantId)) return;
            Sprite icon = uiCatalog.GetPlantIcon(plantId);
            if (icon == null) return;

            var go = new GameObject($"PlantDrop_{plantId}");
            go.transform.SetParent(transform, false);
            go.transform.position = new Vector3(worldPos.x, worldPos.y, 0f);
            go.transform.localScale = new Vector3(0.86f, 0.86f, 1f);

            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = icon;
            sr.sortingLayerName = "Player";
            sr.sortingOrder = 4;
            sr.color = new Color(1.0f, 0.88f, 0.78f, 0.96f);

            _activePlantDrops.Add(new ActivePlantDrop
            {
                go = go,
                renderer = sr,
                startPos = worldPos,
                age = 0f
            });
        }

        public void SpawnShieldBreak(Vector2 worldPos, float radiusUnits, float scaleX)
        {
            EnsurePools();

            // 1) Expanding bright flash ring (0..0.13s, matching Godot DashFx._ShieldBurstFx)
            SpawnShieldFlashRing(worldPos, radiusUnits, scaleX);

            // 2) 18 glossy bubbles with translucent core + bright rim + top-left glint
            const float ppu = GameConfigSO.PixelsPerUnit;
            for (int i = 0; i < 18; i++)
            {
                float ang = (Mathf.PI * 2f * i / 18f) + UnityEngine.Random.Range(-0.16f, 0.16f);
                Vector2 dir = new Vector2(Mathf.Cos(ang) * scaleX, Mathf.Sin(ang)).normalized;
                Vector2 p = worldPos + new Vector2(Mathf.Cos(ang) * radiusUnits * scaleX, Mathf.Sin(ang) * radiusUnits) * UnityEngine.Random.Range(0.86f, 1.04f);
                float spd = UnityEngine.Random.Range(140f, 290f) / ppu * (Mathf.Cos(ang) > 0.15f ? 1.25f : 1f);
                Vector2 vel = dir * spd + new Vector2(45f / ppu, 35f / ppu);
                float diameterPx = UnityEngine.Random.Range(7.2f, 17.6f);
                float life = UnityEngine.Random.Range(0.24f, 0.36f);
                EmitCustomParticle(
                    _glossyBubbleSprite != null ? _glossyBubbleSprite : _pixelSquareSprite,
                    p, vel, life, new Vector2(diameterPx / 24f, diameterPx / 24f),
                    Color.white, accelY: 135f / ppu, dragPerSec: 4.2f, rotateToVel: false, shrinkEndFactor: -0.15f);
            }

            // 3) 16 splashing droplet streaks outward (especially forward rim)
            for (int i = 0; i < 16; i++)
            {
                float ang = UnityEngine.Random.Range(-Mathf.PI * 0.65f, Mathf.PI * 0.85f);
                Vector2 dir = new Vector2(Mathf.Cos(ang) * scaleX, Mathf.Sin(ang)).normalized;
                Vector2 p = worldPos + new Vector2(Mathf.Cos(ang) * radiusUnits * scaleX, Mathf.Sin(ang) * radiusUnits) * UnityEngine.Random.Range(0.92f, 1.08f);
                Vector2 vel = dir * (UnityEngine.Random.Range(210f, 420f) / ppu) + new Vector2(60f / ppu, 25f / ppu);
                float lenPx = UnityEngine.Random.Range(7f, 15f);
                float life = UnityEngine.Random.Range(0.16f, 0.27f);
                EmitCustomParticle(
                    _pixelSquareSprite,
                    p, vel, life, new Vector2(lenPx, 2.4f),
                    new Color(0.76f, 0.97f, 1f, 0.92f), accelY: -140f / ppu, dragPerSec: 5.2f, rotateToVel: true, shrinkEndFactor: 0.45f);
            }

            // 4) 7 fractured water-film arc droplets around rim
            for (int i = 0; i < 7; i++)
            {
                float a = (Mathf.PI * 2f * i / 7f) + UnityEngine.Random.Range(-0.14f, 0.14f);
                Vector2 dir = new Vector2(Mathf.Cos(a) * scaleX, Mathf.Sin(a)).normalized;
                Vector2 p = worldPos + new Vector2(Mathf.Cos(a) * radiusUnits * scaleX, Mathf.Sin(a) * radiusUnits);
                Vector2 vel = dir * (UnityEngine.Random.Range(125f, 210f) / ppu);
                EmitCustomParticle(
                    _pixelSquareSprite,
                    p, vel, 0.26f, new Vector2(18f, 3.4f),
                    new Color(0.90f, 0.99f, 1f, 0.92f), accelY: 0f, dragPerSec: 2.4f, rotateToVel: true, shrinkEndFactor: 0.55f);
            }
        }

        public void SpawnLandingDust(Vector2 worldPos, float intensity = 1f)
        {
            EnsurePools();
            if (SpawnOneShotFx(
                "action/heavy_landing",
                worldPos,
                scale: 1.45f,
                speedScale: 1.55f,
                tint: new Color(0.86f, 0.96f, 1.0f, Mathf.Clamp(0.80f * intensity, 0.50f, 0.85f)),
                sortingOrder: 0))
            {
                return;
            }

            int count = Mathf.Clamp(Mathf.RoundToInt(8 * intensity), 4, 10);
            for (int i = 0; i < count; i++)
            {
                float dirX = (i % 2 == 0 ? -1f : 1f) * UnityEngine.Random.Range(0.9f, 2.6f);
                float dirY = UnityEngine.Random.Range(0.4f, 1.4f);
                EmitParticle(worldPos + new Vector2(UnityEngine.Random.Range(-0.25f, 0.25f), 0.05f),
                    new Vector2(dirX, dirY), 0.24f, 4, ColTrail);
            }
        }

        private bool SpawnOneShotFx(
            string key,
            Vector2 worldPos,
            float scale,
            float speedScale,
            Color tint,
            int sortingOrder,
            bool flipX = false)
        {
            if (fxCatalog == null) return false;
            var go = new GameObject($"Fx_{key.Replace('/', '_')}");
            go.transform.SetParent(transform, false);
            go.transform.position = new Vector3(worldPos.x, worldPos.y, 0f);
            go.transform.localScale = new Vector3(scale, scale, 1f);

            var player = go.AddComponent<PixelFxPlayer>();
            if (!player.Play(fxCatalog, key, oneShot: true, speedScale: speedScale, normalizedPhase: 0f, autoDestroy: true, sortingLayer: "Player", sortingOrder: sortingOrder))
            {
                Destroy(go);
                return false;
            }
            if (player.Renderer != null)
            {
                player.Renderer.color = tint;
            }
            if (flipX)
            {
                player.SetFlippedX(true);
            }
            _activeFxObjects.Add(go);
            return true;
        }

        private void Awake()
        {
            EnsurePools();
        }

        private void OnDestroy()
        {
            _ghostPool?.Dispose();
            _particlePool?.Dispose();
            if (_ghostHdrMat != null) Destroy(_ghostHdrMat);
            if (_ghostGlowMat != null) Destroy(_ghostGlowMat);
            if (_additiveMat != null) Destroy(_additiveMat);
            if (_ringMat != null) Destroy(_ringMat);
            if (_pixelSquareSprite != null) Destroy(_pixelSquareSprite);
            if (_pixelTex != null) Destroy(_pixelTex);
            if (_glossyBubbleSprite != null) Destroy(_glossyBubbleSprite);
            if (_glossyBubbleTex != null) Destroy(_glossyBubbleTex);
            if (_waterBladeSprite != null) Destroy(_waterBladeSprite);
            if (_waterBladeTex != null) Destroy(_waterBladeTex);
            if (_starSparkleSprite != null) Destroy(_starSparkleSprite);
            if (_starSparkleTex != null) Destroy(_starSparkleTex);
            for (int i = _activeShieldRings.Count - 1; i >= 0; i--)
            {
                if (_activeShieldRings[i].go != null) Destroy(_activeShieldRings[i].go);
            }
            _activeShieldRings.Clear();
            for (int i = _activeCompactRings.Count - 1; i >= 0; i--)
            {
                if (_activeCompactRings[i].go != null) Destroy(_activeCompactRings[i].go);
            }
            _activeCompactRings.Clear();
            for (int i = _activeDoubleJumpRipples.Count - 1; i >= 0; i--)
            {
                if (_activeDoubleJumpRipples[i].go != null) Destroy(_activeDoubleJumpRipples[i].go);
            }
            _activeDoubleJumpRipples.Clear();
            CancelDoubleJumpArc();
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f) return;

            if (_dashing && _playerTransform != null)
            {
                _ribbonTime += dt;
                UpdateTailRibbonAnchor();

                float ghostStep = GhostInterval * Mathf.Lerp(1.45f, 1f, _dashIntensity);
                _ghostTimer -= dt;
                if (_ghostTimer <= 0f)
                {
                    _ghostTimer += ghostStep;
                    SpawnGhost();
                }

                float activeTrailRate = TrailRate * Mathf.Lerp(0.45f, 1f, _dashIntensity);
                _emitAcc += activeTrailRate * dt;
                while (_emitAcc >= 1f)
                {
                    _emitAcc -= 1f;
                    EmitTrailParticle();
                }
            }
            else if (_coastTimer > 0f && _playerTransform != null)
            {
                _coastTimer = Mathf.Max(0f, _coastTimer - dt);
                float coastFrac = _coastTimer / CoastAfterglowSec;
                _coastEmitAcc += CoastBubbleRate * coastFrac * dt;
                while (_coastEmitAcc >= 1f)
                {
                    _coastEmitAcc -= 1f;
                    EmitCoastBubble(coastFrac);
                }
            }

            UpdateGhosts(dt);
            UpdateParticles(dt);
            UpdatePlantDrops(dt);
            UpdateShieldRings(dt);
            UpdateCompactRings(dt);
            UpdateDoubleJumpRipples(dt);
            UpdateDoubleJumpArc(dt);

            for (int i = _activeFxObjects.Count - 1; i >= 0; i--)
            {
                if (_activeFxObjects[i] == null) _activeFxObjects.RemoveAt(i);
            }
        }

        private void SpawnGhost()
        {
            if (_playerSprite == null || _playerSprite.sprite == null) return;

            SpriteRenderer sr = _ghostPool.Get();
            sr.sprite = _playerSprite.sprite;
            sr.flipX = _playerSprite.flipX;
            float initAlpha = GhostAlpha * Mathf.Lerp(0.42f, 1f, _dashIntensity);
            if (_ghostGlowMat != null)
            {
                sr.sharedMaterial = _ghostGlowMat;
                Color c = GhostColorStart;
                c.a = initAlpha;
                sr.color = c;
            }
            else if (_ghostHdrMat != null)
            {
                sr.sharedMaterial = _ghostHdrMat;
                sr.color = new Color(1f, 1f, 1f, initAlpha);
            }
            else
            {
                sr.color = GhostTintFallback;
            }
            Vector3 worldPos = _playerSprite.transform.position;
            Vector3 worldScale = _playerSprite.transform.lossyScale;
            Quaternion worldRot = _playerSprite.transform.rotation;
            sr.transform.position = worldPos;
            sr.transform.rotation = worldRot;
            sr.transform.localScale = new Vector3(worldScale.x * 1.03f, worldScale.y * 0.99f, worldScale.z);

            _activeGhosts.Add(new ActiveGhost
            {
                renderer = sr,
                startPos = worldPos,
                startScale = worldScale,
                startRot = worldRot,
                initialAlpha = initAlpha,
                lifeMax = GhostLife,
                age = 0f
            });
        }

        private void EmitTrailParticle()
        {
            const float ppu = GameConfigSO.PixelsPerUnit;
            Vector2 origin = GetEmitOrigin();
            float roll = UnityEngine.Random.value;

            if (roll < 0.55f && _waterBladeSprite != null)
            {
                // Delicate pixel splash droplet / short hydro wisp
                Vector2 pos = origin + new Vector2(
                    UnityEngine.Random.Range(-8f, 6f) / ppu,
                    UnityEngine.Random.Range(-28f, 26f) / ppu);
                Vector2 vel = new Vector2(
                    UnityEngine.Random.Range(TrailVxMin, TrailVxMax),
                    UnityEngine.Random.Range(-TrailVyRange * 0.45f, TrailVyRange * 0.65f));
                float life = TrailLife * UnityEngine.Random.Range(0.55f, 0.95f);
                float lenSc = UnityEngine.Random.Range(0.42f, 0.72f);
                float thSc = UnityEngine.Random.Range(0.38f, 0.60f);
                Color col = UnityEngine.Random.value < 0.35f ? ColTrailHighlight : ColTrail;
                EmitCustomParticle(
                    _waterBladeSprite, pos, vel, life, new Vector2(lenSc, thSc),
                    col, accelY: -55f / ppu, dragPerSec: 3.0f, rotateToVel: true, shrinkEndFactor: 0.45f, useAdditive: true);
            }
            else if (roll < 0.80f && _glossyBubbleSprite != null)
            {
                // Petite glossy rising deep-sea bubble
                Vector2 pos = origin + new Vector2(
                    UnityEngine.Random.Range(-10f, 6f) / ppu,
                    UnityEngine.Random.Range(-24f, 22f) / ppu);
                Vector2 vel = new Vector2(
                    UnityEngine.Random.Range(-72f, -26f) / ppu,
                    UnityEngine.Random.Range(14f, 44f) / ppu);
                float diamPx = UnityEngine.Random.Range(4.8f, 9.5f);
                float life = UnityEngine.Random.Range(0.28f, 0.46f);
                EmitCustomParticle(
                    _glossyBubbleSprite, pos, vel, life, new Vector2(diamPx / 24f, diamPx / 24f),
                    new Color(1f, 1f, 1f, 0.86f), accelY: 95f / ppu, dragPerSec: 3.2f, rotateToVel: false, shrinkEndFactor: -0.08f, useAdditive: false);
            }
            else
            {
                // Tiny crisp 4-point sparkle glint
                Vector2 pos = origin + new Vector2(
                    UnityEngine.Random.Range(-6f, 8f) / ppu,
                    UnityEngine.Random.Range(-30f, 30f) / ppu);
                Vector2 vel = new Vector2(
                    UnityEngine.Random.Range(-85f, -30f) / ppu,
                    UnityEngine.Random.Range(-10f, 22f) / ppu);
                float sc = UnityEngine.Random.Range(0.36f, 0.62f);
                float life = UnityEngine.Random.Range(0.20f, 0.34f);
                EmitCustomParticle(
                    _starSparkleSprite != null ? _starSparkleSprite : _pixelSquareSprite,
                    pos, vel, life, new Vector2(sc, sc),
                    ColTrailHighlight, accelY: 16f / ppu, dragPerSec: 3.6f, rotateToVel: false, shrinkEndFactor: 0.55f, useAdditive: true);
            }
        }

        private void SpawnBurst()
        {
            if (_playerTransform == null) return;
            const float ppu = GameConfigSO.PixelsPerUnit;
            Vector2 origin = GetEmitOrigin() + new Vector2(0f, -6f / ppu);

            // 1) 8 light arcing splash droplets flicked cleanly behind the whale's tail
            for (int i = 0; i < BurstSplashCount; i++)
            {
                float frac = (i + 0.5f) / BurstSplashCount;
                float ang = Mathf.Lerp(-BurstSpreadRad, BurstSpreadRad, frac) + UnityEngine.Random.Range(-0.10f, 0.10f);
                Vector2 dir = new Vector2(-Mathf.Cos(ang), Mathf.Sin(ang) + 0.22f).normalized;
                Vector2 pos = origin + new Vector2(
                    UnityEngine.Random.Range(-6f, 4f) / ppu,
                    UnityEngine.Random.Range(-14f, 14f) / ppu);
                float spd = UnityEngine.Random.Range(BurstSpeedMin, BurstSpeedMax);
                float life = BurstLife * UnityEngine.Random.Range(0.75f, 1.20f);
                float lenSc = UnityEngine.Random.Range(0.48f, 0.80f);
                float thSc = UnityEngine.Random.Range(0.45f, 0.72f);
                Color col = (i % 3 == 0) ? ColTrailHighlight : ColBurst;
                EmitCustomParticle(
                    _waterBladeSprite != null ? _waterBladeSprite : _pixelSquareSprite,
                    pos, dir * spd, life, new Vector2(lenSc, thSc),
                    col, accelY: -120f / ppu, dragPerSec: 4.4f, rotateToVel: true, shrinkEndFactor: 0.50f, useAdditive: true);
            }

            // 2) 4 petite glossy water bubbles rising from wake
            if (_glossyBubbleSprite != null)
            {
                for (int i = 0; i < 4; i++)
                {
                    float ang = UnityEngine.Random.Range(-0.60f, 0.75f);
                    Vector2 dir = new Vector2(-Mathf.Cos(ang), Mathf.Sin(ang));
                    Vector2 pos = origin + new Vector2(UnityEngine.Random.Range(-8f, 4f) / ppu, UnityEngine.Random.Range(-16f, 18f) / ppu);
                    float spd = UnityEngine.Random.Range(85f, 175f) / ppu;
                    float diamPx = UnityEngine.Random.Range(5.5f, 10.5f);
                    EmitCustomParticle(
                        _glossyBubbleSprite, pos, dir * spd, UnityEngine.Random.Range(0.28f, 0.44f),
                        new Vector2(diamPx / 24f, diamPx / 24f), new Color(1f, 1f, 1f, 0.90f),
                        accelY: 105f / ppu, dragPerSec: 3.4f, rotateToVel: false, shrinkEndFactor: -0.10f, useAdditive: false);
                }
            }

            // 3) 3 tiny 4-point star glints
            if (_starSparkleSprite != null)
            {
                for (int i = 0; i < 3; i++)
                {
                    Vector2 pos = origin + new Vector2(UnityEngine.Random.Range(-14f, 6f) / ppu, UnityEngine.Random.Range(-22f, 24f) / ppu);
                    Vector2 vel = new Vector2(UnityEngine.Random.Range(-95f, -35f) / ppu, UnityEngine.Random.Range(8f, 32f) / ppu);
                    float sc = UnityEngine.Random.Range(0.45f, 0.75f);
                    EmitCustomParticle(
                        _starSparkleSprite, pos, vel, UnityEngine.Random.Range(0.22f, 0.34f),
                        new Vector2(sc, sc), ColTrailHighlight, accelY: 18f / ppu, dragPerSec: 3.4f,
                        rotateToVel: false, shrinkEndFactor: 0.60f, useAdditive: true);
                }
            }
        }

        private void SpawnStopBubbles()
        {
            if (_playerTransform == null) return;
            const float ppu = GameConfigSO.PixelsPerUnit;
            Vector2 origin = GetEmitOrigin();

            // 5~6 gentle rising bubbles dissolving the wake when dash finishes
            int count = UnityEngine.Random.Range(5, 7);
            for (int i = 0; i < count; i++)
            {
                Vector2 pos = origin + new Vector2(
                    UnityEngine.Random.Range(-14f, 8f) / ppu,
                    UnityEngine.Random.Range(-24f, 22f) / ppu);
                Vector2 vel = new Vector2(
                    UnityEngine.Random.Range(-85f, -24f) / ppu,
                    UnityEngine.Random.Range(18f, 52f) / ppu);
                float diamPx = UnityEngine.Random.Range(5.2f, 10.5f);
                float life = UnityEngine.Random.Range(0.42f, 0.58f);
                EmitCustomParticle(
                    _glossyBubbleSprite != null ? _glossyBubbleSprite : _pixelSquareSprite,
                    pos, vel, life, new Vector2(diamPx / 24f, diamPx / 24f),
                    new Color(1f, 1f, 1f, 0.84f), accelY: 85f / ppu, dragPerSec: 3.0f,
                    rotateToVel: false, shrinkEndFactor: -0.06f, useAdditive: false, alphaPower: 1.3f);
            }
        }

        private void EmitCoastBubble(float coastFrac)
        {
            const float ppu = GameConfigSO.PixelsPerUnit;
            Vector2 origin = GetEmitOrigin();
            if (UnityEngine.Random.value < 0.72f && _glossyBubbleSprite != null)
            {
                Vector2 pos = origin + new Vector2(
                    UnityEngine.Random.Range(-10f, 6f) / ppu,
                    UnityEngine.Random.Range(-22f, 20f) / ppu);
                Vector2 vel = new Vector2(
                    UnityEngine.Random.Range(-64f, -18f) / ppu,
                    UnityEngine.Random.Range(16f, 42f) / ppu);
                float diamPx = UnityEngine.Random.Range(4.4f, 8.8f);
                float life = UnityEngine.Random.Range(0.42f, 0.56f);
                EmitCustomParticle(
                    _glossyBubbleSprite, pos, vel, life, new Vector2(diamPx / 24f, diamPx / 24f),
                    new Color(1f, 1f, 1f, Mathf.Lerp(0.45f, 0.82f, coastFrac)),
                    accelY: 82f / ppu, dragPerSec: 2.8f, rotateToVel: false, shrinkEndFactor: -0.05f,
                    useAdditive: false, alphaPower: 1.3f);
            }
            else if (_starSparkleSprite != null)
            {
                Vector2 pos = origin + new Vector2(
                    UnityEngine.Random.Range(-8f, 6f) / ppu,
                    UnityEngine.Random.Range(-24f, 24f) / ppu);
                Vector2 vel = new Vector2(
                    UnityEngine.Random.Range(-58f, -20f) / ppu,
                    UnityEngine.Random.Range(8f, 26f) / ppu);
                float sc = UnityEngine.Random.Range(0.32f, 0.52f);
                float life = UnityEngine.Random.Range(0.30f, 0.44f);
                Color col = ColTrailHighlight;
                col.a = Mathf.Lerp(0.35f, 0.78f, coastFrac);
                EmitCustomParticle(
                    _starSparkleSprite, pos, vel, life, new Vector2(sc, sc),
                    col, accelY: 22f / ppu, dragPerSec: 3.2f, rotateToVel: false, shrinkEndFactor: 0.50f,
                    useAdditive: true, alphaPower: 1.3f);
            }
        }

        private void EmitParticle(Vector2 pos, Vector2 vel, float life, int sizePx, Color color)
        {
            EmitCustomParticle(
                _pixelSquareSprite,
                pos,
                vel,
                life,
                new Vector2(sizePx, sizePx),
                color,
                BubbleRiseAccel,
                DragPerSec,
                rotateToVel: false,
                shrinkEndFactor: 0f);
        }

        private void EmitCustomParticle(
            Sprite sprite,
            Vector2 pos,
            Vector2 vel,
            float life,
            Vector2 baseScale,
            Color color,
            float accelY,
            float dragPerSec,
            bool rotateToVel,
            float shrinkEndFactor,
            bool useAdditive = false,
            float alphaPower = 2.0f)
        {
            SpriteRenderer sr = _particlePool.Get();
            sr.sprite = sprite != null ? sprite : _pixelSquareSprite;
            if (useAdditive && _additiveMat != null)
            {
                sr.sharedMaterial = _additiveMat;
            }
            else if (_ringMat != null)
            {
                sr.sharedMaterial = _ringMat;
            }
            sr.color = color;
            sr.transform.localScale = new Vector3(baseScale.x, baseScale.y, 1f);
            sr.transform.localEulerAngles = rotateToVel && vel.sqrMagnitude > 0.0001f
                ? new Vector3(0f, 0f, Mathf.Atan2(vel.y, vel.x) * Mathf.Rad2Deg)
                : Vector3.zero;
            sr.transform.position = SnapToPixel(pos);

            _activeParticles.Add(new ActiveParticle
            {
                renderer = sr,
                pos = pos,
                vel = vel,
                life = life,
                lifeMax = Mathf.Max(life, 0.001f),
                baseColor = color,
                accelY = accelY,
                dragPerSec = dragPerSec,
                rotateToVel = rotateToVel,
                baseScale = baseScale,
                shrinkEndFactor = shrinkEndFactor,
                alphaPower = alphaPower
            });
        }

        private void UpdateGhosts(float dt)
        {
            for (int i = _activeGhosts.Count - 1; i >= 0; i--)
            {
                ActiveGhost g = _activeGhosts[i];
                g.age += dt;
                float lifeMax = g.lifeMax > 0.001f ? g.lifeMax : GhostLife;
                if (g.age >= lifeMax)
                {
                    _ghostPool.Release(g.renderer);
                    _activeGhosts.RemoveAt(i);
                    continue;
                }

                float t = g.age / lifeMax;
                Color c;
                if (_ghostGlowMat != null)
                {
                    c = t < 0.45f
                        ? Color.Lerp(GhostColorStart, GhostColorMid, t / 0.45f)
                        : Color.Lerp(GhostColorMid, GhostColorEnd, (t - 0.45f) / 0.55f);
                    c.a = g.initialAlpha * Mathf.Pow(1f - t, 1.35f);
                }
                else
                {
                    c = _ghostHdrMat != null ? Color.white : GhostTintFallback;
                    c.a = g.initialAlpha * 0.6f * (1f - t);
                }
                g.renderer.color = c;
                g.renderer.transform.position = new Vector3(
                    g.startPos.x - GhostDriftUnits * t,
                    g.startPos.y,
                    g.startPos.z);
                float sx = Mathf.Lerp(1.03f, 0.96f, t);
                float sy = Mathf.Lerp(0.99f, 0.93f, t);
                g.renderer.transform.localScale = new Vector3(g.startScale.x * sx, g.startScale.y * sy, g.startScale.z);
            }
        }

        private void UpdatePlantDrops(float dt)
        {
            const float totalDur = 0.56f;
            const float riseDur = 0.18f;
            const float fallDur = 0.38f;
            const float shiftLeft = 140f / GameConfigSO.PixelsPerUnit;
            const float riseH = 36f / GameConfigSO.PixelsPerUnit;
            const float fallDrop = 64f / GameConfigSO.PixelsPerUnit;

            for (int i = _activePlantDrops.Count - 1; i >= 0; i--)
            {
                ActivePlantDrop item = _activePlantDrops[i];
                if (item.go == null || item.renderer == null)
                {
                    _activePlantDrops.RemoveAt(i);
                    continue;
                }

                item.age += dt;
                if (item.age >= totalDur)
                {
                    Destroy(item.go);
                    _activePlantDrops.RemoveAt(i);
                    continue;
                }

                float ux = Mathf.Clamp01(item.age / totalDur);
                float easeX = 1f - (1f - ux) * (1f - ux);
                float x = item.startPos.x - shiftLeft * easeX;

                float y;
                if (item.age <= riseDur)
                {
                    float ur = item.age / riseDur;
                    float easeRise = 1f - (1f - ur) * (1f - ur);
                    y = item.startPos.y + riseH * easeRise;
                }
                else
                {
                    float uf = Mathf.Clamp01((item.age - riseDur) / fallDur);
                    float easeFall = uf * uf;
                    y = Mathf.Lerp(item.startPos.y + riseH, item.startPos.y - fallDrop, easeFall);
                }

                item.go.transform.position = new Vector3(x, y, 0f);
                item.go.transform.localEulerAngles = new Vector3(0f, 0f, ux * 1.4f * Mathf.Rad2Deg);

                Color c = item.renderer.color;
                c.a = item.age <= 0.26f ? 0.96f : Mathf.Lerp(0.96f, 0f, (item.age - 0.26f) / 0.30f);
                item.renderer.color = c;
            }
        }

        private void UpdateParticles(float dt)
        {
            for (int i = _activeParticles.Count - 1; i >= 0; i--)
            {
                ActiveParticle p = _activeParticles[i];
                p.life -= dt;
                if (p.life <= 0f)
                {
                    _particlePool.Release(p.renderer);
                    _activeParticles.RemoveAt(i);
                    continue;
                }

                float damp = Mathf.Max(0f, 1f - p.dragPerSec * dt);
                p.vel.y += p.accelY * dt;
                p.vel *= damp;
                p.pos += p.vel * dt;

                float t = Mathf.Clamp01(p.life / p.lifeMax);
                float elapsedU = 1f - t;
                Color c = p.baseColor;
                c.a = p.baseColor.a * Mathf.Pow(t, p.alphaPower);
                p.renderer.color = c;
                p.renderer.transform.position = SnapToPixel(p.pos);

                if (p.shrinkEndFactor != 0f)
                {
                    float scaleFactor = Mathf.Max(0.1f, 1f - p.shrinkEndFactor * elapsedU);
                    p.renderer.transform.localScale = new Vector3(p.baseScale.x * scaleFactor, p.baseScale.y * scaleFactor, 1f);
                }

                if (p.rotateToVel && p.vel.sqrMagnitude > 0.0001f)
                {
                    float ang = Mathf.Atan2(p.vel.y, p.vel.x) * Mathf.Rad2Deg;
                    p.renderer.transform.localEulerAngles = new Vector3(0f, 0f, ang);
                }
            }
        }

        private void SpawnShieldFlashRing(Vector2 center, float radiusUnits, float scaleX)
        {
            if (_ringMat == null)
            {
                Shader sh = Shader.Find("Sprites/Default");
                if (sh != null) _ringMat = new Material(sh);
            }

            var go = new GameObject("ShieldBurstFlashRing");
            go.transform.SetParent(transform, false);
            var outer = CreateRingLine(go.transform, "Outer", 4f / GameConfigSO.PixelsPerUnit, new Color(0.45f, 0.90f, 1f, 0.28f));
            var inner = CreateRingLine(go.transform, "Inner", 2.4f / GameConfigSO.PixelsPerUnit, new Color(0.92f, 0.99f, 1f, 0.78f));

            var item = new ActiveShieldRing
            {
                go = go,
                outer = outer,
                inner = inner,
                center = center,
                baseRadius = radiusUnits,
                scaleX = scaleX,
                age = 0f
            };
            _activeShieldRings.Add(item);
            UpdateShieldRingGeometry(item);
        }

        private LineRenderer CreateRingLine(Transform parent, string ringName, float width, Color color)
        {
            var go = new GameObject(ringName);
            go.transform.SetParent(parent, false);
            var lr = go.AddComponent<LineRenderer>();
            lr.useWorldSpace = true;
            lr.loop = true;
            lr.positionCount = 44;
            lr.startWidth = width;
            lr.endWidth = width;
            lr.sortingLayerName = "Player";
            lr.sortingOrder = 4;
            if (_ringMat != null) lr.sharedMaterial = _ringMat;
            lr.startColor = color;
            lr.endColor = color;
            return lr;
        }

        private void UpdateShieldRings(float dt)
        {
            for (int i = _activeShieldRings.Count - 1; i >= 0; i--)
            {
                ActiveShieldRing item = _activeShieldRings[i];
                item.age += dt;
                if (item.age >= 0.13f)
                {
                    if (item.go != null) Destroy(item.go);
                    _activeShieldRings.RemoveAt(i);
                    continue;
                }
                UpdateShieldRingGeometry(item);
            }
        }

        private void SpawnCompactWaterRing(Vector2 center)
        {
            Material mat = _additiveMat != null ? _additiveMat : _ringMat;
            var go = new GameObject("DashCompactWaterRing");
            go.transform.SetParent(transform, false);
            LineRenderer ring = CreateRingLine(go.transform, "Ring", 3.0f / GameConfigSO.PixelsPerUnit, new Color(0.84f, 0.98f, 1f, 0.88f));
            if (mat != null) ring.sharedMaterial = mat;
            ring.sortingOrder = 2;

            var item = new ActiveCompactRing
            {
                go = go,
                ring = ring,
                center = center,
                age = 0f
            };
            _activeCompactRings.Add(item);
            UpdateCompactRingGeometry(item);
        }

        private void UpdateCompactRings(float dt)
        {
            for (int i = _activeCompactRings.Count - 1; i >= 0; i--)
            {
                ActiveCompactRing item = _activeCompactRings[i];
                item.age += dt;
                if (item.age >= CompactRingLife)
                {
                    if (item.go != null) Destroy(item.go);
                    _activeCompactRings.RemoveAt(i);
                    continue;
                }
                UpdateCompactRingGeometry(item);
            }
        }

        private static void UpdateCompactRingGeometry(ActiveCompactRing item)
        {
            const float ppu = GameConfigSO.PixelsPerUnit;
            float u = Mathf.Clamp01(item.age / CompactRingLife);
            float ease = 1f - Mathf.Pow(1f - u, 2.2f);
            // Compact vertical radius (18px -> 42px) so it frames the whale neatly without clipping the ground
            float ry = Mathf.Lerp(18f / ppu, 42f / ppu, ease);
            float fade = Mathf.Pow(1f - u, 1.3f);
            Vector2 c = item.center + new Vector2(-12f / ppu * u, 0f);
            item.ring.startWidth = item.ring.endWidth = Mathf.Lerp(3.0f, 0.8f, u) / ppu;
            SetRingVerts(item.ring, c, ry, 0.44f, Color.Lerp(new Color(0.92f, 1f, 1f, 0.88f * fade), new Color(0.32f, 0.90f, 1f, 0.88f * fade), u));
        }

        private void SpawnDoubleJumpRipple(Vector2 center)
        {
            Material mat = _additiveMat != null ? _additiveMat : _ringMat;
            var go = new GameObject("DoubleJumpWaterRipple");
            go.transform.SetParent(transform, false);
            LineRenderer ring = CreateRingLine(go.transform, "Ripple", 2.8f / GameConfigSO.PixelsPerUnit, new Color(0.90f, 1f, 1f, 0.86f));
            if (mat != null) ring.sharedMaterial = mat;
            ring.sortingOrder = 1;

            var item = new ActiveDoubleJumpRipple
            {
                go = go,
                ring = ring,
                center = center,
                age = 0f
            };
            _activeDoubleJumpRipples.Add(item);
            UpdateDoubleJumpRippleGeometry(item);
        }

        private void UpdateDoubleJumpRipples(float dt)
        {
            for (int i = _activeDoubleJumpRipples.Count - 1; i >= 0; i--)
            {
                ActiveDoubleJumpRipple item = _activeDoubleJumpRipples[i];
                item.age += dt;
                if (item.age >= DoubleJumpRippleLife)
                {
                    if (item.go != null) Destroy(item.go);
                    _activeDoubleJumpRipples.RemoveAt(i);
                    continue;
                }
                UpdateDoubleJumpRippleGeometry(item);
            }
        }

        private static void UpdateDoubleJumpRippleGeometry(ActiveDoubleJumpRipple item)
        {
            const float ppu = GameConfigSO.PixelsPerUnit;
            float u = Mathf.Clamp01(item.age / DoubleJumpRippleLife);
            float ease = 1f - Mathf.Pow(1f - u, 2.3f);
            float rx = Mathf.Lerp(16f / ppu, 54f / ppu, ease);
            float ry = Mathf.Lerp(5f / ppu, 14f / ppu, ease);
            float fade = Mathf.Pow(1f - u, 1.35f);
            Vector2 c = item.center + new Vector2(-10f / ppu * u, -4f / ppu * u);
            item.ring.startWidth = item.ring.endWidth = Mathf.Lerp(2.8f, 0.8f, u) / ppu;
            Color col = Color.Lerp(
                new Color(0.94f, 1f, 1f, 0.86f * fade),
                new Color(0.32f, 0.88f, 1f, 0.86f * fade),
                u);
            item.ring.startColor = col;
            item.ring.endColor = col;
            int n = item.ring.positionCount;
            for (int i = 0; i < n; i++)
            {
                float a = (Mathf.PI * 2f * i) / n;
                item.ring.SetPosition(i, new Vector3(c.x + Mathf.Cos(a) * rx, c.y + Mathf.Sin(a) * ry, 0f));
            }
        }

        private void StartDoubleJumpArc(float duration)
        {
            CancelDoubleJumpArc();
            Material mat = _additiveMat != null ? _additiveMat : _ringMat;
            var go = new GameObject("DoubleJumpHydroArc");
            go.transform.SetParent(transform, false);
            var lr = go.AddComponent<LineRenderer>();
            lr.useWorldSpace = true;
            lr.loop = false;
            lr.positionCount = 24;
            lr.numCapVertices = 2;
            lr.sortingLayerName = "Player";
            lr.sortingOrder = 3;
            if (mat != null) lr.sharedMaterial = mat;

            float maxW = 6.0f / GameConfigSO.PixelsPerUnit;
            lr.widthCurve = new AnimationCurve(
                new Keyframe(0f, 0f),
                new Keyframe(0.55f, maxW * 0.52f),
                new Keyframe(0.88f, maxW),
                new Keyframe(1f, maxW * 0.28f));

            _activeDoubleJumpArc = new ActiveDoubleJumpArc
            {
                go = go,
                arc = lr,
                age = 0f,
                duration = duration
            };
            UpdateDoubleJumpArcGeometry(_activeDoubleJumpArc);
        }

        private void UpdateDoubleJumpArc(float dt)
        {
            if (_activeDoubleJumpArc == null) return;
            _activeDoubleJumpArc.age += dt;
            if (_activeDoubleJumpArc.age >= _activeDoubleJumpArc.duration || _playerTransform == null)
            {
                CancelDoubleJumpArc();
                return;
            }

            float u = Mathf.Clamp01(_activeDoubleJumpArc.age / _activeDoubleJumpArc.duration);
            if (!_activeDoubleJumpArc.droplet1Spawned && u >= 0.30f)
            {
                _activeDoubleJumpArc.droplet1Spawned = true;
                EmitDoubleJumpCentrifugalDroplet(u);
            }
            if (!_activeDoubleJumpArc.droplet2Spawned && u >= 0.58f)
            {
                _activeDoubleJumpArc.droplet2Spawned = true;
                EmitDoubleJumpCentrifugalDroplet(u);
            }
            UpdateDoubleJumpArcGeometry(_activeDoubleJumpArc);
        }

        private void EmitDoubleJumpCentrifugalDroplet(float u)
        {
            if (_playerTransform == null) return;
            const float ppu = GameConfigSO.PixelsPerUnit;
            Vector2 center = (Vector2)_playerTransform.position + new Vector2(0f, 52f / ppu);
            float ease = 1f - Mathf.Pow(1f - u, 2.15f);
            float headRad = (90f - 360f * ease) * Mathf.Deg2Rad;
            Vector2 radial = new Vector2(Mathf.Cos(headRad), Mathf.Sin(headRad));
            Vector2 tangent = new Vector2(Mathf.Sin(headRad), -Mathf.Cos(headRad)); // clockwise tangent
            Vector2 pos = center + radial * (42f / ppu);
            Vector2 vel = (tangent * 0.65f + radial * 0.75f) * (175f / ppu);
            EmitCustomParticle(
                _waterBladeSprite != null ? _waterBladeSprite : _pixelSquareSprite,
                pos, vel, 0.22f, new Vector2(0.42f, 0.38f),
                ColTrailHighlight, accelY: -95f / ppu, dragPerSec: 3.8f, rotateToVel: true, shrinkEndFactor: 0.50f, useAdditive: true);
        }

        private void UpdateDoubleJumpArcGeometry(ActiveDoubleJumpArc item)
        {
            if (item == null || item.arc == null || _playerTransform == null) return;
            const float ppu = GameConfigSO.PixelsPerUnit;
            float u = Mathf.Clamp01(item.age / Mathf.Max(item.duration, 0.05f));
            float ease = 1f - Mathf.Pow(1f - u, 2.15f);

            // Fade smoothly over the final 28% of the flip
            float alphaMult = u < 0.72f ? 1f : Mathf.Clamp01(1f - (u - 0.72f) / 0.28f);
            alphaMult *= alphaMult;

            // Sweep arc span opens quickly (45 -> 185 deg) and tapers cleanly at the end
            float spanDeg = u < 0.20f
                ? Mathf.Lerp(45f, 185f, u / 0.20f)
                : Mathf.Lerp(185f, 105f, Mathf.Clamp01((u - 0.65f) / 0.35f));

            float headDeg = 90f - 360f * ease;
            float tailDeg = headDeg + spanDeg; // trailing counter-clockwise behind clockwise head
            Vector2 center = (Vector2)_playerTransform.position + new Vector2(0f, 52f / ppu);
            float radius = Mathf.Lerp(41f, 46f, ease) / ppu;

            int count = item.arc.positionCount;
            for (int i = 0; i < count; i++)
            {
                float frac = count > 1 ? i / (float)(count - 1) : 1f;
                float deg = Mathf.Lerp(tailDeg, headDeg, frac);
                float rad = deg * Mathf.Deg2Rad;
                item.arc.SetPosition(i, new Vector3(
                    center.x + Mathf.Cos(rad) * radius,
                    center.y + Mathf.Sin(rad) * radius,
                    0f));
            }

            item.arc.widthMultiplier = Mathf.Lerp(0.35f, 1f, alphaMult);

            _doubleJumpArcAlphaKeys[0] = new GradientAlphaKey(0f, 0f);
            _doubleJumpArcAlphaKeys[1] = new GradientAlphaKey(0.68f * alphaMult, 0.60f);
            _doubleJumpArcAlphaKeys[2] = new GradientAlphaKey(0.94f * alphaMult, 0.92f);
            _doubleJumpArcAlphaKeys[3] = new GradientAlphaKey(0.45f * alphaMult, 1f);
            _doubleJumpArcGradient.SetKeys(_doubleJumpArcColorKeys, _doubleJumpArcAlphaKeys);
            item.arc.colorGradient = _doubleJumpArcGradient;
        }

        private void EnsureTailRibbon()
        {
            if (_tailRibbon != null) return;
            Material mat = _additiveMat != null ? _additiveMat : _ringMat;
            var go = new GameObject("DashTailSilkRibbon");
            go.transform.SetParent(transform, false);
            var tr = go.AddComponent<TrailRenderer>();
            tr.sortingLayerName = "Player";
            tr.sortingOrder = 0;
            tr.time = 0.22f;
            tr.minVertexDistance = 0.08f;
            tr.emitting = false;
            tr.autodestruct = false;
            if (mat != null) tr.sharedMaterial = mat;

            float wUnits = 3.2f / GameConfigSO.PixelsPerUnit;
            tr.widthCurve = new AnimationCurve(
                new Keyframe(0f, wUnits),
                new Keyframe(0.55f, wUnits * 0.45f),
                new Keyframe(1f, 0f));

            var grad = new Gradient();
            grad.SetKeys(
                new[]
                {
                    new GradientColorKey(new Color(0.90f, 1.00f, 1.00f), 0f),
                    new GradientColorKey(new Color(0.30f, 0.88f, 1.00f), 0.45f),
                    new GradientColorKey(new Color(0.14f, 0.52f, 0.96f), 1f)
                },
                new[]
                {
                    new GradientAlphaKey(0.62f, 0f),
                    new GradientAlphaKey(0.30f, 0.55f),
                    new GradientAlphaKey(0f, 1f)
                });
            tr.colorGradient = grad;
            _tailRibbon = tr;
        }

        private void ActivateTailRibbon()
        {
            EnsureTailRibbon();
            UpdateTailRibbonAnchor();
            if (_tailRibbon != null)
            {
                _tailRibbon.widthMultiplier = 1f;
                _tailRibbon.Clear();
                _tailRibbon.emitting = true;
            }
        }

        private void UpdateTailRibbonAnchor()
        {
            if (_playerTransform == null || _tailRibbon == null) return;
            const float ppu = GameConfigSO.PixelsPerUnit;
            Vector3 p = _playerTransform.position;
            float waveY = Mathf.Sin(_ribbonTime * 19f) * (3.5f / ppu);
            _tailRibbon.transform.position = new Vector3(
                p.x - 18f / ppu,
                p.y + 34f / ppu + waveY,
                0f);
        }

        private static void UpdateShieldRingGeometry(ActiveShieldRing item)
        {
            float rp = Mathf.Clamp01(item.age / 0.13f);
            float easeRp = 1f - (1f - rp) * (1f - rp);
            float rr = item.baseRadius * (1f + 0.44f * easeRp);
            float ra = (1f - rp) * 0.78f;

            SetRingVerts(item.outer, item.center, rr + 2.5f / GameConfigSO.PixelsPerUnit, item.scaleX, new Color(0.45f, 0.90f, 1f, ra * 0.35f));
            SetRingVerts(item.inner, item.center, rr, item.scaleX, new Color(0.92f, 0.99f, 1f, ra));
        }

        private static void SetRingVerts(LineRenderer lr, Vector2 center, float radius, float scaleX, Color color)
        {
            lr.startColor = color;
            lr.endColor = color;
            int n = lr.positionCount;
            for (int i = 0; i < n; i++)
            {
                float a = (Mathf.PI * 2f * i) / n;
                lr.SetPosition(i, new Vector3(center.x + Mathf.Cos(a) * radius * scaleX, center.y + Mathf.Sin(a) * radius, 0f));
            }
        }

        private Vector2 GetEmitOrigin()
        {
            if (_playerTransform == null) return Vector2.zero;
            return (Vector2)_playerTransform.position + new Vector2(
                -14f / GameConfigSO.PixelsPerUnit,
                58f / GameConfigSO.PixelsPerUnit);
        }

        private static Vector3 SnapToPixel(Vector2 pos)
        {
            float x = Mathf.Round(pos.x * GameConfigSO.PixelsPerUnit) / GameConfigSO.PixelsPerUnit;
            float y = Mathf.Round(pos.y * GameConfigSO.PixelsPerUnit) / GameConfigSO.PixelsPerUnit;
            return new Vector3(x, y, 0f);
        }

        private void EnsurePools()
        {
            if (_ringMat == null)
            {
                Shader defSh = Shader.Find("Sprites/Default");
                if (defSh != null) _ringMat = new Material(defSh);
            }

            if (_ghostGlowMat == null || _additiveMat == null)
            {
                Shader glowSh = Resources.Load<Shader>("Shaders/SpriteDashGlow")
                    ?? Shader.Find("ChubbyWhale/SpriteDashGlow");
                if (glowSh != null)
                {
                    if (_ghostGlowMat == null)
                    {
                        _ghostGlowMat = new Material(glowSh);
                        _ghostGlowMat.SetFloat(SilhouettePropId, 1f);
                    }
                    if (_additiveMat == null)
                    {
                        _additiveMat = new Material(glowSh);
                        _additiveMat.SetFloat(SilhouettePropId, 0f);
                    }
                }
            }

            if (_ghostHdrMat == null)
            {
                Shader sh = Resources.Load<Shader>("Shaders/SpriteHdrModulate")
                    ?? Shader.Find("ChubbyWhale/SpriteHdrModulate");
                if (sh != null)
                {
                    _ghostHdrMat = new Material(sh);
                    _ghostHdrMat.SetVector(ModulatePropId, GhostHdrModulate);
                }
            }

            if (_waterBladeSprite == null)
            {
                const int bw = 32;
                const int bh = 12;
                _waterBladeTex = new Texture2D(bw, bh, TextureFormat.RGBA32, false)
                {
                    filterMode = FilterMode.Bilinear,
                    wrapMode = TextureWrapMode.Clamp
                };
                for (int y = 0; y < bh; y++)
                {
                    float ny = ((y + 0.5f) / bh - 0.5f) * 2f;
                    for (int x = 0; x < bw; x++)
                    {
                        // Leading head at right (nx -> +1), razor-sharp tail at left (nx -> -1)
                        float u = (x + 0.5f) / bw;
                        float halfH = u < 0.75f
                            ? Mathf.Pow(u / 0.75f, 0.72f)
                            : Mathf.Sqrt(Mathf.Max(0f, 1f - Mathf.Pow((u - 0.75f) / 0.25f, 2f)));
                        float d = halfH > 0.01f ? Mathf.Abs(ny) / halfH : 2f;
                        Color px = Color.clear;
                        if (d < 1f)
                        {
                            float core = Mathf.Clamp01(1f - d * 1.45f);
                            float alpha = Mathf.Clamp01(1f - d * d) * Mathf.Clamp01(u * 2.2f);
                            px = Color.Lerp(new Color(0.26f, 0.88f, 1f, alpha), new Color(0.96f, 1f, 1f, alpha), core);
                        }
                        _waterBladeTex.SetPixel(x, y, px);
                    }
                }
                _waterBladeTex.Apply();
                _waterBladeSprite = Sprite.Create(_waterBladeTex, new Rect(0, 0, bw, bh), new Vector2(0.75f, 0.5f), GameConfigSO.PixelsPerUnit);
            }

            if (_starSparkleSprite == null)
            {
                const int ss = 24;
                _starSparkleTex = new Texture2D(ss, ss, TextureFormat.RGBA32, false)
                {
                    filterMode = FilterMode.Bilinear,
                    wrapMode = TextureWrapMode.Clamp
                };
                for (int y = 0; y < ss; y++)
                {
                    float ny = ((y + 0.5f) / ss - 0.5f) * 2f;
                    for (int x = 0; x < ss; x++)
                    {
                        float nx = ((x + 0.5f) / ss - 0.5f) * 2f;
                        float ax = Mathf.Abs(nx);
                        float ay = Mathf.Abs(ny);
                        // Crisp 4-point star diamond falloff
                        float star = Mathf.Max(
                            Mathf.Clamp01(1f - (ax * 1.05f + ay * 4.2f)),
                            Mathf.Clamp01(1f - (ay * 1.05f + ax * 4.2f)));
                        float centerGlow = Mathf.Clamp01(1f - Mathf.Sqrt(nx * nx + ny * ny) * 1.6f);
                        float a = Mathf.Clamp01(Mathf.Max(star, centerGlow * 0.85f));
                        _starSparkleTex.SetPixel(x, y, new Color(0.92f, 1f, 1f, a));
                    }
                }
                _starSparkleTex.Apply();
                _starSparkleSprite = Sprite.Create(_starSparkleTex, new Rect(0, 0, ss, ss), new Vector2(0.5f, 0.5f), GameConfigSO.PixelsPerUnit);
            }

            EnsureTailRibbon();

            if (_pixelSquareSprite == null)
            {
                _pixelTex = new Texture2D(1, 1, TextureFormat.RGBA32, false)
                {
                    filterMode = FilterMode.Point
                };
                _pixelTex.SetPixel(0, 0, Color.white);
                _pixelTex.Apply();
                _pixelSquareSprite = Sprite.Create(
                    _pixelTex,
                    new Rect(0, 0, 1, 1),
                    new Vector2(0.5f, 0.5f),
                    GameConfigSO.PixelsPerUnit);
            }

            if (_glossyBubbleSprite == null)
            {
                const int sz = 24;
                _glossyBubbleTex = new Texture2D(sz, sz, TextureFormat.RGBA32, false)
                {
                    filterMode = FilterMode.Bilinear,
                    wrapMode = TextureWrapMode.Clamp
                };
                for (int y = 0; y < sz; y++)
                {
                    float ny = ((y + 0.5f) / sz - 0.5f) * 2f;
                    for (int x = 0; x < sz; x++)
                    {
                        float nx = ((x + 0.5f) / sz - 0.5f) * 2f;
                        float d = Mathf.Sqrt(nx * nx + ny * ny);
                        Color px = Color.clear;
                        if (d <= 0.96f)
                        {
                            // Translucent cyan fill
                            px = new Color(0.42f, 0.88f, 1.0f, 0.24f);
                            // Crisp rim
                            if (d >= 0.72f)
                            {
                                float rim = 1f - Mathf.Abs(d - 0.84f) / 0.14f;
                                px = Color.Lerp(px, new Color(0.84f, 0.98f, 1.0f, 0.92f), Mathf.Clamp01(rim));
                            }
                            // Top-left white specular glint (+Y is up in Texture2D)
                            float gx = nx + 0.34f;
                            float gy = ny - 0.34f;
                            float gd = Mathf.Sqrt(gx * gx + gy * gy);
                            if (gd < 0.28f)
                            {
                                float ga = Mathf.Clamp01(1f - gd / 0.28f);
                                px = Color.Lerp(px, Color.white, ga * 0.95f);
                            }
                        }
                        _glossyBubbleTex.SetPixel(x, y, px);
                    }
                }
                _glossyBubbleTex.Apply();
                _glossyBubbleSprite = Sprite.Create(_glossyBubbleTex, new Rect(0, 0, sz, sz), new Vector2(0.5f, 0.5f), GameConfigSO.PixelsPerUnit);
            }

            if (_ghostPool == null)
            {
                _ghostPool = new ObjectPool<SpriteRenderer>(
                    createFunc: () => CreatePooledRenderer("DashGhost", sortingOrder: 0, sprite: null),
                    actionOnGet: sr => sr.gameObject.SetActive(true),
                    actionOnRelease: sr =>
                    {
                        sr.sprite = null;
                        sr.transform.localRotation = Quaternion.identity;
                        sr.gameObject.SetActive(false);
                    },
                    actionOnDestroy: sr =>
                    {
                        if (sr != null) Destroy(sr.gameObject);
                    },
                    collectionCheck: false,
                    defaultCapacity: 12,
                    maxSize: 32);
            }

            if (_particlePool == null)
            {
                _particlePool = new ObjectPool<SpriteRenderer>(
                    createFunc: () => CreatePooledRenderer("DashBubble", sortingOrder: 1, sprite: _pixelSquareSprite),
                    actionOnGet: sr => sr.gameObject.SetActive(true),
                    actionOnRelease: sr =>
                    {
                        sr.sprite = _pixelSquareSprite;
                        sr.transform.localEulerAngles = Vector3.zero;
                        sr.transform.localScale = Vector3.one;
                        sr.gameObject.SetActive(false);
                    },
                    actionOnDestroy: sr =>
                    {
                        if (sr != null) Destroy(sr.gameObject);
                    },
                    collectionCheck: false,
                    defaultCapacity: 64,
                    maxSize: 256);
            }
        }

        private SpriteRenderer CreatePooledRenderer(string goName, int sortingOrder, Sprite sprite)
        {
            var go = new GameObject(goName);
            go.transform.SetParent(transform, false);
            SpriteRenderer sr = go.AddComponent<SpriteRenderer>();
            sr.sortingLayerName = "Player";
            sr.sortingOrder = sortingOrder;
            sr.sprite = sprite;
            go.SetActive(false);
            return sr;
        }
    }
}
