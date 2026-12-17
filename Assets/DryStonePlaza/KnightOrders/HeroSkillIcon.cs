using UnityEngine;
using UnityEngine.UI;

namespace Battleheart
{
    // A world-space control parented to the upright health bar. No physics colliders.
    internal sealed class HeroSkillIcon : MonoBehaviour
    {
        enum Skill { GroupTaunt, AimedShot, GroupHeal, Fireburst }
        const float Diameter=96f, PickRadius=52f;
        Skill skill;
        UnitHealth owner;
        SupportHero support;
        Image face, rim, description;
        internal Image Description => description;
        Transform board;
        RectTransform card;
        TablePanelFacing facing;
        float readWidth;
        Text countdown;
        Sprite faceSprite, rimSprite, descriptionSprite;
        double readyAt;
        bool focused;
        const double DescriptionDelay=2.0;
        double gazeBegan;
        internal bool Focused => focused;
        struct Tip { public bool armed, tracked; public Vector3 previous; }
        readonly Tip[] tips=new Tip[2];
        internal int Cooldown { get; private set; }
        internal double Remaining => System.Math.Max(0.0,readyAt-Time.timeAsDouble);

        internal static HeroSkillIcon Create(Transform panel,UnitHealth owner)
        {
            var go=new GameObject("Hero skill",typeof(RectTransform),typeof(Canvas));
            go.SetActive(false);
            var rect=(RectTransform)go.transform;
            rect.SetParent(panel,false);
            rect.localPosition=new Vector3(0,.78f,-.025f);
            rect.localScale=Vector3.one*.01f;
            rect.sizeDelta=Vector2.one*Diameter;
            go.GetComponent<Canvas>().renderMode=RenderMode.WorldSpace;
            var icon=go.AddComponent<HeroSkillIcon>();
            icon.Build(owner);
            return icon;
        }

        void Build(UnitHealth hero)
        {
            owner=hero;
            support=owner.GetComponent<SupportHero>();
            skill=!support ? Skill.GroupTaunt : support.Healer ? Skill.GroupHeal : support.FireMage ? Skill.Fireburst : Skill.AimedShot;
            var durations=hero.Battlefield.Cooldowns;
            Cooldown=skill==Skill.GroupTaunt ? durations.taunt : skill==Skill.GroupHeal ? durations.groupHeal :
                skill==Skill.Fireburst ? durations.fireburst : durations.aimedShot;
            var atlas=Resources.Load<Texture2D>("PartySkills");
            int slot=(int)skill;
            var fire=skill==Skill.Fireburst ? Resources.Load<Texture2D>("FireburstSkill") : null;
            faceSprite=CampArt.Badge(slot);
            rimSprite=CampArt.Badge(slot);
            // The rightmost 96 pixels of the baked labels are empty background.
            descriptionSprite=Tile(fire ? fire : atlas,0,fire ? 128 : 128+slot*128,416,128);
            face=Picture("Skill",faceSprite,Vector2.one*Diameter);
            rim=Picture("Charge",rimSprite,Vector2.one*Diameter);
            rim.type=Image.Type.Filled;
            rim.fillMethod=Image.FillMethod.Radial360;
            rim.fillOrigin=(int)Image.Origin360.Top;
            countdown=Child<Text>("Seconds",Vector2.one*Diameter);
            countdown.font=Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            countdown.fontSize=37;
            countdown.fontStyle=FontStyle.Bold;
            countdown.alignment=TextAnchor.MiddleCenter;
            countdown.color=Color.white;
            // The health bar is upright and non-uniformly scaled. Keep the text
            // on its own plane so yaw, tilt and letter proportions stay independent.
            board=hero.Battlefield.Board;
            card=(RectTransform)new GameObject("Skill details",typeof(RectTransform),typeof(Canvas)).transform;
            card.SetParent(board,false);
            card.sizeDelta=descriptionSprite.rect.size;
            card.pivot=new Vector2(.5f,0f);
            card.GetComponent<Canvas>().renderMode=RenderMode.WorldSpace;
            description=Picture("Gaze description",descriptionSprite,card.sizeDelta);
            description.rectTransform.SetParent(card,false);
            var duration=Child<Text>("Cooldown",new Vector2(150,48));
            duration.rectTransform.SetParent(card,false);
            duration.rectTransform.anchoredPosition=new Vector2(107,34);
            duration.font=countdown.font;
            duration.fontSize=23;
            duration.alignment=TextAnchor.MiddleRight;
            duration.color=new Color(.82f,.88f,.95f);
            duration.text=$"CD {Cooldown}s";
            card.gameObject.SetActive(false);
            Present();
        }

