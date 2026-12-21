using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Rendering.Universal;

namespace Battleheart
{
    // The scene keeps its original colliders, navigation and order handlers.
    [DefaultExecutionOrder(-100)]
    [RequireComponent(typeof(KnightOrders))]
    public sealed class KnightPointer : MonoBehaviour
    {
        internal const float TableScale = .0205f;
        internal const float GripForward = .90f, GripBelowEyes = .40f;
        KnightOrders orders;
        PlazaHealthDisplay healthDisplay;
        UnitHealth heldHero, recentHero;
        Vector3 recentPoint, grabFeet, missedHand;
        double recentUntil, retryUntil;
        int retryOwner=-1;
        bool direct;
        PlazaEncounter encounter;
        BattlefieldHandle handle;
        PlayerSpellBook spellBook;
        Camera view;
        SwanPointer input;
        int captured = -1;
        Vector3 pressedPoint, handOrigin, handDelta, pendingDrag;
        DragHandSource handSource;
        bool rebaseHand;
        float peakHeldTravel;
        float pressedDepth;
        const float DragThreshold = .011f;
        const float PrecisionTravel = .045f, ReachGain = 1.65f;
        bool moved, positioned;
        bool placementPending = true, waitingForFirstView;
        int sceneMask;
        double trackedSince = -1;
        Vector3 lastHeadPosition;
        Quaternion lastHeadRotation;
        RokidRayVisual cursor;
        RokidHandVisual handVisual;
        int lastHandMask=-1;
        double nextHandLog;
        Text prompt;
        Font promptFont;
        double hidePromptAt, trackingLostAt=-1;
        bool trackingPaused, waitingForTarget, tapEligible;
        double tapDeadline, targetDeadline;
        Ray tapRay;
        AimSource tapSource;
        const int PromptLayer=30; // Show only the connection prompt before the first pose.
        internal bool WaitingForTarget => waitingForTarget;
        float cursorDepth;

        void Awake()
        {
            orders = GetComponent<KnightOrders>();
            handle = BattlefieldHandle.Create(orders.Board);
            healthDisplay = orders.Board.GetComponentInChildren<PlazaHealthDisplay>(true);
            encounter = GetComponent<PlazaEncounter>();
            view = Camera.main;
            input = view.gameObject.AddComponent<SwanPointer>();
            input.view = view;
            spellBook = gameObject.AddComponent<PlayerSpellBook>();
            spellBook.Initialize(orders, view);
            // This miniature has no baked light probes. Supply diffuse fill for the textured stone and foliage.
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(.60f,.62f,.65f);
            var ambient = new UnityEngine.Rendering.SphericalHarmonicsL2();
            ambient.AddAmbientLight(new Color(.35f,.36f,.4f));
            RenderSettings.ambientProbe = ambient;
            RenderSettings.reflectionIntensity = 0;
            if (!SwanPointer.StationMode) return;
            view.orthographic = false;
            view.nearClipPlane = .025f;
            view.farClipPlane = 12f;
            view.clearFlags = CameraClearFlags.SolidColor;
            view.backgroundColor = Color.clear;
            view.allowHDR = false;
            view.GetUniversalAdditionalCameraData().allowXRRendering = true;
            view.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
#if UNITY_EDITOR
            view.transform.rotation=Quaternion.Euler(18,0,0);
            view.fieldOfView=32f;
#endif
            orders.Board.localScale = Vector3.one * TableScale;
            // Leave the optical display clear until the first stable head pose.
            sceneMask = view.cullingMask;
            view.cullingMask = 1<<PromptLayer;
            waitingForFirstView = true;
            if (encounter) encounter.enabled = false;
            cursor=RokidRayVisual.Create(view);
            handVisual=new RokidHandVisual(view);
            input.Notice+=ShowPrompt;
#if !UNITY_EDITOR
            Application.targetFrameRate = 90;
#endif
        }

        void OnDestroy()
        {
            if (input) input.Notice-=ShowPrompt;
            cursor?.Dispose();
            handVisual?.Dispose();
            if (prompt && prompt.transform.parent) Destroy(prompt.transform.parent.gameObject);
            if (promptFont) Destroy(promptFont);
        }

