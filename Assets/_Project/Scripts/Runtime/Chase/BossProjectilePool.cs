using System.Collections.Generic;
using ChubbyWhale.Config;
using ChubbyWhale.FX;
using ChubbyWhale.Player;
using ChubbyWhale.Services;
using ChubbyWhale.World;
using UnityEngine;

namespace ChubbyWhale.Chase
{
    /// <summary>
    /// Pooled Boss P2 projectile system: spawns right-edge 0.95s red lane telegraphs,
    /// launches fast right-to-left bullets across 3 heights, supports dash parry (+80 score)
    /// and dodge reward drops (star_algae pickup).
    /// </summary>
    public sealed class BossProjectilePool : MonoBehaviour
    {
        private const float Ppu = GameConfigSO.PixelsPerUnit;
        private const int MaxWarnings = 6;
        private const int MaxProjectiles = 10;
        private const int TrailPoints = 6;

        private sealed class WarnSlot
        {
            public bool active;
            public int lane;
            public float timer;
            public float maxT;
            public float baseY;
            public PixelFxPlayer fx;
            public LineRenderer lineRenderer;
            public SpriteRenderer bandRenderer;
        }

        private sealed class ProjSlot
        {
            public bool active;
            public int lane;
            public float worldX;
            public float worldY;
            public float t;
            public float rotZDeg;
            public SpriteRenderer spriteRenderer;
            public LineRenderer trailRenderer;
            public readonly Vector3[] trailBuffer = new Vector3[TrailPoints];
            public int trailCount;
        }

        [Header("Dependencies & Sprites")]
        [SerializeField] private GameConfigSO gameConfig;
        [SerializeField] private FxCatalogSO fxCatalog;
        [SerializeField] private Sprite projLowSprite;
        [SerializeField] private Sprite projMidSprite;
        [SerializeField] private Sprite projHighSprite;
        [SerializeField] private Sprite starAlgaeSprite;

        private PlayerController _player;
        private TerrainGenerator _terrain;
        private GameStateService _gameState;
        private AudioService _audio;
        private Camera _mainCamera;
        private Transform _plantParent;

        private readonly WarnSlot[] _warns = new WarnSlot[MaxWarnings];
        private readonly ProjSlot[] _projs = new ProjSlot[MaxProjectiles];
        private readonly List<PlantPickup> _spawnedStars = new List<PlantPickup>(8);

        private int _lastLane = -1;
        private Material _spriteDefaultMat;
        private Sprite _whitePixelSprite;
        private Texture2D _whitePixelTex;
        private bool _poolBuilt;

        public bool IsBusy
        {
            get
            {
                for (int i = 0; i < _warns.Length; i++)
                {
                    if (_warns[i] != null && _warns[i].active) return true;
                }
                for (int i = 0; i < _projs.Length; i++)
                {
                    if (_projs[i] != null && _projs[i].active) return true;
                }
                return false;
            }
        }

        public int ActiveWarningCount
        {
            get
            {
                int c = 0;
                for (int i = 0; i < _warns.Length; i++)
                {
                    if (_warns[i] != null && _warns[i].active) c++;
                }
                return c;
            }
        }

        public int ActiveProjectileCount
        {
            get
            {
                int c = 0;
                for (int i = 0; i < _projs.Length; i++)
                {
                    if (_projs[i] != null && _projs[i].active) c++;
                }
                return c;
            }
        }

        public void Initialize(
            GameConfigSO config,
            FxCatalogSO fx,
            PlayerController player,
            TerrainGenerator terrain,
            GameStateService gameState,
            AudioService audio,
            Transform plantParent = null,
            Camera cam = null)
        {
            gameConfig = config;
            fxCatalog = fx;
            _player = player;
            _terrain = terrain;
            _gameState = gameState;
            _audio = audio;
            _plantParent = plantParent != null ? plantParent : transform;
            _mainCamera = cam != null ? cam : Camera.main;

            EnsurePoolBuilt();
            ResetAll();
        }

        public void SetSprites(Sprite low, Sprite mid, Sprite high, Sprite starAlgae)
        {
            if (low != null) projLowSprite = low;
            if (mid != null) projMidSprite = mid;
            if (high != null) projHighSprite = high;
            if (starAlgae != null) starAlgaeSprite = starAlgae;
        }

