using System;
using ChubbyWhale.Config;
using ChubbyWhale.FX;
using ChubbyWhale.Player;
using ChubbyWhale.Services;
using UnityEngine;

namespace ChubbyWhale.World
{
    /// <summary>
    /// Collectible sea plant pickup (kelp, nori, seaweed, star_algae) spawned on terrain surfaces.
    /// </summary>
    [RequireComponent(typeof(CircleCollider2D))]
    public sealed class PlantPickup : MonoBehaviour
    {
        private static readonly Color ColorKelp = new Color(0.45f, 0.96f, 0.68f, 0.92f);
        private static readonly Color ColorNori = new Color(0.82f, 0.56f, 1.00f, 0.94f);
        private static readonly Color ColorSeaweed = new Color(0.48f, 0.96f, 0.96f, 0.95f);
        private static readonly Color ColorStarAlgae = new Color(1.00f, 0.88f, 0.45f, 1.00f);

        private CircleCollider2D _collider;
        private SpriteRenderer _spriteRenderer;

        private GameStateService _gameState;
        private AudioService _audio;
        private FxCatalogSO _fxCatalog;

        private string _plantId = "kelp";
        private float _phase;
        private bool _collected;
        private float _blockedFlashTimer;

        public string PlantId => _plantId;

        public void Configure(
            string plantId,
            Sprite sprite,
            Vector3 localPosition,
            float phaseOffset,
            GameStateService gameState,
            AudioService audio,
            FxCatalogSO fxCatalog)
        {
            _plantId = plantId;
            _phase = phaseOffset;
            _collected = false;
            _blockedFlashTimer = 0f;
            _gameState = gameState;
            _audio = audio;
            _fxCatalog = fxCatalog;

            transform.localPosition = localPosition;

            int hazardLayer = LayerMask.NameToLayer("Hazard");
            gameObject.layer = hazardLayer >= 0 ? hazardLayer : 7;

            EnsureComponents();
            _collider.enabled = true;
            _collider.isTrigger = true;
            _collider.radius = 32f / GameConfigSO.PixelsPerUnit;

            _spriteRenderer.sprite = sprite;
            _spriteRenderer.color = Color.white;
            float sc = _plantId == "star_algae" ? 0.94f : 0.84f;
            _spriteRenderer.transform.localScale = new Vector3(sc, sc, 1f);
            _spriteRenderer.transform.localPosition = Vector3.zero;
            _spriteRenderer.transform.localRotation = Quaternion.identity;
            gameObject.SetActive(true);
        }

        private void Awake()
        {
            EnsureComponents();
        }

        private void Update()
        {
            if (_collected || _spriteRenderer == null) return;

            float dt = Time.deltaTime;
            _phase += dt;

            float bobY = Mathf.Sin(_phase * 2.4f) * (1.5f / GameConfigSO.PixelsPerUnit);
            float rotDeg = Mathf.Sin(_phase * 2.1f) * (0.09f * Mathf.Rad2Deg);
            _spriteRenderer.transform.localPosition = new Vector3(0f, bobY, 0f);
            _spriteRenderer.transform.localRotation = Quaternion.Euler(0f, 0f, rotDeg);

            if (_blockedFlashTimer > 0f)
            {
                _blockedFlashTimer -= dt;
                _spriteRenderer.color = Color.Lerp(Color.white, new Color(1f, 0.45f, 0.45f, 0.7f), Mathf.Clamp01(_blockedFlashTimer / 0.26f));
            }
            else if (_plantId == "star_algae")
            {
                float pulse = 0.86f + 0.14f * Mathf.Sin(_phase * 6.5f);
                _spriteRenderer.color = new Color(1f, 0.96f, 0.78f + 0.22f * pulse, 1f);
            }
            else
            {
                _spriteRenderer.color = Color.white;
            }
        }

        private void OnTriggerEnter2D(Collider2D other)
        {
            if (_collected || !other.TryGetComponent(out PlayerController _)) return;
            if (_gameState == null || !_gameState.IsRunning || _gameState.IsSandbox) return;

            if (!_gameState.AddPlant(_plantId))
            {
                _blockedFlashTimer = 0.26f;
                return;
            }

            _collected = true;
            _collider.enabled = false;

            float pitch = _plantId switch
            {
                "nori" => 1.24f,
                "seaweed" => 1.34f,
                "star_algae" => 1.48f,
                _ => 1.15f
            };
            _audio?.PlaySfx("near_miss", -1.5f, pitch);
            SpawnCollectFx();
            gameObject.SetActive(false);
        }

        private void SpawnCollectFx()
        {
            if (_fxCatalog == null) return;
            var fxGo = new GameObject("PlantCollectFx");
            fxGo.transform.position = transform.position - new Vector3(0f, 12f / GameConfigSO.PixelsPerUnit, 0f);
            float sc = _plantId == "star_algae" ? 0.85f : 0.62f;
            fxGo.transform.localScale = new Vector3(sc, sc, 1f);
            var player = fxGo.AddComponent<PixelFxPlayer>();
            player.Renderer.color = _plantId switch
            {
                "nori" => ColorNori,
                "seaweed" => ColorSeaweed,
                "star_algae" => ColorStarAlgae,
                _ => ColorKelp
            };
            if (!player.Play(_fxCatalog, "action/dash_poof", oneShot: true, speedScale: 2.2f, normalizedPhase: 0f, autoDestroy: true, sortingLayer: "VFXForeground", sortingOrder: 4))
            {
                Destroy(fxGo);
            }
        }

        private void EnsureComponents()
        {
            if (_collider == null)
            {
                _collider = GetComponent<CircleCollider2D>();
            }
            if (_spriteRenderer == null)
            {
                Transform child = transform.Find("Sprite");
                if (child == null)
                {
                    var go = new GameObject("Sprite");
                    go.transform.SetParent(transform, false);
                    _spriteRenderer = go.AddComponent<SpriteRenderer>();
                }
                else
                {
                    _spriteRenderer = child.GetComponent<SpriteRenderer>();
                }
            }

            _spriteRenderer.sortingLayerName = "WorldProps";
            _spriteRenderer.sortingOrder = 1;
        }
    }
}
