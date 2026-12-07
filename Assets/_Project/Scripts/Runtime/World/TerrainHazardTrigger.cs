using System;
using ChubbyWhale.Player;
using UnityEngine;

namespace ChubbyWhale.World
{
    /// <summary>
    /// Non-solid trigger collider for a single hazard column (low or overhead).
    /// Dashing breaks low hazards instead of slowing down.
    /// </summary>
    [RequireComponent(typeof(BoxCollider2D))]
    public sealed class TerrainHazardTrigger : MonoBehaviour
    {
        private BoxCollider2D _collider;
        private Action<int> _onBrokenCallback;
        private string _kind;
        private int _colIndex;
        private bool _broken;

        public void Configure(int colIndex, string kind, Vector2 localCenter, Vector2 size, Action<int> onBroken)
        {
            _colIndex = colIndex;
            _kind = kind;
            _onBrokenCallback = onBroken;
            _broken = false;

            int hazardLayer = LayerMask.NameToLayer("Hazard");
            gameObject.layer = hazardLayer >= 0 ? hazardLayer : 7;

            if (_collider == null) _collider = GetComponent<BoxCollider2D>();
            _collider.isTrigger = true;
            _collider.enabled = true;
            _collider.size = size;
            _collider.offset = Vector2.zero;
            transform.localPosition = new Vector3(localCenter.x, localCenter.y, 0f);
        }

        private void Awake()
        {
            _collider = GetComponent<BoxCollider2D>();
            if (_collider != null) _collider.isTrigger = true;
        }

        private void OnTriggerEnter2D(Collider2D other)
        {
            if (_broken || !other.TryGetComponent(out PlayerController player)) return;

            if (player.IsDashing && _kind == "low")
            {
                _broken = true;
                _collider.enabled = false;
                _onBrokenCallback?.Invoke(_colIndex);
                return;
            }

            player.TakeHit(_kind);
        }
    }
}
