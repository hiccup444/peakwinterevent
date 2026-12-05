using UnityEngine;
using UnityEngine.UI;

namespace PeakWinterEvent
{
    internal sealed class WinterTitleSnow : RawImage
    {
        private struct Flake
        {
            internal float x, y, z, born, spin, phase;
            internal Color32 color;
        }

        private readonly Flake[] flakes = new Flake[OmittedGameData.WinterTitle.VisibleFlakeCount];
        private readonly System.Random random = new System.Random(150);

        protected override void Awake()
        {
            base.Awake();
            for (int i = 0; i < flakes.Length; i++) Seed(i, Time.unscaledTime - OmittedGameData.WinterTitle.FlakeLifetime * Next());
        }

        private float Next() => (float)random.NextDouble();

        private void Seed(int index, float born)
        {
            flakes[index] = new Flake {
                x = (Next() - .5f) * OmittedGameData.WinterTitle.EmitterWidth,
                y = OmittedGameData.WinterTitle.EmitterElevation + (Next() - .5f) * OmittedGameData.WinterTitle.EmitterHeight,
                z = Next() * OmittedGameData.WinterTitle.VisibleEmitterDepth,
                born = born, phase = Next() * Mathf.PI * 2f,
                spin = Mathf.Lerp(OmittedGameData.WinterTitle.MinSpin, OmittedGameData.WinterTitle.MaxSpin, Next()),
                color = Color.Lerp(OmittedGameData.WinterTitle.FlakeColorLow, OmittedGameData.WinterTitle.FlakeColorHigh, Next())
            };
        }

        private void Update() => SetVerticesDirty();

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            var rect = rectTransform.rect;
            var center = rect.center;
            float focal = rect.height * OmittedGameData.WinterTitle.FocalScale;
            float now = Time.unscaledTime;
            for (int i = 0; i < flakes.Length; i++)
            {
                float age = now - flakes[i].born;
                if (age >= OmittedGameData.WinterTitle.FlakeLifetime)
                {
                    age = Mathf.Repeat(age, OmittedGameData.WinterTitle.FlakeLifetime);
                    Seed(i, now - age);
                }
                var flake = flakes[i];
                float depth = flake.z - age * OmittedGameData.WinterTitle.DepthVelocity;
                if (depth < .25f) continue;
                float scale = focal / depth;
                float halfSize = Mathf.Min(rect.height * .15f, scale * OmittedGameData.WinterTitle.FlakeRadius
                    * Mathf.Sin(age * Mathf.PI / OmittedGameData.WinterTitle.FlakeLifetime));
                if (halfSize < .45f) continue;
                float y = center.y + (flake.y - age * OmittedGameData.WinterTitle.VerticalVelocity) * scale;
                if (y + halfSize < rect.yMin || y - halfSize > rect.yMax) continue;
                float x = center.x + (flake.x + Mathf.Sin(age + flake.phase) * .4f) * scale;
                if (x + halfSize < rect.xMin || x - halfSize > rect.xMax) continue;
                var point = new Vector2(x, y);
                float angle = flake.phase + flake.spin * age;
                var right = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * halfSize;
                var up = new Vector2(-right.y, right.x);
                int first = mesh.currentVertCount;
                mesh.AddVert(point - right - up, flake.color, Vector2.zero);
                mesh.AddVert(point - right + up, flake.color, Vector2.up);
                mesh.AddVert(point + right + up, flake.color, Vector2.one);
                mesh.AddVert(point + right - up, flake.color, Vector2.right);
                mesh.AddTriangle(first, first + 1, first + 2);
                mesh.AddTriangle(first + 2, first + 3, first);
            }
        }
    }
}
