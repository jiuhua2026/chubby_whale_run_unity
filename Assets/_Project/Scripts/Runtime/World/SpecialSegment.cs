using ChubbyWhale.Config;
using ChubbyWhale.Player;
using ChubbyWhale.Services;
using UnityEngine;
using static ChubbyWhale.World.SpecialLayout;

namespace ChubbyWhale.World
{
    // Owned by a pooled chunk. Positions in this class are local design pixels, positive Y up.
    public sealed class SpecialSegment
    {
        private readonly TerrainChunk _chunk;
        private readonly SpriteRenderer[] _boards = new SpriteRenderer[2];
        private readonly SpriteRenderer[] _chains = new SpriteRenderer[32];
        private readonly SpriteRenderer[] _steam = new SpriteRenderer[5];
        private readonly SpriteRenderer[] _bits = new SpriteRenderer[20];
        private readonly Sprite[] _frames = new Sprite[8];
        private readonly Mesh[] _falls = new Mesh[3];
        private readonly float[] _age = new float[2], _tilt = new float[2], _sink = new float[2];
        private readonly float[] _previous = new float[2], _previousSlope = new float[2];
        private readonly float[] _pressure = new float[2];
        private readonly float[] _steamAt = new float[5];
        private Mesh _main, _basin;
        private SpriteRenderer _bed, _bubble;
        private Sprite _chip;

        internal void Dispose()
        {
            if (_chip == null) return;
            if (Application.isPlaying) Object.Destroy(_chip);
            else Object.DestroyImmediate(_chip);
        }

        private GameStateService _state;
        private AudioService _audio;
        private float _time, _bubbleTimer, _eruption, _wait, _splash;
        private bool _entered, _mastHit;
        private float _lastBubbleScale;
        public float BubbleScale { get; private set; }
        public bool BubbleReady => Kind == SpecialKind.Bubble && _bubbleTimer <= 0;
        public bool MastActive => !_mastHit;
        public SpecialKind Kind { get; private set; }
        public float Lava { get; private set; }
        public float StartX => _chunk.transform.position.x;
        public float BaseY => _chunk.transform.position.y;
        public float EndX => _chunk.WorldRightUnits;
        public float LocalX(float x) => (x - StartX) * 64;
        public SpecialSegment(TerrainChunk owner) => _chunk = owner;
        public bool IsVolcano => Kind == SpecialKind.Volcano;
        public float Center(int i) => IsVolcano ? 2000 + 460 * i : 920 + 390 * i;
        public float Height(int i) => IsVolcano ? 435 + 165 * i : 32 * i;
        public bool Solid(int i) => IsVolcano ? Lava < Height(i) - _sink[i] : _age[i] < .35f;
        public float Top(int i, float x) => Height(i) - _sink[i] + (x - Center(i)) * Mathf.Tan(_tilt[i]);
        public float Reference(float x) => !IsVolcano ? BaseY :
            BaseY + Rise / 64f * Mathf.InverseLerp(1024, Summit, LocalX(x));

        private SpriteRenderer Put(Sprite s, float x, float y, int order, float w = 0, float h = 0)
        {
            if (s == null) throw new System.InvalidOperationException($"Missing {Kind} sprite at order {order}");
            var sr = _chunk.FeatureSprite(s, order);
            sr.transform.localPosition = new Vector3(x / 64, y / 64);
            if (w > 0) sr.transform.localScale = new Vector3(w / s.rect.width, h / s.rect.height, 1);
            return sr;
        }

