using UnityEngine;
using UnityEngine.Rendering.Universal;
using ByteDance.PICO.XR;

namespace Battleheart
{
    // The scene keeps its original colliders, navigation and order handlers.
    [DefaultExecutionOrder(-100)]
    [RequireComponent(typeof(KnightOrders))]
    public sealed class KnightPointer : MonoBehaviour
    {
        internal const float TableScale = .041f;
        const float GripForward = .32f, GripBelowEyes = .29f;
        KnightOrders orders;
        PlazaHealthDisplay healthDisplay;
        UnitHealth heldHero;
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
        const float DragThreshold = .022f;
        bool moved, positioned;
        bool placementPending = true, waitingForFirstView;
        int sceneMask;
        double trackedSince = -1;
        Vector3 lastHeadPosition;
        GameObject cursor;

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
#if UNITY_ANDROID && !UNITY_EDITOR
            view.orthographic = false;
            view.nearClipPlane = .025f;
            view.farClipPlane = 12f;
            view.clearFlags = CameraClearFlags.SolidColor;
            view.backgroundColor = Color.clear;
            view.allowHDR = false;
            view.GetUniversalAdditionalCameraData().allowXRRendering = true;
            view.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            view.gameObject.AddComponent<PXR_Manager>().eyeTracking = true;
            input.handVisuals = view.gameObject.AddComponent<SwanHandVisuals>();
            orders.Board.localScale = Vector3.one * TableScale;
            // Keep passthrough visible while the headset is being put on.
            sceneMask = view.cullingMask;
            view.cullingMask = 0;
            waitingForFirstView = true;
            if (encounter) encounter.enabled = false;
            cursor = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            cursor.name = "Order cursor";
            cursor.transform.localScale = Vector3.one * .008f;
            cursor.GetComponent<Collider>().enabled = false;
            cursor.SetActive(false);
            Application.targetFrameRate = 90;
#endif
        }

