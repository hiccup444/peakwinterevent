using System.Collections.Generic;
using UnityEngine;

namespace PeakWinterEvent
{
    internal sealed class WrappingPaperMesh
    {
        private const int Sides = 24;
        private readonly List<Vector3> vertices = new List<Vector3>();
        private readonly List<Vector2> uvs = new List<Vector2>();
        private readonly List<int> triangles = new List<int>();
        private static readonly Vector2 Cream = new Vector2(.907f, .411f);
        private static readonly Vector2 Shadow = new Vector2(.934f, .18f);
        private static readonly Vector2 Gold = new Vector2(.755f, .86f);
        private static readonly Vector2 Edge = new Vector2(.023f, .32f);

        private void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector2 uvA, Vector2 uvB, Vector2 uvC, Vector2 uvD)
        {
            int start = vertices.Count;
            vertices.Add(a); vertices.Add(b); vertices.Add(c); vertices.Add(d);
            uvs.Add(uvA); uvs.Add(uvB); uvs.Add(uvC); uvs.Add(uvD);
            triangles.Add(start); triangles.Add(start + 1); triangles.Add(start + 2);
            triangles.Add(start); triangles.Add(start + 2); triangles.Add(start + 3);
        }

        private void Solid(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector2 color)
            => Quad(a,b,c,d,color,color,color,color);

        private static Vector2 Paper(float u, float v) => new Vector2(.009f + .48f * u, .009f + .47f * v);

        internal static Mesh MakeRoll(float scale)
        {
            var mesh = new WrappingPaperMesh();
            Vector3 Tube(float turn, float r, float z) =>
                new Vector3(Mathf.Cos(2 * Mathf.PI * turn) * r, Mathf.Sin(2 * Mathf.PI * turn) * r, z) * scale;
            const float outer = .111f, bore = .044f, half = .30f;
            for (int i = 0; i < Sides; i++)
            {
                float u = (float)i / Sides, v = (float)(i + 1) / Sides;
                mesh.Quad(Tube(u,outer,-half), Tube(v,outer,-half), Tube(v,outer,half), Tube(u,outer,half),
                    Paper(u,0), Paper(v,0), Paper(v,1), Paper(u,1));
                mesh.Solid(Tube(u,bore,half),Tube(v,bore,half),Tube(v,bore,-half),Tube(u,bore,-half),Shadow);
                foreach (int end in new[] { -1, 1 })
                {
                    float a = end == 1 ? u : v, b = end == 1 ? v : u, z = end * half;
                    void Ring(float r1, float r2, Vector2 uv) =>
                        mesh.Solid(Tube(a,r1,z),Tube(b,r1,z),Tube(b,r2,z),Tube(a,r2,z),uv);
                    Ring(outer,.103f,Edge); Ring(.103f,.084f,Cream); Ring(.084f,.081f,Gold);
                    Ring(.081f,.060f,Cream); Ring(.060f,bore,Gold);
                }
            }
            var edges = new[] { new Vector2(-.090f,.065f), new Vector2(-.132f,-.001f),
                new Vector2(-.166f,-.034f), new Vector2(-.208f,-.049f) };
            for (int i = 0; i < edges.Length - 1; i++)
            {
                Vector3 EdgeAt(int j, float z) => new Vector3(edges[j].x,edges[j].y,z) * scale;
                var a = EdgeAt(i,-half); var b = EdgeAt(i+1,-half); var c = EdgeAt(i+1,half); var d = EdgeAt(i,half);
                var underside = new Vector3(.0018f,-.0024f,0f) * scale;
                var s = .72f + i * .075f; var t = s + .075f;
                mesh.Quad(a,b,c,d,Paper(s,0),Paper(t,0),Paper(t,1),Paper(s,1));
                mesh.Quad(d+underside,c+underside,b+underside,a+underside,Paper(s,1),Paper(t,1),Paper(t,0),Paper(s,0));
                mesh.Solid(a,a+underside,b+underside,b,Edge);
                mesh.Solid(c,c+underside,d+underside,d,Edge);
                if (i == edges.Length - 2) mesh.Solid(b,b+underside,c+underside,c,Edge);
            }
            return mesh.Finish("Holiday paper roll");
        }

        private void Band(float y0, float y1, float x0, float z0, float x1, float z1, float slope, float texBottom, float texTop,
            Vector2? solid = null)
        {
            Vector3 Ring(float turn, float y, float x, float z)
            {
                float angle = turn * 2 * Mathf.PI;
                return new Vector3(Mathf.Sin(angle) * x, y + slope * Mathf.Sin(angle), Mathf.Cos(angle) * z);
            }
            for (int i = 0; i < Sides; i++)
            {
                float u = (float)i / Sides, v = (float)(i + 1) / Sides;
                Quad(Ring(u,y0,x0,z0), Ring(v,y0,x0,z0), Ring(v,y1,x1,z1), Ring(u,y1,x1,z1),
                    solid ?? Paper(u,texBottom), solid ?? Paper(v,texBottom), solid ?? Paper(v,texTop), solid ?? Paper(u,texTop));
            }
        }

        internal static Mesh MakeTorso()
        {
            var mesh = new WrappingPaperMesh();
            mesh.Band(-1.08f,-.42f,.76f,.74f,.95f,.80f,.12f,.01f,.32f);
            mesh.Band(-.53f,.08f,.99f,.86f,.97f,.82f,.15f,.32f,.66f);
            mesh.Band(-.55f,-.50f,.94f,.81f,.993f,.865f,.15f,0,0,Edge);
            mesh.Band(-.02f,.54f,1.03f,.88f,.95f,.77f,.16f,.66f,.98f);
            mesh.Band(-.04f,.015f,.972f,.81f,1.035f,.885f,.16f,0,0,Edge);
            mesh.Band(-.10f,.035f,1.04f,.90f,1.04f,.90f,.52f,0,0,Gold);
            return mesh.Finish("Folded holiday jacket");
        }

