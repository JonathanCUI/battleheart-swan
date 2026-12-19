using System.Collections.Generic;
using System.Threading;
using UnityEngine;
using UnityEngine.XR;
#if UNITY_ANDROID && !UNITY_EDITOR
using RokidRemote = UnityEngine.XR.OpenXR.Features.Interactions.RokidControllerProfile.RokidController;
using InputSystem = UnityEngine.InputSystem.InputSystem;
#elif UNITY_EDITOR
using Mouse = UnityEngine.InputSystem.Mouse;
#endif

namespace Battleheart
{
    public enum AimSource { Head, Eyes, Mouse, Controller }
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
            Source == AimSource.Mouse ? "鼠标" : Source == AimSource.Eyes ? "眼动" : "头向";

        const int RemoteOwner = 2, RemoteBit = 1 << RemoteOwner;
        bool armed, held;
        int originChanged;
        XRInputSubsystem trackingSpace;
        readonly List<XRInputSubsystem> inputSpaces = new List<XRInputSubsystem>();
        InputDevice head;
#if UNITY_ANDROID && !UNITY_EDITOR
        readonly List<InputDevice> controllers = new List<InputDevice>();
        InputDevice controller;
        RokidRemote remote;
        bool usingControllerPosition, usingProfile;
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
            Clear();
            if (!paused && isActiveAndEnabled) RefreshTrackingSpace();
        }

        void OnApplicationFocus(bool focus)
        {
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
            return new Ray(origin, space ? space.TransformDirection(forward) : forward);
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
            if (profile!=usingProfile)
            {
                usingProfile=profile;
                Clear();
                return RemoteFrame(headRay);
            }
            if (!profile)
            {
                if (!controller.isValid || !controller.TryGetFeatureValue(CommonUsages.triggerButton,out bool select))
                {
                    Clear();
                    return RemoteFrame(headRay);
                }
                controller.TryGetFeatureValue(CommonUsages.gripButton,out bool cancel);
                return SampleRemote(headRay,ray,select,cancel,0);
            }
            if (remote.Up.wasPressedThisFrame)
            {
                RequestRecenter();
                Clear();
                return RemoteFrame(headRay);
            }
            int zoom = (remote.Right.wasPressedThisFrame ? 1 : 0) - (remote.Left.wasPressedThisFrame ? 1 : 0);
            return SampleRemote(headRay, ray, remote.Select.isPressed, remote.O.isPressed, zoom);
        }
#endif

        static PointerFrame RemoteFrame(Ray ray) => new PointerFrame { remote = true, owner = RemoteOwner, ray = ray };

        internal PointerFrame SampleRemote(Ray headRay, Ray? controllerRay, bool select, bool cancel, int zoom)
        {
            var frame = RemoteFrame(headRay);
            if (cancel || (held && Source == AimSource.Controller && !controllerRay.HasValue))
            {
                frame.cancelSpell = cancel;
                Clear();
                return frame;
            }
            // An aim source is captured until release, including the release
            // sample. Never send a head-ray order after losing a controller.
            if (!held) Source = controllerRay.HasValue ? AimSource.Controller : AimSource.Head;
            if (Source == AimSource.Controller) frame.ray = controllerRay.Value;
            if (!select) armed = true;
            if (!armed) return frame;
            frame.valid = true;
            frame.down = select;
            frame.pinches = select ? RemoteBit : 0;
            frame.pinchEdges = select && !held ? RemoteBit : 0;
            if (!select && !held) frame.zoomStep = zoom;
            held = select;
            return frame;
        }

        public PointerFrame Read()
        {
            TrackHead();
            var headRay = new Ray(view.transform.position, view.transform.forward);
#if UNITY_ANDROID && !UNITY_EDITOR
            return ReadRemote(headRay);
#else
            var frame = new PointerFrame { ray = headRay, owner = -1 };
            Source = AimSource.Head;
#if UNITY_EDITOR
            if (StationMode)
            {
                var keys=UnityEngine.InputSystem.Keyboard.current;
                var mouse=Mouse.current;
                if (mouse==null || (keys!=null && keys.upArrowKey.wasPressedThisFrame))
                {
                    if (mouse!=null) RequestRecenter();
                    Clear();
                    return RemoteFrame(headRay);
                }
                int zoom=keys==null ? 0 : (keys.rightArrowKey.wasPressedThisFrame ? 1 : 0)
                    - (keys.leftArrowKey.wasPressedThisFrame ? 1 : 0);
                var ray=view.ScreenPointToRay(mouse.position.ReadValue());
                return SampleRemote(headRay,ray,mouse.leftButton.isPressed,mouse.rightButton.isPressed,zoom);
            }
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