        public void ResetAll()
        {
            EnsurePoolBuilt();

            for (int i = 0; i < _warns.Length; i++)
            {
                DeactivateWarn(_warns[i]);
            }

            for (int i = 0; i < _projs.Length; i++)
            {
                DeactivateProj(_projs[i]);
            }

            for (int i = _spawnedStars.Count - 1; i >= 0; i--)
            {
                if (_spawnedStars[i] != null)
                {
                    SafeDestroy(_spawnedStars[i].gameObject);
                }
            }
            _spawnedStars.Clear();

            _lastLane = -1;
        }

        public int SpawnAttack(int forcedLane = -1)
        {
            if (_player == null)
            {
                return -1;
            }

            if (_gameState != null && !_gameState.IsRunning)
            {
                return -1;
            }

            EnsurePoolBuilt();

            int lane = forcedLane;
            if (lane < 0 || lane > 2)
            {
                if (_lastLane < 0 || _lastLane > 2)
                {
                    lane = UnityEngine.Random.Range(0, 3);
                }
                else
                {
                    int a = (_lastLane == 0) ? 1 : 0;
                    int b = (_lastLane == 2) ? 1 : 2;
                    if (a == b)
                    {
                        lane = a;
                    }
                    else if (_lastLane == 1)
                    {
                        lane = UnityEngine.Random.value < 0.5f ? 0 : 2;
                    }
                    else
                    {
                        lane = UnityEngine.Random.value < 0.5f ? a : b;
                    }
                }
            }
            _lastLane = lane;

            WarnSlot slot = AcquireWarnSlot();
            float warnTime = gameConfig != null ? gameConfig.bossProjWarnTime : 0.95f;
            slot.active = true;
            slot.lane = lane;
            slot.maxT = warnTime;
            slot.timer = warnTime;

            float baseY = SafeSurfaceY(_player.transform.position.x + 280f / Ppu);
            if (_player.IsOnFloor && _player.transform.position.y < baseY - 18f / Ppu)
            {
                baseY = _player.transform.position.y;
            }
            slot.baseY = baseY;

            if (fxCatalog != null && slot.fx != null)
            {
                slot.fx.gameObject.SetActive(true);
                slot.fx.transform.localScale = new Vector3(1.12f, 1.12f, 1f);
                if (slot.fx.Play(fxCatalog, "chase/skill_warning", oneShot: false, speedScale: 1.4f, normalizedPhase: 0f, autoDestroy: false, sortingLayer: "ChaseBoss", sortingOrder: 18))
                {
                    slot.fx.Renderer.color = new Color(1.0f, 0.92f, 0.92f, 0.98f);
                }
                else
                {
                    slot.fx.gameObject.SetActive(false);
                }
            }

            RefreshWarnVisual(slot, _player.transform.position.x);
            _audio?.PlaySfx("chase_warning", -2.5f, 1.35f);
            return lane;
        }

