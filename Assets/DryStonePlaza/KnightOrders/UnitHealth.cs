using UnityEngine;
using UnityEngine.Rendering;

namespace Battleheart
{
    [DisallowMultipleComponent]
    public sealed class UnitHealth : MonoBehaviour
    {
        [SerializeField, Min(1)] int capacity = 1;
        [SerializeField] SkinnedMeshRenderer skin;
        [SerializeField] Material damageTint, healTint;
        [SerializeField] SkinnedMeshRenderer overlay;
        [SerializeField] SlowShackle slowShackle;
        static readonly int BaseColor=Shader.PropertyToID("_BaseColor");
        const float HealRise=.085f, HealDuration=.52f;
        [SerializeField] SkinnedMeshRenderer mountSkin;
        SkinnedMeshRenderer mountTint;
        Material ink;
        Color hurtColor,healColor;
        float hurtPeak,hurtDuration,healFrom,revealUntil;
        float hurtAt=float.NegativeInfinity,healAt=float.NegativeInfinity;
        internal bool Reveal => Time.time < revealUntil;
        float lost;
        internal void ResetReinforcement() => lost=0;
        internal PanicRun Panic { get; private set; }
        internal bool Afraid => Panic!=null && Panic.Active && Alive;
        internal void Frighten(Vector3 roar,int slot)
        {
            if(!Alive || !Battlefield || Battlefield.EntryLocked)return;
            Panic ??= new PanicRun(this);
            Panic.Start(roar,slot);
        }
        double shieldUntil;
        internal bool Shielded => Alive && Time.timeAsDouble < shieldUntil;
        double rallyUntil;
        SpellEffect rallyLight;
        internal bool Inspired => Alive && Time.timeAsDouble < rallyUntil;
        internal void Inspire()
        {
            if (!Alive || !isActiveAndEnabled) return;
            rallyUntil = Time.timeAsDouble + 5.0;
            if (!Battlefield) return;
            if (!rallyLight)
            {
                rallyLight = SpellEffect.CreateAttached(Battlefield.Board, transform, "Fog_speedFast", .46f, .20f);
            }
            if (!rallyLight.gameObject.activeSelf) rallyLight.Play(.22f);
        }
        internal int AttackDamage(int baseDamage) => Inspired ? baseDamage + Battlefield.Combat.rallyBonus : baseDamage;
        ShieldWallVisual ward;
        HeroSkillBurst skillBurst;
        internal void PlaySkillBurst(float secondsToRelease = 0f)
        {
            if (secondsToRelease > HeroSkillBurst.ApproachTime || !Battlefield || !Alive || !isActiveAndEnabled) return;
            if (!skillBurst) skillBurst = HeroSkillBurst.Create(transform, Battlefield.Board, skin);
            if (secondsToRelease > 0f) skillBurst.Prepare(secondsToRelease);
            else
            {
                Battlefield.EmphasizeSkillRelease();
                skillBurst.Play();
            }
        }
        internal void RaiseShield()
        {
            if (!Alive || !isActiveAndEnabled) return;
            shieldUntil=Time.timeAsDouble+5.0;
            if (!Battlefield) return;
            if (!ward) ward=ShieldWallVisual.Create(this,Battlefield.Board);
            ward.gameObject.SetActive(true);
        }
        bool venomPulse;
        bool gazeFocused;
        internal KnightOrders Battlefield { get; set; }
        internal float BattleTime => Battlefield ? Battlefield.BattleTime : Time.time;

        internal void SetDragonPulse(){hurtPeak=.38f;hurtDuration=.17f;}

