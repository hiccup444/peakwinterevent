using System.Collections.Generic;
using UnityEngine;

namespace PeakWinterEvent
{
    internal sealed partial class VoidHolidayArt
    {
        private void Panel(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Ink color)
        {
            Face(a, b, c, color);
            Face(a, c, d, color);
        }

        private void Box(Vector3 center, Vector3 size, Ink color)
        {
            var half = size * .5f;
            var x = Vector3.right * half.x;
            var y = Vector3.up * half.y;
            var z = Vector3.forward * half.z;
            var a = center - x - y - z;
            var b = center - x + y - z;
            var c = center + x + y - z;
            var d = center + x - y - z;
            var depth = 2f * z;
            Panel(a, b, c, d, color);
            Panel(d + depth, c + depth, b + depth, a + depth, color);
            Panel(b, b + depth, c + depth, c, color);
            Panel(d, d + depth, a + depth, a, color);
            Panel(a + depth, b + depth, b, a, color);
            Panel(d, c, c + depth, d + depth, color);
        }

        private void Spike(Vector3 collar, float length, float radius, int twist)
        {
            var tip = collar + new Vector3(.11f * radius, -length, -.22f * radius);
            for (int i = 0; i < 5; i++)
            {
                float a = Mathf.PI * 2f * (i + twist * .31f) / 5f;
                var p = collar + Circle(a) * radius;
                var q = collar + Circle(a + Mathf.PI * 2f / 5f) * radius;
                var l = Vector3.Lerp(p,tip,.18f) + Circle(a) * radius * .23f;
                var r = Vector3.Lerp(q,tip,.18f) + Circle(a + Mathf.PI * 2f / 5f) * radius * .23f;
                Panel(p, q, r, l, i % 3 == 0 ? Ink.Ice : Ink.Snow);
                Face(l, r, tip, (i + twist) % 4 == 0 ? Ink.Snow : i % 2 == 0 ? Ink.Ice : Ink.Glacier);
            }
        }

        internal Mesh ChainStrand(JungleVine vine, float radius)
        {
            // The vine bends in its shader. Its grab colliders give us the curve.
            var path = new Vector3[vine.colliderRoot.childCount];
            for (int i = 0; i < path.Length; i++)
                path[i] = vine.transform.InverseTransformPoint(vine.colliderRoot.GetChild(i).position + Vector3.down * vine.colliderOffset);
            var previous = Vector3.zero;
            var side = Vector3.Cross(path[1] - path[0], Vector3.up).normalized;
            for (int i = 0; i < path.Length; i++)
            {
                var tangent = (path[Mathf.Min(i+1,path.Length-1)] - path[Mathf.Max(0,i-1)]).normalized;
                side = Vector3.ProjectOnPlane(side,tangent).normalized;
                if (side.sqrMagnitude < .5f) side = Vector3.Cross(tangent,Vector3.right).normalized;
                float angle = i * .45f;
                var radial = side * Mathf.Cos(angle) + Vector3.Cross(tangent,side) * Mathf.Sin(angle);
                var p = path[i] + radial * radius;
                if (i > 0) Cord(previous,p,.035f,Ink.Pine);
                if (i % 3 == 1)
                {
                    var bulb = p + radial * .12f;
                    Cord(p,bulb,.052f,Ink.Gold);
                    Glass(bulb,.14f,.19f,i%4==0?Ink.Amber:i%4==1?Ink.Ruby:i%4==2?Ink.Mint:Ink.Ivory);
                }
                previous = p;
            }
            return Finish("Evergreen cord with glass climbing lights");
        }

        internal Mesh RimeFringe(List<Vector3> anchors, Vector3 origin, int phase)
        {
            for(int i=0;i<anchors.Count;i++)
            {
                var p=anchors[i]-origin;
                float size=1.24f+1.68f*(.5f+.5f*Mathf.Sin(phase+i*2.45f));
                Spike(p + Vector3.up*.16f, size, .16f+size*.065f, i+phase);
                if(i+1<anchors.Count && (anchors[i+1]-anchors[i]).sqrMagnitude<3.1f)
                    Cord(p,anchors[i+1]-origin,.17f,Ink.Ice);
            }
            return Finish("Wind-sculpted island rime");
        }

