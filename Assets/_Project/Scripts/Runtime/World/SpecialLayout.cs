using UnityEngine;
using ChubbyWhale.Config;

namespace ChubbyWhale.World
{
    public enum SpecialKind { None, Ship, Bubble, Ice, Volcano }

    // All dimensions below are design pixels relative to the flat entry of the reserved chunk.
    public static class SpecialLayout
    {
        public const int Rise = 765;
        public const int LastStep = 1353;
        public const float LipWait = 1.25f;
        public const int Crater = 1666;
        public const int Summit = 2802;
        public const int Ledge = 960;
        public const int BubbleX = 768;
        public const int IceStart = 640;
        public const int IceEnd = 1600;
        public const int Mast = 1100;

        public static SpecialKind Kind(string biome) => biome switch
        {
            BiomeIds.Classic => SpecialKind.Ship,
            BiomeIds.Bioluminescent => SpecialKind.Bubble,
            BiomeIds.Glacial => SpecialKind.Ice,
            BiomeIds.Thermal => SpecialKind.Volcano,
            _ => SpecialKind.None
        };

        public static int Columns(SpecialKind kind) => kind switch
        {
            SpecialKind.Ship => 35, SpecialKind.Bubble => 37,
            SpecialKind.Ice => 36, SpecialKind.Volcano => 61, _ => 0
        };

        public static int Count(string biome, double roll, int misses)
        {
            switch (biome)
            {
                case BiomeIds.Classic: return roll < .75 ? 1 : 0;
                case BiomeIds.Thermal: return misses >= 2 || roll < .5 ? 1 : 0;
                case BiomeIds.Glacial:
                case BiomeIds.Bioluminescent: return roll < .5 ? 2 : 1;
                default: return 0;
            }
        }

        public static float SlideMultiplier(string biome, float normal)
            => biome == BiomeIds.Glacial ? 1.15f : normal;

        // Local design pixels. Follow the top planks of ship.png, excluding rails and rigging.
        public const int DeckLeft = 714, DeckRight = 1518, DeckY = 185;
        public const int MastHalfWidth = 19, MastBottom = 91;
        public const int BubbleY = 49, BubbleRadiusX = 52, BubbleRadiusY = 45;
        public const int BubblePadding = 3;
        public const float BubbleBreath = .035f;
        public const float BounceMultiplier = 1.18f;

        public static float DeckTop(float x)
        {
            if (x < 808) return Mathf.Lerp(224, 199, Mathf.InverseLerp(DeckLeft, 808, x));
            if (x < 920) return Mathf.Lerp(199, DeckY, Mathf.InverseLerp(808, 920, x));
            if (x < 1304) return DeckY;
            if (x < 1360) return Mathf.Lerp(DeckY, 224, Mathf.InverseLerp(1304, 1360, x));
            return Mathf.Lerp(224, 237, Mathf.InverseLerp(1360, DeckRight, x));
        }

        // Clip motion to the portion of a physics tick inside one axis of a contact region.
        private static bool Clip(float start, float end, float lo, float hi, ref float enter, ref float exit)
        {
            float delta = end - start;
            if (delta == 0) return start >= lo && start <= hi;
            float a = (lo - start) / delta, b = (hi - start) / delta;
            enter = Mathf.Max(enter, Mathf.Min(a, b));
            exit = Mathf.Min(exit, Mathf.Max(a, b));
            return enter <= exit;
        }

        public static bool SweepDeck(Vector2 from, Vector2 to, float halfFoot, bool grounded, out float landingY)
        {
            landingY = 0;
            if (to.y > from.y || halfFoot * 2 < MinFootOverlap) return false;
            float enter = 0, exit = 1;
            float margin = halfFoot - MinFootOverlap;
            if (!Clip(from.x, to.x, DeckLeft - margin, DeckRight + margin, ref enter, ref exit)) return false;
            // A continuous trough with a flat centre. Support the higher end of the foot.
            float Surface(float t)
            {
                float x = Mathf.Lerp(from.x, to.x, t);
                return Mathf.Max(DeckTop(x - halfFoot), DeckTop(x + halfFoot));
            }
            bool riding = grounded && enter == 0 && Mathf.Abs(from.y - Surface(0)) < 5.12f;
            if (riding && exit < 1) return false;
            if (!riding && (Mathf.Lerp(from.y, to.y, enter) < Surface(enter) - .01f ||
                            Mathf.Lerp(from.y, to.y, exit) > Surface(exit) + .01f)) return false;
            landingY = Surface(exit);
            return true;
        }

