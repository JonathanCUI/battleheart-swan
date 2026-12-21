using System.Collections.Generic;
using System.Threading;
using UnityEngine;
using UnityEngine.XR;
#if UNITY_ANDROID && !UNITY_EDITOR
using RokidAPI = UnityEngine.XR.OpenXR.Features.RokidExtensionAPI;
using RokidRemote = UnityEngine.XR.OpenXR.Features.Interactions.RokidControllerProfile.RokidController;
using InputSystem = UnityEngine.InputSystem.InputSystem;
#elif UNITY_EDITOR
using Mouse = UnityEngine.InputSystem.Mouse;
#endif

namespace Battleheart
{
    public enum AimSource { Head, Eyes, Mouse, Controller, LeftHand, RightHand }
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
        public bool remote;
        internal int handSide;
        public int zoomStep;
        public int owner;
    }

    // Keep the scene's existing pointer contract. The Station Pro is an OpenXR
    // gamepad, so looking it up as a left/right hand misses its aim and buttons.
    public sealed class SwanPointer : MonoBehaviour
    {
#if UNITY_EDITOR
        const string PreviewMenu="Battleheart/Station Pro preview";
        internal static bool StationMode => !Application.isBatchMode ?
            UnityEditor.SessionState.GetBool(PreviewMenu,false) : SwanSceneCheck.IsRokidCheck;

        [UnityEditor.MenuItem(PreviewMenu)]
        static void TogglePreview() => UnityEditor.SessionState.SetBool(PreviewMenu,!StationMode);

        [UnityEditor.MenuItem(PreviewMenu,true)]
        static bool CanTogglePreview()
        {
            UnityEditor.Menu.SetChecked(PreviewMenu,StationMode);
            return !UnityEditor.EditorApplication.isPlayingOrWillChangePlaymode;
        }
#else
        internal static bool StationMode => Application.platform==RuntimePlatform.Android;
#endif
        public Camera view;
        public AimSource Source { get; private set; }
        public string SourceLabel => Source == AimSource.Controller ? "主机" :
            Source == AimSource.LeftHand ? "左手" : Source == AimSource.RightHand ? "右手" :
            Source == AimSource.Mouse ? "鼠标" : Source == AimSource.Eyes ? "眼动" : "头向";

        const int RemoteOwner = 2, RemoteBit = 1 << RemoteOwner;
        bool armed, held;
        bool oHeld;
        double previousO=double.NegativeInfinity;
        readonly RokidHandInput hands=new RokidHandInput();
        internal bool HandsEnabled { get; private set; }=true;
        internal bool LockController { get; set; }
        double preferRemoteUntil;
        bool UsingHand => Source==AimSource.LeftHand || Source==AimSource.RightHand;
        internal event System.Action<string,string> Notice;
        int originChanged;
        XRInputSubsystem trackingSpace;
        readonly List<XRInputSubsystem> inputSpaces = new List<XRInputSubsystem>();
        InputDevice head;
#if UNITY_ANDROID && !UNITY_EDITOR
        readonly List<InputDevice> controllers = new List<InputDevice>();
        InputDevice controller;
        RokidRemote remote;
        bool usingControllerPosition, usingProfile;
        double nextPoseCheck;
        int lastTracking=-1;
        bool? connected;
        bool nativeStatus=true;
        Ray smoothed;
        double smoothedAt=-1;
#endif
        public bool HeadReady { get; private set; }
        internal bool ConsumeOriginChange() => Interlocked.Exchange(ref originChanged, 0) != 0;
        internal void RequestRecenter() => Interlocked.Exchange(ref originChanged, 1);
        internal void TrackingOriginUpdated(XRInputSubsystem _) => RequestRecenter();

        void WatchTrackingSpace(XRInputSubsystem space)
        {
            if (space == trackingSpace) return;
            if (trackingSpace != null) trackingSpace.trackingOriginUpdated -= TrackingOriginUpdated;
            trackingSpace = space;
            if (space != null) space.trackingOriginUpdated += TrackingOriginUpdated;
        }

        void RefreshTrackingSpace()
        {
            var space = head.isValid ? head.subsystem : null;
            if (space == null || !space.running)
            {
                if (trackingSpace != null && trackingSpace.running) return;
                SubsystemManager.GetSubsystems(inputSpaces);
                space = null;
                foreach (var candidate in inputSpaces)
                    if (candidate.running) { space = candidate; break; }
            }
            WatchTrackingSpace(space);
        }

        // AR glasses need no separate headset wear sensor. A valid 6DoF pose
        // and application focus gate placement in KnightPointer.
        internal bool WornForPlacement() => Application.isEditor || HeadReady;

        public void Clear()
        {
            // Wait for a neutral sample after a tracking gap, focus loss or
            // recenter. A key held across the interruption cannot start a drag.
            armed = held = false;
            hands.Clear();
#if UNITY_ANDROID && !UNITY_EDITOR
            smoothedAt=-1;
#endif
        }

        void OnEnable()
        {
            RefreshTrackingSpace();
            Application.onBeforeRender += TrackHead;
        }

        void OnDisable()
        {
            Application.onBeforeRender -= TrackHead;
            WatchTrackingSpace(null);
            Clear();
        }

        void OnApplicationPause(bool paused)
        {
            oHeld=false;
            previousO=double.NegativeInfinity;
            Clear();
            if (!paused && isActiveAndEnabled) RefreshTrackingSpace();
        }

        void OnApplicationFocus(bool focus)
        {
            oHeld=false;
            previousO=double.NegativeInfinity;
            Clear();
            if (focus && isActiveAndEnabled) RefreshTrackingSpace();
        }

        public void TrackHead()
        {
            HeadReady = false;
            if (!view) return;
#if UNITY_ANDROID && !UNITY_EDITOR
            var previous = head;
            head = InputDevices.GetDeviceAtXRNode(XRNode.CenterEye);
            if (!head.isValid) head = InputDevices.GetDeviceAtXRNode(XRNode.Head);
            if (head != previous || trackingSpace == null || !trackingSpace.running) RefreshTrackingSpace();
            if (!head.isValid) return;
            if (head.TryGetFeatureValue(CommonUsages.isTracked, out bool tracked) && !tracked) return;
            const InputTrackingState required = InputTrackingState.Position | InputTrackingState.Rotation;
            if (head.TryGetFeatureValue(CommonUsages.trackingState, out InputTrackingState state) &&
                (state & required) != required) return;
            if (!head.TryGetFeatureValue(CommonUsages.centerEyePosition, out var p) ||
                !head.TryGetFeatureValue(CommonUsages.centerEyeRotation, out var q))
            {
                if (!head.TryGetFeatureValue(CommonUsages.devicePosition, out p) ||
                    !head.TryGetFeatureValue(CommonUsages.deviceRotation, out q)) return;
            }
            if (!float.IsFinite(p.sqrMagnitude) || !ValidRotation(q)) return;
            // A disconnected Station can emit a perfectly "tracked" synthetic pose.
            // Do not mask a moving head if an older driver cannot report USB status.
            if (connected==false && lastTracking!=3 && Mathf.Abs(p.x)+Mathf.Abs(p.z)<.00001f &&
                (Mathf.Abs(p.y-1.6f)<.0001f || Mathf.Abs(p.y)<.0001f) &&
                Quaternion.Angle(q,Quaternion.identity)<.01f) return;
            view.transform.SetLocalPositionAndRotation(p, q.normalized);
#endif
            HeadReady = true;
        }

#if UNITY_ANDROID && !UNITY_EDITOR
        static bool ValidRotation(Quaternion rotation)
        {
            float length = Quaternion.Dot(rotation, rotation);
            return length > .5f && length < 1.5f;
        }

        void PollTracking(double now)
        {
            if (!nativeStatus || now<nextPoseCheck || !Application.isFocused ||
                trackingSpace==null || !trackingSpace.running) return;
            nextPoseCheck=now+1;
            try
            {
                var usb=RokidAPI.isUsbConnect();
                int tracking=RokidAPI.RokidOpenXR_API_GetHeadTrackingStatus();
                if (connected!=usb || tracking!=lastTracking)
                    Debug.Log($"ROKID_TRACKING usb={usb} status={tracking}");
                if (connected==false && usb) RequestRecenter();
                connected=usb;
                lastTracking=tracking;
            }
            catch (System.Exception e)
            {
                nativeStatus=false;
                connected=null;
                Debug.LogWarning("Rokid status unavailable: "+e.Message);
            }
        }

        Ray? ControllerRay()
        {
            if (!controller.isValid)
            {
                if (held && Source == AimSource.Controller) return null;
                InputDevices.GetDevicesWithCharacteristics(
                    InputDeviceCharacteristics.HeldInHand | InputDeviceCharacteristics.Controller, controllers);
                foreach (var candidate in controllers)
                    if (candidate.isValid && candidate.name?.Contains("Rokid") == true)
                    {
                        controller = candidate;
                        break;
                    }
            }

            // The profile puts /input/aim/pose in devicePose. A rotation-only
            // controller can aim from the eye, but a drag may not change origins.
            if (!controller.isValid ||
                (controller.TryGetFeatureValue(CommonUsages.isTracked, out bool tracked) && !tracked) ||
                !controller.TryGetFeatureValue(CommonUsages.deviceRotation, out var rotation) ||
                !ValidRotation(rotation)) return null;
            bool haveState = controller.TryGetFeatureValue(CommonUsages.trackingState, out var state);
            if (haveState && (state & InputTrackingState.Rotation) == 0) return null;
            bool havePosition = controller.TryGetFeatureValue(CommonUsages.devicePosition, out var position) &&
                float.IsFinite(position.sqrMagnitude) && (!haveState || (state & InputTrackingState.Position) != 0);
            if (!held) usingControllerPosition = havePosition;
            if (usingControllerPosition && !havePosition) return null;

            var space = view.transform.parent;
            var origin = usingControllerPosition ? (space ? space.TransformPoint(position) : position) : view.transform.position;
            var forward = rotation.normalized * Vector3.forward;
            var aim=new Ray(origin, space ? space.TransformDirection(forward) : forward);
            double now=Time.unscaledTimeAsDouble;
            float dt=(float)(now-smoothedAt);
            if (smoothedAt>=0 && dt>0 && dt<.1f)
            {
                // Suppress small tremors, but keep deliberate swings responsive.
                float angle=Vector3.Angle(smoothed.direction,aim.direction);
                float w=1f-Mathf.Exp(-dt*Mathf.Lerp(27f,120f,angle/3f));
                aim=new Ray(Vector3.Lerp(smoothed.origin,aim.origin,w),
                    Vector3.Slerp(smoothed.direction,aim.direction,w));
            }
            smoothedAt=now;
            smoothed=aim;
            return aim;
        }

        PointerFrame ReadRemote(Ray headRay)
        {
            var current = InputSystem.GetDevice<RokidRemote>();
            if (remote != current)
            {
                bool interrupted = held;
                Clear();
                remote = current;
                controller = default;
                if (interrupted) return RemoteFrame(headRay);
            }
            if (!HeadReady || !Application.isFocused)
            {
                Clear();
                return RemoteFrame(headRay);
            }
            var ray=ControllerRay();
            // Some runtimes expose the buttons on the XR device before the
            // Input System layout appears. Never switch button sources mid-drag.
            bool profile=remote!=null && remote.enabled;
            double now=Time.unscaledTimeAsDouble;
            // O belongs to the Station Pro calibration gesture, even while
            // a hand owns the pointer. Never map its first tap to Cancel.
            bool o=profile && (remote.O.isPressed || remote.O.wasPressedThisFrame);
            bool cancel=profile && (remote.X.isPressed || remote.X.wasPressedThisFrame);
            if (controller.isValid)
            {
                o |= controller.TryGetFeatureValue(CommonUsages.gripButton,out bool grip) && grip;
                cancel |= controller.TryGetFeatureValue(CommonUsages.primaryButton,out bool x) && x;
            }
            // The Android gpio-keys layout maps O / X to BUTTON_Y / BUTTON_X.
            var pad=UnityEngine.InputSystem.Gamepad.current;
            if (pad!=null && pad.enabled)
            {
                o |= pad.buttonNorth.isPressed || pad.buttonNorth.wasPressedThisFrame;
                cancel |= pad.buttonWest.isPressed || pad.buttonWest.wasPressedThisFrame;
            }
            if (CheckDoubleO(o,now))
            {
                try
                {
                    int code=RokidAPI.RokidOpenXR_API_RecenterPhonePose();
                    Debug.Log($"ROKID_RAY_RECENTER result={code}");
                    if (code==0) Notice?.Invoke("主机射线已归位","Ray centered");
                    else Notice?.Invoke("请对准前方再双击 O","Point forward and double-click O");
                }
                catch (System.Exception e) { Debug.LogWarning("Ray recenter unavailable: "+e.Message); }
                preferRemoteUntil=now+2;
                Clear();
                return RemoteFrame(headRay);
            }
            if (profile!=usingProfile)
            {
                usingProfile=profile;
                Clear();
                return RemoteFrame(headRay);
            }
            bool select=false;
            bool haveButtons=profile || (controller.isValid &&
                controller.TryGetFeatureValue(CommonUsages.triggerButton,out select));
            int zoom=0;
            if (profile)
            {
                select=remote.Select.isPressed || remote.Select.wasPressedThisFrame;
                zoom=(remote.Right.wasPressedThisFrame ? 1 : 0)-(remote.Left.wasPressedThisFrame ? 1 : 0);
                if (remote.Up.wasPressedThisFrame || remote.Down.wasPressedThisFrame)
                {
                    if (remote.Up.wasPressedThisFrame) RequestRecenter();
                    else ToggleHands();
                    Clear();
                    return RemoteFrame(headRay);
                }
            }
            bool canUseHand=HandsEnabled && (!held || UsingHand);
            Ray handRay=default;
            bool pinch=false;
            int side=-1;
            if (canUseHand) hands.TryRead(view,out handRay,out pinch,out side);
            return ChooseRay(headRay,ray,haveButtons,select,cancel,zoom,handRay,pinch,side,now);
        }
#endif

        internal bool CheckDoubleO(bool down,double now)
        {
            bool edge=down && !oHeld;
            oHeld=down;
            if (!edge) return false;
            double interval=now-previousO;
            if (interval>=0 && interval<.055) return false;
            bool twice=interval>=0 && interval<=.45;
            Debug.Log($"ROKID_O double={twice}");
            previousO=twice ? double.NegativeInfinity : now;
            return twice;
        }

        void ToggleHands()
        {
            HandsEnabled=!HandsEnabled;
            Notice?.Invoke(HandsEnabled ? "手势与主机" : "仅主机",
                HandsEnabled ? "Hands + controller" : "Controller only");
        }

        static PointerFrame RemoteFrame(Ray ray) =>
            new PointerFrame { remote=true, owner=RemoteOwner, ray=ray, handSide=-1 };

        internal PointerFrame ChooseRay(Ray headRay,Ray? controllerRay,bool haveButtons,bool select,
            bool cancel,int zoom,Ray handRay,bool pinch,int side,double now)
        {
            if (select || cancel || zoom!=0) preferRemoteUntil=now+1.25;
            if (cancel) return SampleRemote(headRay,controllerRay,false,true,0);
            if (!held && select && (UsingHand || (Source==AimSource.Controller && !controllerRay.HasValue)))
            {
                // The first click switches away from the hand. Do not select an
                // unseen target with the newly active controller or head ray.
                Clear();
                Source=controllerRay.HasValue ? AimSource.Controller : AimSource.Head;
                return RemoteFrame(headRay);
            }
            if (held && UsingHand)
            {
                // Losing the selected hand, or pressing Select to switch mid-drag,
                // cancels instead of committing an order at the other ray's position.
                if (select || side!=(Source==AimSource.LeftHand ? 0 : 1))
                {
                    Clear();
                    return RemoteFrame(headRay);
                }
                return SampleRemote(headRay,handRay,pinch,false,0,side);
            }
            if (!held && side>=0 && HandsEnabled && !LockController && (!haveButtons || now>=preferRemoteUntil))
            {
                // An already closed hand must reopen when returning from the controller.
                if (!UsingHand && pinch) return RemoteFrame(headRay);
                return SampleRemote(headRay,handRay,pinch,false,0,side);
            }
            if (!haveButtons)
            {
                armed=held=false;
                return RemoteFrame(headRay);
            }
            return SampleRemote(headRay,controllerRay,select,false,zoom);
        }

        internal PointerFrame SampleRemote(Ray headRay, Ray? controllerRay, bool select, bool cancel, int zoom,
            int side=-1)
        {
            var frame=RemoteFrame(headRay);
            if (cancel || (held && Source!=AimSource.Head && !controllerRay.HasValue))
            {
                frame.cancelSpell=cancel;
                Clear();
                return frame;
            }
            if (!held)
            {
                Source=side==0 ? AimSource.LeftHand : side==1 ? AimSource.RightHand :
                    controllerRay.HasValue ? AimSource.Controller : AimSource.Head;
            }
            if (Source!=AimSource.Head) frame.ray=controllerRay.Value;
            frame.handSide=side;
            if (!select) armed=true;
            if (!armed) return frame;
            frame.valid=true;
            frame.down=select;
            frame.pinches=select ? RemoteBit : 0;
            frame.pinchEdges=select && !held ? RemoteBit : 0;
            if (!select && !held) frame.zoomStep=zoom;
            if (frame.pinchEdges!=0) Debug.Log($"ROKID_SELECT source={Source}");
            held=select;
            return frame;
        }

        public PointerFrame Read()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            PollTracking(Time.unscaledTimeAsDouble);
#endif
            TrackHead();
            var headRay = new Ray(view.transform.position, view.transform.forward);
#if UNITY_ANDROID && !UNITY_EDITOR
            return ReadRemote(headRay);
#else
            var frame = new PointerFrame { ray = headRay, owner = -1 };
#if UNITY_EDITOR
            if (StationMode)
            {
                var keys=UnityEngine.InputSystem.Keyboard.current;
                var mouse=Mouse.current;
                if (CheckDoubleO(keys!=null && keys.oKey.isPressed,Time.unscaledTimeAsDouble))
                {
                    Clear();
                    return RemoteFrame(headRay);
                }
                if (keys!=null && keys.downArrowKey.wasPressedThisFrame) { ToggleHands(); Clear(); return RemoteFrame(headRay); }
                if (mouse==null || (keys!=null && keys.upArrowKey.wasPressedThisFrame))
                {
                    if (mouse!=null) RequestRecenter();
                    Clear();
                    return RemoteFrame(headRay);
                }
                int zoom=keys==null ? 0 : (keys.rightArrowKey.wasPressedThisFrame ? 1 : 0)
                    - (keys.leftArrowKey.wasPressedThisFrame ? 1 : 0);
                var ray=view.ScreenPointToRay(mouse.position.ReadValue());
                bool hand=HandsEnabled && keys!=null && keys.leftShiftKey.isPressed;
                bool down=mouse.leftButton.isPressed;
                return ChooseRay(headRay,ray,true,down && !hand,mouse.rightButton.isPressed || (keys!=null && keys.xKey.isPressed),zoom,
                    ray,hand && down,hand ? 1 : -1,Time.unscaledTimeAsDouble);
            }
            Source = AimSource.Head;
            if (Mouse.current != null)
            {
                Source = AimSource.Mouse;
                frame.ray = view.ScreenPointToRay(Mouse.current.position.ReadValue());
                frame.valid = true;
                frame.down = Mouse.current.leftButton.isPressed;
                frame.mouse = true;
                frame.owner = 2;
                frame.pinches = frame.down ? 4 : 0;
                frame.pinchEdges = Mouse.current.leftButton.wasPressedThisFrame ? 4 : 0;
                var keyboard = UnityEngine.InputSystem.Keyboard.current;
                frame.palmMenu = keyboard != null && keyboard.tabKey.isPressed;
                frame.cancelSpell = keyboard != null && keyboard.escapeKey.wasPressedThisFrame;
            }
#endif
            return frame;
#endif
        }
    }
}