        internal bool UpdateTablePlacement(bool trackedAndFocused, double now)
        {
            if (input.ConsumeOriginChange())
            {
                // The system owns the long press. Wait for poses in its new tracking space.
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
            if (trackedSince < 0 || (head.position-lastHeadPosition).sqrMagnitude > .10f*.10f)
                trackedSince = now;
            lastHeadPosition = head.position;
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
            Debug.Log($"{(positioned ? "BATTLEHEART_SWAN_RECENTERED" : "BATTLEHEART_SWAN_TABLE_READY")} eye={head.position:F3} board={board.position:F3} grip={handle.transform.position:F3}");
            positioned = true;
            placementPending = false;
            return true; // Discard the frame sampled before moving the board.
        }

        void Update()
        {
            var frame = input.Read();
#if UNITY_ANDROID && !UNITY_EDITOR
            if (UpdateTablePlacement(input.HeadReady && Application.isFocused,Time.unscaledTimeAsDouble)) return;
#endif
            if (!Application.isFocused && !Application.isEditor) { Cancel(); return; }
            Step(frame);
        }

        internal void Step(PointerFrame frame)
        {
            if (spellBook.Step(frame, captured < 0 && !handle.Held))
            {
                healthDisplay.ResetSkillInput();
                healthDisplay.SetFocus(null);
                if (cursor) cursor.SetActive(false);
                wasDown = frame.valid && frame.down;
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
            var ray = frame.ray;
            if (captured >= 0 && !frame.mouse)
            {
                if (frame.down) UpdateHeldHand(frame);
                // Anchor the drag to the original hit. Looking around cannot redirect a held order.
                ray = new Ray(view.transform.position, pressedPoint + handDelta*2.25f - view.transform.position);
            }
            bool hit = Physics.Raycast(ray,out var h,view.farClipPlane,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Collide);
            var target = hit ? h.collider.gameObject : null;
            var point = h.point;
            UnitHealth hero = null;
            if (captured<0 || orders.DraggingHealer)
            {
                hero=healthDisplay.PickHeroBar(ray,hit ? h.distance : view.farClipPlane,out var barPoint);
                if (hero)
                {
                    target=hero.gameObject;
                    point=barPoint;
                }
                else if (hit)
                {
                    var unit=target.GetComponentInParent<UnitHealth>();
                    if (healthDisplay.CanFocus(unit)) hero=unit;
                }
            }
            if (captured<0)
            {
                float nearest=target ? Vector3.Dot(point-ray.origin,ray.direction) : view.farClipPlane;
                if (!handle.Held && healthDisplay.StepSkill(frame,nearest,frame.valid && frame.down && !wasDown))
                {
                    healthDisplay.SetFocus(null);
                    if (cursor) cursor.SetActive(false);
                    wasDown=frame.valid && frame.down;
                    return;
                }
                if (handle.Step(frame,nearest))
                {
                    healthDisplay.ResetSkillInput();
                    healthDisplay.SetFocus(null);
                    if (cursor) cursor.SetActive(false);
                    wasDown=frame.valid && frame.down;
                    return;
                }
            }
            else handle.Cancel();
            healthDisplay.SetFocus(captured<0 ? hero : heldHero);
            if (cursor)
            {
                cursor.SetActive(captured<0 && target);
                if (cursor.activeSelf) cursor.transform.position = point - ray.direction*.005f;
            }
            if (captured < 0)
            {
                if (frame.valid && frame.down && !wasDown && target &&
                    !(encounter && encounter.RestartFrom(target)) &&
                    orders.Begin(frame.owner,hero ? hero.gameObject : target))
                {
                    captured = frame.owner;
                    healthDisplay.ResetSkillInput();
                    heldHero = hero;
                    pressedPoint = point;
                    pressedDepth=Vector3.Dot(point-ray.origin,ray.direction);
                    handOrigin=frame.hand;
                    handSource=frame.handSource;
                    handDelta=pendingDrag=Vector3.zero;
                    rebaseHand=false;
                    peakHeldTravel=0f;
                    moved = false;
                }
            }
            else
            {
                if (frame.mouse)
                {
                    var offset=ray.GetPoint(pressedDepth)-pressedPoint;
                    moved |= orders.Board.InverseTransformVector(offset).sqrMagnitude > .16f*.16f;
                }
                if (moved && (frame.down || frame.mouse))
                {
                    float depth=target ? Vector3.Dot(point-ray.origin,ray.direction) : view.farClipPlane;
                    bool floor=hit && target==h.collider.gameObject && orders.IsFloor(h.collider);
                    orders.AimDrag(captured,point,target,ray,depth,floor);
                }
                if (!frame.down)
                {
                    orders.End(captured,false,!moved);
                    TraceGesture(moved ? "drag" : orders.TapFeedbackHero ? "tap" : "hold");
                    captured = -1;
                    heldHero = null;
                    healthDisplay.SetFocus(null);
                }
            }
            wasDown = frame.valid && frame.down;
        }
        bool wasDown;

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
            handDelta=frame.hand-handOrigin;
            float distance=handDelta.magnitude;
            peakHeldTravel=Mathf.Max(peakHeldTravel,distance);
            if (moved) return;
            if (distance<DragThreshold) { pendingDrag=Vector3.zero; return; }
            // Two held samples beyond the dead zone, on the same side of the press.
            moved=Vector3.Dot(pendingDrag,handDelta)>0;
            pendingDrag=handDelta;
        }

        void TraceGesture(string result)
        {
            var selected=orders.TapFeedbackHero;
            Debug.Log($"BATTLEHEART_GESTURE {result} hero={heldHero?.name} selected={selected?.name} source={handSource} heldPeakMm={peakHeldTravel*1000f:F0}");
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
            if (healthDisplay) { healthDisplay.SetFocus(null); healthDisplay.ResetSkillInput(); }
            wasDown = false;
            if (cursor) cursor.SetActive(false);
        }
        void OnApplicationPause(bool paused) { if (paused) Cancel(); }
        void OnApplicationFocus(bool focused) { if (!focused) Cancel(); }
        void OnDisable() => Cancel();
    }
}