        public static bool SweepMast(Vector2 from, Vector2 to, float halfFoot, float height)
        {
            float enter = 0, exit = 1;
            float reach = MastHalfWidth + halfFoot;
            return Clip(from.x, to.x, Mast - reach, Mast + reach, ref enter, ref exit) &&
                   Clip(from.y, to.y, MastBottom - height + .01f, DeckY - 1, ref enter, ref exit);
        }

        public static bool SweepBubble(Vector2 from, Vector2 to, float halfFoot, float height,
            float oldScale, float scale)
        {
            // In normalized ellipse space, distance from the centre to the moving box
            // minus the linearly changing radius is convex. Only search near the bubble.
            const float rx = BubbleRadiusX + BubblePadding, ry = BubbleRadiusY + BubblePadding;
            float enter = 0, exit = 1, largest = Mathf.Max(oldScale, scale);
            float reach = rx * largest + halfFoot;
            if (!Clip(from.x, to.x, BubbleX - reach, BubbleX + reach, ref enter, ref exit) ||
                !Clip(from.y, to.y, BubbleY - ry * largest - height, BubbleY + ry * largest, ref enter, ref exit))
                return false;

            float Gap(float t)
            {
                float dx = Mathf.Max(0, Mathf.Abs(Mathf.Lerp(from.x, to.x, t) - BubbleX) - halfFoot) / rx;
                float dy = Mathf.Max(0, Mathf.Abs(Mathf.Lerp(from.y, to.y, t) + height * .5f - BubbleY) - height * .5f) / ry;
                return Mathf.Sqrt(dx * dx + dy * dy) - Mathf.Lerp(oldScale, scale, t);
            }
            if (Gap(enter) <= 0 || Gap(exit) <= 0) return true;
            for (int i = 0; i < 16; i++)
            {
                float third = (exit - enter) / 3;
                float a = Gap(enter + third), b = Gap(exit - third);
                if (a <= 0 || b <= 0) return true;
                if (a < b) exit -= third;
                else enter += third;
            }
            return Gap((enter + exit) * .5f) <= .00001f;
        }

        // Actual sprite widths are 160 px (ice) and 196 px (bridge).
        public const float MinFootOverlap = 4f;
        public static float BoardHalfWidth(bool bridge) => bridge ? 98f : 80f;
        public static float LandingReach(bool bridge, float halfFoot)
            => BoardHalfWidth(bridge) + halfFoot - MinFootOverlap;

        // Feet are relative to the board centre X and chunk base Y, in design pixels.
        // Clip the step to the interval with sufficient horizontal overlap, then test
        // the descending feet against the moving support within that interval only.
        public static bool SweepBoard(bool bridge, float halfFoot, Vector2 from, Vector2 to,
            float oldHeight, float height, float oldSlope, float slope, bool grounded, out float landingY)
        {
            landingY = 0;
            if (to.y > from.y || halfFoot * 2 < MinFootOverlap) return false;
            float half = BoardHalfWidth(bridge);
            float reach = LandingReach(bridge, halfFoot);
            if (Mathf.Min(from.x, to.x) > reach || Mathf.Max(from.x, to.x) < -reach) return false;

            // The upper end of the foot/board overlap supports a flat foot on a tilt.
            // Never extrapolate the slope beyond the actual end of the deck.
            float Surface(float t)
            {
                float x = Mathf.Lerp(from.x, to.x, t);
                float m = Mathf.Lerp(oldSlope, slope, t);
                float contactX = Mathf.Clamp(x + (m >= 0 ? halfFoot : -halfFoot), -half, half);
                return Mathf.Lerp(oldHeight, height, t) + contactX * m;
            }

            if (grounded && Mathf.Abs(from.x) <= reach && Mathf.Abs(from.y - Surface(0)) < 5.12f)
            {
                if (Mathf.Abs(to.x) > reach) return false;
                landingY = Surface(1);
                return true;
            }

            float dx = to.x - from.x;
            float enter = 0, exit = 1;
            if (dx != 0)
            {
                float a = (-reach - from.x) / dx, b = (reach - from.x) / dx;
                enter = Mathf.Clamp01(Mathf.Min(a, b));
                exit = Mathf.Clamp01(Mathf.Max(a, b));
            }
            // A crossing before entry is a side hit. A crossing after exit is a miss.
            const float epsilon = .01f;
            if (Mathf.Lerp(from.y, to.y, enter) < Surface(enter) - epsilon ||
                Mathf.Lerp(from.y, to.y, exit) > Surface(exit) + epsilon) return false;
            landingY = Surface(exit);
            return true;
        }

        public static float LavaHeight(float seconds)
        {
            if (seconds < 0f) return 246f;
            if (seconds < .2f) return Mathf.SmoothStep(246f, 276f, seconds / .2f);
            return Mathf.SmoothStep(276f, 759f, Mathf.Clamp01((seconds - .72f) / 2.35f));
        }
    }
}