        internal static Mesh MakeFace()
        {
            var mesh = new WrappingPaperMesh();
            mesh.Band(-.80f,-.47f,.68f,.68f,.94f,.94f,.028f,.06f,.44f);
            mesh.Band(-.50f,-.18f,.96f,.96f,1.02f,1.02f,.028f,.40f,.74f);
            return mesh.Finish("Overlapping holiday scarf");
        }

        internal static Mesh MakeSleeve()
        {
            var mesh = new WrappingPaperMesh();
            mesh.Band(-.12f,.49f,.55f,.56f,.54f,.55f,.04f,.06f,.59f);
            mesh.Band(.45f,.99f,.58f,.58f,.55f,.55f,.04f,.56f,.95f);
            mesh.Band(.97f,1.035f,.551f,.551f,.37f,.37f,.04f,0,0,Edge);
            return mesh.Finish("Wrapping paper sleeve");
        }

        internal static Mesh MakeForearm()
        {
            var mesh = new WrappingPaperMesh();
            mesh.Band(-.21f,.20f,.39f,.38f,.37f,.37f,.07f,.55f,.94f);
            mesh.Band(.12f,.53f,.40f,.39f,.35f,.34f,.07f,.12f,.51f);
            mesh.Band(.49f,.64f,.36f,.35f,.30f,.30f,.065f,0,0,Gold);
            return mesh.Finish("Overlapping wrist binding");
        }

        internal static Mesh MakeHipWrap()
        {
            var mesh = new WrappingPaperMesh();
            mesh.Band(-.23f,.24f,.81f,.72f,.88f,.76f,-.10f,.24f,.64f);
            mesh.Band(.15f,.62f,.91f,.77f,.83f,.73f,-.10f,.66f,.98f);
            mesh.Band(.12f,.17f,.85f,.74f,.92f,.78f,-.10f,0,0,Edge);
            return mesh.Finish("Folded waist binding");
        }

        internal static Mesh MakeThigh()
        {
            var mesh = new WrappingPaperMesh();
            mesh.Band(.05f,.64f,.48f,.50f,.47f,.48f,.08f,.08f,.53f);
            mesh.Band(.52f,1.04f,.51f,.52f,.43f,.44f,.08f,.46f,.93f);
            mesh.Band(.99f,1.12f,.45f,.46f,.34f,.36f,.07f,0,0,Gold);
            return mesh.Finish("Overlapping thigh binding");
        }

        private static readonly Vector2[] directions = MakeDirections();

        private static Vector2[] MakeDirections()
        {
            var result = new Vector2[Sides + 1];
            for (int i = 0; i <= Sides; i++)
            {
                float a = 2 * Mathf.PI * i / Sides;
                result[i] = new Vector2(Mathf.Sin(a), Mathf.Cos(a));
            }
            return result;
        }

        internal static Mesh MakeBinding(out Vector3[] points)
        {
            var mesh = new Mesh { name = "Continuous winding of gift paper", hideFlags = HideFlags.DontSave };
            mesh.MarkDynamic();
            points = new Vector3[(Sides + 1) * 2];
            var uv = new Vector2[points.Length];
            var normals = new Vector3[points.Length];
            var indices = new int[Sides * 6];
            for (int i = 0; i <= Sides; i++)
            {
                int lo = 2 * i;
                uv[lo] = Paper((float)i / Sides,.19f);
                uv[lo+1] = Paper((float)i / Sides,.94f);
                normals[lo] = normals[lo+1] = new Vector3(directions[i].x,0,directions[i].y);
                if (i == Sides) continue;
                int t = i * 6;
                indices[t] = lo; indices[t+1] = lo+2; indices[t+2] = lo+3;
                indices[t+3] = lo; indices[t+4] = lo+3; indices[t+5] = lo+1;
            }
            mesh.vertices = points; mesh.normals = normals; mesh.uv = uv; mesh.triangles = indices;
            return mesh;
        }

        internal static void FitBinding(Mesh mesh, Vector3[] points, Vector3 left, Vector3 right)
        {
            // Keep the outer wrap against the sleeves as the scout moves.
            for (int i = 0; i < directions.Length; i++)
            {
                var n = directions[i];
                float reach = Mathf.Sqrt(n.x*n.x*1.08f*1.08f + n.y*n.y*.94f*.94f);
                var edge = new Vector3(n.x*1.08f*1.08f/reach, .02f, n.y*.94f*.94f/reach);
                var arm = n.x*(left.x-right.x) + n.y*(left.z-right.z) >= 0 ? left : right;
                if (arm.x*n.x + arm.z*n.y + .61f > reach)
                    edge = new Vector3(arm.x+.61f*n.x, arm.y, arm.z+.61f*n.y);
                edge.y += n.x*.21f - .14f;
                points[2*i] = edge;
                points[2*i+1] = edge + Vector3.up*.30f;
            }
            mesh.vertices = points;
            mesh.RecalculateBounds();
        }

        private Mesh Finish(string label)
        {
            var mesh = new Mesh { name = label, hideFlags = HideFlags.DontSave };
            mesh.SetVertices(vertices); mesh.SetUVs(0,uvs); mesh.SetTriangles(triangles,0);
            mesh.RecalculateNormals(); mesh.RecalculateBounds();
            return mesh;
        }
    }
}
