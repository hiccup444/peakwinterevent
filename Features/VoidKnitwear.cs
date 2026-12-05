using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace PeakWinterEvent
{
    internal sealed class VoidKnitwear
    {
        private readonly Dictionary<Mesh,Mesh> variants = new Dictionary<Mesh,Mesh>();
        private readonly List<(MeshRenderer renderer,MeshFilter filter,Mesh original,Material[] materials,Mesh sewn)> fits =
            new List<(MeshRenderer,MeshFilter,Mesh,Material[],Mesh)>();
        private readonly Material cloth;
        private readonly Texture2D stitches;
        private const float Hem = -3.36f, Cuff = -1.32f;

        internal VoidKnitwear()
        {
            const int width=64,height=24;
            stitches=new Texture2D(width,height,TextureFormat.RGBA32,false)
                {name="Solstice knit",hideFlags=HideFlags.DontSave,wrapModeU=TextureWrapMode.Repeat,wrapModeV=TextureWrapMode.Clamp,filterMode=FilterMode.Point};
            var pixels=new Color32[width*height];
            for(int row=0;row<height;row++)
            for(int col=0;col<width;col++)
            {
                var berry=new Color32(116,39,48,255);
                var leaf=new Color32(47,78,69,255);
                var wool=new Color32(202,192,162,255);
                int diamond=Mathf.Abs(col%16-8)+Mathf.Abs(row-12);
                pixels[row*width+col]=row<=2 || row>=21 ? leaf :
                    row==4 || row==19 || diamond==5 || (diamond==0 && col%2==0) ? wool : berry;
            }
            stitches.SetPixels32(pixels);
            stitches.Apply(false,true);
            var shader=Shader.Find("Universal Render Pipeline/Lit");
            if (!shader || !shader.isSupported) return;
            cloth=new Material(shader){name="Solstice knit on stone",hideFlags=HideFlags.DontSave,enableInstancing=true};
            cloth.SetTexture("_BaseMap",stitches);
            cloth.SetFloat("_Smoothness",.12f);
        }

        internal void Dress(Transform hands)
        {
            if (!hands || !cloth) return;
            foreach(var renderer in hands.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (renderer.isPartOfStaticBatch || renderer.additionalVertexStreams ||
                    !renderer.TryGetComponent<MeshFilter>(out var filter) || !filter.sharedMesh) continue;
                var original=filter.sharedMesh;
                var before=renderer.sharedMaterials;
                if (before.Length!=original.subMeshCount) continue;
                if (!variants.TryGetValue(original, out var sewn))
                {
                    try { sewn = Stitch(original); }
                    catch (System.Exception error)
                    {
                        WinterPlugin.Log.LogWarning($"Could not fit a knit cuff to {original.name}: {error.Message}");
                        sewn = null;
                    }
                    variants.Add(original, sewn);
                }
                if (!sewn) continue;
                var after=new Material[before.Length+1];
                before.CopyTo(after,0);
                after[before.Length]=cloth;
                filter.sharedMesh=sewn;
                renderer.sharedMaterials=after;
                fits.Add((renderer,filter,original,before,sewn));
            }
        }

        private static void Clip(List<Vector3> source,float height,bool above,List<Vector3> output)
        {
            output.Clear();
            if(source.Count==0)return;
            var previous=source[source.Count-1];
            foreach(var point in source)
            {
                bool inA=above?previous.y>=height:previous.y<=height;
                bool inB=above?point.y>=height:point.y<=height;
                if(inA!=inB)output.Add(Vector3.LerpUnclamped(previous,point,(height-previous.y)/(point.y-previous.y)));
                if(inB)output.Add(point);
                previous=point;
            }
        }

        private static Mesh Stitch(Mesh original)
        {
            // Fit the cuff to each visible LOD. The collider has a different shape.
            var source=original.isReadable?original:WinterAssets.CopyRenderBuffers(original);
            if(!source)return null;
            try
            {
                var vertices=new List<Vector3>(source.vertexCount);
                source.GetVertices(vertices);
                var normals=new List<Vector3>(); source.GetNormals(normals);
                var tangents=new List<Vector4>(); source.GetTangents(tangents);
                var colors=new List<Color32>(); source.GetColors(colors);
                var uvs=new List<Vector4>[8];
                for(int i=0;i<uvs.Length;i++){uvs[i]=new List<Vector4>();source.GetUVs(i,uvs[i]);}
                while(uvs[0].Count<source.vertexCount)uvs[0].Add(Vector4.zero);
                var fabric=new List<int>();
                var submeshes=new int[source.subMeshCount][];
                var face=new List<Vector3>(5);
                var trimmed=new List<Vector3>(5);
                for(int s=0;s<submeshes.Length;s++)
                {
                    if(source.GetTopology(s)!=MeshTopology.Triangles)return null;
                    var tri=submeshes[s]=source.GetTriangles(s);
                    for(int i=0;i<tri.Length;i+=3)
                    {
                        var a=vertices[tri[i]];var b=vertices[tri[i+1]];var c=vertices[tri[i+2]];
                        if(Mathf.Max(a.y,Mathf.Max(b.y,c.y))<Hem || Mathf.Min(a.y,Mathf.Min(b.y,c.y))>Cuff)continue;
                        face.Clear();
                        face.Add(a); face.Add(b); face.Add(c);
                        Clip(face,Hem,true,trimmed);
                        Clip(trimmed,Cuff,false,face);
                        if(face.Count<3)continue;
                        var normal=Vector3.Cross(b-a,c-a).normalized;
                        float firstU=Longitude(face[0]);
                        int first=vertices.Count;
                        foreach(var point in face)
                        {
                            vertices.Add(point+normal*.0013f);
                            if(normals.Count>0)normals.Add(normal);
                            if(colors.Count>0)colors.Add(new Color32(255,255,255,255));
                            if(tangents.Count>0)tangents.Add(new Vector4(1,0,0,1));
                            float u=Longitude(point);
                            u+=Mathf.Round(firstU-u);
                            uvs[0].Add(new Vector4(u,(point.y-Hem)/(Cuff-Hem),0,0));
                            for(int ch=1;ch<uvs.Length;ch++)if(uvs[ch].Count>0)uvs[ch].Add(Vector4.zero);
                        }
                        for(int j=1;j<face.Count-1;j++){fabric.Add(first);fabric.Add(first+j);fabric.Add(first+j+1);}
                    }
                }
                if(fabric.Count==0)return null;
                var sewn=new Mesh {name=original.name+" with knit trim",hideFlags=HideFlags.DontSave,
                    indexFormat=vertices.Count>65535?IndexFormat.UInt32:IndexFormat.UInt16};
                sewn.SetVertices(vertices);
                if(normals.Count>0)sewn.SetNormals(normals);
                if(colors.Count>0)sewn.SetColors(colors);
                if(tangents.Count>0)sewn.SetTangents(tangents);
                for(int ch=0;ch<uvs.Length;ch++)if(uvs[ch].Count>0)sewn.SetUVs(ch,uvs[ch]);
                sewn.subMeshCount=submeshes.Length+1;
                for(int s=0;s<submeshes.Length;s++)sewn.SetTriangles(submeshes[s],s,false);
                sewn.SetTriangles(fabric,submeshes.Length,false);
                sewn.bounds=original.bounds;
                sewn.UploadMeshData(true);
                return sewn;
            }
            finally {if(source!=original)Object.Destroy(source);}
        }

        private static float Longitude(Vector3 p) => Mathf.Atan2(p.z-.53f,p.x-.04f)/(2f*Mathf.PI);

        internal void Release()
        {
            foreach(var fit in fits)
            {
                if(fit.filter && fit.filter.sharedMesh==fit.sewn)fit.filter.sharedMesh=fit.original;
                if(!fit.renderer)continue;
                var current=fit.renderer.sharedMaterials;
                if(current.Length!=fit.materials.Length+1 || current[current.Length-1]!=cloth)continue;
                System.Array.Resize(ref current,current.Length-1);
                fit.renderer.sharedMaterials=current;
            }
            foreach(var mesh in variants.Values)if(mesh)Object.Destroy(mesh);
            if(cloth)Object.Destroy(cloth);
            Object.Destroy(stitches);
        }
    }
}
