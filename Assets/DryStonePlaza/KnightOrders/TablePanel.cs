using UnityEngine;

namespace Battleheart
{
    // XY stays in panel coordinates. Measure approach and release along the
    // panel normal in metres, independently of the board's current zoom.
    internal struct FingerStroke
    {
        bool armed;
        Vector3 previous, armedAt;
        double sampledAt;

        internal float Contact(Transform panel,bool tracked,Vector3 position,bool remote,out Vector3 hit)
        {
            hit=default;
            double now=Time.unscaledTimeAsDouble;
            if (remote && now-sampledAt>.10) armed=false;
            if (!tracked || !float.IsFinite(position.sqrMagnitude))
            {
                // Bridge a brief missing joint sample. A stale tip must first
                // come back in front of the button before it can press again.
                if (!remote) armed=false;
                return float.PositiveInfinity;
            }
            sampledAt=now;
            var local=panel.InverseTransformPoint(position);
            local.z=Vector3.Dot(position-panel.position,panel.forward);
            float contact=remote ? -.010f : -.002f;
            float fraction=float.PositiveInfinity;
            if (armed && previous.z<contact && local.z>=contact)
            {
                armed=false;
                // Idle fingers must not press an icon that moves into them.
                if (!remote || (local.z<.075f && Vector3.Dot(position-armedAt,panel.forward)>.003f))
                {
                    fraction=(contact-previous.z)/(local.z-previous.z);
                    hit=Vector3.Lerp(previous,local,fraction);
                }
            }
            if (local.z<(remote ? -.019f : -.012f))
            {
                armed=true;
                armedAt=position;
            }
            previous=local;
            return fraction;
        }
    }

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

        readonly FingerStroke[] fingers=new FingerStroke[2];

        int Poke(int side,bool tracked,Vector3 position,bool remote)
        {
            float fraction=fingers[side].Contact(transform,tracked,position,remote,out var p);
            if (!float.IsFinite(fraction)) return None;
            int action=Hit(p);
            if (!remote || action!=None) return action;
            // Allow a 5 mm miss at an outer edge. Never guess between adjacent
            // difficulty options or between a difficulty and the start button.
            for (int i=0;i<4;i++)
            {
                var axis=i<2 ? transform.right : transform.up;
                int candidate=Hit(p+transform.InverseTransformVector(axis*((i%2==0) ? .005f : -.005f)));
                if (candidate==None) continue;
                if (action!=None && action!=candidate) return None;
                action=candidate;
            }
            return action;
        }

        int FingerAction(PointerFrame frame)
        {
            int left=Poke(0,(frame.trackedTips&1)!=0,frame.leftIndexTip,frame.remote);
            int right=Poke(1,(frame.trackedTips&2)!=0,frame.rightIndexTip,frame.remote);
            return left!=None ? left : right;
        }

        internal void ResetPokes() => fingers[0]=fingers[1]=default;

        // Sample once before the controller path, even if there is no valid ray.
        internal bool TryPoke(PointerFrame frame)
        {
            if (!frame.remote || !Interactive) return false;
            int action=FingerAction(frame);
            if (action==None) return false;
            focus=action;
            Activate(action);
            return true;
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
            int action=frame.remote ? None : FingerAction(frame);
            if (action==None && (frame.pinchEdges!=0 || pressed)) action=focus;
            if (Interactive && action!=None) Activate(action);
            return action!=None || HoverDepth>0f;
        }
    }
}
