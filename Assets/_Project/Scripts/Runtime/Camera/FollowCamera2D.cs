using ChubbyWhale.Config;
using ChubbyWhale.World;
using UnityEngine;

namespace ChubbyWhale.CameraSystem
{
    /// <summary>
    /// 2D orthographic follow camera matching Godot Main.gd camera framing (Orthographic Size = 5.625,
    /// player at 30% horizontal screen ratio, +3.28125u vertical look-above-feet offset, and non-drifting shake).
    /// </summary>
    [RequireComponent(typeof(Camera))]
    public sealed class FollowCamera2D : MonoBehaviour
    {
        public const float ReferenceOrthoSize = 720f / GameConfigSO.PixelsPerUnit * 0.5f; // 5.625f
        public const float DefaultYOffsetUnits = 210f / GameConfigSO.PixelsPerUnit;     // 3.28125f

        [SerializeField] private GameConfigSO gameConfig;
        [SerializeField] private Transform target;
        [SerializeField] private float yOffsetUnits = DefaultYOffsetUnits;
        [SerializeField] private float shakeKickDecayRate = 4.5f;

        private Camera _cam;
        private Vector2 _basePosition;
        private float _shakeKick;

        public TerrainGenerator Terrain { get; set; }
        public float ChasePressure { get; set; }
        public float ShakeScale { get; set; } = 1.0f;
        public bool ManualStepOnly { get; set; }
        public Vector2 BasePosition => _basePosition;
        public float GetViewWidthUnits() => _cam != null ? _cam.orthographicSize * 2f * _cam.aspect : 20f;

        public void Initialize(GameConfigSO config, Transform followTarget)
        {
            gameConfig = config;
            target = followTarget;
            EnsureCameraSetup();
            SnapToTarget();
        }

        public void SetTarget(Transform followTarget, bool snap = true)
        {
            target = followTarget;
            if (snap)
            {
                SnapToTarget();
            }
        }

        public void TriggerHitShake(float strength = 1.0f)
        {
            _shakeKick = Mathf.Max(_shakeKick, Mathf.Clamp(strength, 0f, 1.5f));
        }

        public void ResetShake()
        {
            _shakeKick = 0f;
            if (_cam != null)
            {
                transform.position = new Vector3(_basePosition.x, _basePosition.y, transform.position.z);
            }
        }

        public void SnapToTarget()
        {
            EnsureCameraSetup();
            if (target == null)
            {
                _basePosition = new Vector2(transform.position.x, transform.position.y);
                return;
            }

            float targetX = ComputeTargetX(target.position.x);
            float targetY = target.position.y + yOffsetUnits;
            _basePosition = new Vector2(targetX, targetY);
            _shakeKick = 0f;
            transform.position = new Vector3(_basePosition.x, _basePosition.y, transform.position.z);
        }

        public void StepFollow(float deltaTime)
        {
            if (target == null) return;
            EnsureCameraSetup();

            float targetX = ComputeTargetX(target.position.x);
            float targetY = target.position.y + yOffsetUnits;

            // Keep the lower bridge and rising surface in view, then blend back over the cold exit.
            var area = Terrain != null ? Terrain.SpecialAt(target.position.x) : null;
            if (area != null && area.IsVolcano)
            {
                float x = area.LocalX(target.position.x);
                float blend = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(1024, SpecialLayout.Crater, x)) *
                    (1 - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(SpecialLayout.Summit, 3720, x)));
                targetX -= GetViewWidthUnits() * .12f * blend;
                targetY -= 90f / GameConfigSO.PixelsPerUnit * blend;
            }

            float ySmooth = gameConfig != null ? gameConfig.cameraYSmooth : 6.0f;
            float smoothedY = Mathf.Lerp(_basePosition.y, targetY, Mathf.Clamp01(ySmooth * deltaTime));
            _basePosition = new Vector2(targetX, smoothedY);

            _shakeKick = Mathf.MoveTowards(_shakeKick, 0f, shakeKickDecayRate * deltaTime);

            float chaseShake = gameConfig != null ? gameConfig.chaseShakeUnits : (6f / 64f);
            float hitShake = gameConfig != null ? gameConfig.hitShakeUnits : (8f / 64f);
            float p = Mathf.Clamp01(ChasePressure);
            float amp = (p * p * p * chaseShake + _shakeKick * hitShake) * Mathf.Clamp01(ShakeScale);

            Vector2 offset = Vector2.zero;
            if (amp > (0.05f / GameConfigSO.PixelsPerUnit))
            {
                offset = new Vector2(
                    UnityEngine.Random.Range(-amp, amp),
                    UnityEngine.Random.Range(-amp, amp));
            }

            transform.position = new Vector3(
                _basePosition.x + offset.x,
                _basePosition.y + offset.y,
                transform.position.z);
        }

        private void Awake()
        {
            EnsureCameraSetup();
            _basePosition = new Vector2(transform.position.x, transform.position.y);
        }

        private void OnValidate()
        {
            EnsureCameraSetup();
        }

        private void LateUpdate()
        {
            if (ManualStepOnly || target == null) return;
            StepFollow(Time.deltaTime);
        }

        private float ComputeTargetX(float playerX)
        {
            float ratio = gameConfig != null ? gameConfig.cameraPlayerScreenRatio : 0.30f;
            float aspect = (_cam != null && _cam.aspect > 0.01f) ? _cam.aspect : (16f / 9f);
            float orthoSize = _cam != null ? _cam.orthographicSize : ReferenceOrthoSize;
            float viewportWidthUnits = 2.0f * orthoSize * aspect;
            return playerX + viewportWidthUnits * (0.5f - ratio);
        }

        private void EnsureCameraSetup()
        {
            if (_cam == null)
            {
                _cam = GetComponent<Camera>();
            }

            if (_cam != null)
            {
                _cam.orthographic = true;
                _cam.orthographicSize = ReferenceOrthoSize;
            }
        }
    }
}
