using System;
using UnityEngine;

namespace PeakWinterEvent
{
    // Outfit icons are in a T-pose. Fit the sleeves and legs separately.
    internal sealed class GingerbreadClothing
    {
        private readonly Color32[] source;
        private readonly int sampleSize, size;
        private readonly Color32[] garment;
        private readonly int[] left, right, top, bottom;
        private int xMin, xMax, yMin, yMax;
        private float armRow;
        private readonly bool skirt, shorts, sleeveless;

        private readonly struct Seam
        {
            internal readonly float X, Y, Across;
            internal Seam(float x, float y, float across) { X = x; Y = y; Across = across; }
        }

        internal static void BakeInto(Color32[] garment, Color32[] source, Color32[] fabric, int sampleSize, int size, string outfit) =>
            new GingerbreadClothing(garment, source, fabric, sampleSize, size, outfit);

        private GingerbreadClothing(Color32[] target, Color32[] pixels, Color32[] fabric, int sampleSize, int size, string outfit)
        {
            this.sampleSize = sampleSize;
            this.size = size;
            garment = target;
            Array.Clear(garment, 0, garment.Length);
            source = pixels;
            left = new int[sampleSize]; right = new int[sampleSize];
            top = new int[sampleSize]; bottom = new int[sampleSize];
            bool bundled = outfit.StartsWith("Fit_Bundled_", StringComparison.Ordinal);
            skirt = outfit.EndsWith("_Skirt", StringComparison.Ordinal) || outfit == "Fit_Gothic" ||
                outfit == "Fit_Fairy" || outfit == "Fit_SleepyGuy" || outfit == "Fit_Toga" ||
                outfit == "Fit_PlagueDoctor" || outfit == "Fit_Starboy";
            shorts = outfit.EndsWith("_Shorts", StringComparison.Ordinal) || outfit == "Fit_Knight" || bundled;
            sleeveless = outfit == "Fit_Climber";
            if (source != null) source = Measure(bundled) ? SoftenOutline(fabric) : null;
            if (source == null) armRow = .42f;

            float cuff = sleeveless ? .155f : (shorts || skirt) && !bundled ? .282f : .330f;
            var shoulder = new[] { new Seam(0,.617f,0), new Seam(.083f,.632f,.26f),
                new Seam(.146f,.608f,.56f), new Seam(cuff,.631f,1) };
            var underarm = new[] { new Seam(0,.494f,0), new Seam(.075f,.488f,.26f),
                new Seam(.142f,.475f,.56f), new Seam(cuff + .023f,.525f,1) };
            if (sleeveless)
            {
                shoulder[3] = new Seam(.154f,.600f,1);
                underarm[3] = new Seam(.147f,.476f,1);
            }
            Band(shoulder, underarm, 0, 1, true);

            var chest = new[] { new Seam(0,.494f,0), new Seam(.075f,.488f,.26f/.56f), new Seam(.142f,.475f,1) };
            var waist = new[] { new Seam(0,.378f,0), new Seam(.077f,.379f,.50f), new Seam(.140f,.387f,1) };
            Band(chest, waist, armRow, .65f, false);
            if (skirt)
            {
                var hem = new[] { new Seam(0,.250f,0), new Seam(.096f,.254f,.50f), new Seam(.177f,.274f,1) };
                Band(waist, hem, .65f, 1, false);
            }
            else
            {
                float crotch = shorts ? .322f : .302f;
                var hips = new[] { new Seam(0,crotch,0), new Seam(.082f,.307f,.50f), new Seam(.157f,.316f,1) };
                Band(waist, hips, .65f, .76f, false);
                var hem = shorts
                    ? new[] { new Seam(.051f,.238f,0), new Seam(.110f,.250f,.50f), new Seam(.176f,.280f,1) }
                    : new[] { new Seam(.074f,.157f,0), new Seam(.143f,.170f,.50f), new Seam(.208f,.193f,1) };
                Band(hips, hem, .76f, 1, false);
            }
        }