        public void Configure(SpecialKind kind, BiomeConfigSO biome, GameStateService state, AudioService audio)
        {
            Kind = kind;

            _state = state;
            _audio = audio;
            _time = _bubbleTimer = _wait = 0;
            _eruption = _splash = -1;
            _entered = _mastHit = false;
            BubbleScale = _lastBubbleScale = 1f;
            Lava = 108;
            for (int i = 0; i < 2; i++)
            {
                _age[i] = -1;
                _tilt[i] = _sink[i] = _pressure[i] = _previous[i] = _previousSlope[i] = 0;
            }
            if (kind == SpecialKind.Ship)
            {
                Put(biome.SpecialSprite("ship"), Mast - 22, 254, 7);
                return;
            }
            if (kind == SpecialKind.Bubble)
                _bubble = Put(biome.SpecialSprite("bubble"), BubbleX, BubbleY, 8);
            else
            {
                for (int i = 0; i < 2; i++)
                {
                    _boards[i] = Put(biome.SpecialSprite(IsVolcano ? "chainBridge" : "ice"),
                        Center(i), Height(i) - (IsVolcano ? 15 : 25), 10);
                }
            }

            if (IsVolcano)
            {
                _chunk.FeatureGround(0, 1024, 0);
                _chunk.FeatureGround(1024, 1190, 90);
                _chunk.FeatureGround(1190, LastStep, 180);
                _chunk.FeatureGround(LastStep, Crater, 270);
                _chunk.FeatureGround(Summit, Columns(Kind) * 64, Rise);
                Put(biome.SpecialSprite("bank"), 876, 75, 6);
                Put(biome.SpecialSprite("summit"), Summit - 310 + 679, 365, 20);
                // Extend the cold exit only past the end of the baked right bank.
                int end = Columns(Kind) * 64;
                for (int j = 0; j < 4; j++)
                    Put(biome.fill, end - 128, Rise - 135 - j * 256, 0);
                Put(biome.topVariants[0], end - 32, Rise - 10, 2);
                _bed = Put(biome.SpecialSprite("bed"), 2210, -122, 5, 1200, 165);
                var lava = biome.SpecialSprite("lava");
                _main = _chunk.OpenLiquid(lava, 4);
                _basin = _chunk.OpenLiquid(lava, 14);
                for (int i = 0; i < 3; i++) _falls[i] = _chunk.OpenLiquid(biome.SpecialSprite("spill"), 12);
                for (int i = 0; i < _chains.Length; i++) _chains[i] = Put(biome.overHazardExts[3], 0, 0, 9);
                for (int i = 0; i < 8; i++) _frames[i] = biome.SpecialSprite("steam" + i);
                for (int i = 0; i < 5; i++)
                {
                    _steamAt[i] = -1;
                    _steam[i] = Put(_frames[0], 0, 0, 17);
                    _steam[i].gameObject.SetActive(false);
                }
                DrawLava();
            }
            // Particle tint is supplied per renderer, shared across ice shards, spray and hot sparks.
            if (_chip == null)
                _chip = Sprite.Create(Texture2D.whiteTexture, new Rect(0, 0, 1, 1), Vector2.one * .5f, 32,
                    0, SpriteMeshType.FullRect);
            for (int i = 0; i < _bits.Length; i++)
            {
                _bits[i] = Put(_chip, 0, 0, 19);
                _bits[i].gameObject.SetActive(false);
            }
        }

        public void Step(PlayerController player, float dt)
        {
            _time += dt;
            float x = LocalX(player.transform.position.x);
            float feet = (player.transform.position.y - BaseY) * 64;
            if (Kind == SpecialKind.Ship) return;
            if (Kind == SpecialKind.Bubble)
            {
                _bubbleTimer = Mathf.Max(0, _bubbleTimer - dt);
                _bubble.gameObject.SetActive(BubbleReady);
                _lastBubbleScale = BubbleScale;
                BubbleScale = 1 + BubbleBreath * Mathf.Sin(_time * 5);
                _bubble.transform.localScale = Vector3.one * BubbleScale;
                if (_splash >= 0)
                {
                    Burst(BubbleX, 92, _time - _splash, Color.cyan);
                    if (_time - _splash >= .52f) _splash = -1;
                }
                return;
            }

            if (IsVolcano && x >= 0) Erupt(player, x, feet, dt);
            for (int i = 0; i < 2; i++) Board(i, x, dt, player.FootHalfWidthPx);
        }

        private void TriggerBubble(PlayerController player)
        {
            _bubbleTimer = .6f;
            _splash = _time;
            if (_bubble != null) _bubble.gameObject.SetActive(false);
            player.Bounce();
            _audio?.PlaySfx("bubble_spring", -2f);
        }

        private void Burst(float x, float y, float age, Color color)
        {
            for (int j = 0; j < _bits.Length; j++)
            {
                var b = _bits[j];
                b.gameObject.SetActive(age < .52f);
                if (age >= .52f) continue;
                float vel = 160 + (j * 73 % 235);
                b.transform.localPosition = new Vector3(x + (j - 9.5f) * 26 * age, y + age * (vel - 820 * age)) / 64;
                b.color = Color.Lerp(color, Color.white, (j % 4) * .23f);
                b.transform.localScale = Vector3.one * (1 + j % 3);
            }
        }