        public void StepProjectiles(float dt)
        {
            if (_player == null)
            {
                return;
            }

            if (_gameState != null && !_gameState.IsRunning)
            {
                return;
            }

            float vw = GetViewWidthUnits();
            float ratio = gameConfig != null ? gameConfig.cameraPlayerScreenRatio : 0.30f;
            float rightRel = vw * (1f - ratio);
            float leftRel = -vw * ratio;
            float px = _player.transform.position.x;

            // 1) Update warnings & launch when timer reaches 0
            for (int i = 0; i < _warns.Length; i++)
            {
                WarnSlot wi = _warns[i];
                if (!wi.active) continue;

                wi.timer -= dt;
                if (_player.IsOnFloor && _player.transform.position.y < wi.baseY - 18f / Ppu)
                {
                    wi.baseY = _player.transform.position.y;
                }

                if (wi.timer <= 0f)
                {
                    int lane = wi.lane;
                    float baseY = wi.baseY;
                    DeactivateWarn(wi);
                    LaunchProjectile(lane, baseY, rightRel);
                }
                else
                {
                    RefreshWarnVisual(wi, px, leftRel, vw);
                }
            }

            // 2) Step projectiles right-to-left & test parry / lethal / dodge
            float speed = gameConfig != null ? gameConfig.bossProjWorldSpeed : 460f / Ppu;
            float standH = gameConfig != null ? gameConfig.standHeight : 104f / Ppu;
            float slideRatio = gameConfig != null ? gameConfig.slideHeightRatio : 0.52f;
            float pBot = _player.transform.position.y;
            float pTop = pBot + standH * (_player.IsSliding ? slideRatio : 1f);
            float halfHitX = 32f / Ppu;

            for (int i = 0; i < _projs.Length; i++)
            {
                ProjSlot pi = _projs[i];
                if (!pi.active) continue;

                pi.t += dt;
                float prevWx = pi.worldX;
                pi.worldX -= speed * dt;
                float wx = pi.worldX;

                // Append trail
                AppendTrailPoint(pi, new Vector3(wx + 24f / Ppu, pi.worldY, 0f));
                RefreshProjVisual(pi, dt);

                bool hitX = Mathf.Min(wx, prevWx) <= px + halfHitX && Mathf.Max(wx, prevWx) >= px - halfHitX;
                float halfH = (pi.lane == 0 ? 18f : (pi.lane == 1 ? 16f : 36f)) / Ppu;
                bool hitY = (pi.worldY - halfH) <= pTop && (pi.worldY + halfH) >= pBot;

                if (hitX && hitY)
                {
                    Vector2 hitPos = new Vector2(wx, pi.worldY);
                    if (_player.IsDashing)
                    {
                        SpawnParryBurst(hitPos);
                        _gameState?.AddBonusScore(80);
                        _audio?.PlayCounter(parry: true);
                        DeactivateProj(pi);
                        continue;
                    }

                    SpawnLethalBurst(hitPos);
                    _audio?.PlaySfx("chase_bite", 2.0f);
                    DeactivateProj(pi);
                    _player.Kill("caught_by_boss_proj");
                    return;
                }

                if (wx < px - vw * 0.34f)
                {
                    DeactivateProj(pi);
                    if (_gameState != null)
                    {
                        _gameState.RunProjDodged++;
                        _gameState.AddBonusScore(60);
                        if (UnityEngine.Random.value < _gameState.EffectiveStarDropChance())
                        {
                            SpawnStarAlgaeReward();
                        }
                    }
                }
            }

            // Cleanup collected/far-behind star rewards
            float recycleX = px - vw;
            for (int i = _spawnedStars.Count - 1; i >= 0; i--)
            {
                PlantPickup star = _spawnedStars[i];
                if (star == null || !star.gameObject.activeSelf || star.transform.position.x < recycleX)
                {
                    if (star != null) Destroy(star.gameObject);
                    _spawnedStars.RemoveAt(i);
                }
            }
        }

        private void OnDestroy()
        {
            SafeDestroy(_spriteDefaultMat);
            SafeDestroy(_whitePixelSprite);
            SafeDestroy(_whitePixelTex);
        }

        private static void SafeDestroy(Object obj)
        {
            if (obj == null) return;
            if (Application.isPlaying) Destroy(obj);
            else DestroyImmediate(obj);
        }

        private float SafeSurfaceY(float worldX)
        {
            if (_terrain != null)
            {
                int lv = _terrain.LevelAtWorldX(worldX);
                if (lv > TerrainSequencePlanner.LevelUnloaded && lv <= 0)
                {
                    float tile = gameConfig != null ? gameConfig.tileSizeUnits : 1f;
                    return _terrain.BaseAt(worldX) - lv * tile;
                }
            }
            return 0f;
        }

        public static float LaneOffsetYUnits(int lane)
        {
            if (lane == 0) return 28f / Ppu;
            if (lane == 1) return 76f / Ppu;
            return 120f / Ppu;
        }

