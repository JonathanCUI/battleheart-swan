using UnityEngine;
using UnityEngine.Rendering;

namespace Battleheart
{
    internal sealed class ShieldWallVisual : MonoBehaviour
    {
        UnitHealth wearer;
        Mesh shield;
        Material bronze, enamel;
        readonly Transform[] plates=new Transform[3];
        double started;

        internal static ShieldWallVisual Create(UnitHealth wearer,Transform board)
        {
            var root=new GameObject("Shield wall orbit");
            root.transform.SetParent(board,false);
            var orbit=root.AddComponent<ShieldWallVisual>();
            orbit.wearer=wearer;
            orbit.Build();
            return orbit;
        }

        void Build()
        {
            // Each buckler has a raised enamel face and a bevelled bronze border.
            Vector2[] outline={new(-.25f,.19f),new(0,.26f),new(.25f,.19f),new(.22f,-.06f),new(.13f,-.20f),new(0,-.30f),new(-.13f,-.20f),new(-.22f,-.06f)};
            int n=outline.Length;
            var verts=new Vector3[n*2+2];
            var border=new int[n*9];
            var face=new int[n*3];
            for (int i=0;i<n;i++)
            {
                int j=(i+1)%n;
                verts[i]=outline[i];
                verts[n+i]=new Vector3(outline[i].x*.78f,outline[i].y*.78f,.045f);
                int k=i*9;
                border[k]=i; border[k+1]=n+i; border[k+2]=j;
                border[k+3]=j; border[k+4]=n+i; border[k+5]=n+j;
                border[k+6]=i; border[k+7]=j; border[k+8]=n*2+1;
                face[i*3]=n+i; face[i*3+1]=n*2; face[i*3+2]=n+j;
            }
            verts[n*2]=new Vector3(0,.035f,.13f);
            verts[n*2+1]=Vector3.back*.04f;
            shield=new Mesh{name="Shield wall buckler",vertices=verts,subMeshCount=2};
            shield.SetTriangles(border,0);
            shield.SetTriangles(face,1);
            shield.RecalculateNormals();
            shield.RecalculateBounds();
            var shader=Shader.Find("Universal Render Pipeline/Lit");
            bronze=new Material(shader){color=new Color(.99f,.71f,.29f)};
            enamel=new Material(shader){color=new Color(.20f,.67f,.91f)};
            for (int i=0;i<plates.Length;i++)
            {
                var plate=new GameObject("Buckler",typeof(MeshFilter),typeof(MeshRenderer));
                plates[i]=plate.transform;
                plates[i].SetParent(transform,false);
                plate.GetComponent<MeshFilter>().sharedMesh=shield;
                var skin=plate.GetComponent<MeshRenderer>();
                skin.sharedMaterials=new[]{bronze,enamel};
                skin.shadowCastingMode=ShadowCastingMode.Off;
                skin.receiveShadows=false;
            }
        }
        internal void Show()
        {
            started=Time.timeAsDouble;
            gameObject.SetActive(true);
            LateUpdate();
        }
        void LateUpdate()
        {
            if (!wearer || !wearer.isActiveAndEnabled || !wearer.Shielded) { gameObject.SetActive(false); return; }
            transform.position=wearer.transform.position;
            float phase=(float)(Time.timeAsDouble-started)*2.3f;
            for (int i=0;i<plates.Length;i++)
            {
                float a=phase+i*(Mathf.PI*2f/plates.Length);
                var outward=new Vector3(Mathf.Sin(a),0,Mathf.Cos(a));
                plates[i].localPosition=outward*.84f + Vector3.up*(1.06f+.09f*Mathf.Sin(a*2f));
                plates[i].localRotation=Quaternion.LookRotation(outward,Vector3.up);
            }
        }
        void OnDestroy() { Destroy(shield); Destroy(bronze); Destroy(enamel); }
    }
}