        private void Board(int i, float x, float dt, float halfFoot)
        {
            _previous[i] = _sink[i];
            _previousSlope[i] = Mathf.Tan(_tilt[i]);
            if (_age[i] >= 0) _age[i] += dt;
            float a = Mathf.Max(0, _age[i]), dx = x - Center(i);
            if (IsVolcano)
            {
                float at = Mathf.Sin(4 * _time + i) * 2.5f;
                if (a > 0 && a < .38f && Mathf.Abs(dx) <= LandingReach(true, halfFoot))
                    _pressure[i] = Mathf.Lerp(_pressure[i], -dx * .09f, dt * 15);
                else _pressure[i] = Mathf.MoveTowards(_pressure[i], 0, dt * 20);
                _tilt[i] = Mathf.Clamp(at + _pressure[i], -6.5f, 6.5f) * Mathf.Deg2Rad;
                _sink[i] = Mathf.Sin(a * 19) * Mathf.Exp(-6 * a) * 11;
                float hot = Mathf.InverseLerp(Height(i) - 54, Height(i), Lava);
                _boards[i].color = Color.Lerp(Color.white, new Color(1,.22f,.05f), hot);
                for (int k = 0; k < 2; k++)
                {
                    float cx = Center(i) + (k == 0 ? -74 : 74);
                    float bottom = Top(i, cx);
                    for (int link = 0; link < 8; link++)
                    {
                        var chain = _chains[(i * 2 + k) * 8 + link];
                        chain.transform.localPosition = new Vector3(cx, bottom + 72 + link * 144) / 64;
                    }
                }
            }
            else if (_age[i] >= 0)
            {
                float fall = Mathf.Max(0, a - .35f);
                _tilt[i] = Mathf.Min(1, fall * 3) * (i == 0 ? -.9f : .8f);
                _sink[i] = 2 * Mathf.Sin(a * 95) + 1000 * fall * fall;
                if (a < .52f + dt) Burst(Center(i), Height(i), a, new Color(.35f,.82f,1));
                _boards[i].gameObject.SetActive(fall < 1);
            }
            var tr = _boards[i].transform;
            tr.localPosition = new Vector3(Center(i), Height(i) - _sink[i] - (IsVolcano ? 15 : 25)) / 64;
            tr.localRotation = Quaternion.Euler(0, 0, _tilt[i] * Mathf.Rad2Deg);
        }

        // A true result grounds the player. A bubble changes velocity without grounding.
        public bool ResolveMotion(PlayerController player, Vector2 previous, ref Vector2 next, bool grounded)
        {
            float x = LocalX(next.x);
            float old = previous.y - BaseY, y = next.y - BaseY;
            var start = new Vector2(LocalX(previous.x), old * 64);
            var end = new Vector2(x, y * 64);
            if (Kind == SpecialKind.Ship)
            {
                if (SweepDeck(start, end, player.FootHalfWidthPx, grounded, out float deck))
                {
                    next.y = BaseY + deck / 64;
                    return true;
                }
                if (!_mastHit && SweepMast(start, end, player.FootHalfWidthPx, player.BodyHeightPx))
                {
                    _mastHit = true;
                    player.TakeHit("overhead");
                }
                return false;
            }
            if (Kind == SpecialKind.Bubble)
            {
                if (BubbleReady && player.Alive && !grounded &&
                    SweepBubble(start, end, player.FootHalfWidthPx, player.BodyHeightPx, _lastBubbleScale, BubbleScale))
                    TriggerBubble(player);
                return false;
            }
            if (y > old) return false;
            for (int i = 0; i < 2; i++)
            {
                if (!Solid(i)) continue;
                float center = Center(i);
                var from = new Vector2(start.x - center, start.y);
                var to = new Vector2(end.x - center, end.y);
                if (!SweepBoard(IsVolcano, player.FootHalfWidthPx, from, to,
                    Height(i) - _previous[i], Height(i) - _sink[i], _previousSlope[i],
                    Mathf.Tan(_tilt[i]), grounded, out float top)) continue;
                next.y = BaseY + top / 64;
                if (_age[i] < 0)
                {
                    _age[i] = 0;
                    if (!IsVolcano) _audio?.PlaySfx("ice_break", -2f);
                }
                return true;
            }
            return false;
        }

