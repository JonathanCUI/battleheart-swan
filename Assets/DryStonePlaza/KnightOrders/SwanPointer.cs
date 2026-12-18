using System.Collections.Generic;
using System.Threading;
using ByteDance.PICO.XR;
using UnityEngine;
using UnityEngine.XR;
#if UNITY_EDITOR
using Mouse = UnityEngine.InputSystem.Mouse;
#endif

namespace Battleheart
{
    public enum AimSource { Head, Eyes, Mouse }
    internal enum DragHandSource { PinchMidpoint, Palm, AimPose }

    public struct PointerFrame
    {
        public Ray ray;
        public Vector3 hand;
        internal DragHandSource handSource;
        internal bool hasPinchPosition;
        internal bool awaitingHand;
        public Vector3 leftHand,rightHand;
        public Vector3 leftIndexTip,rightIndexTip;
        internal Vector3 spellPalm;
        internal bool palmMenu, cancelSpell, rightPinchTracked, rightAimTracked;
        public int trackedTips;
        public int pinches,pinchEdges;
        public bool valid, down, mouse;
        public int owner;
    }

    public sealed class SwanPointer : MonoBehaviour
    {
        public Camera view;
        internal SwanHandVisuals handVisuals;
        public AimSource Source { get; private set; }
        public string SourceLabel => Source == AimSource.Eyes ? "鐪煎姩" : Source == AimSource.Mouse ? "榧犳爣" : "澶村悜";
        readonly HandJointLocations[] joints = new HandJointLocations[2];
        readonly bool[] pinched = new bool[2], armed = new bool[2];
        readonly List<InputDevice> eyes = new List<InputDevice>();
        InputDevice eye;
        EyeTrackingData eyeData;
        EyeTrackingDataGetInfo eyeQuery;
        bool eyeService, startedEye, poseRequested, eyePermission;
        float retry;
        int active=-1;
        bool leftPalmOpen;
        double lastOwnerSample;
        int originChanged;
        XRInputSubsystem trackingSpace;
        readonly List<XRInputSubsystem> inputSpaces=new List<XRInputSubsystem>();
        InputDevice head;
        public bool HeadReady { get; private set; }
        internal bool ConsumeOriginChange() => Interlocked.Exchange(ref originChanged,0)!=0;
        // The PICO loader can deliver the system key notification from native code.
        void OriginChanged() => Interlocked.Exchange(ref originChanged,1);
        internal void TrackingOriginUpdated(XRInputSubsystem _) => OriginChanged();
        void WatchTrackingSpace(XRInputSubsystem space)
        {
            if (space==trackingSpace) return;
            if (trackingSpace!=null) trackingSpace.trackingOriginUpdated-=TrackingOriginUpdated;
            trackingSpace=space;
            if (space!=null) space.trackingOriginUpdated+=TrackingOriginUpdated;
        }
        void RefreshTrackingSpace()
        {
            // CenterEye may have a pose before Unity associates it with the XR input
            // subsystem. Also rebind when the loader replaces that subsystem on resume.
            var space=head.isValid ? head.subsystem : null;
            if (space==null || !space.running)
            {
                if (trackingSpace!=null && trackingSpace.running) return;
                SubsystemManager.GetSubsystems(inputSpaces);
                space=null;
                foreach (var candidate in inputSpaces)
                    if (candidate.running) { space=candidate; break; }
            }
            WatchTrackingSpace(space);
        }