        private void LaunchProjectile(int lane, float baseY, float rightRel)
        {
            ProjSlot pi = AcquireProjSlot();
            pi.active = true;
            pi.lane = lane;
            pi.worldX = _player.transform.position.x + rightRel + 28f / Ppu;
            pi.worldY = baseY + LaneOffsetYUnits(lane);
            pi.t = 0f;
            pi.rotZDeg = 0f;
            pi.trailCount = 0;

            if (pi.spriteRenderer != null)
            {
                Sprite sp = lane == 0 ? projLowSprite : (lane == 1 ? projMidSprite : projHighSprite);
                pi.spriteRenderer.sprite = sp;
                pi.spriteRenderer.enabled = sp != null;
                pi.spriteRenderer.transform.position = new Vector3(pi.worldX, pi.worldY, 0f);
                pi.spriteRenderer.transform.localRotation = Quaternion.identity;
                pi.spriteRenderer.transform.localScale = lane == 0
                    ? new Vector3(1.06f, 1.06f, 1f)
                    : (lane == 1 ? new Vector3(0.95f, 0.95f, 1f) : Vector3.one);
            }
        }

        private void RefreshWarnVisual(WarnSlot wi, float playerX, float leftRel = -6f, float vw = 20f)
        {
            float ratio = gameConfig != null ? gameConfig.cameraPlayerScreenRatio : 0.30f;
            if (vw <= 0.1f) vw = GetViewWidthUnits();
            float rightRel = vw * (1f - ratio);
            leftRel = -vw * ratio;

            float laneY = wi.baseY + LaneOffsetYUnits(wi.lane);
            float prog = 1f - Mathf.Clamp01(wi.timer / Mathf.Max(wi.maxT, 0.01f));
            float pulse = 0.55f + 0.45f * Mathf.Sin(prog * Mathf.PI * 7f);

            if (wi.fx != null && wi.fx.gameObject.activeSelf)
            {
                wi.fx.transform.position = new Vector3(playerX + rightRel - 46f / Ppu, laneY - 42f / Ppu, 0f);
            }

            float leftX = playerX + leftRel;
            float rightX = leftX + vw;
            if (wi.lineRenderer != null)
            {
                Color col = new Color(1.0f, 0.20f, 0.34f, (0.30f + 0.44f * prog) * pulse);
                float width = (prog > 0.65f ? 2.5f : 1.5f) / Ppu;
                wi.lineRenderer.enabled = true;
                wi.lineRenderer.startWidth = width;
                wi.lineRenderer.endWidth = width;
                wi.lineRenderer.startColor = col;
                wi.lineRenderer.endColor = col;
                wi.lineRenderer.SetPosition(0, new Vector3(leftX, laneY, 0f));
                wi.lineRenderer.SetPosition(1, new Vector3(rightX, laneY, 0f));
            }

            if (wi.bandRenderer != null && _whitePixelSprite != null)
            {
                wi.bandRenderer.enabled = true;
                wi.bandRenderer.transform.position = new Vector3((leftX + rightX) * 0.5f, laneY, 0f);
                wi.bandRenderer.transform.localScale = new Vector3(vw, 18f / Ppu, 1f);
                wi.bandRenderer.color = new Color(1.0f, 0.12f, 0.24f, 0.07f * pulse);
            }
        }

