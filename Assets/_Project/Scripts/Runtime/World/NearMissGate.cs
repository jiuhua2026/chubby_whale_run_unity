using ChubbyWhale.Config;
using ChubbyWhale.Player;
using UnityEngine;

namespace ChubbyWhale.World
{
    /// <summary>
    /// Near-miss evaluation gate matching Godot NearMissGate.gd:
    /// - Low hazards measure vertical foot clearance above the 64px hitbox top.
    /// - Overhead hazards measure how late the player initiated the slide before hazard left edge.
    /// </summary>
    [RequireComponent(typeof(BoxCollider2D))]
    public sealed class NearMissGate : MonoBehaviour
    {
        private const float GateHeightUnits = 580f / GameConfigSO.PixelsPerUnit;

        private BoxCollider2D _collider;
        private GameConfigSO _gameConfig;
        private int _kind;
        private float _lowJudgeTopY;
        private float _hazardLeftX;

        private PlayerController _player;
        private bool _armed;
        private float _minClearUnits;
        private float _slideLeadUnits;
        private int _enterHitSerial;

        public void Configure(
            GameConfigSO gameConfig,
            int kind,
            float lowJudgeTopWorldY,
            float leftWorldX,
            float rightWorldX,
            float surfaceWorldY,
            Vector3 chunkWorldPos)
        {
            _gameConfig = gameConfig;
            _kind = kind;
            _lowJudgeTopY = lowJudgeTopWorldY;
            _hazardLeftX = leftWorldX;
            _player = null;
            _armed = false;
            _minClearUnits = float.PositiveInfinity;
            _slideLeadUnits = float.PositiveInfinity;

            int hazardLayer = LayerMask.NameToLayer("Hazard");
            gameObject.layer = hazardLayer >= 0 ? hazardLayer : 7;

            if (_collider == null)
            {
                _collider = GetComponent<BoxCollider2D>();
            }
            _collider.isTrigger = true;

            float standW = gameConfig != null ? gameConfig.standWidth : (44f / 64f);
            _collider.size = new Vector2((rightWorldX - leftWorldX) + standW, GateHeightUnits);

            // Center horizontally on hazard segment, spanning generously above surface
            float centerX = (leftWorldX + rightWorldX) * 0.5f - chunkWorldPos.x;
            float centerY = surfaceWorldY + (GateHeightUnits * 0.5f) - (90f / GameConfigSO.PixelsPerUnit) - chunkWorldPos.y;
            transform.localPosition = new Vector3(centerX, centerY, 0f);
        }

        private void Awake()
        {
            _collider = GetComponent<BoxCollider2D>();
            if (_collider != null) _collider.isTrigger = true;
        }

        private void Update()
        {
            if (_armed && TerrainPatterns.IsGroundHazard(_kind))
            {
                TrackLowClearance();
            }
        }

        private void OnTriggerEnter2D(Collider2D other)
        {
            if (_armed || !other.TryGetComponent(out PlayerController player)) return;

            _player = player;
            _armed = true;
            _minClearUnits = float.PositiveInfinity;
            _slideLeadUnits = float.PositiveInfinity;
            _enterHitSerial = _player.HitSerial;

            if (TerrainPatterns.IsGroundHazard(_kind))
            {
                TrackLowClearance();
            }
            else
            {
                _slideLeadUnits = _player.IsSliding
                    ? (_hazardLeftX - _player.SlideStartedX)
                    : 0f;
            }
        }

        private void OnTriggerExit2D(Collider2D other)
        {
            if (!_armed || !other.TryGetComponent(out PlayerController player) || player != _player)
            {
                return;
            }

            _armed = false;
            if (_player.HitSerial != _enterHitSerial)
            {
                return;
            }

            float margin = _gameConfig != null ? _gameConfig.nearMissMargin : (48f / 64f);
            float slideLeadMax = _gameConfig != null ? _gameConfig.nearMissSlideLead : (150f / 64f);

            bool ok = TerrainPatterns.IsGroundHazard(_kind)
                ? (_minClearUnits <= margin)
                : (_slideLeadUnits >= 0f && _slideLeadUnits <= slideLeadMax);

            if (ok)
            {
                _player.AwardNearMiss();
            }
        }

        private void TrackLowClearance()
        {
            if (_player == null) return;
            // +Y is up in Unity: player feet above hitbox top -> positive clearance
            float clearance = _player.transform.position.y - _lowJudgeTopY;
            if (clearance < _minClearUnits)
            {
                _minClearUnits = clearance;
            }
        }
    }
}