        private void Parcel(Vector3 basePoint, Vector3 size, Ink wrap, Ink ribbon)
        {
            var center = basePoint + Vector3.up * size.y * .5f;
            Box(center, size, wrap);
            Box(center, new Vector3(.13f, size.y + .016f, size.z + .016f), ribbon);
            Box(center, new Vector3(size.x + .018f, size.y + .02f, .13f), ribbon);
            var knot = basePoint + Vector3.up * (size.y + .055f);
            for (int s = -1; s <= 1; s += 2)
            {
                var outwards = new Vector3(s * .19f, .13f, .04f);
                var end = knot + outwards;
                Cord(knot, end, .035f, ribbon);
                Cord(end, knot + Vector3.right * s * .24f, .035f, ribbon);
                Cord(knot + Vector3.right * s * .24f, knot, .034f, ribbon);
            }
        }

        private Mesh MakeSled()
        {
            for (int s = -1; s <= 1; s += 2)
            {
                float x = s * .56f;
                var rail = new Vector3(x, .10f, -1.25f);
                var curve = rail + new Vector3(0f,.14f,-.32f);
                Cord(rail + Vector3.forward * 2.58f, rail, .082f, Ink.Steel);
                Cord(rail, curve, .082f, Ink.Steel);
                Cord(curve, curve + new Vector3(0f,.37f,-.14f), .079f, Ink.Gold);
                foreach(float z in new[] { -.84f, .83f }) Box(new Vector3(x,.24f,z),new Vector3(.14f,.34f,.17f),Ink.Bark);
                Cord(new Vector3(x,.53f,.92f),new Vector3(x,1.18f,1.39f),.068f,Ink.Timber);
            }
            Cord(new Vector3(-.56f,1.18f,1.39f),new Vector3(.56f,1.18f,1.39f),.069f,Ink.Bark);
            for(int slat=0;slat<5;slat++) Box(new Vector3((slat-2)*.315f,.48f,0),new Vector3(.30f,.15f,2.55f),slat%2==0?Ink.Cedar:Ink.Timber);
            Parcel(new Vector3(-.19f,.56f,-.55f),new Vector3(1.02f,.73f,.87f),Ink.Cranberry,Ink.Gold);
            Parcel(new Vector3(.13f,.56f,.48f),new Vector3(1.05f,.72f,.98f),Ink.Pine,Ink.Ivory);
            Parcel(new Vector3(.16f,1.29f,.45f),new Vector3(.69f,.50f,.64f),Ink.Gold,Ink.Cranberry);
            return Finish("Parcel sled with turned runners");
        }

        private Mesh MakeChalet()
        {
            Box(new Vector3(0,-.66f,0),new Vector3(4.37f,1.1f,3.74f),Ink.Steel);
            for (int row = 0; row < 8; row++)
                Box(new Vector3(0f,-.20f + row * .38f,0f), new Vector3(4.34f + row % 2 * .09f,.41f,3.65f + (1-row%2)*.1f),
                    row % 3 == 1 ? Ink.Timber : Ink.Bark);
            float eave = 2.55f, ridge = 4.06f;
            foreach(int s in new[]{-1,1})
            {
                float z = 1.81f * s;
                var left = new Vector3(-2.24f,eave,z);
                var right = new Vector3(2.24f,eave,z);
                var top = new Vector3(0,ridge,z);
                if(s == -1) Face(left,top,right,Ink.Cedar);
                else Face(right,top,left,Ink.Cedar);
            }
            foreach(int sign in new[]{-1,1})
            {
                var a = new Vector3(2.78f * sign,eave-.19f,-2.29f);
                var b = new Vector3(0f,ridge,-2.29f);
                var dz = Vector3.forward * 4.58f;
                var snow = Vector3.up * .22f;
                if(sign > 0) Panel(a+snow,b+snow,b+snow+dz,a+snow+dz,Ink.Snow);
                else Panel(a+snow+dz,b+snow+dz,b+snow,a+snow,Ink.Snow);
                Box(new Vector3(a.x,eave-.08f,0),new Vector3(.17f,.25f,4.65f),Ink.Ice);
                Cord(a,b,.135f,Ink.Cedar); Cord(a+dz,b+dz,.135f,Ink.Cedar);
                Cord(a+snow,b+snow,.115f,Ink.Snow); Cord(a+dz+snow,b+dz+snow,.115f,Ink.Snow);
                for (int i=0; i<6; i++) Spike(a + Vector3.forward * (.21f + i*.75f), .19f + (i%3)*.11f,.057f,i);
            }
            Box(new Vector3(1.18f,3.73f,.7f),new Vector3(.57f,1.45f,.64f),Ink.Bark);
            Box(new Vector3(1.18f,4.47f,.7f),new Vector3(.74f,.18f,.82f),Ink.Snow);
            FrontWindow(new Vector3(-.73f,1.31f,-1.918f),1.70f);
            Box(new Vector3(1.09f,.92f,-1.94f),new Vector3(.99f,2.03f,.16f),Ink.Steel);
            Box(new Vector3(1.09f,1.00f,-2.039f),new Vector3(.79f,1.83f,.046f),Ink.Cranberry);
            Box(new Vector3(1.09f,1.50f,-2.075f),new Vector3(.52f,.46f,.034f),Ink.Ivory);
            Glass(new Vector3(1.36f,.89f,-2.10f),.063f,.073f,Ink.Gold);
            FrontWindow(new Vector3(0,3.05f,-1.845f),.62f,.51f);
            for(int side = -1; side <= 1; side+=2)
            {
                float x = 2.24f*side;
                Box(new Vector3(x,1.35f,0),new Vector3(.12f,1.05f,1.19f),Ink.Cranberry);
                Box(new Vector3(x+.08f*side,1.35f,0),new Vector3(.055f,.77f,.94f),Ink.Ivory);
                Box(new Vector3(x+.125f*side,1.35f,0),new Vector3(.04f,.83f,.09f),Ink.Bark);
            }
            for (int i=-3;i<=3;i++)
            {
                var p=new Vector3(i*.57f,2.61f+.08f*Mathf.Abs(i),-1.99f);
                var end=p+new Vector3(.57f,.08f*(Mathf.Abs(i+1)-Mathf.Abs(i)),0);
                if(i<3) Cord(p,end,.095f,Ink.Holly);
                Glass(p+Vector3.down*.14f,.084f,.105f,i%2==0 ? Ink.Ruby : Ink.Amber);
            }
            return Finish("Snow-roofed trailhead chalet");
        }