        private void RefreshProjVisual(ProjSlot pi, float dt)
        {
            if (pi.spriteRenderer != null)
            {
                Transform tr = pi.spriteRenderer.transform;
                tr.position = new Vector3(pi.worldX, pi.worldY, 0f);

                if (pi.lane == 1)
                {
                    pi.rotZDeg += dt * 9.5f * Mathf.Rad2Deg;
                    tr.localEulerAngles = new Vector3(0f, 0f, pi.rotZDeg);
                }
                else if (pi.lane == 2)
                {
                    tr.localEulerAngles = new Vector3(0f, 0f, -Mathf.Sin(pi.t * 12f) * 0.08f * Mathf.Rad2Deg);
                    float p2 = 1f + 0.05f * Mathf.Sin(pi.t * 16f);
                    tr.localScale = new Vector3(1f / p2, p2, 1f);
                }
                else
                {
                    float pulse = 1f + 0.07f * Mathf.Sin(pi.t * 18f);
                    tr.localScale = new Vector3(1.06f * pulse, 1.06f / pulse, 1f);
                }
            }

            if (pi.trailRenderer != null)
            {
                if (pi.trailCount >= 2)
                {
                    pi.trailRenderer.enabled = true;
                    pi.trailRenderer.positionCount = pi.trailCount;
                    for (int i = 0; i < pi.trailCount; i++)
                    {
                        pi.trailRenderer.SetPosition(i, pi.trailBuffer[i]);
                    }

                    Color tailCol = pi.lane == 1
                        ? new Color(0.95f, 0.22f, 0.38f, 0.08f)
                        : new Color(0.28f, 0.85f, 1.0f, 0.08f);
                    Color headCol = pi.lane == 1
                        ? new Color(0.95f, 0.22f, 0.38f, 0.42f)
                        : new Color(0.28f, 0.85f, 1.0f, 0.38f);
                    pi.trailRenderer.startColor = tailCol;
                    pi.trailRenderer.endColor = headCol;
                    pi.trailRenderer.startWidth = 1.5f / Ppu;
                    pi.trailRenderer.endWidth = 5.0f / Ppu;
                }
                else
                {
                    pi.trailRenderer.enabled = false;
                }
            }
        }

        private static void AppendTrailPoint(ProjSlot pi, Vector3 pt)
        {
            if (pi.trailCount < TrailPoints)
            {
                pi.trailBuffer[pi.trailCount++] = pt;
            }
            else
            {
                for (int i = 0; i < TrailPoints - 1; i++)
                {
                    pi.trailBuffer[i] = pi.trailBuffer[i + 1];
                }
                pi.trailBuffer[TrailPoints - 1] = pt;
            }
        }

        private void SpawnParryBurst(Vector2 worldPos)
        {
            if (fxCatalog == null) return;
            var go = new GameObject("ParryBurstFx");
            go.transform.SetParent(_plantParent, false);
            go.transform.position = new Vector3(worldPos.x, worldPos.y - 26f / Ppu, 0f);
            go.transform.localScale = new Vector3(1.25f, 1.25f, 1f);
            var fx = go.AddComponent<PixelFxPlayer>();
            if (!fx.Play(fxCatalog, "action/dash_shockwave", oneShot: true, speedScale: 1.5f, normalizedPhase: 0f, autoDestroy: true, sortingLayer: "ChaseBoss", sortingOrder: 18))
            {
                Destroy(go);
            }
        }

        private void SpawnLethalBurst(Vector2 worldPos)
        {
            if (fxCatalog == null) return;
            var go = new GameObject("LethalBurstFx");
            go.transform.SetParent(_plantParent, false);
            go.transform.position = new Vector3(worldPos.x, worldPos.y - 48f / Ppu, 0f);
            go.transform.localScale = new Vector3(1.05f, 1.05f, 1f);
            var fx = go.AddComponent<PixelFxPlayer>();
            if (!fx.Play(fxCatalog, "chase/dark_explosion", oneShot: true, speedScale: 1.6f, normalizedPhase: 0.1f, autoDestroy: true, sortingLayer: "ChaseBoss", sortingOrder: 19))
            {
                Destroy(go);
            }
        }

        private void SpawnStarAlgaeReward()
        {
            if (_player == null || _terrain == null || starAlgaeSprite == null)
            {
                return;
            }

            float spawnX = _player.transform.position.x + 520f / Ppu;
            float tile = gameConfig != null ? gameConfig.tileSizeUnits : 1f;
            for (int off = 0; off < 6; off++)
            {
                float tx = spawnX + off * tile;
                int lv = _terrain.LevelAtWorldX(tx);
                if (lv > TerrainSequencePlanner.LevelUnloaded && lv <= 0)
                {
                    float wy = _terrain.BaseAt(tx) - lv * tile + 24f / Ppu;
                    var go = new GameObject("StarAlgaeDrop");
                    go.transform.SetParent(_plantParent, false);
                    var pick = go.AddComponent<PlantPickup>();
                    pick.Configure(
                        "star_algae",
                        starAlgaeSprite,
                        new Vector3(tx, wy, 0f),
                        UnityEngine.Random.Range(0f, Mathf.PI * 2f),
                        _gameState,
                        _audio,
                        fxCatalog);
                    _spawnedStars.Add(pick);
                    return;
                }
            }
        }