        void ShowPrompt(string zh,string en)
        {
            if (!prompt)
            {
                var plane=CampArt.Plane(view.transform,"Rokid hint",.00035f);
                plane.gameObject.layer=PromptLayer;
                plane.localPosition=new Vector3(0,.158f,1);
                var rect=(RectTransform)plane;
                rect.sizeDelta=new Vector2(1150,82);
                var go=new GameObject("Message",typeof(RectTransform),typeof(Text));
                go.layer=PromptLayer;
                prompt=go.GetComponent<Text>();
                prompt.rectTransform.SetParent(plane,false);
                prompt.rectTransform.sizeDelta=rect.sizeDelta;
                promptFont=Font.CreateDynamicFontFromOSFont(new[] { "Noto Sans CJK SC", "Noto Sans SC",
                    "Droid Sans Fallback", "PingFang SC", "Microsoft YaHei" },48);
                prompt.font=promptFont && promptFont.HasCharacter('棋') ? promptFont :
                    Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
                prompt.fontSize=48;
                prompt.resizeTextForBestFit=true;
                prompt.resizeTextMinSize=28;
                prompt.resizeTextMaxSize=48;
                prompt.color=new Color(1,.93f,.65f);
                prompt.alignment=TextAnchor.MiddleCenter;
                prompt.raycastTarget=false;
            }
            prompt.text=prompt.font==promptFont ? zh : en;
            prompt.enabled=true;
            hidePromptAt=Time.unscaledTimeAsDouble+1.7;
        }

        void PauseForTracking(bool pause)
        {
            if (trackingPaused==pause) return;
            trackingPaused=pause;
            if (pause)
            {
                Cancel("tracking");
                input.Clear();
                ShowPrompt("请连接眼镜，抬头看向前方","Check glasses and look ahead");
            }
            else
            {
                if (prompt) prompt.enabled=false;
                input.Clear();
            }
            if (orders) orders.PauseForTracking(pause);
        }

        internal bool UpdateTablePlacement(bool trackedAndFocused, double now)
        {
            if (input.ConsumeOriginChange())
            {
                // A controller request or a new OpenXR origin needs a fresh, stable pose.
                placementPending = true;
                trackedSince = -1;
                Cancel();
                input.Clear();
            }
            if (!placementPending) return false;
            if (!trackedAndFocused || !input.WornForPlacement())
            {
                trackedSince = -1;
                return true;
            }
            var head = view.transform;
            // The runtime can apply the new heading a frame after the origin event,
            // including a turn in place with no corresponding position change.
            if (trackedSince < 0 || (head.position-lastHeadPosition).sqrMagnitude > .10f*.10f ||
                Quaternion.Angle(lastHeadRotation,head.rotation)>15f)
                trackedSince = now;
            lastHeadPosition = head.position;
            lastHeadRotation = head.rotation;
            if (now-trackedSince < .22) return true;

            var forward = Vector3.ProjectOnPlane(head.forward,Vector3.up);
            if (forward.sqrMagnitude < .001f) forward = Vector3.Cross(head.right,Vector3.up);
            forward.Normalize();
            var board = orders.Board;
            board.rotation = Quaternion.LookRotation(forward,Vector3.up);
            Vector3 gripHome = head.position + forward*GripForward - Vector3.up*GripBelowEyes;
            board.position += gripHome - handle.transform.position;
            Physics.SyncTransforms();
            if (waitingForFirstView)
            {
                view.cullingMask = sceneMask | (1<<PromptLayer);
                if (encounter) encounter.enabled = true;
                waitingForFirstView = false;
            }
            input.Clear();
            Debug.Log($"{(positioned ? "ROKID_RECENTERED" : "ROKID_TABLE_READY")} eye={head.position:F3} board={board.position:F3} grip={handle.transform.position:F3}");
            positioned = true;
            placementPending = false;
            return true; // Discard the frame sampled before moving the board.
        }

        void Update()
        {
            input.LockController=waitingForTarget && tapSource==AimSource.Controller;
            var frame = input.Read();
            double now=Time.unscaledTimeAsDouble;
            if (prompt && prompt.enabled && !trackingPaused && now>=hidePromptAt) prompt.enabled=false;
            if (!Application.isFocused && !Application.isEditor) { handVisual?.Hide(); Cancel(); return; }
            if (cursor!=null)
            {
                if (!input.HeadReady)
                {
                    handVisual.Hide();
                    if (trackingLostAt<0) { trackingLostAt=now; Cancel("tracking"); }
                    if (now-trackingLostAt>.45) PauseForTracking(true);
                    if (placementPending) trackedSince=-1;
                    return;
                }
                trackingLostAt=-1;
                if (trackingPaused)
                {
                    PauseForTracking(false);
                    input.RequestRecenter();
                }
                if (UpdateTablePlacement(true,now)) return;
                if (input.HandsEnabled) handVisual.Draw(frame.valid && frame.down ? frame.handSide : -1);
                else handVisual.Hide();
                if (handVisual.VisibleMask!=lastHandMask && now>=nextHandLog)
                {
                    lastHandMask=handVisual.VisibleMask;
                    nextHandLog=now+.4;
                    Debug.Log($"ROKID_HANDS mask={lastHandMask} enabled={input.HandsEnabled} source={input.Source}");
                }
            }
            Step(frame);
        }

