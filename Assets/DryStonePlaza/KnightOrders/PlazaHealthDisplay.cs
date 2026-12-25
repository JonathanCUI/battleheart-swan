using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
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
            [NonSerialized] public HeroSkillIcon skill;
            [NonSerialized] public CampArt.Meter meter;
            [NonSerialized] public VenomStatus venom;
            [NonSerialized] public SkeletonTarget enemy;
            [NonSerialized] public Image[] statusIcons;
            [NonSerialized] public int statusMask;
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
        readonly Sprite[] statusSprites = new Sprite[6];
        readonly HeroSkillIcon[] touched=new HeroSkillIcon[2];
        readonly HeroSkillIcon[] directTouched=new HeroSkillIcon[2];

        internal void RegisterReinforcement(SkeletonTarget unit, SkeletonTarget template)
        {
            var sample=Array.Find(bars,x=>x.health.transform==template.transform);
            var panel=new GameObject("Reinforcement health").transform;
            panel.SetParent(sample.panel.parent,false);
            panel.gameObject.SetActive(false);
            Array.Resize(ref bars,bars.Length+1);
            bars[bars.Length-1]=new Bar{health=unit.GetComponent<UnitHealth>(),panel=panel,height=sample.height};
        }

        void Start()
        {
            frameColor=new MaterialPropertyBlock();
            var atlas = Resources.Load<Texture2D>("BattleStatusRunes");
            for (int i = 0; i < 4; i++)
                statusSprites[i] = Sprite.Create(atlas, new Rect(i % 2 * 256, (1 - i / 2) * 256, 256, 256),
                    Vector2.one * .5f, 100, 0, SpriteMeshType.FullRect);
            statusSprites[4] = PlayerSpellBook.Art((int)PlayerSpell.Rally);
            var art=Resources.Load<Texture2D>("WyrmUI");
            if(art)statusSprites[5]=Sprite.Create(art,new Rect(896,0,128,128),Vector2.one*.5f,100,0,SpriteMeshType.FullRect);
            foreach (var bar in bars)
            {
                bar.venom = bar.health.GetComponent<VenomStatus>();
                bar.enemy = bar.health.GetComponent<SkeletonTarget>();
                bool enemy=Array.IndexOf(knightOrders.Party,bar.health)<0;
                foreach(var old in bar.panel.GetComponentsInChildren<MeshRenderer>(true))old.enabled=false;
                bar.panel.localScale=new Vector3(1.04f,1.04f,1f);
                var gauge=CampArt.Plane(bar.panel,"Camp life",.01f);
                bar.meter=new CampArt.Meter(gauge,enemy,139);
                if (enemy) continue;
                bar.heroFrame=bar.panel.Find("Bar frame").GetComponent<Renderer>();
                bar.frameScale=bar.heroFrame.transform.localScale;
                heroes.Add(bar.health,bar);
                bar.skill=HeroSkillIcon.Create(bar.panel,bar.health);
            }
        }

        void RefreshStatus(Bar bar)
        {
            int mask = 0;
            if (bar.health.isActiveAndEnabled && bar.health.Alive && knightOrders.isActiveAndEnabled && !knightOrders.EntryLocked)
            {
                if (bar.health.Afraid) mask |= 32;
                if (bar.venom && bar.venom.Poisoned) mask |= 1;
                if (bar.health.MovementMultiplier < 1f) mask |= 2;
                if (bar.enemy && bar.enemy.ShowHeavyChop) mask |= 4;
                if (bar.enemy && bar.enemy.ShowFlailCombo) mask |= 8;
                if (bar.health.Inspired || (bar.enemy && bar.enemy.Enraged)) mask |= 16;
            }
            if (mask == bar.statusMask) return;
            bar.statusMask = mask;
            if (bar.statusIcons == null)
            {
                var root = new GameObject("Battle status", typeof(RectTransform), typeof(Canvas));
                root.transform.SetParent(bar.panel, false);
                root.transform.localPosition = new Vector3(.91f, .02f, -.025f);
                root.transform.localScale = Vector3.one * .01f;
                root.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
                bar.statusIcons = new Image[statusSprites.Length];
                for (int i = 0; i < bar.statusIcons.Length; i++)
                {
                    var icon = new GameObject("Status", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
                    icon.rectTransform.SetParent(root.transform, false);
                    icon.rectTransform.sizeDelta = Vector2.one * 66f;
                    icon.rectTransform.anchoredPosition = new Vector2(i * 68f, 0f);
                    icon.raycastTarget = false;
                    bar.statusIcons[i] = icon;
                }
            }
            int slot = 0;
            for (int i = 0; i < statusSprites.Length; i++)
            {
                if ((mask & (1 << i)) == 0) continue;
                var image = bar.statusIcons[slot++];
                image.sprite = statusSprites[i];
                image.enabled = true;
            }
            for (; slot < bar.statusIcons.Length; slot++) bar.statusIcons[slot].enabled = false;
        }

        void OnDestroy()
        {
            foreach (var sprite in statusSprites) if (sprite) Destroy(sprite);
        }

        internal bool CanFocus(UnitHealth unit) => unit && unit.isActiveAndEnabled && unit.Alive && !unit.Afraid &&
            knightOrders.isActiveAndEnabled && !knightOrders.EntryLocked && heroes.ContainsKey(unit);

        internal bool StepSkill(PointerFrame frame,ref float nearest,bool pinch,bool overHero=false)
        {
            HeroSkillIcon gaze=null;
            foreach (var bar in heroes.Values)
            {
                if (!bar.skill.isActiveAndEnabled || !CanFocus(bar.health)) continue;
                float depth=bar.skill.RayHitDepth(frame.ray,!frame.mouse && !overHero);
                if (depth>=nearest) continue;
                nearest=depth;
                gaze=bar.skill;
            }
            // Let the eye move up to read the card. Only the icon accepts a cast.
            HeroSkillIcon reading=null;
            if (!gaze && !overHero)
                foreach (var bar in heroes.Values)
                    if (bar.skill.isActiveAndEnabled && CanFocus(bar.health) && bar.skill.Reading(frame.ray))
                    {
                        reading=bar.skill;
                        break;
                    }
            foreach (var bar in heroes.Values)
                if (bar.skill.isActiveAndEnabled)
                    bar.skill.SetGazeFocus(bar.skill==gaze || bar.skill==reading,Time.unscaledTimeAsDouble);

            // Station Pro tips have already been sampled before ray dispatch.
            if (!frame.remote && TryPoke(frame)) return true;
            if (gaze && (pinch || frame.pinchEdges!=0)) gaze.Use();
            return gaze || reading;
        }

        internal bool TryPoke(PointerFrame frame)
        {
            var left=PickPoke(0,(frame.trackedTips&1)!=0,frame.leftIndexTip,frame.remote);
            var right=PickPoke(1,(frame.trackedTips&2)!=0,frame.rightIndexTip,frame.remote);
            var pressed=left ? left : right;
            if (!pressed) return false;
            pressed.Use();
            return true;
        }

        // Use the visible span from the feet to the bar for selection only.
        // This covers loose clothing, the head and gaps in a casting pose without
        // inflating any of the colliders used for combat, pathfinding or occlusion.
        internal UnitHealth AssistHero(Ray ray,float nearest,out Vector3 point)
        {
            point=default;
            UnitHealth winner=null;
            float best=float.PositiveInfinity;
            float scale=knightOrders.Board.TransformVector(Vector3.up).magnitude;
            foreach (var bar in heroes.Values)
            {
                if (!CanFocus(bar.health) || !bar.panel.gameObject.activeInHierarchy) continue;
                var bottom=bar.health.transform.position+Vector3.up*(scale*.18f);
                var top=bar.panel.position;
                // Project the vertical segment into the plane normal to the gaze ray.
                var span=Vector3.ProjectOnPlane(top-bottom,ray.direction);
                float t=Mathf.Clamp01(Vector3.Dot(ray.origin-bottom,span)/Mathf.Max(1e-8f,span.sqrMagnitude));
                var center=Vector3.Lerp(bottom,top,t);
                float depth=Vector3.Dot(center-ray.origin,ray.direction);
                if (depth<=0 || depth>nearest+scale*.5f) continue;
                float miss=(ray.GetPoint(depth)-center).magnitude;
                float radius=scale*.38f+Mathf.Min(scale*.27f,depth*.013f);
                if (miss>radius || miss/depth>=best) continue;
                best=miss/depth;
                winner=bar.health;
                point=center;
            }
            return winner;
        }

        internal UnitHealth NearPinch(Vector3 pinch,bool directGrab=false)
        {
            float scale=knightOrders.Board.TransformVector(Vector3.up).magnitude;
            float best=directGrab ? .027f : Mathf.Clamp(scale*.48f+.004f,.013f,.033f);
            UnitHealth winner=null;
            foreach(var bar in heroes.Values)
            {
                if(!CanFocus(bar.health) || !bar.panel.gameObject.activeInHierarchy) continue;
                Vector3 feet=bar.health.transform.position;
                float margin=directGrab ? .023f : .006f;
                if(pinch.y<feet.y-(directGrab ? margin : .008f) || pinch.y>bar.panel.position.y+margin) continue;
                float gap=Vector3.ProjectOnPlane(pinch-feet,Vector3.up).magnitude;
                if(gap>=best) continue;
                best=gap;
                winner=bar.health;
            }
            return winner;
        }
        HeroSkillIcon PickPoke(int hand,bool tracked,Vector3 position,bool remote)
        {
            var contacts=remote ? directTouched : touched;
            var last=contacts[hand];
            if (last && (!last.isActiveAndEnabled || (tracked ? last.Retracted(position) : !remote)))
                contacts[hand]=null;
            HeroSkillIcon first=null;
            float earliest=float.PositiveInfinity;
            foreach (var bar in heroes.Values)
            {
                if (!bar.skill.isActiveAndEnabled || !CanFocus(bar.health)) continue;
                float contact=bar.skill.PokeFraction(hand,tracked,position,remote);
                if (contact>=earliest) continue;
                earliest=contact;
                first=bar.skill;
            }
            // One forward stroke cannot fire another hero behind the first icon.
            if (contacts[hand] || !first) return null;
            contacts[hand]=first;
            return first;
        }

        // Independent of hover/reset events from the controller or a missing ray.
        internal void ResetPokes()
        {
            directTouched[0]=directTouched[1]=null;
            foreach (var bar in heroes.Values) if (bar.skill) bar.skill.ResetPokes();
        }

        internal void ResetSkillInput()
        {
            touched[0]=touched[1]=null;
            foreach (var bar in heroes.Values) if (bar.skill.isActiveAndEnabled) bar.skill.ResetInput();
        }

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
            if(!part)return;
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
                if (bar.skill)
                {
                    bool show=CanFocus(bar.health);
                    if (show!=bar.skill.gameObject.activeSelf) bar.skill.gameObject.SetActive(show);
                }
                RefreshStatus(bar);
                if (bar.hourglass)
                {
                    if (bar.health.isActiveAndEnabled && knightOrders.isActiveAndEnabled && bar.health.Alive)
                        bar.hourglass.Present(bar.health.HourglassFraction, dt);
                    else if (bar.ClockVisible) bar.hourglass.Hide();
                }
                if(knightOrders.EntryLocked || !bar.health.isActiveAndEnabled)
                {
                    if(bar.panel.gameObject.activeSelf) bar.panel.gameObject.SetActive(false);
                    continue;
                }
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
                bool visible = bar.emptyTime < .38f && (bar.enemy || bar.heroFrame || value < 1f || bar.health.Reveal || bar.ClockVisible || bar.statusMask != 0 || knightOrders.ShowHealthOf(bar.health.transform));
                if(visible)bar.meter?.Draw(value,bar.trail,bar.health==focused);
                if (bar.panel.gameObject.activeSelf != visible) bar.panel.gameObject.SetActive(visible);
                if (!visible) continue;
                float height=transform.TransformVector(Vector3.up*(bar.height+.12f)).magnitude;
                var anchor=bar.health.transform.position+Vector3.up*height;
                var facing=viewer ? anchor-viewer.transform.position : bar.panel.forward;
                bar.panel.SetPositionAndRotation(anchor,Quaternion.LookRotation(
                    facing.sqrMagnitude>1e-8f ? facing : Vector3.forward,Vector3.up));
                if (viewer && bar.skill) bar.skill.PlaceDescription(viewer.transform.position,Time.unscaledDeltaTime);
            }
        }
    }
}