        private Color32 Pixel(int x, int y) => source[(sampleSize - 1 - y) * sampleSize + x];

        private int Alpha(int x, int y) =>
            x < 0 || y < 0 || x >= sampleSize || y >= sampleSize ? 0 : Pixel(x,y).a;

        private Color32[] SoftenOutline(Color32[] softened)
        {
            // A stretched sleeve makes the thumbnail's dark outline too thick.
            Array.Copy(source, softened, source.Length);
            int radius = Math.Max(2, Mathf.RoundToInt(sampleSize * .032f));
            for (int y = yMin; y <= yMax; y++)
                for (int x = xMin; x <= xMax; x++)
                {
                    Color32 ink = Pixel(x,y);
                    if (ink.a < 64 || ink.r > 75 || ink.g > 75 || ink.b > 75) continue;
                    var inward = new Vector2(Alpha(x+radius,y) - Alpha(x-radius,y),
                        Alpha(x,y+radius) - Alpha(x,y-radius));
                    if (inward.sqrMagnitude < 80*80) continue;
                    inward = inward.normalized * radius;
                    int ix = Mathf.Clamp(Mathf.RoundToInt(x+inward.x), xMin, xMax);
                    int iy = Mathf.Clamp(Mathf.RoundToInt(y+inward.y), yMin, yMax);
                    var cloth = Pixel(ix,iy);
                    if (cloth.a < 230) continue;
                    Color32 blended = Color.Lerp(ink, cloth, .70f);
                    blended.a = ink.a;
                    softened[(sampleSize - 1 - y) * sampleSize + x] = blended;
                }
            return softened;
        }

        private bool Measure(bool bundled)
        {
            xMin = yMin = sampleSize;
            xMax = yMax = -1;
            for (int y = 0; y < sampleSize; y++)
            {
                left[y] = sampleSize; right[y] = -1;
                for (int x = 0; x < sampleSize; x++)
                {
                    if (Pixel(x,y).a < 128) continue;
                    left[y] = Math.Min(left[y], x); right[y] = x;
                    yMin = Math.Min(yMin, y); yMax = y;
                }
            }
            if (yMax - yMin < 4) return false;
            // Parka thumbnails include the whole hood above the shoulders.
            if (bundled) yMin = Mathf.RoundToInt(Mathf.Lerp(yMin, yMax, .48f));
            for (int y = yMin; y <= yMax; y++)
            {
                xMin = Math.Min(xMin, left[y]); xMax = Math.Max(xMax, right[y]);
            }
            if (xMax - xMin < 4) return false;
            for (int x = xMin; x <= xMax; x++)
            {
                top[x] = yMax; bottom[x] = yMin;
                for (int y = yMin; y <= yMax; y++)
                    if (Pixel(x,y).a >= 128) { top[x] = Math.Min(top[x], y); bottom[x] = y; }
            }
            // Look for the sleeve ends. Sleeveless tops use the chest row.
            armRow = .42f;
            int bestDrop = (xMax - xMin) / 6;
            int span = Math.Max(1, sampleSize / 80);
            for (int y = Row(.24f); y <= Row(.56f); y++)
            {
                int before = Math.Max(yMin, y - span), after = Math.Min(yMax, y + span);
                int drop = (right[before] - left[before]) - (right[after] - left[after]);
                if (!sleeveless && drop > bestDrop)
                {
                    bestDrop = drop;
                    armRow = Mathf.InverseLerp(yMin, yMax, after);
                }
            }
            return true;
        }

        private int Row(float v) => Mathf.RoundToInt(Mathf.Lerp(yMin, yMax, v));

        private void Band(Seam[] upper, Seam[] lower, float from, float to, bool chest)
        {
            for (int side = -1; side <= 1; side += 2)
                for (int i = 1; i < upper.Length; i++)
                {
                    Triangle(upper[i-1], from, lower[i-1], to, upper[i], from, side, chest);
                    Triangle(upper[i], from, lower[i-1], to, lower[i], to, side, chest);
                }
        }

