using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR;

namespace Battleheart
{
    public sealed class PlazaHealthDisplay : MonoBehaviour
    {
        [Serializable]
        sealed class Bar
        {
            public UnitHealth health;
            public Transform panel, fill, recent;
            public SlowHourglass hourglass;
            public bool ClockVisible => hourglass && hourglass.gameObject.activeSelf;
            public float height;
            [NonSerialized] public float ratio, trail, hold, emptyTime;
            [NonSerialized] public Renderer heroFrame;
            [NonSerialized] public Vector3 frameScale;
        }

        [SerializeField] Bar[] bars;
        [SerializeField] KnightOrders knightOrders;
        Camera viewer;
        internal KnightOrders Orders => knightOrders;
        const float FillWidth = .96f;
        readonly Dictionary<UnitHealth,Bar> heroes = new Dictionary<UnitHealth,Bar>();
        MaterialPropertyBlock frameColor;
        internal static readonly Color FocusColor = new Color(1f,.83f,.34f);
        static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
        UnitHealth focused;

        void Start()
        {
            frameColor=new MaterialPropertyBlock();
            foreach (var bar in bars)
            {
                if (Array.IndexOf(knightOrders.Party,bar.health)<0) continue;
                bar.heroFrame=bar.panel.Find("Bar frame").GetComponent<Renderer>();
                bar.frameScale=bar.heroFrame.transform.localScale;
                heroes.Add(bar.health,bar);
            }
        }

        internal bool CanFocus(UnitHealth unit) => unit && unit.isActiveAndEnabled && unit.Alive &&
            knightOrders.isActiveAndEnabled && !knightOrders.EntryLocked && heroes.ContainsKey(unit);

        // Test the displayed rectangle without putting UI colliders into navigation or combat queries.
        internal UnitHealth PickHeroBar(Ray ray,float nearest,out Vector3 point)
        {
            UnitHealth owner=null;
            point=default;
            foreach (var pair in heroes)
            {
                var bar=pair.Value;
                if (!bar.panel.gameObject.activeInHierarchy || !CanFocus(bar.health)) continue;
                var normal=bar.panel.forward;
                float dot=Vector3.Dot(ray.direction,normal);
                if (dot<.0001f) continue;
                float depth=Vector3.Dot(bar.panel.position-ray.origin,normal)/dot;
                if (depth<=0 || depth>=nearest) continue;
                var hit=ray.GetPoint(depth);
                var local=bar.panel.InverseTransformPoint(hit);
                if (Mathf.Abs(local.x)>.55f || Mathf.Abs(local.y)>.21f) continue;
                nearest=depth;
                point=hit;
                owner=bar.health;
            }
            return owner;
        }

        internal void SetFocus(UnitHealth next)
        {
            if (!CanFocus(next)) next=null;
            if (focused==next) return;
            if (focused)
            {
                var bar=heroes[focused];
                bar.heroFrame.SetPropertyBlock(null);
                bar.heroFrame.transform.localScale=bar.frameScale;
                focused.SetGazeFocus(false);
            }
            focused=next;
            if (focused)
            {
                var bar=heroes[focused];
                frameColor.SetColor(BaseColor,FocusColor);
                bar.heroFrame.SetPropertyBlock(frameColor);
                bar.heroFrame.transform.localScale=Vector3.Scale(bar.frameScale,new Vector3(1.04f,1.5f,1f));
                focused.SetGazeFocus(true);
            }
        }
        void OnDisable() => SetFocus(null);

        void OnEnable()
        {
            if (bars == null) return;
            for (int i = 0; i < bars.Length; i++)
            {
                var bar = bars[i];
                if (bar.hourglass) bar.hourglass.Hide();
                bar.trail = bar.ratio = (float)bar.health.Current / bar.health.Maximum;
                bar.hold = bar.emptyTime = 0f;
                bar.panel.gameObject.SetActive(bar.health.isActiveAndEnabled && bar.health.Alive);
                SetWidth(bar.fill, bar.ratio);
                SetWidth(bar.recent, bar.trail);
            }
        }

        void LateUpdate() => Refresh(Time.deltaTime);

        internal Quaternion ViewRotation()
        {
            if (!viewer || !viewer.isActiveAndEnabled) viewer = Camera.main;
#if UNITY_ANDROID && !UNITY_EDITOR
            // Spatial windows can render natively without a Unity stereo camera.
            if (!viewer || !viewer.stereoEnabled)
            {
                var eye = InputDevices.GetDeviceAtXRNode(XRNode.CenterEye);
                if (eye.TryGetFeatureValue(CommonUsages.deviceRotation, out var rotation))
                    return rotation;
                return transform.rotation * Quaternion.Euler(35f, 0f, 0f);
            }
#endif
            return viewer ? viewer.transform.rotation : transform.rotation * Quaternion.Euler(35f, 0f, 0f);
        }

        static void SetWidth(Transform part, float fraction)
        {
            bool visible = fraction > .001f;
            if (part.gameObject.activeSelf != visible) part.gameObject.SetActive(visible);
            if (!visible) return;
            var scale = part.localScale;
            var position = part.localPosition;
            scale.x = FillWidth * fraction;
            position.x = (scale.x - FillWidth) * .5f;
            part.localScale = scale;
            part.localPosition = position;
        }

        internal void Refresh(float dt)
        {
            if (bars == null) return;
            if (!viewer || !viewer.isActiveAndEnabled) viewer = Camera.main;
            for (int i = 0; i < bars.Length; i++)
            {
                var bar = bars[i];
                if (bar.hourglass)
                {
                    if (bar.health.isActiveAndEnabled && knightOrders.isActiveAndEnabled && bar.health.Alive)
                        bar.hourglass.Present(bar.health.HourglassFraction, dt);
                    else if (bar.ClockVisible) bar.hourglass.Hide();
                }
                if(!bar.health.isActiveAndEnabled){if(bar.panel.gameObject.activeSelf)bar.panel.gameObject.SetActive(false);continue;}
                float value = (float)bar.health.Current / bar.health.Maximum;
                if (value < bar.ratio) bar.hold = .15f;
                if (value != bar.ratio) SetWidth(bar.fill, value);
                bar.ratio = value;
                if (bar.hold > 0f) bar.hold -= dt;
                else if (bar.trail != value)
                {
                    bar.trail = Mathf.MoveTowards(bar.trail, value, dt * 2.4f);
                    SetWidth(bar.recent, bar.trail);
                }
                bar.emptyTime = value <= 0f ? bar.emptyTime + dt : 0f;
                bool visible = bar.emptyTime < .38f && (bar.heroFrame || value < 1f || bar.health.Reveal || bar.ClockVisible || knightOrders.ShowHealthOf(bar.health.transform));
                if (bar.panel.gameObject.activeSelf != visible) bar.panel.gameObject.SetActive(visible);
                if (!visible) continue;
                float height=transform.TransformVector(Vector3.up*(bar.height+.12f)).magnitude;
                var anchor=bar.health.transform.position+Vector3.up*height;
                var facing=viewer ? Vector3.ProjectOnPlane(anchor-viewer.transform.position,Vector3.up) : Vector3.zero;
                if (facing.sqrMagnitude<1e-8f) facing=Vector3.ProjectOnPlane(bar.panel.forward,Vector3.up);
                bar.panel.SetPositionAndRotation(anchor,Quaternion.LookRotation(
                    facing.sqrMagnitude>=1e-8f ? facing : Vector3.forward,Vector3.up));
            }
        }
    }
}
