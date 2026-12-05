using UnityEngine;

namespace PeakWinterEvent
{
    internal sealed class GingerbreadHat
    {
        internal const int CookieSize = 160, AtlasSize = 180;
        internal const int LeftMargin = (AtlasSize - CookieSize) / 2;
        private readonly Color32[] illustration;
        private readonly Rect source;
        private readonly bool wizard;
        internal Rect Bounds { get; }
        private Mesh mesh;

        internal GingerbreadHat(Color32[] pixels, string style)
        {
            illustration = pixels;
            source = VisibleArea(pixels);
            if (source.width == 0f)
            {
                illustration = null;
                Bounds = new Rect(.316f, .884f, .368f, .168f);
                return;
            }

            float center = .50f, bottom = .884f;
            float width = source.width * .431f, height = Mathf.Min(source.height * .303f, .222f);
            switch (style)
            {
                case "Hat_1_Beret":
                    center = .556f;
                    width = source.width * .395f; height = source.height * .268f;
                    break;
                case "Hat_23_Cowboy":
                case "Hat_16_WizardHat":
                    wizard = style == "Hat_16_WizardHat";
                    bottom = wizard ? .890f : .871f;
                    width = source.width * .512f;
                    height = wizard ? .221f : Mathf.Min(source.height * .332f, .222f);
                    break;
                case "Hat_22_SunHat":
                case "Hat_12_Scoutmaster":
                    bottom = .871f; width = source.width * .486f;
                    height = Mathf.Min(source.height * .332f, .222f);
                    break;
            }
            Bounds = new Rect(center - width * .5f, bottom, width, height);
        }

        internal Mesh Shape => mesh ? mesh : mesh = GingerbreadCutter.Bake(this);
        internal void Release() { if (mesh) Object.Destroy(mesh); mesh = null; }

        // Leave room above the crown without shrinking the cookie.
        internal static Vector2 AtlasUV(Vector2 p) =>
            new Vector2(p.x * CookieSize + LeftMargin, p.y * CookieSize) / AtlasSize;

        private static Rect VisibleArea(Color32[] pixels)
        {
            if (pixels == null) return default;
            int left = CookieSize, right = -1, bottom = CookieSize, top = -1;
            for (int y = 0; y < CookieSize; y++)
                for (int x = 0; x < CookieSize; x++)
                    if (pixels[y * CookieSize + x].a > 12)
                    {
                        left = Mathf.Min(left, x); right = Mathf.Max(right, x);
                        bottom = Mathf.Min(bottom, y); top = Mathf.Max(top, y);
                    }
            if (right < left) return default;
            return new Rect((float)left / CookieSize, (float)bottom / CookieSize,
                (right - left + 1f) / CookieSize, (top - bottom + 1f) / CookieSize);
        }

        internal Color32 Pixel(Vector2 p)
        {
            if (!Bounds.Contains(p)) return default;
            float u = (p.x - Bounds.x) / Bounds.width;
            float v = (p.y - Bounds.y) / Bounds.height;
            if (illustration == null)
            {
                float dx = (u - .5f) * 2f, dy = (v - .5f + .20f * dx) * 2f;
                if (dx * dx + dy * dy > 1f) return default;
                return dy < -.34f ? new Color32(70, 87, 80, 255) : new Color32(105, 137, 117, 255);
            }
            return wizard ? WizardPixel(u, v) : Ink(u, v);
        }

        // The wardrobe shows the wizard brim from above. Lay it flatter and lift the starred cone.
        private Color32 WizardPixel(float u, float v)
        {
            const float radius = .164f, brimTop = .41f;
            float offset = u - .5f;
            float side = Mathf.Abs(offset) / radius;
            if (side < 1f)
            {
                float foot = .14f + .046f * side * side;
                float rise = (v - foot) / (1f - foot);
                if (rise >= 0f && side <= 1f - rise)
                    return Ink(.5f + offset * .86f, Mathf.Lerp(.375f, .986f, rise));
            }
            if (v >= brimTop) return default;
            return Ink(u, v * (.795f / brimTop));
        }

        private Color32 Ink(float u, float v)
        {
            int x = Mathf.Clamp((int)((source.x + u * source.width) * CookieSize), 0, CookieSize - 1);
            int y = Mathf.Clamp((int)((source.y + v * source.height) * CookieSize), 0, CookieSize - 1);
            return illustration[y * CookieSize + x];
        }
    }
}