        private void Erupt(PlayerController player, float x, float feet, float dt)
        {
            if (!_entered)
            {
                _entered = true;
                _state?.NotifyThermalVisit(true);
            }
            if (x >= LastStep && _eruption < 0)
            {
                if (_wait == 0)
                {
                    player.VolcanoShake();
                }
                _wait += dt;
                if (x >= Crater - 40 || _wait >= LipWait)
                {
                    _eruption = 0;
                    _audio?.PlaySfx("vent", -2f);
                }
            }
            if (_eruption < 0)
            {
                Lava = Mathf.SmoothStep(108, 246, Mathf.InverseLerp(820, Crater - 40, x));
            }
            else
            {
                _eruption += dt;
                Lava = LavaHeight(_eruption);
            }
            DrawLava();
            // The overflowing lip reaches each step before the lower pool catches up.
            float danger = x >= Crater ? Lava : LeftLevel;
            if (x < Crater && _eruption >= .2f)
            {
                int step = x >= LastStep ? 0 : x >= 1190 ? 1 : 2;
                float edge = step == 0 ? Crater : step == 1 ? LastStep : 1190;
                if (x >= 1024 && x >= edge - FlowWidth(step))
                    danger = Mathf.Max(danger, 276 - step * 90);
            }
            if (x < Summit && feet <= danger) player.Kill("caught_by_lava");
        }

        private float LeftLevel => Mathf.SmoothStep(-32, 276, Mathf.InverseLerp(.42f, .8f, _eruption));

        private void Pool(Mesh mesh, float start, float end, float level)
        {
            const float width = 3100;
            float u = .016f + .004f * Mathf.Sin(_time * 4);
            _chunk.ClipLiquid(mesh, start, end, level + 63, level - 959,
                u + start / width, u + end / width, 0, 1);
        }

        private float FlowWidth(int step)
        {
            float length = step == 0 ? 510 : 278;
            return length * Mathf.InverseLerp(.2f + step * .1f, .37f + step * .1f, _eruption);
        }

        private void DrawLava()
        {
            bool joined = _eruption >= .8f;
            Pool(_main, 1540, Summit + 10, Lava);
            float edge = LeftLevel < 90 ? 1024 : LeftLevel < 180 ? 1190 : LeftLevel < 270 ? LastStep : Crater;
            if (joined) Pool(_basin, 0, Summit, Lava);
            else if (_eruption > .42f) Pool(_basin, 0, edge, LeftLevel);
            _bed.color = new Color(1, 1, 1, 1 - Mathf.InverseLerp(200, 440, Lava));
            for (int i = 0; i < 3; i++)
            {
                float top = 270 - 90 * i;
                float end = i == 0 ? Crater : i == 1 ? LastStep : 1190;
                float span = i == 0 ? 510 : 278;
                float progress = FlowWidth(i) / span;
                float bottom = Mathf.Max(top - 105, LeftLevel);
                float offset = Mathf.Sin(_time * 23 + i) * 2;
                float upper = top + 27 + offset;
                _chunk.ClipLiquid(_falls[i], end - span * progress, end, upper,
                    joined || LeftLevel > top ? upper : bottom, 1-progress, 1, (bottom-upper+127)/127, 1);
                if (progress >= .82f && _steamAt[i] < 0) _steamAt[i] = _time;
                Steam(i, end - span + 48, top - 90, 80);
            }
            for (int i = 0; i < 2; i++)
            {
                if (Lava >= Height(i) - 30 && _steamAt[3+i] < 0)
                {
                    _steamAt[3+i] = _time;
                }
                Steam(i+3, Center(i), Lava, 180);
                if (_steamAt[3+i] >= 0 && (_time - _steamAt[3+i]) < .60f)
                    Burst(Center(i), Lava, _time - _steamAt[3+i], new Color(1,.5f,.06f));
            }
        }

        private void Steam(int i, float x, float y, float size)
        {
            if (_steamAt[i] < 0) return;
            float age = _time - _steamAt[i];
            var sr = _steam[i];
            int frame = (int)(age * 14);
            sr.gameObject.SetActive(frame < 8);
            if (frame >= 8) return;
            sr.sprite = _frames[frame];
            sr.transform.localPosition = new Vector3(x, y + size * (.36f + age * .3f)) / 64;
            sr.transform.localScale = Vector3.one * (size / 36);
        }
    }
}
