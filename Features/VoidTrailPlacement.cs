using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace PeakWinterEvent
{
    internal static partial class HolidayVoid
    {
        private static readonly Dictionary<JungleVine,MeshFilter> chainLights = new Dictionary<JungleVine,MeshFilter>();
        private static Transform nativeChains;

        private static void Trailhead(Transform segment, Transform shore, Vector3 arrival, Vector3 forward, Vector3 side, float sea)
        {
            var holder = garden.transform;
            float best = float.PositiveInfinity;
            var chaletAt = Vector3.zero;
            var facing = Quaternion.identity;
            var sledAt = Vector3.zero;
            var sledRotation = Quaternion.identity;
            var beach = shore.GetComponent<MeshCollider>();
            if (!beach) return;
            var obstacles = new Collider[24];
            var boatBounds=new List<Bounds>();
            var boat=segment.Find("Boat");
            if (boat)
                foreach(var renderer in boat.GetComponentsInChildren<MeshRenderer>(true))
                    boatBounds.Add(renderer.bounds);
            for (int along = 4; along <= 36; along += 2)
            for (int across = -22; across <= 22; across += 2)
            {
                if (Mathf.Abs(across) < 7) continue;
                var near = arrival + side*across + forward*along;
                if (!BeachFooting(beach,near,sea,out var ground)) continue;
                var towardsPath = Vector3.ProjectOnPlane(arrival+forward*12f-ground,Vector3.up).normalized;
                var rotation = Quaternion.LookRotation(-towardsPath);
                bool supported = true;
                float low = ground.y, high = ground.y;
                for (int x=-1;x<=1;x+=2)
                    for (int z=-1;z<=1;z+=2)
                    {
                        var corner = ground + rotation * new Vector3(x*2f,0,z*1.72f);
                        if (!BeachFooting(beach,corner,sea,out var contact)) { supported=false;continue; }
                        low = Mathf.Min(low,contact.y);high=Mathf.Max(high,contact.y);
                    }
                if (!supported || high-low > 1.5f) continue;
                if (OverlapsBoat(art.Chalet,ground,rotation,boatBounds)) continue;
                var physics = scene.GetPhysicsScene();
                var basePoint=new Vector3(ground.x,high-.08f,ground.z);
                var door=basePoint+rotation*new Vector3(1.09f,1.5f,-2.11f);
                const float doorClearance=.65f;
                if(physics.Raycast(door,rotation*Vector3.back,out var rock,doorClearance,HelperFunctions.terrainMapMask,
                    QueryTriggerInteraction.Ignore) && rock.distance<doorClearance)continue;
                var center=new Vector3(ground.x,high+2.16f,ground.z);
                int count=physics.OverlapBox(center,new Vector3(2.51f,1.93f,2.38f),obstacles,rotation,
                    HelperFunctions.terrainMapMask,QueryTriggerInteraction.Ignore);
                int nearby=0;
                for(int i=0;i<count;i++)
                    if(obstacles[i]!=beach && obstacles[i].transform.IsChildOf(segment) &&
                        (obstacles[i].GetComponent<MeshRenderer>() || obstacles[i].GetComponentInParent<LODGroup>())) nearby++;
                foreach(Transform planted in holder)
                    if(planted.name=="Frosted fir" && Vector3.ProjectOnPlane(planted.position-ground,Vector3.up).sqrMagnitude<27f)
                        nearby++;
                float cabin_score = (high-low) + Mathf.Abs(along-14)*.05f + Mathf.Abs(Mathf.Abs(across)-11)*.06f + nearby*12f;
                if (cabin_score>=best) continue;
                for(int sign=-1;sign<=1;sign+=2)
                {
                    var beside=ground+rotation*new Vector3(3.63f*sign,0,-1.66f);
                    var yaw=rotation*Quaternion.Euler(0,sign*18f,0);
                    if (!BeachFooting(beach,beside,sea,out var runner) ||
                        !BeachFooting(beach,runner+yaw*new Vector3(-.58f,0,-1.22f),sea,out var frontLeft) ||
                        !BeachFooting(beach,runner+yaw*new Vector3(.58f,0,-1.22f),sea,out var frontRight) ||
                        !BeachFooting(beach,runner+yaw*new Vector3(-.58f,0,1.22f),sea,out var rearLeft) ||
                        !BeachFooting(beach,runner+yaw*new Vector3(.58f,0,1.22f),sea,out var rearRight)) continue;
                    var axis=((rearLeft+rearRight)-(frontLeft+frontRight)).normalized;
                    var up=Vector3.Cross(axis,(frontRight-frontLeft).normalized).normalized;
                    if(up.y<.93f || Mathf.Abs(frontLeft.y+rearRight.y-frontRight.y-rearLeft.y)>.31f) continue;
                    var seat=Quaternion.LookRotation(axis,up);
                    runner=(frontLeft+frontRight+rearLeft+rearRight)*.25f;
                    if(OverlapsBoat(art.Sled,runner,seat,boatBounds)) continue;
                    int sledHits=physics.OverlapBox(runner+seat*new Vector3(0,1.13f,0),new Vector3(.85f,.86f,1.5f),obstacles,seat,
                        HelperFunctions.terrainMapMask,QueryTriggerInteraction.Ignore);
                    float score=cabin_score+(1f-up.y)*6f;
                    for(int i=0;i<sledHits;i++)
                        if(obstacles[i]!=beach && obstacles[i].transform.IsChildOf(segment) &&
                            (obstacles[i].GetComponent<MeshRenderer>() || obstacles[i].GetComponentInParent<LODGroup>()))score+=12f;
                    if(score>=best)continue;
                    best=score;
                    chaletAt=basePoint;
                    facing=rotation;
                    sledAt=runner;
                    sledRotation=seat;
                }
            }
            if (float.IsPositiveInfinity(best)) return;
            art.Place(holder,"Trailhead chalet",art.Chalet,chaletAt,1f,facing.eulerAngles.y);
            art.Place(holder,"Chalet parcel sled",art.Sled,sledAt).rotation=sledRotation;
        }

        private static bool OverlapsBoat(Mesh decoration,Vector3 basePoint,Quaternion rotation,List<Bounds> protectedAreas)
        {
            // Leave room for suitcase lids to open toward the beach.
            var local=decoration.bounds;
            var center=basePoint+rotation*local.center;
            var x=rotation*Vector3.right*local.extents.x;
            var y=rotation*Vector3.up*local.extents.y;
            var z=rotation*Vector3.forward*local.extents.z;
            float width=Mathf.Abs(x.x)+Mathf.Abs(y.x)+Mathf.Abs(z.x)+1f;
            float depth=Mathf.Abs(x.z)+Mathf.Abs(y.z)+Mathf.Abs(z.z)+1f;
            foreach(var area in protectedAreas)
                if(Mathf.Abs(center.x-area.center.x)<width+area.extents.x && Mathf.Abs(center.z-area.center.z)<depth+area.extents.z)
                    return true;
            return false;
        }

        private static bool BeachFooting(MeshCollider beach,Vector3 near,float sea,out Vector3 point)
        {
            point=default;
            if (!beach.Raycast(new Ray(near+Vector3.up*14,Vector3.down),out var hit,32) || hit.point.y < sea-.15f || hit.normal.y<.60f)
                return false;
            point=hit.point;
            return true;
        }

        private static void DressShrine(Transform segment,Transform shrine,Vector3 forward,Vector3 side,float sea)
        {
            var terrace=segment.Find("Platform");
            if (!terrace || !terrace.TryGetComponent<MeshCollider>(out var floor)) return;
            for (int sign=-1; sign<=1; sign+=2)
            {
                var foot = shrine.position + side*(5.5f*sign) - forward*4.2f;
                if (floor.Raycast(new Ray(foot+Vector3.up*3.5f,Vector3.down),out var surface,7f) && surface.normal.y>.65f)
                    art.Place(garden.transform,"Solstice bell",art.Bells,surface.point,1f,Quaternion.LookRotation(forward).eulerAngles.y + (sign>0?0:180f));
            }
        }

        private static IEnumerable<bool> DressClimb(Transform segment,float sea)
        {
            nativeChains=segment.Find("Default/Props/Chains");
            if (nativeChains)
                foreach (Transform chain in nativeChains)
                {
                    if (chain.TryGetComponent<JungleVine>(out var vine)) DressChain(vine);
                    yield return true;
                }
            foreach (var step in DressRoute(segment)) yield return step;
            DressSummitWall(segment);
            yield return true;
            DressStairs(segment.Find("Default/Props/Stairs"));
            yield return true;
            knitwear=new VoidKnitwear();
            knitwear.Dress(segment.Find("Default/Props/Hands"));

            var islands=segment.Find("Default/Base Rocks/Islands Bottom");
            if (!islands) yield break;
            var markers = new List<Vector3>();
            int island=0;
            foreach(Transform body in islands)
            {
                yield return true;
                var rock=body.GetComponent<MeshCollider>() ?? body.GetComponentInChildren<MeshCollider>();
                if (!rock || !rock.enabled || !rock.gameObject.activeInHierarchy) continue;
                var b=rock.bounds;
                if (b.size.y<4f || b.center.y<sea+10f) continue;
                int sequence=island++;
                var yaw=Quaternion.AngleAxis((sequence%3-1)*21f,Vector3.up);
                Rime(rock,yaw*Vector3.back,sequence);
                Rime(rock,yaw*(sequence%2==0?Vector3.right:Vector3.left),sequence+5);
                float side=sequence%2==0 ? .46f : -.46f;
                var start=b.center+new Vector3(side*b.extents.x,b.extents.y+2f,-b.extents.z*.38f);
                if (!rock.Raycast(new Ray(start,Vector3.down),out var hit,b.size.y+3f) || hit.normal.y<.66f ||
                    markers.Exists(p => (hit.point-p).sqrMagnitude<100f)) continue;
                int nearby=scene.GetPhysicsScene().Raycast(hit.point+Vector3.up*.22f,Vector3.up,hits,3.5f,HelperFunctions.terrainMapMask,QueryTriggerInteraction.Ignore);
                if(nearby>0) continue;
                art.Place(garden.transform,"Island storm lantern",art.Beacon,hit.point,1.18f,sequence*137.5f);
                markers.Add(hit.point);
            }
        }

        private static void Rime(MeshCollider rock,Vector3 outward,int phase)
        {
            var b=rock.bounds;
            float radius=b.extents.magnitude;
            var side=Vector3.Cross(Vector3.up,outward);
            var center=b.center+Vector3.up*b.extents.y*(.10f+.13f*Mathf.Sin(phase*.83f));
            var anchors=new List<Vector3>(9);
            for(int i=-4;i<=4;i++)
            {
                var start=center+side*(i*.67f)+outward*(radius+2f);
                if (!rock.Raycast(new Ray(start,-outward),out var hit,radius*2f+4f) || hit.normal.y>.21f) continue;
                var p=hit.point + hit.normal*.095f;
                if (scene.GetPhysicsScene().Raycast(p+outward*.14f,Vector3.down,hits,1.1f,
                    HelperFunctions.terrainMapMask,QueryTriggerInteraction.Ignore)>0) continue;
                anchors.Add(p);
            }
            if (anchors.Count < 3) return;
            var origin=anchors[0];
            art.Place(garden.transform,"Island icicle fringe",art.RimeFringe(anchors,origin,phase),origin);
        }

        private static IEnumerable<bool> DressRoute(Transform segment)
        {
            var shrine=segment.Find("Soul Statue");
            var gate=segment.Find("Nadir Peak/Peak Gate Moon");
            if (!shrine || !gate) yield break;
            var forward=Vector3.ProjectOnPlane(gate.position-shrine.position,Vector3.up).normalized;
            var right=Vector3.Cross(Vector3.up,forward);
            float rise=gate.position.y-shrine.position.y;
            if (rise<35f) yield break;
            var footing=new List<Vector3>();
            var walls=new List<Vector3>();
            var physics=scene.GetPhysicsScene();
            for (int row=0; row*11f < rise-18f; row++)
            {
                yield return true;
                var center=Vector3.Lerp(shrine.position,gate.position,(15f+row*11f)/rise);
                for(int col=-4; col<=4; col++)
                for(int depth=-2; depth<=2; depth++)
                {
                    int pattern=(row*71 + (col+4)*19 + (depth+2)*13);
                    float x=col*12f+Mathf.Sin(pattern*1.73f)*3.5f;
                    float z=depth*15f+Mathf.Sin(pattern*.91f)*4f;
                    var sample=center+right*x+forward*z;
                    if (physics.Raycast(sample+Vector3.up*6f,Vector3.down,out var hit,15f,
                        HelperFunctions.terrainMapMask,QueryTriggerInteraction.Ignore) && hit.normal.y>=.65f && IsRock(segment,hit.transform))
                    {
                        var at=hit.point;
                        float height = 4.5f + 1.9f*(.5f+.5f*Mathf.Sin(pattern*.54f));
                        if (!footing.Exists(p=>(p-at).sqrMagnitude<110f) &&
                            !physics.Raycast(at+Vector3.up*.18f,Vector3.up,out _,height,HelperFunctions.terrainMapMask,QueryTriggerInteraction.Ignore))
                        {
                            bool pole=pattern%3==0;
                            art.Place(garden.transform,pole?"Peppermint trail marker":"Alpine spruce",
                                pole?art.Pole:art.AlpineFir,at-Vector3.up*.08f,pole?1.13f:height,pattern*37f);
                            footing.Add(at);
                        }
                    }
                    if ((row+col+depth)%2!=0) continue;
                    var toward=Quaternion.AngleAxis(pattern%70-35,Vector3.up)*
                        (depth<0?forward:depth>0?-forward:col<0?right:-right);
                    if (!physics.Raycast(sample,toward,out var wall,14f,HelperFunctions.terrainMapMask,QueryTriggerInteraction.Ignore) ||
                        wall.normal.y>.55f || wall.normal.y<-.86f || !IsRock(segment,wall.transform)) continue;
                    var outward=Vector3.ProjectOnPlane(wall.normal,Vector3.up).normalized;
                    var hook=wall.point+outward*.10f;
                    if (walls.Exists(p=>(p-hook).sqrMagnitude<100f) ||
                        physics.Raycast(hook+outward*1.12f,Vector3.down,out _,3.1f,HelperFunctions.terrainMapMask,QueryTriggerInteraction.Ignore)) continue;
                    art.Place(garden.transform,"Cliff star lantern",art.StarLantern,hook,1.28f,Quaternion.LookRotation(-outward).eulerAngles.y);
                    walls.Add(hook);
                }
            }
        }

        private static void DressSummitWall(Transform segment)
        {
            var bridge=segment.Find("Nadir Peak/Peak Bridge.001");
            if (!bridge || !bridge.TryGetComponent<MeshCollider>(out var face)) return;
            var bounds=face.bounds;
            var across=bounds.size.x<bounds.size.z?Vector3.right:Vector3.forward;
            var along=Vector3.Cross(across,Vector3.up);
            float span=Mathf.Abs(Vector3.Dot(bounds.extents,along));
            for(int side=-1;side<=1;side+=2)
            {
                var outward=across*side;
                for(int i=-2;i<=2;i++)
                {
                    var center=bounds.center+along*(i*span*.32f);
                    for(int row=0;row<2;row++)
                    {
                        var start=center+outward*(bounds.extents.magnitude+1f);
                        start.y=bounds.max.y-(4.4f+row*12f);
                        if (!face.Raycast(new Ray(start,-outward),out var contact,2f*bounds.extents.magnitude) ||
                            Vector3.Dot(contact.normal,outward)<.83f) continue;
                        art.Place(garden.transform,"Solstice bridge standard",art.Banner,contact.point+outward*.07f,
                            row==0?1.25f:1.48f,Quaternion.LookRotation(-outward).eulerAngles.y);
                    }
                }
            }
        }

        private static void DressStairs(Transform group)
        {
            if (!group) return;
            var meshes=new Dictionary<Mesh,Mesh>();
            foreach(Transform prop in group)
            {
                if (!prop.gameObject.activeInHierarchy || !prop.TryGetComponent<MeshCollider>(out var collider) || !collider.sharedMesh) continue;
                if (!meshes.TryGetValue(collider.sharedMesh,out var trim))
                {
                    trim=art.StairGarlands(collider);
                    meshes.Add(collider.sharedMesh,trim);
                }
                if (!trim) continue;
                var fit=art.Place(garden.transform,"Stair garland",trim,prop.position);
                fit.rotation=prop.rotation;
                fit.localScale=prop.lossyScale;
            }
        }

        private static void DressChain(JungleVine vine)
        {
            if (!nativeChains || vine.transform.parent!=nativeChains || !vine.gameObject.activeInHierarchy ||
                !vine.colliderRoot || vine.colliderRoot.childCount<2) return;
            var link=vine.transform.Find("Mesh/Jungle_HangingVine");
            if (!link || !link.TryGetComponent<MeshFilter>(out var filter) || !filter.sharedMesh) return;
            float radius=filter.sharedMesh.bounds.extents.x*Mathf.Abs(link.lossyScale.x);
            var strand=art.ChainStrand(vine,radius);
            if (chainLights.TryGetValue(vine,out var old) && old)
            {
                art.ReleaseMesh(old.sharedMesh);
                old.sharedMesh=strand;
                return;
            }
            var lighting=art.Place(vine.transform,"Light-wrapped chain",strand,vine.transform.position);
            lighting.localRotation=Quaternion.identity;
            chainLights[vine]=lighting.GetComponent<MeshFilter>();
        }

        [HarmonyPatch(typeof(JungleVine),nameof(JungleVine.ForceBuildVine))]
        private static class RebuiltChain
        {
            private static void Postfix(JungleVine __instance) => DressChain(__instance);
        }
    }
}