        private void FrontWindow(Vector3 center,float width,float height=.96f)
        {
            Box(center, new Vector3(width+.27f,height+.22f,.13f),Ink.Cranberry);
            var glass=center+Vector3.back*.087f;
            Box(glass,new Vector3(width,height,.048f),Ink.Ivory);
            Box(glass+Vector3.back*.034f,new Vector3(.084f,height+.03f,.04f),Ink.Bark);
            Box(glass+Vector3.back*.038f,new Vector3(width+.03f,.084f,.04f),Ink.Bark);
            Box(glass + Vector3.down*(height*.5f+.08f),new Vector3(width+.28f,.13f,.27f),Ink.Snow);
        }

        private Mesh MakeBeacon()
        {
            Cord(Vector3.down*.33f,Vector3.up*2.44f,.122f,Ink.Timber);
            for (int band=0;band<3;band++) Cord(Vector3.up*(.41f+band*.32f),Vector3.up*(.54f+band*.32f),.13f,
                band%2==0 ? Ink.Cranberry : Ink.Ivory);
            Cord(new Vector3(0,2.29f,0),new Vector3(.76f,2.29f,0),.093f,Ink.Bark);
            Cord(new Vector3(0,1.83f,0),new Vector3(.51f,2.29f,0),.073f,Ink.Timber);
            Cord(new Vector3(.64f,2.29f,0),new Vector3(.64f,2.1f,0),.033f,Ink.Gold);
            var lantern=new Vector3(.64f,1.76f,0);
            Box(lantern,new Vector3(.35f,.45f,.35f),Ink.Ivory);
            Box(lantern+Vector3.down*.254f,new Vector3(.45f,.09f,.45f),Ink.Steel);
            Box(lantern+Vector3.up*.252f,new Vector3(.47f,.08f,.47f),Ink.Steel);
            foreach(int x in new[]{-1,1}) foreach(int z in new[]{-1,1})
                Box(lantern+new Vector3(x*.18f,0,z*.18f),new Vector3(.049f,.47f,.049f),Ink.Steel);
            Glass(lantern+Vector3.up*.32f,.33f,.10f,Ink.Snow);
            return Finish("Timber storm lantern");
        }

