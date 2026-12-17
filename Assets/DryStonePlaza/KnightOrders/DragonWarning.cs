using UnityEngine;
using UnityEngine.Rendering;

namespace Battleheart
{
    // Both the shader and the hit test use the same frozen board-space footprint.
    internal sealed class DragonWarning : MonoBehaviour
    {
        Material material;
        KnightOrders orders;
        MeshFilter filter;
        Mesh plane;
        MeshCollider floor;
        Vector3 origin, forward;
        float radius, cosine;
        static readonly int Progress=Shader.PropertyToID("_Progress");

        internal static DragonWarning Create(KnightOrders orders)
        {
            var go=new GameObject("Dragon forecast");
            go.transform.SetParent(orders.Board,false);
            var shape=go.AddComponent<DragonWarning>();
            shape.orders=orders;
            foreach(var surface in orders.Board.GetComponentsInChildren<MeshCollider>())
                if(orders.IsFloor(surface)){shape.floor=surface;break;}
            var mesh=shape.plane=new Mesh {name="Forecast plane"};
            mesh.vertices=new[]{new Vector3(-1,0,-1),new Vector3(-1,0,1),new Vector3(1,0,1),new Vector3(1,0,-1)};
            mesh.triangles=new[]{0,1,2,0,2,3};
            shape.filter=go.AddComponent<MeshFilter>();
            var renderer=go.AddComponent<MeshRenderer>();
            renderer.shadowCastingMode=ShadowCastingMode.Off;
            renderer.receiveShadows=false;
            renderer.sharedMaterial=shape.material=new Material(Resources.Load<Shader>("DragonWarning"));
            shape.Hide();
            return shape;
        }

        internal void Show(Vector3 point,Vector3 direction,float reach,float halfAngle,bool fear=false)
        {
            material.SetFloat("_Fear",fear?1f:0f);
            origin=point;forward=direction;radius=reach;
            cosine=Mathf.Cos(halfAngle*Mathf.Deg2Rad);
            // Use the camp silhouette at the edge. Keep small central markers
            // on tight quads so a volley doesn't shade the entire board three times.
            if(floor && floor.sharedMesh && (cosine>0 || !FitsOnBoard(point,reach))){
                filter.sharedMesh=floor.sharedMesh;
                transform.SetParent(floor.transform,false);
                transform.localPosition=Vector3.up*.039f;
                transform.localRotation=Quaternion.identity;
                transform.localScale=Vector3.one;
            }else{
                filter.sharedMesh=plane;
                transform.SetParent(orders.Board,false);
                transform.localPosition=point+Vector3.up*.039f;
                transform.localRotation=Quaternion.LookRotation(direction);
                transform.localScale=Vector3.one*(reach+.07f);
            }
            var local=Matrix4x4.TRS(point,Quaternion.LookRotation(direction),Vector3.one).inverse;
            material.SetMatrix("_ToMark",local*orders.Board.worldToLocalMatrix*transform.localToWorldMatrix);
            material.SetVector("_Bounds",new Vector4(reach,cosine,Mathf.Sin(halfAngle*Mathf.Deg2Rad),reach+.07f));
            gameObject.SetActive(true);
            Draw(0);
        }

        bool FitsOnBoard(Vector3 p,float r)
        {
            for(int x=-1;x<=1;x+=2)
                for(int z=-1;z<=1;z+=2)
                    if(!orders.Surface(p+new Vector3(x*r,0,z*r),out _))return false;
            return true;
        }

        internal bool Contains(Vector3 point)
        {
            var delta=point-origin;delta.y=0;
            float d=delta.magnitude;
            return d<=radius && (cosine<0 || Vector3.Dot(delta,forward)>=cosine*d);
        }
        internal void Draw(float t)=>material.SetFloat(Progress,Mathf.Clamp01(t));
        internal void Hide()=>gameObject.SetActive(false);
        void OnDestroy(){Destroy(material);Destroy(plane);}
    }
}