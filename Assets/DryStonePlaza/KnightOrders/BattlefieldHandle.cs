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
        internal System.Func<bool> OnReleased;
        internal bool Snapped { get; set; }
        internal float HoverDepth { get; private set; }
        internal float DragDepth => mouseDepth;
        const float MinScale=KnightPointer.TableScale*.75f, MaxScale=KnightPointer.TableScale*1.25f;
        const float MinSpan=.04f;
        bool rebase;
        Color gripColor;
        float startSpan, startScale, mouseDepth;
        Vector3 previousHand, grabLocal, grabWorld;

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
            brass.color=new Color(1f,.75f,.36f);
            brass.SetFloat("_Metallic",.25f);
            brass.SetFloat("_Smoothness",.64f);
            // Keep the grip legible in shadow when the board turns on an optical display.
            var unlit=Shader.Find("Universal Render Pipeline/Unlit");
            grip=new Material(unlit ? unlit : shader);
            SetGripColor(false);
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
        static readonly Color RestColor=PlazaHealthDisplay.FocusColor;
        static readonly Color HoverColor=new Color(1f,.97f,.84f);
        static readonly Color HeldColor=new Color(.32f,1f,.95f);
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

        internal bool NearGrip(Vector3 point) =>
            (pickArea.ClosestPoint(point)-point).sqrMagnitude<=.021f*.021f;

        internal bool Step(PointerFrame frame,float nearest,Vector3 eye)
        {
            // A missed tip sample must not turn a two-hand pinch into a one-hand move.
            if (Held && frame.awaitingHand && (held & (1<<frame.owner))!=0)
            {
                rebase=true;
                return true;
            }
            bool direct=frame.remote && frame.handSide>=0;
            RaycastHit hit=default;
            bool looking=direct ? NearGrip(frame.hand) : pickArea.Raycast(frame.ray,out hit,nearest);
            HoverDepth=looking ? hit.distance : 0f;
            int previous=held;
            int joining=(previous!=0 || looking) ? frame.pinchEdges : 0;
            held=(previous|joining)&frame.pinches;
            SetGripColor(looking);
            if (held==0)
            {
                // Only a real button/finger release can place the table.
                // Focus loss and interrupted tracking go through Cancel().
                if (previous!=0 && OnReleased!=null) Snapped=OnReleased();
                return previous!=0 || looking;
            }
            if (previous==0)
            {
                Snapped=false;
                grabWorld=direct ? frame.hand : hit.point;
                grabLocal=board.InverseTransformPoint(grabWorld);
                mouseDepth=hit.distance;
            }
            bool changed=held!=previous || rebase;
            rebase=false;
            float scale=board.localScale.x;
            if (held==3)
            {
                float span=Vector3.Distance(frame.leftHand,frame.rightHand);
                if (changed || startSpan<MinSpan)
                {
                    startSpan=span;
                    startScale=scale;
                    return true;
                }
                // Measure from the start of this pinch, even after reaching either limit.
                scale=Mathf.Clamp(startScale*span/startSpan,MinScale,MaxScale);
            }
            else
            {
                var hand=direct ? frame.hand : (frame.mouse || frame.remote) ? frame.ray.GetPoint(mouseDepth) : held==1 ? frame.leftHand : frame.rightHand;
                if (!changed) grabWorld+=hand-previousHand;
                previousHand=hand;
                if (changed) return true;
            }
            Place(eye,scale);
            return true;
        }

        internal void Zoom(int step)
        {
            if (Held || step==0) return;
            float scale=Mathf.Clamp(board.localScale.x+step*KnightPointer.TableScale*.05f,MinScale,MaxScale);
            if (Mathf.Approximately(board.localScale.x,scale)) return;
            float bottom=RokidTablePlanes.Bottom(board).y;
            Vector3 pivot=transform.position;
            board.localScale=Vector3.one*scale;
            board.position+=pivot-transform.position;
            if (Snapped) board.position+=Vector3.up*(bottom-RokidTablePlanes.Bottom(board).y);
            Physics.SyncTransforms();
        }

        void Place(Vector3 eye,float scale)
        {
            bool resized=!Mathf.Approximately(board.localScale.x,scale);
            if (resized) board.localScale=Vector3.one*scale;
            // Face the grip's centre towards the viewer, even when holding an end.
            // Below the head the horizontal bearing is unstable, so keep the last yaw.
            var grip=grabWorld+board.TransformVector(transform.localPosition-grabLocal);
            var forward=Vector3.ProjectOnPlane(grip-eye,Vector3.up);
            var rotation=board.rotation;
            if (forward.sqrMagnitude>.09f*.09f)
            {
                var target=Quaternion.LookRotation(forward,Vector3.up);
                float dt=Mathf.Min(Time.unscaledDeltaTime,.05f);
                float turn=Quaternion.Angle(rotation,target)*(1f-Mathf.Exp(-24f*dt));
                rotation=Quaternion.RotateTowards(rotation,target,Mathf.Min(turn,240f*dt));
            }
            // Rotate and scale about the actual pick, keeping it under the same hand.
            var position=grabWorld-rotation*Vector3.Scale(grabLocal,board.lossyScale);
            if (!resized && position==board.position && rotation==board.rotation) return;
            board.SetPositionAndRotation(position,rotation);
            Physics.SyncTransforms();
        }
        void SetGripColor(bool looking)
        {
            var color=Held ? HeldColor : looking ? HoverColor : RestColor;
            if (gripColor==color) return;
            gripColor=color;
            grip.color=color;
        }
        internal void Cancel()
        {
            HoverDepth=0f;
            held=0;
            rebase=false;
            SetGripColor(false);
        }
        void OnDestroy()
        {
            Destroy(grip);
            Destroy(brass);
        }
    }
}
