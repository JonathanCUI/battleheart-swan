using UnityEngine;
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
        GameObject cursor;
        Material cursorMaterial;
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
            view.cullingMask = 0;
            waitingForFirstView = true;
            if (encounter) encounter.enabled = false;
            cursor = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            cursor.name = "Station Pro cursor";
            cursor.layer = LayerMask.NameToLayer("Ignore Raycast");
            cursor.transform.localScale = Vector3.one * .008f;
            cursor.GetComponent<Collider>().enabled = false;
            var renderer=cursor.GetComponent<Renderer>();
            renderer.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
            cursorMaterial=new Material(Shader.Find("Universal Render Pipeline/Unlit"));
            renderer.sharedMaterial=cursorMaterial;
            cursor.SetActive(false);
#if !UNITY_EDITOR
            Application.targetFrameRate = 90;
#endif
        }

        void OnDestroy()
        {
            if (cursor) Destroy(cursor);
            if (cursorMaterial) Destroy(cursorMaterial);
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
                view.cullingMask = sceneMask;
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
            var frame = input.Read();
            if (cursor && UpdateTablePlacement(input.HeadReady && (Application.isFocused || Application.isEditor),
                Time.unscaledTimeAsDouble)) return;
            if (!Application.isFocused && !Application.isEditor) { Cancel(); return; }
            Step(frame);
        }

        void UpdateRemoteCursor(PointerFrame frame)
        {
            cursor.SetActive(frame.valid && !frame.cancelSpell);
            if (!cursor.activeSelf) return;
            // Reuse the winning hit. An independent physics ray would miss the UI,
            // health bars and grip, causing stereo disparity at the selection point.
            Ray ray=frame.ray;
            float depth=cursorDepth>0 ? cursorDepth : Vector3.Distance(ray.origin,orders.Board.position);
            var target=ray.GetPoint(depth);
            var eye=view.transform.position;
            float size=Mathf.Clamp(Vector3.Distance(eye,target)*.007f,.003f,.012f);
            cursor.transform.position=Vector3.MoveTowards(target,eye,size*.8f);
            cursor.transform.localScale=Vector3.one*size;
            cursorMaterial.color=frame.down ? new Color(1f,.68f,.10f) : new Color(.35f,1f,1f);
        }

        internal void Step(PointerFrame frame)
        {
            cursorDepth=0f;
            Dispatch(frame);
            if (cursor && frame.remote) UpdateRemoteCursor(frame);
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
            var source=cursor ? input.Source.ToString() : handSource.ToString();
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
            if (cursor) cursor.SetActive(false);
        }
        void OnApplicationPause(bool paused) { if (paused) Cancel(); }
        void OnApplicationFocus(bool focused) { if (!focused) Cancel(); }
        void OnDisable() => Cancel();
    }
}