        private Mesh MakeRibbonPole()
        {
            var path = new List<Vector3>();
            for (int i=0; i<=16; i++) path.Add(new Vector3(0,-.3f+i*.23f,0));
            for (int i=1; i<=12; i++)
            {
                float a = i*Mathf.PI/12f;
                path.Add(new Vector3(.57f*(1f-Mathf.Cos(a)),3.38f+Mathf.Sin(a)*.57f,0));
            }
            path.Add(new Vector3(1.14f,3.12f,0));
            for (int j=0; j<path.Count-1; j++)
            {
                Vector3 Ring(int row,int side)
                {
                    var axis=(path[Mathf.Min(path.Count-1,row+1)]-path[Mathf.Max(0,row-1)]).normalized;
                    var right=Vector3.Cross(axis,Vector3.forward);
                    float a = (side + row*.62f) * Mathf.PI/4f;
                    return path[row] + (right*Mathf.Cos(a) + Vector3.forward*Mathf.Sin(a))*.18f;
                }
                for (int i=0; i<8; i++)
                    Panel(Ring(j,i),Ring(j+1,i),Ring(j+1,i+1),Ring(j,i+1),i%4<2 ? Ink.Ivory : Ink.Cranberry);
            }
            Cord(path[path.Count-1],new Vector3(1.14f,2.64f,0),.038f,Ink.Gold);
            Star(new Vector3(1.14f,2.40f,0),.33f,.05f);
            return Finish("Peppermint crook and brass star");
        }

        private void Bough(Vector3 anchor,Vector3 tip)
        {
            var axis=tip-anchor;
            var side=Vector3.Cross(axis,Vector3.back).normalized;
            for (int i=0; i<5; i++)
            {
                var at=anchor+axis*(i*.18f);
                var end=at+axis*.31f;
                float width=.21f*(1-i*.13f);
                foreach(int sign in new[]{-1,1})
                {
                    var edge=at+sign*width*side;
                    var seam=at+Vector3.back*.13f;
                    Face(edge,end,seam,sign<0?Ink.Pine:Ink.Holly);
                    Face(seam,end,edge,Ink.Spruce);
                }
            }
        }

        private Mesh MakeStarLantern()
        {
            var hook=new Vector3(0,-.1f,-.85f);
            Cord(Vector3.forward*.2f,hook,.12f,Ink.Timber);
            Cord(new Vector3(0,-.50f,.1f),hook,.083f,Ink.Bark);
            for(int i=0;i<4;i++)
            {
                float side=i%2==0 ? -1f : 1f;
                var tip=hook+new Vector3(side*(i<2?.65f:.38f),i<2?-.16f:-.46f,-.08f);
                Bough(hook,tip);
            }
            Glass(hook+Vector3.back*.16f,.17f,.14f,Ink.Ruby);
            Cord(hook,hook+Vector3.down*.82f,.041f,Ink.Gold);
            var star=hook+Vector3.down*1.44f;
            Star(star,.76f,.02f);
            Star(star,.62f,Mathf.PI*.5f);
            Glass(star+Vector3.down*.88f,.095f,.13f,Ink.Ruby);
            return Finish("Holly and hanging brass star lantern");
        }

        private Mesh MakeBanner()
        {
            const int columns=10, rows=18;
            for(int sign=-1; sign<=1; sign+=2)
            {
                var bracket=new Vector3(sign*1.48f,0,0);
                Cord(bracket+Vector3.forward*.18f,bracket+Vector3.back*.51f,.10f,Ink.Steel);
                Glass(bracket+Vector3.back*.53f,.16f,.16f,Ink.Gold);
            }
            Cord(new Vector3(-1.82f,0,-.5f),new Vector3(1.82f,0,-.5f),.092f,Ink.Gold);
            Vector3 Cloth(float x,float y)
            {
                float hem=4.9f-.68f*Mathf.Abs(x);
                return new Vector3(x*1.43f,-.10f-y*hem,-.52f-.09f*Mathf.Sin(x*8f+.5f*y)-y*.12f);
            }
            for(int row=0; row<rows; row++)
            for(int col=0; col<columns; col++)
            {
                float x0=2f*col/columns-1f, x1=2f*(col+1)/columns-1f;
                float y0=(float)row/rows, y1=(row+1f)/rows;
                bool border=col==0 || col==columns-1;
                var color=row==1 || row==rows-2 ? Ink.Gold :
                    row<4 || row>=rows-3 ? Ink.Pine : border ? Ink.Timber : Ink.Cranberry;
                var a=Cloth(x0,y0);var b=Cloth(x1,y0);var c=Cloth(x1,y1);var d=Cloth(x0,y1);
                Panel(a,b,c,d,color);
                Panel(d,c,b,a,color);
            }
            var center=Cloth(0,.48f)+Vector3.back*.17f;
            for(int i=0;i<6;i++)
            {
                float a=Mathf.PI*i/3f;
                var dir=new Vector3(Mathf.Sin(a),Mathf.Cos(a),0);
                var side=new Vector3(dir.y,-dir.x,0);
                Cord(center,center+dir*.83f,.068f,Ink.Ivory);
                for(int sign=-1;sign<=1;sign+=2)
                    Cord(center+dir*.40f,center+dir*.65f+side*(.24f*sign),.056f,Ink.Ivory);
            }
            return Finish("Crimson solstice standard with sewn snowflake");
        }