        internal bool WornForPlacement()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            if (head.TryGetFeatureValue(CommonUsages.userPresence,out bool worn)) return worn;
            // Older runtimes can omit the Unity presence feature; a failed sensor query is unknown.
            return PXR_Plugin.Pxr_GetPSensorState(ref worn)!=0 || worn;
#else
            return true;
#endif
        }
        public void Clear()
        {
            active=-1;
            leftPalmOpen=false;
            for(int i=0;i<2;i++) { pinched[i]=false; armed[i]=false; }
            if(handVisuals) handVisuals.Hide();
        }
        void Awake()
        {
            eyeQuery.flags=EyeTrackingDataGetFlags.PXR_EYE_ORIENTATION;
            eyeData.eyeDatas=new PerEyeData[(int)PerEyeUsage.EyeCount];
            for(int i=0;i<eyeData.eyeDatas.Length;i++) eyeData.eyeDatas[i].SetVersion(PXR_MotionTracking.PXR_EYE_TRACKING_API_VERSION);
        }
        void OnEnable()
        {
            PXR_Plugin.System.RecenterSuccess+=OriginChanged;
            RefreshTrackingSpace();
            Application.onBeforeRender+=TrackHead;
        }
        void OnDisable()
        {
            PXR_Plugin.System.RecenterSuccess-=OriginChanged;
            WatchTrackingSpace(null);
            Application.onBeforeRender-=TrackHead;Clear();
            if(startedEye)
            {EyeTrackingStopInfo stop=default;PXR_MotionTracking.StopEyeTracking(ref stop);startedEye=eyeService=false;}
        }
        void OnApplicationPause(bool paused){Clear(); if(!paused){retry=0;eyeService=false;}}
        void OnApplicationFocus(bool focus)
        {
            Clear();eyePermission=false;retry=0;
            if (focus && isActiveAndEnabled) RefreshTrackingSpace();
        }
        public void TrackHead()
        {
            if(!view)return;
#if UNITY_ANDROID && !UNITY_EDITOR
            var previous=head;
            head=InputDevices.GetDeviceAtXRNode(XRNode.CenterEye);
            if (!head.isValid) head=InputDevices.GetDeviceAtXRNode(XRNode.Head);
            HeadReady=false;
            if (head!=previous || trackingSpace==null || !trackingSpace.running) RefreshTrackingSpace();
            if (!head.isValid) return;
            if (head.TryGetFeatureValue(CommonUsages.isTracked,out bool tracked) && !tracked) return;
            const InputTrackingState required=InputTrackingState.Position | InputTrackingState.Rotation;
            if (head.TryGetFeatureValue(CommonUsages.trackingState,out InputTrackingState state) && (state & required)!=required) return;
            if (!head.TryGetFeatureValue(CommonUsages.centerEyePosition,out var p) ||
                !head.TryGetFeatureValue(CommonUsages.centerEyeRotation,out var q))
            {
                if (!head.TryGetFeatureValue(CommonUsages.devicePosition,out p) ||
                    !head.TryGetFeatureValue(CommonUsages.deviceRotation,out q)) return;
            }
            float length=Quaternion.Dot(q,q);
            if (!float.IsFinite(p.sqrMagnitude) || !(length>.5f && length<1.5f)) return;
            view.transform.SetLocalPositionAndRotation(p,q.normalized);
            HeadReady=true;
#else
            HeadReady=true;
#endif
        }
        Ray Focus()
        {
            var t=view.transform; Source=AimSource.Head;
#if UNITY_ANDROID && !UNITY_EDITOR
            if(Time.unscaledTime>=retry)
            {
                retry=Time.unscaledTime+2;
                PXR_Manager.EnableVideoSeeThrough=true;
                var permission="com.picovr.permission.EYE_TRACKING";
                eyePermission=UnityEngine.Android.Permission.HasUserAuthorizedPermission(permission);
                if(!eyePermission && !poseRequested)
                {
                    poseRequested=true;
                    UnityEngine.Android.Permission.RequestUserPermission(permission);
                }
                if(eyePermission)
                {
                    bool tracking=false; EyeTrackingState state=default;
                    eyeService=PXR_MotionTracking.GetEyeTrackingState(ref tracking,ref state)==0 && tracking;
                    if(!eyeService)
                    {
                        var start=new EyeTrackingStartInfo{mode=EyeTrackingMode.PXR_ETM_BOTH,needCalibration=1};
                        if(PXR_MotionTracking.StartEyeTracking(ref start)==0)startedEye=eyeService=true;
                    }
                }
                InputDevices.GetDevicesWithCharacteristics(InputDeviceCharacteristics.EyeTracking,eyes);
                eye=eyes.Count>0?eyes[0]:default;
            }
            if(eyePermission && eye.isValid && eye.TryGetFeatureValue(PXR_Usages.combinedEyePoseStatus,out uint status)
                && status!=0 && eye.TryGetFeatureValue(PXR_Usages.combineEyeVector,out var gaze) && gaze.z>.001f)
            {Source=AimSource.Eyes;return new Ray(t.position,t.TransformDirection(gaze.normalized));}
            if(eyePermission && eyeService && PXR_MotionTracking.GetEyeTrackingData(ref eyeQuery,ref eyeData)==0)
            {
                var combined=eyeData.eyeDatas[(int)PerEyeUsage.Combined];var q=combined.pose.orientation;
                var dir=new Quaternion(q.x,q.y,-q.z,-q.w)*Vector3.forward;
                if(combined.isPoseValid!=0 && dir.z>0){Source=AimSource.Eyes;return new Ray(t.position,t.TransformDirection(dir));}
            }
#endif
            return new Ray(t.position,t.forward);
        }

