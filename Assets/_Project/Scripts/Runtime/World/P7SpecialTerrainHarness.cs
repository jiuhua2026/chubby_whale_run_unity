using ChubbyWhale.CameraSystem;
using ChubbyWhale.Config;
using ChubbyWhale.Core;
using ChubbyWhale.Player;
using ChubbyWhale.Services;
using TMPro;
using UnityEngine;
using static ChubbyWhale.World.SpecialLayout;

namespace ChubbyWhale.World
{
    [DefaultExecutionOrder(-20)]
    public sealed class P7SpecialTerrainHarness : MonoBehaviour
    {
        [SerializeField] private GameConfigSO gameConfig;
        [SerializeField] private DifficultyConfigSO difficultyConfig;
        [SerializeField] private BiomeCatalogSO biomeCatalog;
        [SerializeField] private AudioCatalogSO audioCatalog;
        [SerializeField] private FxCatalogSO fxCatalog;
        [SerializeField] private WhaleSkinAnimationSO defaultSkin;
        [SerializeField] private PlayerController player;
        [SerializeField] private FollowCamera2D followCamera;
        [SerializeField] private DashAfterimagePool dashFx;
        [SerializeField] private TerrainGenerator terrainGenerator;
        [SerializeField] private BiomeBackdropController backdrop;
        [SerializeField] private AmbientSeaFxController ambientFx;
        [SerializeField] private AudioService audioService;
        [SerializeField] private TMP_Text hudText;
        [SerializeField] private TMP_Text biomeRibbonText;

        private GameStateService _state;
        private readonly AutoPilotAgent _pilot = new AutoPilotAgent();
        private int _index;
        private bool _debug;
        private float _speed = 550;

        private void Start()
        {
            _state = new GameStateService(gameConfig);
            audioService.Initialize(audioCatalog);
            dashFx.SetCatalogs(fxCatalog, null);
            player.Initialize(gameConfig, difficultyConfig, _state, audioService, defaultSkin, dashFx);
            player.OnVolcano += Shake;
            terrainGenerator.Initialize(gameConfig, difficultyConfig, biomeCatalog, fxCatalog, _state, audioService);
            _pilot.Initialize(player, terrainGenerator, gameConfig, _state);
            backdrop.Initialize(biomeCatalog);
            ambientFx.Initialize(biomeCatalog, fxCatalog);
            followCamera.Terrain = terrainGenerator;
            followCamera.Initialize(gameConfig, player.transform);
            Restart();
        }

        private void Shake() => followCamera.TriggerHitShake();
        private void OnDestroy() { if (player != null) player.OnVolcano -= Shake; }

        private void Restart()
        {
            string id = BiomeIds.All[_index];
            audioService?.StopSfx();
            _pilot.Reset();
            _state.StartRun(GameMode.Practice);
            _state.SpeedOverrideUnits = _speed / 64;
            _state.SetBiome(id, "", "", 0, true);
            terrainGenerator.Preview = SpecialLayout.Kind(id);
            terrainGenerator.ResetGenerator(biomeOverride: id);
            player.ResetPlayer(new Vector2(12, 0));
            followCamera.SnapToTarget();
            backdrop.SnapBiome(id);
            ambientFx.SnapBiome(id);
            biomeRibbonText.text = "";
        }

        private void Update()
        {
            for (int i = 0; i < 4; i++)
                if (Input.GetKeyDown((KeyCode)((int)KeyCode.Alpha1 + i))) { _index = i; Restart(); }
            if (Input.GetKeyDown(KeyCode.R)) Restart();
            if (Input.GetKeyDown(KeyCode.G)) _debug = !_debug;
            if (Input.GetKeyDown(KeyCode.F)) { _pilot.Enabled = !_pilot.Enabled; _pilot.Reset(); }
            if (Input.GetKeyDown(KeyCode.Equals) || Input.GetKeyDown(KeyCode.KeypadPlus)) _speed += 35;
            if (Input.GetKeyDown(KeyCode.Minus) || Input.GetKeyDown(KeyCode.KeypadMinus)) _speed -= 35;
            _speed = Mathf.Clamp(_speed, 470, 655);
            _state.SpeedOverrideUnits = _speed / 64;
            var pos = followCamera.BasePosition;
            backdrop.transform.position = Vector3.up * terrainGenerator.BackdropY;
            ambientFx.GroundY = terrainGenerator.BackdropY;
            backdrop.Follow(pos.x, pos.y);
            ambientFx.Follow(pos.x);
            var area = terrainGenerator.SpecialAt(player.transform.position.x);
            string lava = area != null && area.IsVolcano ? $"   岩浆 +{area.Lava:0}px" : "";
            hudText.text = $"[1] 沉船  [2] 弹泡  [3] 冰桥  [4] 火山   R 重开   F 自动跑 {(_pilot.Enabled ? "开" : "关")}   G 碰撞   +/- 调速\n" +
                $"{biomeCatalog.GetBiome(_state.CurrentBiomeId).displayName}   速度 {player.SpeedUnits*64:0}/{_speed} px/s   高度 {player.transform.position.y*64:0}px   空跳 {player.AirJumpsRemaining}{lava}";
        }