        internal Mesh StairGarlands(MeshCollider stair)
        {
            var tr=stair.transform;
            var b=stair.sharedMesh.bounds;
            foreach(int sign in new []{-1,1})
            {
                Vector3 previous=default;
                int anchor=0;
                for(int j=0;j<14;j++)
                {
                    float y=Mathf.Lerp(b.min.y+.67f,b.max.y-.66f,j/13f);
                    for(int col=0;col<34;col++)
                    {
                        float x=b.center.x+sign*Mathf.Lerp(b.extents.x,b.extents.x*-.86f,col/33f);
                        var origin=new Vector3(x,y,b.max.z+1f);
                        if (!stair.Raycast(new Ray(tr.TransformPoint(origin),-tr.forward),out var hit,
                            tr.TransformVector(Vector3.forward*(b.size.z+2f)).magnitude)) continue;
                        var edge=tr.InverseTransformPoint(hit.point)+new Vector3(.13f*sign,0,-.17f);
                        if (anchor>0)
                        {
                            var low=(previous+edge)*.5f-Vector3.forward*.30f;
                            Cord(previous,low,.14f,Ink.Pine);
                            Cord(low,edge,.14f,Ink.Holly);
                            Cord(previous,low-Vector3.forward*.10f,.045f,Ink.Gold);
                            Cord(low-Vector3.forward*.10f,edge,.045f,Ink.Gold);
                            var lamp=low-Vector3.forward*.35f;
                            Cord(low,lamp,.046f,Ink.Gold);
                            Glass(lamp,.19f,.19f,j%3==0 ? Ink.Ruby : j%3==1 ? Ink.Ivory : Ink.Mint);
                        }
                        previous=edge;
                        anchor++;
                        break;
                    }
                }
            }
            return Finish("Pine and glass garland following the curved stairs");
        }

        private void Bell(Vector3 crown, float scale)
        {
            Vector3 previous = new Vector3(0f,.03f,0f);
            foreach (Vector2 profile in new [] {new Vector2(.21f,0f),new Vector2(.31f,-.21f),
                new Vector2(.34f,-.52f),new Vector2(.48f,-.64f),new Vector2(.46f,-.72f),new Vector2(.37f,-.67f)})
            {
                for (int i=0;i<10;i++)
                {
                    var p = Circle(i*Mathf.PI/5f);
                    var q = Circle((i+1)*Mathf.PI/5f);
                    var upper = crown+Vector3.up*previous.y*scale;
                    var lower = crown+Vector3.up*profile.y*scale;
                    Panel(upper+p*previous.x*scale,upper+q*previous.x*scale,lower+q*profile.x*scale,lower+p*profile.x*scale,
                        previous.y<-.53f || i%5==0 ? Ink.Amber : Ink.Gold);
                }
                previous = new Vector3(profile.x,profile.y,0f);
            }
            Glass(crown+Vector3.down*.70f*scale,.11f*scale,.18f*scale,Ink.Gold);
        }

        private Mesh MakeBells()
        {
            Cord(Vector3.down*.2f,Vector3.up*3.48f,.136f,Ink.Timber);
            Cord(new Vector3(0,3.2f,0),new Vector3(1.14f,3.2f,0),.105f,Ink.Pine);
            Cord(new Vector3(0,2.52f,0),new Vector3(.68f,3.2f,0),.086f,Ink.Holly);
            Cord(new Vector3(.96f,3.2f,0),new Vector3(.96f,2.82f,0),.08f,Ink.Cranberry);
            Bell(new Vector3(.96f,2.82f,0),1.08f);
            Star(new Vector3(0,3.56f,0),.26f,0);
            return Finish("Yule bell and evergreen bracket");
        }
    }
}