        bool Hand(int side,out Vector3 pos,out bool down,out bool tracked,out bool fromAim)
        {
            var type=side==0?HandType.HandLeft:HandType.HandRight;
            HandAimState aim=default;
            bool rays=PXR_HandTracking.GetAimState(type,ref aim) && (aim.aimStatus & HandAimStatus.AimRayValid)!=0;
            pos=Vector3.zero;down=false;fromAim=false;
            tracked=PXR_HandTracking.GetJointLocations(type,ref joints[side]) && joints[side].isActive!=0 &&
                joints[side].jointLocations!=null && joints[side].jointLocations.Length>(int)HandJoint.JointIndexTip &&
                joints[side].jointCount>(int)HandJoint.JointIndexTip;
            if(tracked)
            {
                var a=joints[side].jointLocations[(int)HandJoint.JointThumbTip];
                var b=joints[side].jointLocations[(int)HandJoint.JointIndexTip];
                if((a.locationStatus & b.locationStatus & HandLocationStatus.PositionValid)!=0)
                {
                    Vector3 thumb=a.pose.Position.ToVector3(),index=b.pose.Position.ToVector3();
                    pos=(thumb+index)*.5f;
                    // A confident system pinch can arrive before the reconstructed
                    // tips close. Keep a physical limit and a separate release threshold.
                    bool systemPinch=rays && (aim.aimStatus & HandAimStatus.AimIndexPinching)!=0;
                    down=Vector3.Distance(thumb,index)<(pinched[side]?.033f:systemPinch?.028f:.022f);
                    return true;
                }
            }
            if(!rays)return false;
            fromAim=true;
            pos=aim.aimRayPose.Position.ToVector3();
            down=(aim.aimStatus & (HandAimStatus.AimIndexPinching | HandAimStatus.AimRayTouched))!=0;
            return true;
        }
        bool OpenLeftPalm(out Vector3 position)
        {
            position = default;
            var samples = joints[0].jointLocations;
            if (samples == null || joints[0].jointCount <= (int)HandJoint.JointLittleTip ||
                samples.Length <= (int)HandJoint.JointLittleTip) return false;
            bool Point(HandJoint joint, out Vector3 p)
            {
                var sample = samples[(int)joint];
                p = sample.pose.Position.ToVector3();
                if (view.transform.parent) p = view.transform.parent.TransformPoint(p);
                return (sample.locationStatus & HandLocationStatus.PositionValid) != 0;
            }
            if (!Point(HandJoint.JointPalm, out position) || !Point(HandJoint.JointWrist, out var wrist) ||
                !Point(HandJoint.JointIndexProximal, out var index) || !Point(HandJoint.JointLittleProximal, out var little) ||
                !Point(HandJoint.JointIndexTip, out var indexTip) || !Point(HandJoint.JointMiddleTip, out var middleTip) ||
                !Point(HandJoint.JointRingTip, out var ringTip) || !Point(HandJoint.JointLittleTip, out var littleTip)) return false;
            var palmAxis = (index + little) * .5f - wrist;
            var fingers = palmAxis.normalized;
            var normal = Vector3.Cross(index - wrist, little - wrist).normalized;
            float reach = palmAxis.magnitude * .47f;
            return Vector3.Dot(normal, Vector3.up) > (leftPalmOpen ? .43f : .60f) &&
                Vector3.Dot(indexTip-index,fingers)>reach && Vector3.Dot(middleTip-index,fingers)>reach &&
                Vector3.Dot(ringTip-little,fingers)>reach && Vector3.Dot(littleTip-little,fingers)>reach*.65f;
        }

