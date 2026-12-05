using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Battleheart
{
    public sealed class KnightRouteLine : MonoBehaviour
    {
        const float ReleaseDuration=.20f;
        const float StartRadius=.14f, EndRadius=.27f, HalfWidth=.062f;
        static readonly int Ink=Shader.PropertyToID("_Ink"), Style=Shader.PropertyToID("_Style");
        static readonly int StartDisc=Shader.PropertyToID("_StartDisc"), EndDisc=Shader.PropertyToID("_EndDisc");
        static readonly Color MoveGreen=new Color(.32f,.88f,.50f);
        static readonly Color HealGreen=new Color(.49f,1f,.64f);
        static readonly Color AttackRed=new Color(.89f,.46f,.42f);
        readonly List<Vector3> curve=new List<Vector3>(32);
        readonly List<Vector3> vertices=new List<Vector3>(256), growth=new List<Vector3>(256);
        readonly List<int> triangles=new List<int>(640);
        readonly List<Stroke> strokes=new List<Stroke>(3);
        Material material;
        Stroke live;
        internal MeshRenderer LiveRenderer => live?.renderer;

        sealed class Stroke
        {
            public Mesh mesh;
            public MeshRenderer renderer;
            public readonly MaterialPropertyBlock tint=new MaterialPropertyBlock();
            public Color ink;
            public double releasedAt;
        }

        Stroke Acquire()
        {
            foreach (var stroke in strokes)
                if (!stroke.renderer.enabled) return stroke;
            if (!material) material=new Material(Resources.Load<Shader>("OrderGuide"));
            var go=new GameObject("Order guide",typeof(MeshFilter),typeof(MeshRenderer));
            go.transform.SetParent(transform,false);
            var s=new Stroke { mesh=new Mesh {name="Order guide geometry"}, renderer=go.GetComponent<MeshRenderer>() };
            s.mesh.MarkDynamic();
            go.GetComponent<MeshFilter>().sharedMesh=s.mesh;
            s.renderer.sharedMaterial=material;
            s.renderer.shadowCastingMode=ShadowCastingMode.Off;
            s.renderer.receiveShadows=false;
            strokes.Add(s);
            return s;
        }

        static float Distance(Vector3 a, Vector3 b) => new Vector2(a.x-b.x,a.z-b.z).magnitude;

        void RoundCorners(Vector3 start, Vector3[] path, int next)
        {
            curve.Clear();
            curve.Add(start);
            for (int i = next; i < path.Length-1; i++)
            {
                var corner = path[i];
                var a = i == next ? start : path[i-1];
                var b = path[i+1];
                float before = Distance(a,corner), after = Distance(corner,b);
                float trim = Mathf.Min(.20f, .22f*Mathf.Min(before,after));
                if (trim < .01f) { curve.Add(corner); continue; }
                var entry = Vector3.Lerp(corner,a,trim/before);
                var exit = Vector3.Lerp(corner,b,trim/after);
                curve.Add(entry);
                curve.Add(.25f*entry + .5f*corner + .25f*exit);
                curve.Add(exit);
            }
            curve.Add(path[path.Length-1]);
        }

        internal void DrawStart(Vector3 start)
        {
            curve.Clear();
            curve.Add(start);
            Draw(false,MoveGreen);
        }

        internal void DrawTarget(Vector3 start,Vector3 end,bool healing)
        {
            curve.Clear();
            curve.Add(start);
            curve.Add(end);
            Draw(true,healing ? HealGreen : AttackRed);
        }

        internal void DrawGround(Vector3 start,Vector3[] path,Vector3 end)
        {
            if (path.Length<2)
            {
                curve.Clear();
                curve.Add(start);
                curve.Add(end);
            }
            else RoundCorners(start,path,1);
            curve[curve.Count-1]=end;
            Draw(false,MoveGreen);
        }

        // Positions and radial offsets are in board space. The shader widens each
        // edge about its local centre, leaving the route and endpoints anchored.
        void Draw(bool snapped,Color ink)
        {
            live??=Acquire();
            live.ink=ink;
            vertices.Clear();
            growth.Clear();
            triangles.Clear();
            // All pieces share one board plane so their circular boundaries meet in either eye.
            float planeY=curve[curve.Count-1].y+.004f;
            for (int i=0;i<curve.Count;i++)
                curve[i]=new Vector3(curve[i].x,planeY,curve[i].z);
            var start=curve[0];
            var end=curve[curve.Count-1];
            live.tint.SetVector(StartDisc,new Vector4(start.x,start.z,StartRadius,0));
            live.tint.SetVector(EndDisc,new Vector4(end.x,end.z,curve.Count>1 ? EndRadius : 0f,0));
            if (curve.Count>1)
            {
                AddStrip(HalfWidth);
                AddDisc(end,EndRadius,true,snapped);
            }
            AddDisc(start,StartRadius,false);
            var mesh=live.mesh;
            mesh.Clear();
            mesh.SetVertices(vertices);
            mesh.SetUVs(0,growth);
            mesh.SetTriangles(triangles,0);
            var bounds=mesh.bounds;
            bounds.Expand(.5f);
            mesh.bounds=bounds;
            SetStyle(live,snapped ? .88f : .43f,1f,0f);
            live.renderer.enabled=true;
        }

        static Vector3 Normal(Vector3 a,Vector3 b) => new Vector3(a.z-b.z,0,b.x-a.x).normalized;
        void AddStrip(float halfWidth)
        {
            Vector3 before=Normal(curve[0],curve[1]);
            for (int i=0;i<curve.Count;i++)
            {
                var after=i+1<curve.Count ? Normal(curve[i],curve[i+1]) : before;
                var side=(before+after).normalized;
                if (side.sqrMagnitude<.01f) side=after;
                var edge=side*(halfWidth/Mathf.Max(.55f,Vector3.Dot(side,after)));
                Vertex(curve[i]-edge,-edge,0);
                Vertex(curve[i]+edge,edge,0);
                if (i>0) Quad(2*i-2,2*i-1,2*i+1,2*i);
                before=after;
            }
        }

        void Vertex(Vector3 position,Vector3 radial,float kind)
        {
            vertices.Add(position);
            growth.Add(new Vector3(radial.x,radial.z,kind));
        }
        void Quad(int a,int b,int c,int d)
        {
            triangles.Add(a); triangles.Add(b); triangles.Add(c);
            triangles.Add(a); triangles.Add(c); triangles.Add(d);
        }

        static readonly Vector3[] DiscCorners=
        {
            new Vector3(-1,0,-1),new Vector3(-1,0,1),new Vector3(1,0,1),new Vector3(1,0,-1)
        };
        void AddDisc(Vector3 center,float radius,bool grow,bool atUnitFeet=false)
        {
            int first=vertices.Count;
            float kind=atUnitFeet ? 3 : grow ? 2 : 1;
            foreach (var corner in DiscCorners)
            {
                var edge=corner*radius;
                Vertex(center+edge,grow ? edge : Vector3.zero,kind);
            }
            Quad(first,first+1,first+2,first+3);
        }
        static void SetStyle(Stroke stroke,float lineAlpha,float dotAlpha,float expansion)
        {
            stroke.tint.SetColor(Ink,stroke.ink);
            stroke.tint.SetVector(Style,new Vector4(lineAlpha,dotAlpha,expansion,0f));
            stroke.renderer.SetPropertyBlock(stroke.tint);
        }

        internal void Confirm()
        {
            if (live==null) return;
            live.releasedAt=Time.unscaledTimeAsDouble;
            ApplyRelease(live,0f);
            live=null; // The frozen board-space mesh can fade while a new gesture is drawing.
        }
        static void ApplyRelease(Stroke s,float t)
        {
            float pop=Mathf.SmoothStep(0f,1f,Mathf.Clamp01(t/.25f));
            float fade=1f-Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(.18f,1f,t));
            SetStyle(s,fade,fade,.06f+.20f*pop);
        }
        void LateUpdate() => RefreshReleases(Time.unscaledTimeAsDouble);

        internal void RefreshReleases(double now)
        {
            foreach (var stroke in strokes)
            {
                if (stroke==live || !stroke.renderer.enabled) continue;
                float t=(float)((now-stroke.releasedAt)/ReleaseDuration);
                if (t>=1f) stroke.renderer.enabled=false;
                else ApplyRelease(stroke,t);
            }
        }
        public void Clear()
        {
            if (live==null) return;
            live.renderer.enabled=false;
            live=null;
        }
        internal void ClearAll()
        {
            live=null;
            foreach (var stroke in strokes) stroke.renderer.enabled=false;
        }
        void OnDisable() => ClearAll();
        void OnDestroy()
        {
            foreach (var stroke in strokes) Destroy(stroke.mesh);
            if (material) Destroy(material);
        }
    }
}