        void UpdateRemoteCursor(PointerFrame frame)
        {
            if (!frame.valid || frame.cancelSpell) { cursor.Hide(); return; }
            float depth=cursorDepth>0 ? cursorDepth : Vector3.Distance(frame.ray.origin,orders.Board.position);
            cursor.Show(frame.ray,frame.ray.GetPoint(depth),frame.down,frame.handSide);
        }

        // A short stationary press picks an actor or spell. Continue showing its
        // normal drag preview until a second press, cancellation or timeout.
        void ResolveTap(ref PointerFrame frame)
        {
            if (!frame.valid || frame.cancelSpell) return;
            double now=Time.unscaledTimeAsDouble;
            if (waitingForTarget)
            {
                if (now>=targetDeadline || input.Source!=tapSource || orders.EntryLocked ||
                    (captured>=0 && !orders.Planning) || (captured<0 && !spellBook.Aiming))
                {
                    frame.valid=false;
                    input.Clear();
                    return;
                }
                frame.zoomStep=0;
                if (frame.pinchEdges!=0)
                {
                    waitingForTarget=false;
                    if (prompt) prompt.enabled=false;
                    frame.down=false;
                    frame.pinches=frame.pinchEdges=0;
                    input.Clear(); // Swallow the physical release of this confirmation.
                }
                else frame.down=true;
                return;
            }
            if (frame.pinchEdges!=0)
            {
                tapRay=frame.ray;
                tapDeadline=now+.4;
                tapSource=input.Source;
                tapEligible=true;
            }
            if (!tapEligible) return;
            if (now>tapDeadline || (moved && captured>=0) || input.Source!=tapSource ||
                (tapRay.GetPoint(.8f)-frame.ray.GetPoint(.8f)).sqrMagnitude>.014f*.014f)
                tapEligible=false;
            if (!frame.down)
            {
                if (tapEligible && (captured>=0 || spellBook.Aiming))
                {
                    waitingForTarget=true;
                    targetDeadline=now+4;
                    frame.down=true;
                    ShowPrompt("再点目标确认，按 X 取消","Tap a target or press X to cancel");
                }
                tapEligible=false;
            }
        }

        internal void Step(PointerFrame frame)
        {
            cursorDepth=0f;
            if (frame.remote) ResolveTap(ref frame);
            Dispatch(frame);
            if (cursor!=null && frame.remote) UpdateRemoteCursor(frame);
        }