        private void EnsurePoolBuilt()
        {
            if (_poolBuilt)
            {
                return;
            }

            _poolBuilt = true;
            _spriteDefaultMat = new Material(Shader.Find("Sprites/Default"));

            _whitePixelTex = new Texture2D(1, 1, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Point
            };
            _whitePixelTex.SetPixel(0, 0, Color.white);
            _whitePixelTex.Apply();
            _whitePixelSprite = Sprite.Create(_whitePixelTex, new Rect(0, 0, 1, 1), new Vector2(0.5f, 0.5f), 1f);

            for (int i = 0; i < MaxWarnings; i++)
            {
                var bandGo = new GameObject($"WarnBand_{i}");
                bandGo.transform.SetParent(transform, false);
                var bandSr = bandGo.AddComponent<SpriteRenderer>();
                bandSr.sharedMaterial = _spriteDefaultMat;
                bandSr.sprite = _whitePixelSprite;
                bandSr.sortingLayerName = "ChaseBoss";
                bandSr.sortingOrder = 15;
                bandSr.enabled = false;

                var lineGo = new GameObject($"WarnLine_{i}");
                lineGo.transform.SetParent(transform, false);
                var lr = lineGo.AddComponent<LineRenderer>();
                lr.useWorldSpace = true;
                lr.positionCount = 2;
                lr.sharedMaterial = _spriteDefaultMat;
                lr.sortingLayerName = "ChaseBoss";
                lr.sortingOrder = 16;
                lr.enabled = false;

                var fxGo = new GameObject($"WarnFx_{i}");
                fxGo.transform.SetParent(transform, false);
                fxGo.SetActive(false);
                var fx = fxGo.AddComponent<PixelFxPlayer>();

                _warns[i] = new WarnSlot
                {
                    active = false,
                    bandRenderer = bandSr,
                    lineRenderer = lr,
                    fx = fx
                };
            }

            for (int i = 0; i < MaxProjectiles; i++)
            {
                var projGo = new GameObject($"Proj_{i}");
                projGo.transform.SetParent(transform, false);
                var sr = projGo.AddComponent<SpriteRenderer>();
                sr.sharedMaterial = _spriteDefaultMat;
                sr.sortingLayerName = "ChaseBoss";
                sr.sortingOrder = 17;
                sr.enabled = false;

                var trailGo = new GameObject($"ProjTrail_{i}");
                trailGo.transform.SetParent(transform, false);
                var tr = trailGo.AddComponent<LineRenderer>();
                tr.useWorldSpace = true;
                tr.sharedMaterial = _spriteDefaultMat;
                tr.sortingLayerName = "ChaseBoss";
                tr.sortingOrder = 16;
                tr.enabled = false;

                _projs[i] = new ProjSlot
                {
                    active = false,
                    spriteRenderer = sr,
                    trailRenderer = tr
                };
            }
        }

        private WarnSlot AcquireWarnSlot()
        {
            for (int i = 0; i < _warns.Length; i++)
            {
                if (!_warns[i].active) return _warns[i];
            }
            DeactivateWarn(_warns[0]);
            return _warns[0];
        }

        private ProjSlot AcquireProjSlot()
        {
            for (int i = 0; i < _projs.Length; i++)
            {
                if (!_projs[i].active) return _projs[i];
            }
            DeactivateProj(_projs[0]);
            return _projs[0];
        }

        private static void DeactivateWarn(WarnSlot wi)
        {
            if (wi == null) return;
            wi.active = false;
            if (wi.fx != null) wi.fx.gameObject.SetActive(false);
            if (wi.lineRenderer != null) wi.lineRenderer.enabled = false;
            if (wi.bandRenderer != null) wi.bandRenderer.enabled = false;
        }

        private static void DeactivateProj(ProjSlot pi)
        {
            if (pi == null) return;
            pi.active = false;
            pi.trailCount = 0;
            if (pi.spriteRenderer != null) pi.spriteRenderer.enabled = false;
            if (pi.trailRenderer != null) pi.trailRenderer.enabled = false;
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
