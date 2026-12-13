using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Battleheart
{
    // Solid silhouettes supplement the much softer particle prefabs on a passthrough display.
    // Each active effect draws one mesh in board units, including when the table is resized.
    internal sealed class SpellAccent : MonoBehaviour
    {
        internal const float FlightTime = .40f;
        static readonly Color Gold = new(1f,.56f,.065f,.96f);
        static readonly Color Light = new(1f,.93f,.50f,1f);
        readonly List<Vector3> points = new(400);
        readonly List<Color> colors = new(400);
        readonly List<int> indices = new(400);
        PlayerSpell kind;
        Mesh mesh;
        Material ink;
        Transform eye;
        double started;
        Vector3 launchOffset;
        float radius = .95f, height = 1f;

        internal static SpellAccent Create(Transform board, PlayerSpell kind, UnitHealth wearer = null, Transform effect = null)
        {
            var root = new GameObject(kind + " accent", typeof(MeshFilter), typeof(MeshRenderer));
            root.transform.SetParent(board, false);
            var a = root.AddComponent<SpellAccent>();
            a.kind = kind;
            a.eye = Camera.main.transform;
            a.mesh = new Mesh { name = root.name };
            a.mesh.MarkDynamic();
            root.GetComponent<MeshFilter>().sharedMesh = a.mesh;
            var renderer = root.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = a.ink = new Material(Resources.Load<Shader>("SpellAccent"));
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            if (wearer)
            {
                root.transform.position = wearer.transform.position;
                root.transform.SetParent(effect,true);
                var capsule = wearer.GetComponent<CapsuleCollider>();
                if (capsule)
                {
                    float scale = capsule.transform.lossyScale.x / board.lossyScale.x;
                    a.radius = Mathf.Max(.94f, capsule.radius * scale + .37f);
                    a.height = Mathf.Clamp(capsule.height * scale * .48f,.85f,1.45f);
                }
            }
            return a;
        }

        internal void Launch(Vector3 hand, Vector3 destination)
        {
            transform.position = destination;
            launchOffset = transform.InverseTransformPoint(hand);
            gameObject.SetActive(true);
            started = Time.timeAsDouble;
            LateUpdate();
        }

        void OnEnable() => started = Time.timeAsDouble;

        void Tri(Vector3 a,Vector3 b,Vector3 c, Color color)
        {
            int i = points.Count;
            points.Add(a); points.Add(b); points.Add(c);
            colors.Add(color); colors.Add(color); colors.Add(color);
            indices.Add(i); indices.Add(i+1); indices.Add(i+2);
        }

        void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color color)
        {
            Tri(a,b,c,color);
            Tri(a,c,d,color);
        }

        void LateUpdate()
        {
            if (!eye) return;
            float t = (float)(Time.timeAsDouble-started);
            points.Clear(); colors.Clear(); indices.Clear();
            var right = transform.InverseTransformDirection(eye.right);
            var up = transform.InverseTransformDirection(eye.up);
            switch (kind)
            {
                case PlayerSpell.Ward: Orbit(t); break;
                case PlayerSpell.Rally: Rally(t,right,up); break;
                case PlayerSpell.Flame:
                    if (t >= FlightTime+.30f) { gameObject.SetActive(false); return; }
                    Fire(t,right,up);
                    break;
            }
            mesh.Clear();
            mesh.SetVertices(points);
            mesh.SetColors(colors);
            mesh.SetTriangles(indices,0);
        }

        void Orbit(float t)
        {
            for (int i=0; i<3; i++)
            {
                float angle = t*2.4f + i*(2f*Mathf.PI/3f);
                var outward = new Vector3(Mathf.Sin(angle),0,Mathf.Cos(angle));
                var center = outward*radius + Vector3.up*(height+.085f*Mathf.Sin(2f*angle));
                var x = Vector3.Cross(Vector3.up,outward)*.235f;
                var y = (Vector3.up-outward*.36f)*.275f;
                Plate(center,x,y,Gold);
                Plate(center,x*.77f,y*.78f,new Color(.028f,.29f,.73f,1f));
                Quad(center-y*.52f,center+x*.26f,center+y*.56f,center-x*.26f,Light);
            }
        }

        void Plate(Vector3 p,Vector3 x,Vector3 y,Color c)
        {
            Quad(p-x+y*.66f,p+y,p-y*1.08f,p-x-y*.32f,c);
            Quad(p+x+y*.66f,p+y,p-y*1.08f,p+x-y*.32f,c);
        }

        void Rally(float t,Vector3 right,Vector3 up)
        {
            var side = Vector3.ProjectOnPlane(right,Vector3.up).normalized;
            for (int i=0;i<3;i++)
            {
                float f = Mathf.Repeat(t*.84f+i/3f,1f);
                var color = Color.Lerp(Gold,Light,f);
                color.a = Mathf.Clamp01(Mathf.Sin(f*Mathf.PI)*1.8f);
                var p = side*radius+Vector3.up*(.32f+f*height*1.54f);
                var x = right*.225f;
                var y = up*.15f;
                Quad(p-x,p+y,p+y*.24f,p-x-y*.76f,color);
                Quad(p+x,p+y,p+y*.24f,p+x-y*.76f,color);
            }
        }

        Vector3 Path(float f) => launchOffset*(1f-f)+Vector3.up*(3.2f*f*(1f-f)+.25f*f);

        void Fire(float t,Vector3 right,Vector3 up)
        {
            float f = Mathf.Min(1,t/FlightTime);
            var p = Path(f);
            float impact = Mathf.Clamp01((t-FlightTime)/.30f);
            var orange = new Color(1f,.115f,.012f,1f-impact);
            var yellow = new Color(1f,.72f,.08f,1f-impact);
            if (f<1)
            {
                var trail = Path(Mathf.Max(0,f-.26f));
                Tri(trail,p-right*.29f,p+right*.29f,orange);
                Tri(trail,p-right*.13f,p+right*.13f,yellow);
            }
            for(int i=0;i<24;i++)
            {
                float a = i*(Mathf.PI/12f), b = (i+1)*(Mathf.PI/12f);
                var u = right*Mathf.Cos(a)+up*Mathf.Sin(a);
                var v = right*Mathf.Cos(b)+up*Mathf.Sin(b);
                float size = .35f*(1f+impact);
                Tri(p,p+u*size,p+v*size,orange);
                Tri(p,p+u*size*.73f,p+v*size*.73f,yellow);
                Tri(p,p+u*size*.44f,p+v*size*.44f,new Color(1f,.98f,.69f,1f-impact));
                if (impact<=0) continue;
                var x = new Vector3(Mathf.Cos(a),0,Mathf.Sin(a));
                var y = new Vector3(Mathf.Cos(b),0,Mathf.Sin(b));
                float r = Mathf.Lerp(.4f,PlayerSpellBook.Radius,Mathf.Sqrt(impact));
                Quad(x*r,y*r,y*(r-.12f),x*(r-.12f),yellow);
            }
        }
        void OnDestroy() { Destroy(mesh); Destroy(ink); }
    }
}
