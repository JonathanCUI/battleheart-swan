using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR;
using UnityEngine.XR.Hands;

namespace Battleheart
{
    // The controller and the hands can be present simultaneously. A hand only
    // takes ownership after it is visible and open, never halfway through a pinch.
    internal sealed class RokidHandInput
    {
        const double ArmDelay=.08, EdgeDelay=.025, MaxGap=.20;
        const float CloseDistance=.022f, OpenDistance=.034f;
        readonly InputDevice[] devices=new InputDevice[2];
        readonly List<InputDevice> candidates=new List<InputDevice>();
        readonly List<XRHandSubsystem> subsystems=new List<XRHandSubsystem>();
        XRHandSubsystem hands;
        double nextScan, lastTime, changedAt;
        int owner=-1;
        bool usingJoints, armed, rawDown, pressed;
        Ray filtered;

        internal void Clear()
        {
            owner=-1;
            armed=rawDown=pressed=usingJoints=false;
        }

        internal bool TryRead(Camera view,out Ray ray,out bool pinched,out int side)
        {
            double now=Time.unscaledTimeAsDouble;
            // Rediscover devices only between gestures. Replacing a disconnected
            // device in the middle of a drag can look like a valid release.
            if (owner<0 && now>=nextScan)
            {
                nextScan=now+.35;
                FindSources();
            }
            // Try the right hand first when both appear together. Dropping the
            // active hand must cancel the old drag before another can begin.
            int selected=owner>=0 ? owner : 1;
            bool valid=Sample(view.transform,selected,out var pose,out bool down);
            if (owner<0 && (!valid || down))
            {
                selected=0;
                valid=Sample(view.transform,selected,out pose,out down);
            }
            return Filter(pose,down,valid ? selected : -1,now,out ray,out pinched,out side);
        }

        void FindSources()
        {
            if (hands==null || !hands.running)
            {
                SubsystemManager.GetSubsystems(subsystems);
                foreach (var subsystem in subsystems)
                    if (subsystem.running) { hands=subsystem; break; }
            }
            if (devices[0].isValid && devices[1].isValid) return;
            InputDevices.GetDevicesWithCharacteristics(InputDeviceCharacteristics.HandTracking,candidates);
            foreach (var device in candidates)
            {
                if (!device.isValid || device.name?.Contains("Rokid")!=true) continue;
                var flags=device.characteristics;
                if ((flags&InputDeviceCharacteristics.Left)!=0) devices[0]=device;
                if ((flags&InputDeviceCharacteristics.Right)!=0) devices[1]=device;
            }
        }

        bool Sample(Transform eye,int side,out Ray ray,out bool down)
        {
            var space=eye.parent;
            ray=default;
            down=false;
            // Rokid OpenXR maps /input/aim/pose to devicePose and /input/pinch/click
            // to TriggerButton. The SDK's combined indexPressed also accepts a fist.
            if (owner<0 || !usingJoints)
            {
                var device=devices[side];
                const InputTrackingState both=InputTrackingState.Position|InputTrackingState.Rotation;
                if (device.isValid &&
                    (!device.TryGetFeatureValue(CommonUsages.isTracked,out bool tracked) || tracked) &&
                    (!device.TryGetFeatureValue(CommonUsages.trackingState,out var state) || (state&both)==both) &&
                    device.TryGetFeatureValue(CommonUsages.devicePosition,out var pos) &&
                    device.TryGetFeatureValue(CommonUsages.deviceRotation,out var rot) &&
                    Quaternion.Dot(rot,rot)>.5f && Quaternion.Dot(rot,rot)<1.5f &&
                    device.TryGetFeatureValue(CommonUsages.triggerButton,out down))
                {
                    if (!down && device.TryGetFeatureValue(CommonUsages.gripButton,out bool grip) && grip)
                        return false;
                    var forward=rot.normalized*Vector3.forward;
                    ray=new Ray(space ? space.TransformPoint(pos) : pos,
                        space ? space.TransformDirection(forward) : forward);
                    if (InReach(eye,ray))
                    {
                        usingJoints=false;
                        return true;
                    }
                }
                // Never jump from an aim pose to a joint ray during an interaction.
                if (owner>=0) return false;
            }

            // Fall back to the tracked knuckle, which remains steady while the
            // fingertips move. Only use joints updated for this particular hand.
            if (hands==null || !hands.running) return false;
            var updated=side==0 ? XRHandSubsystem.UpdateSuccessFlags.LeftHandJoints :
                XRHandSubsystem.UpdateSuccessFlags.RightHandJoints;
            if ((hands.updateSuccessFlags&updated)==0) return false;
            var hand=side==0 ? hands.leftHand : hands.rightHand;
            if (!hand.isTracked ||
                !hand.GetJoint(XRHandJointID.ThumbTip).TryGetPose(out var thumb) ||
                !hand.GetJoint(XRHandJointID.IndexTip).TryGetPose(out var index) ||
                !hand.GetJoint(XRHandJointID.IndexProximal).TryGetPose(out var knuckle)) return false;
            float gap=Vector3.Distance(index.position,thumb.position);
            if (!float.IsFinite(gap) || gap>.20f) return false;
            down=gap<(rawDown ? OpenDistance : CloseDistance);
            var origin=space ? space.TransformPoint(knuckle.position) : knuckle.position;
            var shoulder=eye.position+eye.right*(side==0 ? -.12f : .12f)-Vector3.up*.10f;
            ray=new Ray(origin,origin-shoulder);
            usingJoints=true;
            return InReach(eye,ray);
        }

        static bool InReach(Transform eye,Ray ray)
        {
            var offset=ray.origin-eye.position;
            return offset.sqrMagnitude<1.21f && Vector3.Dot(offset,eye.forward)>.08f &&
                Vector3.Dot(ray.direction,eye.forward)>.1f;
        }

        internal bool Filter(Ray sample,bool down,int sampleSide,double now,
            out Ray ray,out bool pinched,out int side)
        {
            ray=default;
            pinched=false;
            side=-1;
            double dt=now-lastTime;
            lastTime=now;
            if ((sampleSide!=0 && sampleSide!=1) ||
                (owner>=0 && (owner!=sampleSide || dt>MaxGap || dt<0)) ||
                !float.IsFinite(sample.origin.sqrMagnitude) || !(sample.direction.sqrMagnitude>.5f))
            {
                Clear();
                return false;
            }
            if (owner<0)
            {
                if (down) return false;
                owner=sampleSide;
                changedAt=now;
                filtered=sample;
            }
            if (rawDown!=down)
            {
                rawDown=down;
                changedAt=now;
            }
            // Freeze through both transitions. Closing the fingers must pick the
            // highlighted target, and opening them must commit the last preview.
            if (pressed==down)
            {
                float weight=1f-Mathf.Exp(-35f*(float)dt);
                filtered=new Ray(Vector3.Lerp(filtered.origin,sample.origin,weight),
                    Vector3.Slerp(filtered.direction,sample.direction,weight));
            }
            if (!armed)
            {
                if (down || now-changedAt<ArmDelay) return false;
                armed=true;
            }
            if (now-changedAt>=EdgeDelay) pressed=down;
            ray=filtered;
            pinched=pressed;
            side=owner;
            return true;
        }
    }
}
