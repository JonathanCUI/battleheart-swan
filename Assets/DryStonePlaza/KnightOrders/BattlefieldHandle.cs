using UnityEngine;

namespace Battleheart
{
    internal sealed class BattlefieldHandle : MonoBehaviour
    {
        Transform board;
        CapsuleCollider pickArea;
        Material brass,grip;
        int held;
        internal bool Held => held!=0;
        bool lit;
        float normalScale,previousSpan,mouseDepth;
        Vector3 previousHand,grabLocal;

        internal static BattlefieldHandle Create(Transform board)
        {
            var mount=new GameObject("Battlefield grip");
            mount.layer=LayerMask.NameToLayer("Ignore Raycast");
            mount.transform.SetParent(board,false);
            mount.transform.localPosition=new Vector3(0f,.25f,-10.6f);
            return mount.AddComponent<BattlefieldHandle>();
        }

        void Awake()
        {
            board=transform.parent;
            var shader=Shader.Find("Universal Render Pipeline/Lit");
            brass=new Material(shader);
            brass.color=new Color(.67f,.42f,.15f);
            brass.SetFloat("_Metallic",.55f);
            brass.SetFloat("_Smoothness",.64f);
            grip=new Material(shader);
            grip.color=RestColor;
            grip.SetFloat("_Smoothness",.32f);
            Cylinder("Brass shaft",0f,8.2f,.38f,brass);
            Cylinder("Wrapped grip",0f,5.9f,.46f,grip);
            foreach(float side in new[]{-1f,1f})
            {
                Cylinder("Grip collar",side*2.99f,.18f,.53f,brass);
                Cylinder("End cap",side*4.06f,.27f,.56f,brass);
            }
            pickArea=gameObject.AddComponent<CapsuleCollider>();
            pickArea.direction=0;
            pickArea.radius=.53f;
            pickArea.height=8.8f;
            pickArea.isTrigger=true;
        }
        static readonly Color RestColor=new Color(.19f,.13f,.085f);
        void Cylinder(string label,float x,float length,float diameter,Material material)
        {
            var part=GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            part.name=label;
            part.layer=gameObject.layer;
            part.GetComponent<Collider>().enabled=false;
            part.GetComponent<Renderer>().sharedMaterial=material;
            part.transform.SetParent(transform,false);
            part.transform.localPosition=Vector3.right*x;
            part.transform.localRotation=Quaternion.Euler(0,0,90f);
            part.transform.localScale=new Vector3(diameter,length*.5f,diameter);
        }

        internal bool Step(PointerFrame frame,float nearest)
        {
            bool looking=pickArea.Raycast(frame.ray,out var hit,nearest);
            int previous=held;
            int joining=(previous!=0 || looking) ? frame.pinchEdges : 0;
            held=(previous|joining)&frame.pinches;
            SetLight(looking || held!=0);
            if (held==0) return previous!=0 || looking;
            if (previous==0)
            {
                if (normalScale==0f) normalScale=board.localScale.x;
                grabLocal=board.InverseTransformPoint(hit.point);
                mouseDepth=hit.distance;
            }
            if (held==3)
            {
                float span=Vector3.Distance(frame.leftHand,frame.rightHand);
                if (held==previous && previousSpan>=.04f && span>=.04f)
                {
                    var anchor=board.TransformPoint(grabLocal);
                    float scale=Mathf.Clamp(board.localScale.x*span/previousSpan,normalScale*.5f,normalScale*2f);
                    if (!Mathf.Approximately(scale,board.localScale.x))
                    {
                        board.localScale=Vector3.one*scale;
                        board.position+=anchor-board.TransformPoint(grabLocal);
                        Physics.SyncTransforms();
                    }
                }
                previousSpan=span;
            }
            else
            {
                var hand=frame.mouse ? frame.ray.GetPoint(mouseDepth) : held==1 ? frame.leftHand : frame.rightHand;
                if (held==previous && hand!=previousHand)
                {
                    board.position+=hand-previousHand;
                    Physics.SyncTransforms();
                }
                previousHand=hand;
            }
            return true;
        }
        void SetLight(bool value)
        {
            if (lit==value) return;
            lit=value;
            grip.color=lit ? new Color(.78f,.57f,.26f) : RestColor;
        }
        internal void Cancel()
        {
            held=0;
            SetLight(false);
        }
        void OnDestroy()
        {
            Destroy(grip);
            Destroy(brass);
        }
    }
}