        public PointerFrame Read()
        {
            TrackHead();
            var frame=new PointerFrame{ray=Focus(),owner=-1};
#if UNITY_EDITOR
            if(Mouse.current!=null)
            {
                Source=AimSource.Mouse;frame.ray=view.ScreenPointToRay(Mouse.current.position.ReadValue());
                frame.valid=true;frame.down=Mouse.current.leftButton.isPressed;frame.mouse=true;frame.owner=2;
                frame.pinches=frame.down ? 4 : 0;
                frame.pinchEdges=Mouse.current.leftButton.wasPressedThisFrame ? 4 : 0;
                var keyboard = UnityEngine.InputSystem.Keyboard.current;
                frame.palmMenu = keyboard != null && keyboard.tabKey.isPressed;
                frame.cancelSpell = keyboard != null && keyboard.escapeKey.wasPressedThisFrame;
            }
#else
            int prior=active;
            for(int i=0;i<2;i++)
            {
                bool valid=Hand(i,out var pos,out bool down,out bool tracked,out bool fromAim);
                if (i == 0) leftPalmOpen = frame.palmMenu = tracked && !down && OpenLeftPalm(out frame.spellPalm);
                if (i == 1)
                {
                    frame.rightPinchTracked = tracked && valid && !fromAim;
                    frame.rightAimTracked = tracked && valid && fromAim;
                }
                if (tracked)
                {
                    var tip=joints[i].jointLocations[(int)HandJoint.JointIndexTip];
                    if ((tip.locationStatus & HandLocationStatus.PositionValid)!=0)
                    {
                        var world=tip.pose.Position.ToVector3();
                        if (view.transform.parent) world=view.transform.parent.TransformPoint(world);
                        frame.trackedTips|=1<<i;
                        if (i==0) frame.leftIndexTip=world; else frame.rightIndexTip=world;
                    }
                }
                double age=Time.unscaledTimeAsDouble-lastOwnerSample;
                // A transient switch to the fallback aim pose can report an open hand
                // for a frame while the fingertips occlude each other.
                if (active==i && ((!valid && age<.10) || (fromAim && !down && age<.05)))
                {
                    frame.owner=i;
                    frame.awaitingHand=true;
                    if (handVisuals) handVisuals.SetPose(i,tracked,ref joints[i],false);
                    continue;
                }
                bool edge=valid && down && !pinched[i] && armed[i];
                pinched[i]=valid && down;
                if(!valid)armed[i]=false;else if(!down)armed[i]=true;
                if(handVisuals) handVisuals.SetPose(i,tracked,ref joints[i],pinched[i] && armed[i]);
                if(view.transform.parent) pos=view.transform.parent.TransformPoint(pos);
                if(i==0)frame.leftHand=pos;else frame.rightHand=pos;
                if(pinched[i] && armed[i])frame.pinches|=1<<i;
                if(edge)frame.pinchEdges|=1<<i;
                if(active<0 && edge && prior<0)active=i;
                if(active!=i)continue;
                frame.owner=i;frame.valid=valid;frame.hand=pos;frame.down=valid && down;
                frame.handSource=fromAim ? DragHandSource.AimPose : DragHandSource.PinchMidpoint;
                frame.hasPinchPosition=valid && !fromAim;
                if (valid) lastOwnerSample=Time.unscaledTimeAsDouble;
                // Palm rotation is not finger travel. Only use the palm when the tips are unavailable.
                if (tracked && fromAim)
                {
                    var palm=joints[i].jointLocations[(int)HandJoint.JointPalm];
                    if ((palm.locationStatus & HandLocationStatus.PositionValid)!=0)
                    {
                        var local=palm.pose.Position.ToVector3();
                        frame.hand=view.transform.parent ? view.transform.parent.TransformPoint(local) : local;
                        frame.handSource=DragHandSource.Palm;
                    }
                }
                if(!frame.down)active=-1;
            }
#endif
            return frame;
        }
    }
}