        void Awake()
        {
            if (slowShackle && TryGetComponent(out Animator walker) && walker.runtimeAnimatorController)
            {
                foreach (var parameter in walker.parameters)
                    if (parameter.nameHash == StrideRate && parameter.type == AnimatorControllerParameterType.Float)
                    { strideAnimator = walker; break; }
            }
            var body=GetComponent<MeleeSurface>();
            if (!skin && body) skin=body.Skin;
            if (!damageTint && body) damageTint=body.HitTint;
            bool enemy=GetComponent<SkeletonTarget>()!=null;
            hurtPeak=enemy?.90f:.76f;
            hurtDuration=enemy?.26f:.32f;
            if(damageTint) hurtColor=damageTint.GetColor(BaseColor);
            if(healTint) healColor=healTint.GetColor(BaseColor);
        }
        public static Material CreateTintMaterial(Shader shader)
        {
            var m=new Material(shader){name="Character pulse"};
            m.SetFloat("_Surface",1);m.SetFloat("_ZWrite",0);
            m.SetFloat("_SrcBlend",(float)BlendMode.SrcAlpha);m.SetFloat("_DstBlend",(float)BlendMode.OneMinusSrcAlpha);
            // Match CharacterPulse.mat. MR uses the framebuffer alpha for passthrough,
            // so a faint tint must not replace the opaque character's coverage.
            m.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
            m.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
            m.SetOverrideTag("RenderType","Transparent");m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.renderQueue=(int)RenderQueue.Transparent;m.SetColor(BaseColor,new Color(1,1,1,0));
            return m;
        }
        public static SkinnedMeshRenderer CreateTintOverlay(SkinnedMeshRenderer source,Material material)
        {
            var go=new GameObject("Character tint");go.SetActive(false);go.layer=source.gameObject.layer;
            go.transform.SetParent(source.transform,false);
            var layer=go.AddComponent<SkinnedMeshRenderer>();
            layer.sharedMesh=source.sharedMesh;layer.bones=source.bones;layer.rootBone=source.rootBone;
            layer.localBounds=source.localBounds;layer.quality=source.quality;layer.updateWhenOffscreen=source.updateWhenOffscreen;
            layer.shadowCastingMode=ShadowCastingMode.Off;layer.receiveShadows=false;
            var slots=source.sharedMaterials;
            for(int i=0;i<slots.Length;i++) slots[i]=material;
            layer.sharedMaterials=slots;
            return layer;
        }
        void Pulse(bool healing)
        {
            float now=Time.time;
            revealUntil=now+.9f;
            if(!skin || !(healing?healTint:damageTint))return;
            PrepareOverlay();
            if(healing){healFrom=HealingWeight(now);healAt=now;}
            else hurtAt=now;
            overlay.gameObject.SetActive(true);
            Draw(now);
        }
        void PrepareOverlay()
        {
            if(!ink)
            {
                if(!overlay)
                {
                    // Older scenes have the original skin and tint references only.
                    var shader=Shader.Find("Universal Render Pipeline/Unlit");
                    ink=CreateTintMaterial(shader?shader:(damageTint?damageTint:healTint).shader);
                    overlay=CreateTintOverlay(skin,ink);
                }
                else
                {
                    ink=new Material(overlay.sharedMaterial);
                    var slots=overlay.sharedMaterials;
                    for(int i=0;i<slots.Length;i++)slots[i]=ink;
                    overlay.sharedMaterials=slots;
                }
                if (mountSkin) mountTint=CreateTintOverlay(mountSkin,ink);
            }
        }
        internal void SetGazeFocus(bool value)
        {
            if (gazeFocused==value || !skin) return;
            gazeFocused=value;
            if (value)
            {
                PrepareOverlay();
                overlay.gameObject.SetActive(true);
            }
            if (ink) Draw(Time.time);
        }
        float HealingWeight(float now)
        {
            float t=now-healAt;
            if(t<HealRise)return Mathf.SmoothStep(healFrom,.68f,t/HealRise);
            return .68f*(1f-Mathf.SmoothStep(0f,1f,(t-HealRise)/(HealDuration-HealRise)));
        }
        void Draw(float now)
        {
            float damage=hurtPeak*(1f-Mathf.SmoothStep(0f,1f,(now-hurtAt)/hurtDuration));
            float heal=HealingWeight(now)*(1f-damage);
            float weight=damage+heal;
            var color=Color.Lerp(healColor,venomPulse?new Color(.74f,.34f,1f):hurtColor,damage/Mathf.Max(weight,.00001f));
            float focus=gazeFocused ? .075f*(1f-weight) : 0f;
            color=Color.Lerp(color,PlazaHealthDisplay.FocusColor,focus/Mathf.Max(.001f,focus+weight));
            color.a=focus+weight;ink.SetColor(BaseColor,color);
            bool visible=gazeFocused || now-hurtAt<hurtDuration || now-healAt<HealDuration;
            if (mountTint && mountTint.gameObject.activeSelf!=visible) mountTint.gameObject.SetActive(visible);
            if (!visible) overlay.gameObject.SetActive(false);
        }
        void LateUpdate()
        {
            if (rallyLight && rallyLight.gameObject.activeSelf && !Inspired) rallyLight.gameObject.SetActive(false);
            if (ink && overlay.gameObject.activeSelf) Draw(Time.time);
            float stride = MovementMultiplier;
            if (strideAnimator && lastStride != stride && strideAnimator.isInitialized)
            {
                strideAnimator.SetFloat(StrideRate, stride);
                lastStride = stride;
            }
        }
        void OnDisable()
        {
            hurtAt=healAt=float.NegativeInfinity;healFrom=0;
            gazeFocused=false;
            slowedUntil=float.NegativeInfinity;
            shieldUntil=0;
            rallyUntil=0;
            if (rallyLight) rallyLight.gameObject.SetActive(false);
            if (ward) ward.gameObject.SetActive(false);
            lastStride = float.NaN;
            if(slowShackle)slowShackle.gameObject.SetActive(false);
            if(overlay)overlay.gameObject.SetActive(false);
            if(mountTint)mountTint.gameObject.SetActive(false);
        }
        void OnDestroy(){if(ink)Destroy(ink);}

