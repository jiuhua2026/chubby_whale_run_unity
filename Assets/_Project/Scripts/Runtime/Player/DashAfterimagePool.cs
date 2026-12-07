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
        private const float GhostInterval = 0.055f;
        private const float GhostLife = 0.20f;
        private const float GhostDriftUnits = 22f / GameConfigSO.PixelsPerUnit;
        private const float GhostShrink = 0.88f;
        private const float GhostAlpha = 0.36f;
        private static readonly Vector4 GhostHdrModulate = new Vector4(0.46f, 1.55f, 2.10f, 1f);
        private static readonly Color GhostTintFallback = new Color(0.46f, 1.0f, 1.0f, GhostAlpha);
        private static readonly int ModulatePropId = Shader.PropertyToID("_Modulate");

        private const float TrailRate = 120f;
        private const float TrailLife = 0.46f;
        private const float TrailVxMin = -145f / GameConfigSO.PixelsPerUnit;
        private const float TrailVxMax = -55f / GameConfigSO.PixelsPerUnit;
        private const float TrailVyRange = 32f / GameConfigSO.PixelsPerUnit;

        private const int BurstCount = 16;
        private const float BurstSpreadRad = 0.85f;
        private const float BurstSpeedMin = 190f / GameConfigSO.PixelsPerUnit;
        private const float BurstSpeedMax = 430f / GameConfigSO.PixelsPerUnit;
        private const float BurstLife = 0.26f;

        private const float BubbleRiseAccel = 95f / GameConfigSO.PixelsPerUnit;
        private const float DragPerSec = 3.4f;

        private static readonly Color ColTrail = new Color(0.68f, 0.94f, 1.00f, 1f);
        private static readonly Color ColTrailHighlight = new Color(0.95f, 1.00f, 1.00f, 1f);
        private static readonly Color ColBurst = new Color(0.85f, 0.98f, 1.00f, 1f);
        private static readonly int[] TrailSizesPx = { 3, 3, 4, 4, 5 };
        private static readonly int[] BurstSizesPx = { 3, 3, 4, 5 };

        private sealed class ActiveGhost
        {
            public SpriteRenderer renderer;
            public Vector3 startPos;
            public Vector3 startScale;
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

        private ObjectPool<SpriteRenderer> _ghostPool;
        private ObjectPool<SpriteRenderer> _particlePool;
        private Material _ghostHdrMat;
        private Material _ringMat;
        private Sprite _pixelSquareSprite;
        private Texture2D _pixelTex;
        private Sprite _glossyBubbleSprite;
        private Texture2D _glossyBubbleTex;

        private Transform _playerTransform;
        private SpriteRenderer _playerSprite;
        private bool _dashing;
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
            _ghostTimer = 0f;
            _emitAcc = 0f;
            SpawnBurst();
            if (_playerTransform != null)
            {
                SpawnOneShotFx(
                    "action/dash_poof",
                    (Vector2)_playerTransform.position + new Vector2(-10f / GameConfigSO.PixelsPerUnit, 34f / GameConfigSO.PixelsPerUnit),
                    scale: 1.6f,
                    speedScale: 2.2f,
                    tint: new Color(0.90f, 0.98f, 1.0f, 0.88f),
                    sortingOrder: 0);
            }
        }

        public void StopDash()
        {
            _dashing = false;
        }

        public void ClearAll()
        {
            _dashing = false;
            _ghostTimer = 0f;
            _emitAcc = 0f;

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
            if (_ringMat != null) Destroy(_ringMat);
            if (_pixelSquareSprite != null) Destroy(_pixelSquareSprite);
            if (_pixelTex != null) Destroy(_pixelTex);
            if (_glossyBubbleSprite != null) Destroy(_glossyBubbleSprite);
            if (_glossyBubbleTex != null) Destroy(_glossyBubbleTex);
            for (int i = _activeShieldRings.Count - 1; i >= 0; i--)
            {
                if (_activeShieldRings[i].go != null) Destroy(_activeShieldRings[i].go);
            }
            _activeShieldRings.Clear();
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f) return;

            if (_dashing && _playerTransform != null)
            {
                _ghostTimer -= dt;
                if (_ghostTimer <= 0f)
                {
                    _ghostTimer += GhostInterval;
                    SpawnGhost();
                }

                _emitAcc += TrailRate * dt;
                while (_emitAcc >= 1f)
                {
                    _emitAcc -= 1f;
                    EmitTrailParticle();
                }
            }

            UpdateGhosts(dt);
            UpdateParticles(dt);
            UpdatePlantDrops(dt);
            UpdateShieldRings(dt);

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
            if (_ghostHdrMat != null)
            {
                sr.sharedMaterial = _ghostHdrMat;
                sr.color = new Color(1f, 1f, 1f, GhostAlpha);
            }
            else
            {
                sr.color = GhostTintFallback;
            }
            Vector3 worldPos = _playerSprite.transform.position;
            Vector3 worldScale = _playerSprite.transform.lossyScale;
            sr.transform.position = worldPos;
            sr.transform.localScale = worldScale;

            _activeGhosts.Add(new ActiveGhost
            {
                renderer = sr,
                startPos = worldPos,
                startScale = worldScale,
                age = 0f
            });
        }

        private void EmitTrailParticle()
        {
            Vector2 origin = GetEmitOrigin();
            Vector2 pos = origin + new Vector2(
                UnityEngine.Random.Range(-6f, 6f) / GameConfigSO.PixelsPerUnit,
                UnityEngine.Random.Range(-18f, 18f) / GameConfigSO.PixelsPerUnit);
            Vector2 vel = new Vector2(
                UnityEngine.Random.Range(TrailVxMin, TrailVxMax),
                UnityEngine.Random.Range(-TrailVyRange, TrailVyRange));
            float life = TrailLife * UnityEngine.Random.Range(0.7f, 1.15f);
            int sizePx = TrailSizesPx[UnityEngine.Random.Range(0, TrailSizesPx.Length)];
            Color col = UnityEngine.Random.value < 0.2f ? ColTrailHighlight : ColTrail;
            EmitParticle(pos, vel, life, sizePx, col);
        }

        private void SpawnBurst()
        {
            if (_playerTransform == null) return;
            Vector2 origin = GetEmitOrigin();
            for (int i = 0; i < BurstCount; i++)
            {
                float ang = UnityEngine.Random.Range(-BurstSpreadRad, BurstSpreadRad);
                Vector2 dir = new Vector2(-Mathf.Cos(ang), Mathf.Sin(ang));
                Vector2 pos = origin + new Vector2(
                    UnityEngine.Random.Range(-8f, 8f) / GameConfigSO.PixelsPerUnit,
                    UnityEngine.Random.Range(-14f, 14f) / GameConfigSO.PixelsPerUnit);
                float spd = UnityEngine.Random.Range(BurstSpeedMin, BurstSpeedMax);
                float life = BurstLife * UnityEngine.Random.Range(0.75f, 1.2f);
                int sizePx = BurstSizesPx[UnityEngine.Random.Range(0, BurstSizesPx.Length)];
                EmitParticle(pos, dir * spd, life, sizePx, ColBurst);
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
            float shrinkEndFactor)
        {
            SpriteRenderer sr = _particlePool.Get();
            sr.sprite = sprite != null ? sprite : _pixelSquareSprite;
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
                shrinkEndFactor = shrinkEndFactor
            });
        }

        private void UpdateGhosts(float dt)
        {
            for (int i = _activeGhosts.Count - 1; i >= 0; i--)
            {
                ActiveGhost g = _activeGhosts[i];
                g.age += dt;
                if (g.age >= GhostLife)
                {
                    _ghostPool.Release(g.renderer);
                    _activeGhosts.RemoveAt(i);
                    continue;
                }

                float t = g.age / GhostLife;
                Color c = _ghostHdrMat != null ? Color.white : GhostTintFallback;
                c.a = GhostAlpha * (1f - t);
                g.renderer.color = c;
                g.renderer.transform.position = new Vector3(
                    g.startPos.x - GhostDriftUnits * t,
                    g.startPos.y,
                    g.startPos.z);
                g.renderer.transform.localScale = Vector3.Lerp(g.startScale, g.startScale * GhostShrink, t);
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
                c.a = p.baseColor.a * (t * t);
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