        internal void PlaceDescription(Vector3 eye,float dt)
        {
            if (!card.gameObject.activeSelf) return;
            var clearance=transform.TransformVector(Vector3.up*(Diameter*.5f)).magnitude+.004f;
            var anchor=transform.position+board.up*clearance;
            card.SetPositionAndRotation(anchor,facing.Update(board,anchor,eye,dt));
            // About 23 degrees across at normal seated distances. Do not resize
            // with every small movement of the headset or with tactical slow motion.
            float width=Mathf.Clamp(Vector3.Distance(eye,anchor)*.415f,.14f,.38f);
            if (readWidth<=0) readWidth=width;
            else if (Mathf.Abs(width-readWidth)>readWidth*.08f)
                readWidth=Mathf.MoveTowards(readWidth,width,.07f*dt);
            card.localScale=Vector3.one*(readWidth/(board.lossyScale.x*card.rect.width));
        }

        internal bool Reading(Ray ray)
        {
            if (!card.gameObject.activeSelf || readWidth<=0) return false;
            var plane=new Plane(card.forward,card.position);
            if (!plane.Raycast(ray,out float distance)) return false;
            var p=card.InverseTransformPoint(ray.GetPoint(distance));
            return Mathf.Abs(p.x)<=card.rect.xMax+8 && p.y>=-16 && p.y<=card.rect.yMax+8;
        }
        static Sprite Tile(Texture2D atlas,int x,int y,int w,int h) =>
            Sprite.Create(atlas,new Rect(x,atlas.height-y-h,w,h),Vector2.one*.5f,100,0,SpriteMeshType.FullRect);

        T Child<T>(string label,Vector2 size) where T : Graphic
        {
            var go=new GameObject(label,typeof(RectTransform),typeof(CanvasRenderer),typeof(T));
            var graphic=go.GetComponent<T>();
            graphic.raycastTarget=false;
            graphic.rectTransform.SetParent(transform,false);
            graphic.rectTransform.sizeDelta=size;
            return graphic;
        }
        Image Picture(string label,Sprite sprite,Vector2 size)
        {
            var image=Child<Image>(label,size);
            image.sprite=sprite;
            return image;
        }

        internal float RayHitDepth(Ray ray,bool assist=false)
        {
            float dot=Vector3.Dot(ray.direction,transform.forward);
            if (dot<=.0001f) return float.PositiveInfinity;
            float depth=Vector3.Dot(transform.position-ray.origin,transform.forward)/dot;
            if (depth<=0) return float.PositiveInfinity;
            Vector2 p=transform.InverseTransformPoint(ray.GetPoint(depth));
            // The larger exit radius steadies a highlighted icon through the pinch.
            // Never grow the region down onto an actual body or health bar hit.
            float radius=assist ? (focused ? 67f : 58f) : PickRadius;
            if (assist && p.y < -PickRadius) return float.PositiveInfinity;
            return p.sqrMagnitude<=radius*radius ? depth : float.PositiveInfinity;
        }
        const float FingerRetract=-.012f;
        internal bool Retracted(Vector3 position) => Vector3.Dot(position-transform.position,transform.forward)<FingerRetract;
        internal float PokeFraction(int hand,bool tracked,Vector3 position)
        {
            ref var tip=ref tips[hand];
            if (!tracked) { tip=default; return float.PositiveInfinity; }
            var local=transform.InverseTransformPoint(position);
            // XY in icon pixels, Z in metres, so the finger travel is independent of board zoom.
            local.z=Vector3.Dot(position-transform.position,transform.forward);
            float firstContact=float.PositiveInfinity;
            const float contact=-.002f;
            if (tip.armed && tip.tracked && tip.previous.z<contact && local.z>=contact)
            {
                float fraction=(contact-tip.previous.z)/(local.z-tip.previous.z);
                var hit=Vector3.Lerp(tip.previous,local,fraction);
                if (hit.x*hit.x+hit.y*hit.y<=PickRadius*PickRadius) firstContact=fraction;
                tip.armed=false;
            }
            if (local.z<FingerRetract) tip.armed=true;
            tip.previous=local;
            tip.tracked=true;
            return firstContact;
        }

