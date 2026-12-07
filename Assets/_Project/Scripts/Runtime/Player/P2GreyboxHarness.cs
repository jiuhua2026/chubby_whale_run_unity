using ChubbyWhale.CameraSystem;
using ChubbyWhale.Config;
using ChubbyWhale.Services;
using TMPro;
using UnityEngine;

namespace ChubbyWhale.Player
{
    /// <summary>
    /// Minimal P2 greybox test harness for validating jump/slide/coyote/buffer/dash feel and camera follow.
    /// </summary>
    public sealed class P2GreyboxHarness : MonoBehaviour
    {
        [SerializeField] private GameConfigSO gameConfig;
        [SerializeField] private DifficultyConfigSO difficultyConfig;
        [SerializeField] private AudioCatalogSO audioCatalog;
        [SerializeField] private WhaleSkinAnimationSO defaultSkin;
        [SerializeField] private WhaleSkinAnimationSO cozyKnitSkin;
        [SerializeField] private PlayerController player;
        [SerializeField] private FollowCamera2D followCamera;
        [SerializeField] private DashAfterimagePool dashFx;
        [SerializeField] private AudioService audioService;
        [SerializeField] private TMP_Text statusText;

        private GameStateService _gameState;
        private float _startX;
        private bool _usingCozySkin;

        private void Start()
        {
            _gameState = new GameStateService(gameConfig);
            if (audioService != null && audioCatalog != null)
            {
                audioService.Initialize(audioCatalog);
            }

            if (player != null)
            {
                player.Initialize(gameConfig, difficultyConfig, _gameState, audioService, defaultSkin, dashFx);
                player.OnHitTaken += _ => followCamera?.TriggerHitShake(1f);
            }

            if (followCamera != null && player != null)
            {
                followCamera.Initialize(gameConfig, player.transform);
            }

            RestartGreybox();
        }

        private void Update()
        {
            if (Input.GetKeyDown(KeyCode.R))
            {
                RestartGreybox();
            }

            if (Input.GetKeyDown(KeyCode.K) && player != null && defaultSkin != null && cozyKnitSkin != null)
            {
                _usingCozySkin = !_usingCozySkin;
                player.SetSkin(_usingCozySkin ? cozyKnitSkin : defaultSkin);
            }

            if (Input.GetKeyDown(KeyCode.G) && player != null)
            {
                player.AwardNearMiss();
            }

            if (player != null && _gameState != null && _gameState.IsRunning)
            {
                float dx = Mathf.Max(0f, player.transform.position.x - _startX);
                _gameState.AddDistanceUnits(dx);
                _startX = player.transform.position.x;

                if (player.transform.position.y < -6f)
                {
                    RestartGreybox();
                }
            }

            UpdateHud();
        }

        private void RestartGreybox()
        {
            if (player == null || _gameState == null) return;
            _gameState.StartRun(GameMode.Normal);
            player.ResetPlayer(Vector2.zero);
            _startX = player.transform.position.x;
            followCamera?.SnapToTarget();
        }

        private void UpdateHud()
        {
            if (statusText == null || player == null || _gameState == null) return;

            statusText.text =
                $"P2 灰盒手感验证   距离: {Mathf.FloorToInt(_gameState.DistanceUnits)} m   速度: {player.SpeedUnits:F2} u/s ({player.SpeedUnits * 64f:F0} px/s)\n" +
                $"状态: {player.State}   动作: {player.CurrentAnimAction}   势能: {player.DashCharge}/{_gameState.EffectiveDashChargeMax()}   护盾: {player.BubbleShield}\n" +
                $"操作: W/↑ 跳(短按矮跳) | S/↓ 滑铲/速降 | Space 冲刺 | G 模拟擦身+1 | K 换装 | R 重置";
        }
    }
}
