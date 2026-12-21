using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.XR.Interaction.Toolkit.Interactors.Visuals;

namespace Battleheart
{
    // The line itself is the XRInteractorLineVisual from RokidController.
    // Feed it the winning game hit, including UI without colliders.
    internal sealed class RokidRayVisual : MonoBehaviour, ILineRenderable
    {
        const int Segments=32;
        const int Beam=Segments*2;
        Transform eye;
        Vector3 start,end;
        bool validHit;
        GameObject root;
        Material material;
        Mesh mesh;
        readonly Vector3[] vertices=new Vector3[Beam];
        readonly Vector2[] circle=new Vector2[Segments];
        readonly Color32[] colors=new Color32[Beam];
        bool lastPressed;

        internal Vector3 Position => root.transform.position;
        internal bool Visible => root && root.activeSelf;

        internal static RokidRayVisual Create(Camera view)
        {
            var instance=Instantiate(Resources.Load<GameObject>("RokidSdkRay"));
            var beam=instance.AddComponent<RokidRayVisual>();
            beam.Initialize(view);
            return beam;
        }

        void Initialize(Camera view)
        {
            eye=view.transform;
            root=new GameObject("Station Pro cursor",typeof(MeshFilter),typeof(MeshRenderer));
            root.layer=LayerMask.NameToLayer("Ignore Raycast");
            root.SetActive(false);
            transform.SetParent(root.transform,false);
            gameObject.layer=root.layer;
            gameObject.SetActive(true);
            // Reuse the game's stereo, unlit, feathered ribbon pass. It reads
            // vertex colour and UV.y, alpha blends and never writes depth.
            material=new Material(Resources.Load<Shader>("PlayerSpellGuide")) { renderQueue=3020 };
            material.SetFloat("_Part",1f);
            var renderer=root.GetComponent<MeshRenderer>();
            renderer.sharedMaterial=material;
            // The sample's built-in particle material is replaced with our URP
            // stereo pass; preserve the SDK width curve, gradient and blending.
            GetComponent<LineRenderer>().sharedMaterial=material;
            Debug.Log($"ROKID_SDK_RAY active={GetComponent<XRInteractorLineVisual>().enabled}");
            renderer.shadowCastingMode=ShadowCastingMode.Off;
            renderer.receiveShadows=false;
            renderer.allowOcclusionWhenDynamic=false;
            mesh=new Mesh { name="Rokid pointer" };
            mesh.MarkDynamic();
            root.GetComponent<MeshFilter>().sharedMesh=mesh;

            var uv=new Vector2[vertices.Length];
            var indices=new int[6*Segments];
            for (int i=0;i<Segments;i++)
            {
                float a=i*(2f*Mathf.PI/Segments);
                circle[i]=new Vector2(Mathf.Cos(a),Mathf.Sin(a));
            }
            for (int i=0;i<Segments;i++)
            {
                int a=2*i, b=i==Segments-1 ? 0 : a+2;
                int n=i*6;
                indices[n]=a; indices[n+1]=a+1; indices[n+2]=b;
                indices[n+3]=b; indices[n+4]=a+1; indices[n+5]=b+1;
            }
            for (int i=1;i<uv.Length;i+=2) uv[i]=Vector2.up;
            mesh.vertices=vertices;
            mesh.uv=uv;
            mesh.triangles=indices;
            Tint(false);
        }

        void Tint(bool pressed)
        {
            lastPressed=pressed;
            Color32 ink=pressed ? new Color32(255,165,28,255) : new Color32(64,245,255,255);
            for (int i=0;i<Beam;i++) colors[i]=ink;
            mesh.colors32=colors;
        }

        internal void Show(Ray ray,Vector3 target,bool pressed,int handSide)
        {
            var toTarget=target-eye.position;
            float depth=toTarget.magnitude;
            if (!float.IsFinite(depth) || depth<.05f || Vector3.Dot(toTarget,eye.forward)<=0f)
            {
                Hide();
                return;
            }
            var axis=toTarget/depth;
            var right=Vector3.Cross(eye.up,axis).normalized;
            var up=Vector3.Cross(axis,right);
            var center=target-axis*Mathf.Min(.008f,depth*.007f);
            root.transform.position=center;
            float radius=Mathf.Clamp(depth*(pressed ? .0065f : .008f),.003f,.014f);
            for (int i=0;i<Segments;i++)
            {
                var rim=(right*circle[i].x+up*circle[i].y)*radius;
                vertices[2*i]=rim*.54f;
                vertices[2*i+1]=rim;
            }

            var source=ray.origin-eye.position;
            float along=Vector3.Dot(source,axis);
            var lateral=source-axis*along;
            // A rotation-only remote may shoot from the eye itself. Give a
            // nearly end-on beam a visible tail below and beside the target.
            if (!float.IsFinite(source.sqrMagnitude) || along<.12f || along>=depth ||
                lateral.sqrMagnitude<.08f*.08f*along*along)
            {
                along=Mathf.Min(.48f,depth*.62f);
                lateral=(right*(handSide==0 ? -.16f : .16f)-up*.23f)*along;
                source=axis*along+lateral;
            }
            var direction=lateral.normalized;
            start=eye.position+source;
            end=center+direction*radius;
            validHit=pressed;
            mesh.vertices=vertices;
            mesh.RecalculateBounds();
            if (lastPressed!=pressed) Tint(pressed);
            if (!Visible) root.SetActive(true);
        }

        public bool GetLinePoints(ref Vector3[] points,out int count)
        {
            if (points==null || points.Length<2) points=new Vector3[2];
            points[0]=start;
            points[1]=end;
            count=2;
            return Visible;
        }

        public bool TryGetHitInfo(out Vector3 point,out Vector3 normal,out int index,out bool valid)
        {
            point=end;
            normal=(start-end).normalized;
            index=1;
            valid=validHit;
            return Visible;
        }

        internal void Hide()
        {
            if (Visible) root.SetActive(false);
        }

        internal void Dispose()
        {
            Hide();
            if (root) Object.Destroy(root);
            if (mesh) Object.Destroy(mesh);
            if (material) Object.Destroy(material);
        }
    }
}