        // Highlight and cast immediately. Only a continuous look at this icon
        // opens the card and cooldown digits, even during tactical slow motion.
        internal void SetGazeFocus(bool value,double now)
        {
            if (focused!=value)
            {
                focused=value;
                gazeBegan=now;
                if (!value) card.gameObject.SetActive(false);
            }
            else if (value && !card.gameObject.activeSelf && now-gazeBegan>=DescriptionDelay)
            {
                facing=default;
                readWidth=0;
                card.gameObject.SetActive(true);
                var camera=Camera.main;
                if (camera) PlaceDescription(camera.transform.position,0);
            }
            else return;
            if (isActiveAndEnabled) Present();
        }
        double rejectedUntil;
        internal void Use()
        {
            if (Remaining>0 || !owner.isActiveAndEnabled || !owner.Alive || owner.Afraid) return;
            rejectedUntil=Time.unscaledTimeAsDouble+.32;
            switch (skill)
            {
                case Skill.GroupTaunt:
                    if (!owner.Battlefield || !owner.Battlefield.TryGroupTaunt()) return;
                    break;
                case Skill.AimedShot:
                case Skill.Fireburst: if (!support.TryPowerShot()) return; break;
                case Skill.GroupHeal: support.HealParty(); break;
            }
            rejectedUntil=0;
            readyAt=Time.timeAsDouble+Cooldown;
            card.gameObject.SetActive(false);
            gazeBegan=Time.unscaledTimeAsDouble;
            Present();
            Debug.Log($"BATTLEHEART_SKILL {skill} {Cooldown}s");
        }
        internal void ResetInput()
        {
            tips[0]=tips[1]=default;
            SetGazeFocus(false,Time.unscaledTimeAsDouble);
        }
        void OnDisable() { if (description) ResetInput(); }
        void OnDestroy()
        {
            if (card) Destroy(card.gameObject);
            Destroy(faceSprite); Destroy(rimSprite); Destroy(descriptionSprite);
        }
        void LateUpdate() => Present();
        void Present()
        {
            float remaining=(float)Remaining;
            bool cooling=remaining>0f;
            float brightness=cooling ? .30f : (skill==Skill.AimedShot || skill==Skill.Fireburst) && !support.CanUsePowerShot ? .62f : 1f;
            face.color=new Color(brightness,brightness,brightness,1f);
            bool rejected=Time.unscaledTimeAsDouble<rejectedUntil;
            rim.enabled=cooling || focused || rejected;
            rim.color=rejected ? new Color(1f,.51f,.21f) : owner.Shielded ? new Color(1f,.80f,.34f) : focused ? Color.white : new Color(.75f,.87f,.91f);
            rim.fillAmount=cooling ? 1f-remaining/Cooldown : 1f;
            if(cooling)rim.color=new Color(.75f,.84f,.9f,.4f);
            countdown.enabled=cooling;
            if (countdown.enabled)
            {
                int seconds=Mathf.CeilToInt(remaining);
                if (seconds!=shownSeconds) { shownSeconds=seconds; countdown.text=seconds.ToString(); }
            }
        }
        int shownSeconds;
    }
}
