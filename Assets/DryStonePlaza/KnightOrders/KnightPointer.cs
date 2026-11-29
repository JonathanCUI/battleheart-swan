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
        KnightOrders orders;
        PlazaHealthDisplay healthDisplay;
        UnitHealth heldHero;
        PlazaEncounter encounter;
        BattlefieldHandle handle;
        Camera view;
        SwanPointer input;
        int captured = -1;
        Vector3 pressedPoint, pressedHand;
        bool moved, positioned;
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
            PlaceInFront();
            cursor = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            cursor.name = "Order cursor";
            cursor.transform.localScale = Vector3.one * .008f;
            cursor.GetComponent<Collider>().enabled = false;
            cursor.SetActive(false);
            Application.targetFrameRate = 90;
#endif
        }

        void PlaceInFront()
        {
            var forward = Vector3.ProjectOnPlane(view.transform.forward,Vector3.up).normalized;
            if (forward.sqrMagnitude < .01f) forward = Vector3.forward;
            orders.Board.SetPositionAndRotation(view.transform.position + forward*.80f - Vector3.up*.48f,
                Quaternion.LookRotation(forward,Vector3.up));
            Physics.SyncTransforms();
        }

        void Update()
        {
            var frame = input.Read();
#if UNITY_ANDROID && !UNITY_EDITOR
            if (!positioned && input.HeadReady)
            {
                PlaceInFront();
                positioned = true;
                Debug.Log("BATTLEHEART_SWAN_TABLE_READY unity=" + Application.unityVersion);
            }
            if (!positioned) return;
#endif
            if (!Application.isFocused && !Application.isEditor) { Cancel(); return; }
            Step(frame);
        }

        internal void Step(PointerFrame frame)
        {
            if (captured >= 0 && (!frame.valid || frame.owner != captured))
            {
                Cancel();
                return;
            }
            var ray = frame.ray;
            if (captured >= 0 && !frame.mouse)
            {
                var delta = frame.hand - pressedHand;
                moved |= delta.sqrMagnitude > .012f*.012f;
                // Anchor the drag to the original hit. Looking around cannot redirect a held order.
                ray = new Ray(view.transform.position, pressedPoint + delta*2.25f - view.transform.position);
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
                if (handle.Step(frame,nearest))
                {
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
                cursor.SetActive(target);
                if (target) cursor.transform.position = point - ray.direction*.005f;
            }
            if (captured < 0)
            {
                if (frame.valid && frame.down && !wasDown && target &&
                    !(encounter && encounter.RestartFrom(target)) &&
                    orders.Begin(frame.owner,hero ? hero.gameObject : target))
                {
                    captured = frame.owner;
                    heldHero = hero;
                    pressedPoint = point;
                    pressedHand = frame.hand;
                    moved = false;
                }
            }
            else
            {
                if (frame.mouse)
                {
                    var dragPoint=target ? point : ray.GetPoint(Vector3.Distance(ray.origin,pressedPoint));
                    moved |= orders.Board.InverseTransformVector(dragPoint-pressedPoint).sqrMagnitude > .16f*.16f;
                }
                if (moved)
                {
                    float depth=target ? Vector3.Dot(point-ray.origin,ray.direction) : view.farClipPlane;
                    bool floor=hit && target==h.collider.gameObject && orders.IsFloor(h.collider);
                    var snapped=orders.AimDrag(captured,point,target,ray,depth,floor);
                    if (snapped && cursor)
                    {
                        cursor.SetActive(true);
                        cursor.transform.position=snapped.position+orders.Board.TransformVector(Vector3.up*1.05f)-ray.direction*.005f;
                    }
                }
                if (!frame.down)
                {
                    orders.End(captured,false);
                    captured = -1;
                    heldHero = null;
                    healthDisplay.SetFocus(null);
                }
            }
            wasDown = frame.valid && frame.down;
        }
        bool wasDown;

        void Cancel()
        {
            if (handle) handle.Cancel();
            if (captured >= 0) orders.End(captured,true);
            captured = -1;
            heldHero = null;
            if (healthDisplay) healthDisplay.SetFocus(null);
            wasDown = false;
            if (cursor) cursor.SetActive(false);
        }
        void OnApplicationPause(bool paused) { if (paused) Cancel(); }
        void OnApplicationFocus(bool focused) { if (!focused) Cancel(); }
        void OnDisable() => Cancel();
    }
}