        void Dispatch(PointerFrame frame)
        {
            if (frame.remote)
            {
                if (!frame.valid || frame.cancelSpell) { Cancel("remote"); return; }
                if (frame.zoomStep!=0 && captured<0 && !frame.down && !handle.Held)
                    handle.Zoom(frame.zoomStep);
            }
            if (encounter && encounter.Panel && !handle.Held && captured<0 &&
                encounter.Panel.Step(frame,frame.valid && frame.down && !wasDown))
            {
                cursorDepth=encounter.Panel.HoverDepth;
                healthDisplay.ResetSkillInput();
                ClearHover(frame.valid && frame.down);
                return;
            }
            if (spellBook.Step(frame, captured < 0 && !handle.Held))
            {
                cursorDepth=spellBook.RemoteHoverDepth;
                if (frame.remote && cursorDepth<=0 && Physics.Raycast(frame.ray,out var surface,
                    view.farClipPlane,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Collide))
                    cursorDepth=surface.distance;
                healthDisplay.ResetSkillInput();
                ClearHover(frame.valid && frame.down);
                return;
            }
            if (captured>=0 && frame.owner==captured && frame.awaitingHand)
            {
                rebaseHand=true;
                pendingDrag=Vector3.zero;
                return;
            }
            if (captured >= 0 && (!frame.valid || frame.owner != captured))
            {
                Cancel("tracking");
                return;
            }
            // Naked-hand drags are owned by the selected unit, not by the current gaze ray.
            // Keep mouse ray picking in the simulator, including its world-space target hits.
            if (captured>=0 && !frame.mouse && !frame.remote)
            {
                if (frame.down)
                {
                    UpdateHeldHand(frame);
                    if (moved)
                    {
                        var offset=handDelta;
                        float distance=offset.magnitude;
                        if (!direct && distance>PrecisionTravel)
                            offset*=1f+(ReachGain-1f)*(distance-PrecisionTravel)/distance;
                        orders.AimBoard(captured,grabFeet+orders.Board.InverseTransformVector(offset));
                    }
                }
                else Release(); // Opening fingers never moves the last visible endpoint.
                wasDown=frame.down;
                return;
            }

            var ray = frame.ray;
            bool hit = Physics.Raycast(ray,out var h,view.farClipPlane,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Collide);
            var target = hit ? h.collider.gameObject : null;
            var point = h.point;
            if (hit) cursorDepth=h.distance;
            float nearest=hit ? h.distance : view.farClipPlane;
            UnitHealth hero=null;
            bool barHit=false;
            if (captured<0 || orders.DraggingHealer)
            {
                hero=healthDisplay.PickHeroBar(ray,nearest,out var barPoint);
                if (hero)
                {
                    barHit=true;
                    target=hero.gameObject;
                    point=barPoint;
                    nearest=Vector3.Dot(point-ray.origin,ray.direction);
                    cursorDepth=nearest;
                }
                else if (hit)
                {
                    var unit=target.GetComponentInParent<UnitHealth>();
                    if (healthDisplay.CanFocus(unit)) hero=unit;
                }
            }
            if (captured<0)
            {
                double now=Time.unscaledTimeAsDouble;
                bool down=frame.valid && frame.down;
                bool edge=down && !wasDown;
                // A visible grip owns both hands until release, even over a nearby hero.
                if (handle.Step(frame,nearest,view.transform.position))
                {
                    cursorDepth=handle.Held ? handle.DragDepth : handle.HoverDepth;
                    healthDisplay.ResetSkillInput();
                    ClearHover(down);
                    return;
                }
                UnitHealth near=edge && frame.hasPinchPosition ? healthDisplay.NearPinch(frame.hand) : null;
                if (!near && healthDisplay.StepSkill(frame,ref nearest,edge,hero))
                {
                    if (nearest<view.farClipPlane) cursorDepth=nearest;
                    ClearHover(down);
                    return;
                }
                if (!down) retryOwner=-1;
                bool retry=down && retryOwner==frame.owner && now<=retryUntil &&
                    (frame.hand-missedHand).sqrMagnitude<.022f*.022f;
                if (near)
                {
                    hero=near;
                    point=frame.hand;
                }
                else if (!frame.mouse)
                {
                    if (!hero && (!hit || orders.IsFloor(h.collider)))
                    {
                        hero=healthDisplay.AssistHero(ray,nearest,out var assisted);
                        if (hero) point=assisted;
                    }
                    // A slight slip off a front hero's bar can hit a second hero
                    // far behind it. Protect the highlighted unit on the pinch edge
                    // only. A new bar, a nearer body or a direct grab wins immediately.
                    bool background=edge && !barHit && hero && hero!=recentHero &&
                        nearest>Vector3.Dot(recentPoint-ray.origin,ray.direction)+.012f;
                    if ((background || (!hero && (!hit || orders.IsFloor(h.collider)))) &&
                        now<=recentUntil && healthDisplay.CanFocus(recentHero) && WithinGrabMargin(ray))
                    {
                        hero=recentHero;
                        point=recentPoint;
                    }
                    else if (hero)
                    {
                        recentHero=hero;
                        recentPoint=point;
                        recentUntil=now+.14;
                    }
                }
                healthDisplay.SetFocus(hero);
                if (hero) cursorDepth=Vector3.Dot(point-ray.origin,ray.direction);
                if ((edge || retry) && hero && orders.Begin(frame.owner,hero.gameObject))
                {
                    captured=frame.owner;
                    recentHero=null;
                    retryOwner=-1;
                    healthDisplay.ResetSkillInput();
                    heldHero=hero;
                    direct=near;
                    grabFeet=orders.Board.InverseTransformPoint(hero.transform.position);
                    pressedDepth=Vector3.Dot(point-ray.origin,ray.direction);
                    // Assisted picks can snap off-ray. Measure motion from the real press.
                    pressedPoint=frame.remote ? ray.GetPoint(pressedDepth) : point;
                    handOrigin=frame.hand;
                    handSource=frame.handSource;
                    handDelta=pendingDrag=Vector3.zero;
                    rebaseHand=false;
                    peakHeldTravel=0f;
                    moved=false;
                }
                else if (edge && !frame.mouse && !frame.remote && !hero && (!hit || orders.IsFloor(h.collider)))
                {
                    // Let a slightly early pinch meet the gaze sample arriving just after it.
                    retryOwner=frame.owner;
                    retryUntil=now+.085;
                    missedHand=frame.hand;
                }
            }
            else
            {
                var offset=ray.GetPoint(pressedDepth)-pressedPoint;
                float threshold=frame.remote ? .42f : .16f;
                moved |= orders.Board.InverseTransformVector(offset).sqrMagnitude > threshold*threshold;
                if (moved)
                {
                    bool floor=hit && target==h.collider.gameObject && orders.IsFloor(h.collider);
                    orders.AimDrag(captured,point,target,ray,nearest,floor);
                }
                if (!frame.down) Release();
            }
            wasDown=frame.valid && frame.down;
        }
        bool wasDown;

