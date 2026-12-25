using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR.Hands;

namespace Battleheart
{
    // Each hand owns its own contact. Losing one must never release the other
    // or transfer an in-progress grab to a newly tracked hand.
    internal sealed class RokidHandInput
    {
        const double ArmDelay=.08, EdgeDelay=.025, MaxGap=.20;
        const float CloseDistance=.022f, OpenDistance=.034f;

        struct Contact
        {
            public bool seen, armed, closed, pressed;
            public double lastTime, changedAt;
            public Vector3 point;
        }

        readonly Contact[] contacts=new Contact[2];
        readonly List<XRHandSubsystem> subsystems=new List<XRHandSubsystem>();
        XRHandSubsystem hands;
        double nextScan;

        internal void Clear() => contacts[0]=contacts[1]=default;

        // The return value describes the filtered grab only. A fingertip can
        // already be usable while the grab is arming or the thumb is hidden.
        internal bool TryRead(Camera view,int side,out Vector3 world,out bool pressed,out Vector3 tip,out bool canPoke)
        {
            tip=default;
            canPoke=false;
            double now=Time.unscaledTimeAsDouble;
            if (hands==null || !hands.running)
            {
                Clear();
                if (now>=nextScan)
                {
                    nextScan=now+.35;
                    SubsystemManager.GetSubsystems(subsystems);
                    foreach (var subsystem in subsystems)
                        if (subsystem.running) { hands=subsystem; break; }
                }
            }
            if (view && hands!=null && hands.running && (side==0 || side==1))
            {
                var updated=side==0 ? XRHandSubsystem.UpdateSuccessFlags.LeftHandJoints :
                    XRHandSubsystem.UpdateSuccessFlags.RightHandJoints;
                var hand=side==0 ? hands.leftHand : hands.rightHand;
                if ((hands.updateSuccessFlags&updated)!=0 && hand.isTracked &&
                    hand.GetJoint(XRHandJointID.IndexTip).TryGetPose(out var index) &&
                    !IsFist(hand,index.position))
                {
                    // Joint positions are relative to the tracking origin, not the head.
                    var space=view.transform.parent;
                    tip=space ? space.TransformPoint(index.position) : index.position;
                    bool hasThumb=hand.GetJoint(XRHandJointID.ThumbTip).TryGetPose(out var thumb);
                    float gap=hasThumb ? Vector3.Distance(index.position,thumb.position) : float.NaN;
                    // Veto a closing pinch immediately. A visible thumb joint
                    // can still indicate a pinch when its tip disappears.
                    bool pinching=hasThumb ? gap<OpenDistance :
                        hand.GetJoint(XRHandJointID.ThumbDistal).TryGetPose(out var distal) &&
                        Vector3.Distance(index.position,distal.position)<OpenDistance;
                    canPoke=float.IsFinite(tip.sqrMagnitude) && !pinching &&
                        IndexExtended(hand,index.position);
                    if (hasThumb)
                    {
                        var point=(index.position+thumb.position)*.5f;
                        if (space) point=space.TransformPoint(point);
                        return Filter(point,gap,side,now,out world,out pressed);
                    }
                }
            }
            return Filter(default,float.NaN,side,now,out world,out pressed);
        }

        static bool IndexExtended(XRHand hand,Vector3 tip)
        {
            if (!hand.GetJoint(XRHandJointID.IndexProximal).TryGetPose(out var knuckle)) return false;
            if (hand.GetJoint(XRHandJointID.IndexIntermediate).TryGetPose(out var joint))
            {
                var first=joint.position-knuckle.position;
                var rest=tip-joint.position;
                // Allow a relaxed bend of up to 60 degrees, independent of hand size.
                return Vector3.Dot(first,rest)>.5f*first.magnitude*rest.magnitude;
            }
            // Some providers can lose the middle joint behind the fingertip.
            return hand.GetJoint(XRHandJointID.Wrist).TryGetPose(out var wrist) &&
                (tip-wrist.position).sqrMagnitude>1.6f*(knuckle.position-wrist.position).sqrMagnitude;
        }

        // A closed fist can bring thumb and index together too. Compare each
        // folded fingertip with its own knuckle, independent of hand size or yaw.
        static bool IsFist(XRHand hand,Vector3 index)
        {
            if (!hand.GetJoint(XRHandJointID.Wrist).TryGetPose(out var wrist) ||
                !hand.GetJoint(XRHandJointID.IndexProximal).TryGetPose(out var baseJoint) ||
                (index-wrist.position).sqrMagnitude>(baseJoint.position-wrist.position).sqrMagnitude*1.15f)
                return false;
            return Folded(hand,wrist.position,XRHandJointID.MiddleProximal,XRHandJointID.MiddleTip) &&
                Folded(hand,wrist.position,XRHandJointID.RingProximal,XRHandJointID.RingTip);
        }

        static bool Folded(XRHand hand,Vector3 wrist,XRHandJointID knuckle,XRHandJointID tip) =>
            hand.GetJoint(knuckle).TryGetPose(out var a) && hand.GetJoint(tip).TryGetPose(out var b) &&
            (b.position-wrist).sqrMagnitude<(a.position-wrist).sqrMagnitude;

        internal bool Filter(Vector3 point,float gap,int side,double now,out Vector3 world,out bool pressed)
        {
            world=default;
            pressed=false;
            if (side!=0 && side!=1) return false;
            ref var c=ref contacts[side];
            double dt=now-c.lastTime;
            if (!double.IsFinite(now) || !float.IsFinite(point.sqrMagnitude) ||
                !float.IsFinite(gap) || gap<0f || gap>.20f || (c.seen && (dt>MaxGap || dt<0)))
            {
                c=default;
                return false;
            }
            // Require an unambiguous open hand after startup or a tracking gap.
            if (!c.armed && gap<OpenDistance)
            {
                c=default;
                return false;
            }
            if (!c.seen)
            {
                c.seen=true;
                c.changedAt=now;
                c.point=point;
            }
            c.lastTime=now;
            bool closed=gap<(c.closed ? OpenDistance : CloseDistance);
            if (closed!=c.closed)
            {
                c.closed=closed;
                c.changedAt=now;
            }

            // The contact follows the pinch throughout the grab. Opening the
            // fingers changes their midpoint, so retain the last preview until
            // the debounced release has been delivered.
            if (!c.pressed || closed)
            {
                float weight=1f-Mathf.Exp(-48f*(float)dt);
                c.point=Vector3.Lerp(c.point,point,weight);
            }
            if (!c.armed)
            {
                if (now-c.changedAt<ArmDelay) return false;
                c.armed=true;
            }
            if (now-c.changedAt>=EdgeDelay) c.pressed=closed;
            world=c.point;
            pressed=c.pressed;
            return true;
        }
    }
}
