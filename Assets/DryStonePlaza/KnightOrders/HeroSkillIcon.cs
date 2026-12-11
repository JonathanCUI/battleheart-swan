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
        Text countdown;
        Sprite faceSprite, rimSprite, descriptionSprite;
        double readyAt;
        bool focused;
        struct Tip { public bool armed, tracked; public Vector3 previous; }
        readonly Tip[] tips=new Tip[2];
        const float Cooldown=10f;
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
            var atlas=Resources.Load<Texture2D>("PartySkills");
            int slot=(int)skill;
            var fire=skill==Skill.Fireburst ? Resources.Load<Texture2D>("FireburstSkill") : null;
            faceSprite=fire ? Tile(fire,0,0,128,128) : Tile(atlas,slot*128,0,128,128);
            rimSprite=Tile(atlas,384,0,128,128);
            descriptionSprite=fire ? Tile(fire,0,128,512,128) : Tile(atlas,0,128+slot*128,512,128);
            face=Picture("Skill",faceSprite,Vector2.one*Diameter);
            rim=Picture("Charge",rimSprite,Vector2.one*Diameter);
            rim.type=Image.Type.Filled;
            rim.fillMethod=Image.FillMethod.Radial360;
            rim.fillOrigin=(int)Image.Origin360.Top;
            countdown=Child<Text>("Seconds",Vector2.one*Diameter);
            countdown.font=Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            countdown.fontSize=44;
            countdown.fontStyle=FontStyle.Bold;
            countdown.alignment=TextAnchor.MiddleCenter;
            countdown.color=Color.white;
            description=Picture("Gaze description",descriptionSprite,new Vector2(257,64));
            description.rectTransform.anchoredPosition=new Vector2(0,84);
            Present();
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

        internal float RayHitDepth(Ray ray)
        {
            float dot=Vector3.Dot(ray.direction,transform.forward);
            if (dot<=.0001f) return float.PositiveInfinity;
            float depth=Vector3.Dot(transform.position-ray.origin,transform.forward)/dot;
            if (depth<=0) return float.PositiveInfinity;
            Vector2 p=transform.InverseTransformPoint(ray.GetPoint(depth));
            return p.sqrMagnitude<=PickRadius*PickRadius ? depth : float.PositiveInfinity;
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

        internal void SetGazeFocus(bool value)
        {
            if (focused==value) return;
            focused=value;
            Present();
        }
        internal void Use()
        {
            if (Remaining>0 || !owner.isActiveAndEnabled || !owner.Alive) return;
            switch (skill)
            {
                case Skill.GroupTaunt:
                    if (!owner.Battlefield || !owner.Battlefield.TryGroupTaunt()) return;
                    break;
                case Skill.AimedShot:
                case Skill.Fireburst: if (!support.TryPowerShot()) return; break;
                case Skill.GroupHeal: support.HealParty(); break;
            }
            readyAt=Time.timeAsDouble+Cooldown;
            Present();
            Debug.Log($"BATTLEHEART_SKILL {skill} {Cooldown}s");
        }
        internal void ResetInput()
        {
            tips[0]=tips[1]=default;
            focused=false;
            description.enabled=false;
        }
        void OnDisable() { if (description) ResetInput(); }
        void OnDestroy()
        {
            Destroy(faceSprite); Destroy(rimSprite); Destroy(descriptionSprite);
        }
        void LateUpdate() => Present();
        void Present()
        {
            float remaining=(float)Remaining;
            bool cooling=remaining>0f;
            float brightness=cooling ? .30f : (skill==Skill.AimedShot || skill==Skill.Fireburst) && !support.CanUsePowerShot ? .62f : 1f;
            face.color=new Color(brightness,brightness,brightness,1f);
            rim.enabled=cooling || focused;
            rim.color=owner.Shielded ? new Color(1f,.80f,.34f) : focused ? Color.white : new Color(.75f,.87f,.91f);
            rim.fillAmount=cooling ? 1f-remaining/Cooldown : 1f;
            countdown.enabled=cooling;
            if (cooling)
            {
                int seconds=Mathf.CeilToInt(remaining);
                if (seconds!=shownSeconds) { shownSeconds=seconds; countdown.text=seconds.ToString(); }
            }
            description.enabled=focused;
        }
        int shownSeconds;
    }
}