        bool WithinGrabMargin(Ray ray)
        {
            // Near the player a small miss on the same bar spans a larger visual angle.
            // Measure at the highlighted point, capped both in metres and in angular size.
            float depth=Vector3.Dot(recentPoint-ray.origin,ray.direction);
            if(depth<=0f) return false;
            float radius=Mathf.Min(depth*.087f, Mathf.Clamp(orders.Board.TransformVector(Vector3.right*.80f).magnitude,.018f,.042f));
            return (ray.GetPoint(depth)-recentPoint).sqrMagnitude<=radius*radius;
        }

        void ClearHover(bool down)
        {
            recentHero=null;
            retryOwner=-1;
            healthDisplay.SetFocus(null);
            wasDown=down;
        }

        void Release()
        {
            orders.End(captured,false,!moved);
            TraceGesture(moved ? "drag" : orders.TapFeedbackHero ? "tap" : "hold");
            captured=-1;
            heldHero=null;
            healthDisplay.SetFocus(null);
        }

        void UpdateHeldHand(PointerFrame frame)
        {
            // Palm, fingertip midpoint and aim pose have different physical origins.
            if (rebaseHand || handSource!=frame.handSource)
            {
                handOrigin=frame.hand-handDelta;
                handSource=frame.handSource;
                pendingDrag=Vector3.zero;
                rebaseHand=false;
                return;
            }
            handDelta=Vector3.ProjectOnPlane(frame.hand-handOrigin,orders.Board.up);
            float distance=handDelta.magnitude;
            peakHeldTravel=Mathf.Max(peakHeldTravel,distance);
            if (moved) return;
            float threshold=frame.handSource==DragHandSource.PinchMidpoint ? DragThreshold : .016f;
            if (distance<threshold) { pendingDrag=Vector3.zero; return; }
            // Two held samples beyond the dead zone, on the same side of the press.
            moved=Vector3.Dot(pendingDrag,handDelta)>0;
            pendingDrag=handDelta;
        }

        void TraceGesture(string result)
        {
            var selected=orders.TapFeedbackHero;
            var source=cursor!=null ? input.Source.ToString() : handSource.ToString();
            Debug.Log($"BATTLEHEART_GESTURE {result} hero={heldHero?.name} selected={selected?.name} source={source} heldPeakMm={peakHeldTravel*1000f:F0}");
        }

        void Cancel(string reason="cancel")
        {
            if (spellBook) spellBook.Cancel();
            if (handle) handle.Cancel();
            if (captured >= 0)
            {
                orders.End(captured,true);
                TraceGesture(reason);
            }
            captured = -1;
            heldHero = null;
            recentHero=null;
            retryOwner=-1;
            if (healthDisplay) { healthDisplay.SetFocus(null); healthDisplay.ResetSkillInput(); }
            wasDown = false;
            if (waitingForTarget && prompt) prompt.enabled=false;
            waitingForTarget=tapEligible=false;
            cursor?.Hide();
        }
        void OnApplicationPause(bool paused) { if (paused) Cancel(); }
        void OnApplicationFocus(bool focused) { if (!focused) Cancel(); }
        void OnDisable()
        {
            Cancel();
            handVisual?.Hide();
            if (trackingPaused && orders) PauseForTracking(false);
        }
    }
}
