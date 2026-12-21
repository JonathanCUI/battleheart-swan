using UnityEngine;

namespace Battleheart
{
    // World-space menu input. A fingertip crossing takes priority over gaze + pinch.
    internal abstract class TablePanel : MonoBehaviour
    {
        protected const int None=-1;
        protected int focus=None;
        protected bool closing;
        internal abstract bool Interactive { get; }
        internal float HoverDepth { get; private set; }
        protected abstract int Hit(Vector3 local);
        protected abstract void Activate(int action);

        struct Finger { public bool armed; public Vector3 previous; }
        readonly Finger[] fingers=new Finger[2];

        int Poke(int side,bool tracked,Vector3 position)
        {
            ref var finger=ref fingers[side];
            if (!tracked) { finger=default; return None; }
            var p=transform.InverseTransformPoint(position);
            p.z=Vector3.Dot(position-transform.position,transform.forward);
            int touch=None;
            if (finger.armed && finger.previous.z<-.002f && p.z>=-.002f)
            {
                float fraction=(-.002f-finger.previous.z)/(p.z-finger.previous.z);
                touch=Hit(Vector3.Lerp(finger.previous,p,fraction));
                finger.armed=false;
            }
            if (p.z<-.012f) finger.armed=true;
            finger.previous=p;
            return touch;
        }

        internal bool TryGrab(Vector3 contact)
        {
            if (!Interactive || Mathf.Abs(Vector3.Dot(contact-transform.position,transform.forward))>.032f)
                return false;
            int action=Hit(transform.InverseTransformPoint(contact));
            if (action==None) return false;
            Activate(action);
            return true;
        }

        internal bool Step(PointerFrame frame,bool pressed)
        {
            var plane=new Plane(transform.forward,transform.position);
            bool hit=plane.Raycast(frame.ray,out float distance);
            var point=frame.ray.GetPoint(distance);
            var local=transform.InverseTransformPoint(point);
            HoverDepth=hit && ((RectTransform)transform).rect.Contains(local) ? distance : 0f;
            if (closing) return true;
            focus=hit ? Hit(local) : None;
            int left=Poke(0,(frame.trackedTips&1)!=0,frame.leftIndexTip);
            int right=Poke(1,(frame.trackedTips&2)!=0,frame.rightIndexTip);
            int action=left!=None ? left : right;
            if (action==None && (frame.pinchEdges!=0 || pressed)) action=focus;
            if (Interactive && action!=None) Activate(action);
            return action!=None || HoverDepth>0f;
        }
    }
}