        private void FixedUpdate()
        {
            if (!_state.IsRunning) return;
            float x = player.transform.position.x;
            terrainGenerator.StepFor(x, x - 12);
            terrainGenerator.StepEvents(player, Time.fixedDeltaTime);
            _pilot.Step(Time.fixedDeltaTime);
            if (player.transform.position.y < terrainGenerator.ActiveBaseY - 150f/64) player.Kill("fell_into_chasm");
            if (!player.Alive) biomeRibbonText.text = _state.DeathReason + "   R 重试";
            else if (x > 24 + SpecialLayout.Columns(terrainGenerator.Preview))
            {
                _state.EndRun("complete");
                biomeRibbonText.text = "已通过   R 重试";
            }
        }

        private void OnGUI()
        {
            if (!_debug || Camera.main == null) return;
            var cam = Camera.main;
            void Box(Vector3 center, Vector2 size, Color color)
            {
                Vector3 pt = cam.WorldToScreenPoint(center);
                float scale = Screen.height / (2 * cam.orthographicSize);
                GUI.color = color;
                GUI.DrawTexture(new Rect(pt.x - size.x*scale/2, Screen.height-pt.y-size.y*scale/2,
                    size.x*scale, size.y*scale), Texture2D.whiteTexture);
            }
            Color green = new Color(0, 1, .5f, .28f), red = new Color(1, 0, 0, .55f);
            foreach (var col in terrainGenerator.GetComponentsInChildren<BoxCollider2D>())
                if (col.enabled) Box(col.bounds.center, col.bounds.size, green);
            var body = player.GetComponent<BoxCollider2D>().bounds;
            Box(body.center, body.size, Color.yellow * .65f);
            var area = terrainGenerator.SpecialAt(24);
            if (area != null)
            {
                void Mark(float x,float y,float w,float h,Color color) =>
                    Box(new Vector3(area.StartX+x/64,area.BaseY+y/64), new Vector2(w,h)/64,color);
                if (area.Kind == SpecialKind.Ship)
                {
                    for (int x = DeckLeft; x < DeckRight; x += 4)
                        Mark(x + 2, DeckTop(x + 2), 4, 5, green);
                    float margin = player.FootHalfWidthPx - MinFootOverlap;
                    Mark(DeckLeft - margin, DeckTop(DeckLeft), 2, 16, Color.cyan);
                    Mark(DeckRight + margin, DeckTop(DeckRight), 2, 16, Color.cyan);
                    if (area.MastActive)
                        Mark(Mast, (DeckY + MastBottom) * .5f, MastHalfWidth * 2, DeckY - MastBottom, red);
                }
                else if (area.Kind == SpecialKind.Bubble)
                {
                    if (area.BubbleReady)
                    {
                        Color purple = new Color(.85f, .35f, 1f, .9f);
                        for (int i = 0; i < 128; i++)
                        {
                            float angle = i * Mathf.PI / 64;
                            Mark(BubbleX + (BubbleRadiusX + BubblePadding) * area.BubbleScale * Mathf.Cos(angle),
                                BubbleY + (BubbleRadiusY + BubblePadding) * area.BubbleScale * Mathf.Sin(angle),
                                3, 3, purple);
                        }
                    }
                }
                else
                {
                    float half = SpecialLayout.BoardHalfWidth(area.IsVolcano);
                    float reach = SpecialLayout.LandingReach(area.IsVolcano, player.FootHalfWidthPx);
                    for (int i = 0; i < 2; i++)
                    {
                        if (!area.Solid(i)) continue;
                        float center = area.Center(i);
                        for (float dx = -half; dx < half; dx += 4)
                        {
                            float x = center + dx + 2;
                            Mark(x, area.Top(i, x), 4, 5, green);
                        }
                        for (int side = -1; side <= 1; side += 2)
                        {
                            float y = area.Top(i, center + side * half);
                            Mark(center + side * reach, y, 2, 16, Color.cyan);
                        }
                    }
                    if (area.IsVolcano) Mark(2234,area.Lava,1136,5,red);
                }
            }
            GUI.color = Color.white;
        }
    }
}