        private static float Cross(Vector2 a, Vector2 b) => a.x * b.y - a.y * b.x;
        private void Triangle(Seam a, float av, Seam b, float bv, Seam c, float cv, int side, bool chest)
        {
            Vector2 first = new Vector2(.5f + side*a.X, a.Y) * size;
            Vector2 second = new Vector2(.5f + side*b.X, b.Y) * size;
            Vector2 third = new Vector2(.5f + side*c.X, c.Y) * size;
            Vector2 ab = second - first, ac = third - first;
            float det = Cross(ab, ac);
            if (Mathf.Abs(det) < .0001f) return;
            var lo = Vector2.Min(first, Vector2.Min(second,third));
            var hi = Vector2.Max(first, Vector2.Max(second,third));
            for (int y = Mathf.FloorToInt(lo.y); y < Mathf.CeilToInt(hi.y); y++)
                for (int x = Mathf.FloorToInt(lo.x); x < Mathf.CeilToInt(hi.x); x++)
                {
                    var p = new Vector2(x + .5f, y + .5f) - first;
                    float wb = Cross(p, ac) / det, wc = Cross(ab, p) / det, wa = 1f - wb - wc;
                    if (wa < -.0001f || wb < -.0001f || wc < -.0001f) continue;
                    float across = (wa*a.Across + wb*b.Across + wc*c.Across) * side;
                    float v = wa*av + wb*bv + wc*cv;
                    garment[y*size + x] = Sample(across, v, chest, side);
                }
        }

        private Color32 Sample(float across, float v, bool chest, int side)
        {
            if (source == null)
            {
                float height = chest ? v * armRow : v;
                if (height < .10f && Mathf.Abs(across) < .34f) return new Color32(246,224,172,255);
                return height < .61f ? new Color32(151,165,122,255) : new Color32(103,130,122,255);
            }
            float center = .5f * (xMin + xMax);
            float sx, sy;
            if (chest)
            {
                sx = Mathf.Lerp(xMin + 1, xMax - 1, .5f + across*.5f);
                int column = Mathf.FloorToInt(sx);
                float topEdge = Mathf.Lerp(top[column], top[column+1], sx-column);
                float bottomEdge = Mathf.Lerp(bottom[column], bottom[column+1], sx-column);
                float cuff = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.57f, .78f, Mathf.Abs(across)));
                float underarm = Mathf.Lerp(yMin, yMax - 1, armRow);
                float end = Mathf.Lerp(underarm, Math.Min(bottomEdge - 1.5f, Row(armRow + .09f)), cuff);
                sy = Mathf.Lerp(Math.Min(topEdge + 1, end), end, v);
            }
            else
            {
                sy = Mathf.Lerp(yMin, yMax - 1, v);
                int row = Mathf.Clamp(Mathf.RoundToInt(sy), yMin, yMax);
                // Sample each side separately for off-center buttons and scarves.
                float border = across < 0 ? left[row] + 1 : right[row] - 1;
                float join = center + Mathf.Sign(across) * (xMax - xMin - 2) * .28f;
                border = Mathf.Lerp(join, border, Mathf.InverseLerp(armRow, armRow + .085f, v));
                float inseam = skirt ? 0f : .08f * Mathf.InverseLerp(.76f, 1f, v);
                float inside = center + side * Mathf.Abs(border - center) * inseam;
                sx = Mathf.Lerp(inside, border, Mathf.Abs(across));
            }
            int ix = Mathf.Clamp(Mathf.FloorToInt(sx), xMin, xMax), iy = Mathf.Clamp(Mathf.FloorToInt(sy), yMin, yMax);
            int nx = Math.Min(ix+1,xMax), ny = Math.Min(iy+1,yMax);
            return Color.Lerp(Color.Lerp(Pixel(ix,iy), Pixel(nx,iy), sx-ix),
                Color.Lerp(Pixel(ix,ny), Pixel(nx,ny), sx-ix), sy-iy);
        }
    }
}