        ParticleSystem recoveryLight;
        internal bool HealOne() => Heal(1);
        internal bool Heal(int amount)
        {
            if (!Alive) return false;
            bool gained = lost > 0;
            if (gained) lost=Mathf.Max(0f,lost-amount);
            Pulse(true);
            if (Battlefield)
            {
                if (!recoveryLight)
                {
                    recoveryLight = Instantiate(Resources.Load<GameObject>("CombatVfx/Regeneration_health").GetComponent<ParticleSystem>(), Battlefield.Board, false);
                    recoveryLight.transform.SetPositionAndRotation(transform.position, Battlefield.Board.rotation);
                    recoveryLight.transform.localScale = Vector3.one * .78f;
                    recoveryLight.transform.SetParent(transform, true);
                }
                recoveryLight.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                recoveryLight.Play(true);
            }
            return gained;
        }
        // Applied before the first spawn. Keep authored capacity intact on replay.
        internal float CapacityScale { get; set; } = 1f;
        public float Maximum => Mathf.Max(1,capacity)*CapacityScale;
        public float Current => Mathf.Max(0f, Maximum - lost);
        public bool Alive => Current > 0;

        const float SlowDuration = 1.7f;
        static readonly int StrideRate = Animator.StringToHash("StrideRate");
        Animator strideAnimator;
        float lastStride = float.NaN;
        float slowedUntil=float.NegativeInfinity;
        internal float HourglassFraction => Alive && slowShackle && slowShackle.UsesHourglass
            ? Mathf.Clamp01((slowedUntil - BattleTime) / SlowDuration) : 0f;
        internal float MovementMultiplier => BattleTime < slowedUntil ? .60f : 1f;
        internal void SlowMovement()
        {
            if(!Alive)return;
            slowedUntil=BattleTime+SlowDuration;
            if(slowShackle)slowShackle.Show();
        }

        internal void TakeOneHit() => TakeDamage(1);

        internal void TakeDamage(float points,bool venom=false)
        {
            if (!Alive) return;
            lost=Mathf.Min(Maximum,lost+points*(Shielded ? .5f : 1f));
            if (!Alive && Battlefield) Battlefield.Sound.Fall(this);
            if (!Alive && recoveryLight) recoveryLight.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
            venomPulse=venom;
            Pulse(false);
        }

        // Older plaza scenes stored the maximum directly on each combat controller.
        internal static UnitHealth FindOrCreate(GameObject unit, int previousMaximum)
        {
            var health = unit.GetComponent<UnitHealth>();
            if (health) return health;
            health = unit.AddComponent<UnitHealth>();
            health.capacity = Mathf.Max(1, previousMaximum);
            return health;
        }
    }
}
