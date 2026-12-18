using UnityEngine;

namespace Battleheart
{
    [RequireComponent(typeof(Animator), typeof(CapsuleCollider))]
    public sealed class SkeletonTarget : MonoBehaviour
    {
        public enum AttackStyle { Sword, FlailPair, HeavyChop, Grasp, Pounce, WolfBite, BoarCharge, BearSwipe }
        [SerializeField] AttackStyle style;
        internal Emberwing Dragon { get; set; }
        internal AttackStyle Style => style;
        [SerializeField] AnimationClip followUp;
        static readonly int SecondAttack=Animator.StringToHash("Base Layer.Follow Up");
        bool secondSwing, charging;
        internal bool Enraged => style==AttackStyle.BearSwipe && Alive && health.Current<=health.Maximum*.5f;
        int strikeState;
        float attackPhaseTime;
        Vector3[] leapRoute;
        int leapCorner;
        [SerializeField, HideInInspector] int hitsToDefeat = 3;
        [SerializeField] AnimationClip counterSwing;
        [SerializeField] float advanceSpeed=2.65f, standOff=1.26f;
        [SerializeField] Vector2 contactWindow=new Vector2(.24f,.405f);
        bool invading;
        bool guardReady;
        int entryTarget;
        bool pursuing;
        internal bool ShowHeavyChop => elapsed>=0f && !contact && (charging ||
            (style==AttackStyle.HeavyChop && elapsed<ChopRelease));
        float ChopRelease => counterSwing.length*.15f+.52f;
        internal bool ShowFlailCombo => style == AttackStyle.FlailPair && followUp && (elapsed >= 0f || secondSwing);

        internal bool Reserves(Vector3 goal,float gap)
        {
            var path=leapRoute ?? pursuit;
            if (path==null || path.Length==0) return false;
            var delta=path[path.Length-1]-goal;
            return delta.x*delta.x+delta.z*delta.z<gap*gap;
        }
        static readonly int Death = Animator.StringToHash("Base Layer.Death");
        const float CorpseHold = 1.5f;
        const float CorpseFadeSeconds = .85f;
        bool watchingDeath;
        double fadeStartsAt = double.PositiveInfinity;
        CorpseFade corpseFade;
        UnitHealth health;
        Animator animator;
        internal MeleeSurface Body { get; private set; }
        static readonly int Attack = Animator.StringToHash("Base Layer.Attack");
        static readonly int Pursue = Animator.StringToHash("Base Layer.Pursue");
        static readonly int Idle = Animator.StringToHash("Base Layer.Idle");
        static readonly int HitState = Animator.StringToHash("Base Layer.Hit");
        const float HitReleaseBlend = .075f;
        bool engaged, contact;
        SupportHero challenger;
        UnitHealth taunter;
        double tauntUntil, stunnedUntil;
        double holdHitUntil;
        internal bool Flying => Dragon && Dragon.Airborne;
        internal bool MovementLocked => Dragon || Stunned || holdHitUntil > 0;
        SpellEffect stunStars;
        internal bool Stunned => Time.timeAsDouble < stunnedUntil;

        internal void Stun(Transform board, float seconds)
        {
            if (Dragon || !Alive) return;
            stunnedUntil = Time.timeAsDouble + seconds;
            holdHitUntil = 0;
            ResetAttack();
            recovery = 0f;
            pursuit = null;
            planIn = 0f;
            animator.CrossFadeInFixedTime("Base Layer.Idle", .09f);
            if (!stunStars)
            {
                stunStars = SpellEffect.Create(board, "Stun_loop", "Stun stars", .43f);
                var body = GetComponent<CapsuleCollider>();
                Vector3 top = transform.TransformPoint(body.center + Vector3.up * (body.height * .5f));
                stunStars.transform.SetPositionAndRotation(top + board.TransformVector(Vector3.up * .67f), board.rotation);
                stunStars.transform.SetParent(transform, true);
            }
            if (!stunStars.gameObject.activeSelf) stunStars.Play(.20f);
        }

        void ClearStun()
        {
            stunnedUntil = 0;
            if (stunStars) stunStars.gameObject.SetActive(false);
        }
        internal bool Taunted => taunter && taunter.isActiveAndEnabled && taunter.Alive && Time.timeAsDouble < tauntUntil;
        internal Transform AttackTarget(KnightOrders orders) =>
            !engaged ? null : challenger ? challenger.transform : orders.KnightHealth.transform;
        Vector3[] pursuit;
        int nextCorner;
        float planIn;
        internal void Taunt(UnitHealth warrior, double until)
        {
            taunter = warrior;
            tauntUntil = until;
            if(Dragon)return;
            entryTarget = -1;
            // A blow or leap aimed at a different hero must not land after the call.
            if (challenger || !engaged)
                ChangeTarget(null);
        }

        void ChangeTarget(SupportHero support)
        {
            ResetAttack();
            pursuit = null;
            planIn = 0f;
            challenger = support;
            engaged = true;
            if (!MovementLocked) animator.CrossFadeInFixedTime(Idle, .10f);
        }

        void OnDisable()
        {
            holdHitUntil = 0;
            ClearStun();
            if (!taunter) return;
            taunter = null;
            engaged = false;
            challenger = null;
            pursuit = null;
            planIn = 0f;
            ResetAttack();
        }

        internal void Provoke(SupportHero source)
        {
            if (Dragon || invading || !Alive || (engaged && !challenger)) return;
            if(elapsed>=0f)return;
            if (challenger != source) { pursuit = null; planIn = 0f; }
            challenger = source;
            engaged = true;
        }
        bool CloseTo(SupportHero ally,KnightOrders orders) => ally && ally.Alive &&
            (orders.Board.InverseTransformPoint(ally.transform.position)-orders.Board.InverseTransformPoint(transform.position)).sqrMagnitude<=1.6f*1.6f &&
            orders.ClearSight(transform,ally.transform);

        internal void SetHealthScale(float scale)
        {
            // Inactive enemies in older scenes may not have run Awake yet.
            if (!health) health=UnitHealth.FindOrCreate(gameObject,hitsToDefeat);
            health.CapacityScale=scale;
        }
        // Reuse a reinforcement only once its full death and fade have finished.
        internal void Reinforce(int preferred,float strength)
        {
            SetHealthScale(strength);
            health.ResetReinforcement();
            gameObject.SetActive(true);
            ResetAttack();
            contact=engaged=false;
            pursuit=null;
            holdHitUntil=tauntUntil=0;
            taunter=null;
            challenger=null;
            recovery=planIn=0;
            GetComponent<CapsuleCollider>().enabled=true;
            animator.Play(Idle,0,0);
            EnterBattle(preferred);
        }
        internal void EnterBattle(int preferred)
        {
            invading=true;entryTarget=preferred;guardReady=style==AttackStyle.Sword;
        }
        internal bool DeflectArrow(Vector3 incoming,Transform board)
        {
            if(MovementLocked || !guardReady || elapsed>=0f || recovery>0f || !Alive)return false;
            var towardBow=Vector3.ProjectOnPlane(-incoming,board.up).normalized;
            if(Vector3.Dot(transform.forward,towardBow)<.55f)return false;
            guardReady=false;
            if(animator.layerCount>1)animator.Play(Flinch,1,0f);
            return true;
        }
        void Chase(KnightOrders orders,Transform target,float dt)
        {
            var board=orders.Board;
            var from=board.InverseTransformPoint(transform.position);
            var to=board.InverseTransformPoint(target.position);
            var direction=Vector3.ProjectOnPlane(from-to,Vector3.up).normalized;
            if(direction.sqrMagnitude<.01f)direction=Vector3.forward;
            float spacing=orders.StandDistance(transform,target,standOff);
            planIn-=dt;
            if (planIn<=0f)
            {
                planIn=.38f;
                bool found=false;
                for(int i=0;i<12 && !found;i++)
                {
                    float angle=((i+1)/2)*30f*(i%2==0?1f:-1f);
                    var endPoint=to+Quaternion.Euler(0f,angle,0f)*direction*spacing;
                    found=orders.TryPath(from,endPoint,out var end) && orders.EnemySlotFree(this,end) && orders.ClearSightFrom(end,transform,target);
                }
                if (found)
                {
                    pursuing=true;
                    pursuit=orders.BoardCorners();
                    nextCorner=1;
                }
                else if (pursuit==null && pursuing) { pursuing=false; animator.CrossFadeInFixedTime("Base Layer.Idle",.16f); }
            }
            if (pursuit == null) return;
            bool blending = animator.IsInTransition(0);
            var pose = blending ? animator.GetNextAnimatorStateInfo(0) : animator.GetCurrentAnimatorStateInfo(0);
            if (pose.fullPathHash != Pursue)
            {
                animator.CrossFadeInFixedTime(Pursue,.14f);
                return;
            }
            float stride = blending ? Mathf.Clamp01(animator.GetAnimatorTransitionInfo(0).normalizedTime) : 1f;
            float speed=Enraged ? advanceSpeed*1.3f : advanceSpeed;
            if (orders.March(transform,pursuit,ref nextCorner,dt*speed*stride,dt,0f))
            {
                pursuit=null;
                planIn=0f;
            }
        }
        float elapsed = -1f, recovery;
        static readonly int Flinch = Animator.StringToHash("Impact.Flinch");
        public bool Alive => isActiveAndEnabled && health && health.Alive && (!Dragon || Dragon.Targetable);

        void Awake()
        {
            animator = GetComponent<Animator>();
            Body = GetComponent<MeleeSurface>();
            health = UnitHealth.FindOrCreate(gameObject, hitsToDefeat);
        }

        internal void Engage()
        {
            if (Dragon || !Alive || (engaged && !challenger)) return;
            ResetAttack();challenger=null; pursuit=null;planIn=0f;pursuing=false;
            engaged = true;
            recovery = Mathf.Max(recovery, .24f);
        }

        internal void Tick(KnightOrders knight, float dt)
        {
            if (Dragon || !Alive || Stunned) return;
            recovery = Mathf.Max(0f, recovery - dt);
            if (holdHitUntil > 0 && !FinishHitReaction()) return;
            if (!counterSwing) return;
            if (taunter && !Taunted)
            {
                taunter = null;
                int nearest = knight.ClosestParty(knight.Board.InverseTransformPoint(transform.position));
                if (nearest < 0)
                {
                    ChangeTarget(null);
                    engaged = false;
                    return;
                }
                var next = knight.Party[nearest].GetComponent<SupportHero>();
                if (next != challenger) ChangeTarget(next);
            }
            if (challenger && !challenger.Alive) { challenger=null; engaged=false; pursuit=null; ResetAttack(); animator.CrossFadeInFixedTime("Base Layer.Idle",.10f); }
            if(invading && (!engaged || (!challenger && !knight.KnightHealth.Alive)))
            {
                ResetAttack();
                engaged=false;
                int next=entryTarget;
                if (next<0 || next>=knight.Party.Length || !knight.Party[next].isActiveAndEnabled || !knight.Party[next].Alive)
                    next=knight.ClosestParty(knight.Board.InverseTransformPoint(transform.position));
                entryTarget=-1;
                if (next>=0)
                {
                    challenger=knight.Party[next].GetComponent<SupportHero>();
                    engaged=true;
                }
                if(!engaged)return;
            }
            if (!engaged)
            {
                var near = knight.NearbySupport(transform);
                if (!near) return;
                Provoke(near);
            }
            var target=AttackTarget(knight);
            var here=knight.Board.InverseTransformPoint(transform.position);
            var offset=Vector3.ProjectOnPlane(here-knight.Board.InverseTransformPoint(target.position),Vector3.up);
            if(elapsed>=0f)
            {
                AdvanceAttack(knight,dt);
                return;
            }
            bool inReach=challenger?CloseTo(challenger,knight):knight.InEnemyReach(this);
            float spacing=knight.StandDistance(transform,target,standOff);
            bool chasingWarrior = invading || Taunted;
            bool needsSlot=chasingWarrior && (offset.magnitude>spacing+.13f || !knight.EnemySlotFree(this,here,false));
            float lungeRange = style == AttackStyle.BoarCharge ? 3.65f : 2.75f;
            bool canLunge = style == AttackStyle.Pounce || style == AttackStyle.BoarCharge;
            bool pounce=canLunge && recovery<=0 && offset.magnitude<=lungeRange &&
                offset.magnitude>spacing+.12f && TryLeap(knight,here,target,offset);
            if (!pounce && (!inReach || needsSlot) && (chasingWarrior || challenger))
            {
                elapsed=-1f;
                if (recovery<=0f) Chase(knight,target,dt);
                return;
            }
            if (!inReach && !pounce)
            {
                engaged = false;
                elapsed = -1f;
                // A stagger plays out even if the knight withdraws.
                if (recovery <= 0f) animator.CrossFadeInFixedTime("Base Layer.Idle", .12f);
                return;
            }
            pursuit=null;
            if (recovery > 0f) return;
            if (elapsed < 0f)
            {
                var look = Vector3.ProjectOnPlane((challenger ? challenger.transform.position : knight.KnightPosition) - transform.position, knight.BoardUp);
                if (!knight.Turn(transform,look,dt,12f)) return;
                charging=pounce && style==AttackStyle.BoarCharge && offset.magnitude>=2.1f;
                pursuing=false;
                strikeState=secondSwing && followUp?SecondAttack:Attack;
                animator.CrossFadeInFixedTime(strikeState, .07f, 0, 0f);
                elapsed = 0f;
                attackPhaseTime=0f;
                contact = false;
                if (Body) Body.ResetStroke();
            }
            AdvanceAttack(knight,dt);
        }

        bool TryLeap(KnightOrders orders,Vector3 from,Transform target,Vector3 offset)
        {
            var stop=orders.Board.InverseTransformPoint(target.position)+offset.normalized*orders.StandDistance(transform,target,standOff);
            if(!orders.TryPath(from,stop,out var end) || !orders.EnemySlotFree(this,end) || !orders.ClearSight(transform,target))return false;
            var route=orders.BoardCorners();
            if(route.Length!=2)return false;
            leapRoute=route;leapCorner=1;
            return true;
        }

        void ResetAttack()
        {
            elapsed=-1f;leapRoute=null;secondSwing=false;pursuing=false;charging=false;animator.speed=1f;
        }

        bool FinishHitReaction()
        {
            if (Time.timeAsDouble < holdHitUntil) return false;
            if (animator.GetCurrentAnimatorStateInfo(0).fullPathHash == Idle && !animator.IsInTransition(0))
            {
                holdHitUntil = 0;
                return true;
            }
            if (!animator.IsInTransition(0) || animator.GetNextAnimatorStateInfo(0).fullPathHash != Idle)
                animator.CrossFadeInFixedTime(Idle, HitReleaseBlend);
            return false;
        }

        void AdvanceAttack(KnightOrders orders,float dt)
        {
            var clip=secondSwing && followUp?followUp:counterSwing;
            elapsed+=dt;
            // Hold the raised axe briefly. Both the direction and the spider's landing are committed.
            bool windup=style==AttackStyle.HeavyChop && elapsed>clip.length*.15f && elapsed<ChopRelease;
            animator.speed=windup?.10f:(style==AttackStyle.FlailPair?1.32f:style==AttackStyle.WolfBite?1.18f:1f);
            attackPhaseTime+=dt*animator.speed;
            if(leapRoute!=null && elapsed>.21f && orders.March(transform,leapRoute,ref leapCorner,dt*8.2f,dt,0f))
                leapRoute=null;
            if (attackPhaseTime >= clip.length + .08f)
            {
                bool combo=style==AttackStyle.FlailPair && followUp && !secondSwing;
                ResetAttack();
                if(invading)
                {
                    secondSwing=combo;
                    recovery=combo?.10f:style==AttackStyle.HeavyChop?1.80f:
                        style==AttackStyle.WolfBite?.62f:style==AttackStyle.BoarCharge?1.65f:style==AttackStyle.BearSwipe?(Enraged?.95f:1.75f):
                        style==AttackStyle.Pounce?1.55f:style==AttackStyle.FlailPair?1.45f:.98f;
                    animator.CrossFadeInFixedTime("Base Layer.Idle",.12f);
                }
            }
        }

        internal void CheckBlade(KnightOrders knight)
        {
            if (MovementLocked || contact || !Body || !engaged || elapsed < 0f || !Alive) return;
            // A close target can touch the axe while it is still raised.
            if (style==AttackStyle.HeavyChop && elapsed<ChopRelease) return;
            var target=AttackTarget(knight);
            var offset=knight.Board.InverseTransformVector(target.position-transform.position);
            if (Mathf.Abs(offset.y)>.75f || offset.x*offset.x+offset.z*offset.z>1.83f*1.83f ||
                !knight.ClearSight(transform,target)) return;
            var victim=challenger ? challenger.GetComponent<MeleeSurface>() : knight.Body;
            float open=challenger?Mathf.Min(.16f,contactWindow.x):contactWindow.x;
            float close=challenger?Mathf.Max(.70f,contactWindow.y):contactWindow.y;
            if (victim && Body.Touch(victim, false, strikeState, open, close, out var point))
            {
                contact = true;
                bool heavy = charging || style == AttackStyle.HeavyChop || style == AttackStyle.BearSwipe;
                int damage = knight.Combat.Strike(style,charging);
#if UNITY_EDITOR
                if (Application.isBatchMode) Debug.Log($"FLOW_HIT {Time.time:F2} {name} -> {target.name} damage={damage*knight.EnemyPower}");
#endif
                knight.Sound.Strike(point);
                if (challenger) { challenger.ReceiveDamage(damage*knight.EnemyPower); knight.Impact(transform,challenger.transform,point); }
                else knight.ReceiveStrikeFrom(this,point,damage,heavy);
                if(style==AttackStyle.Grasp)victim.GetComponent<UnitHealth>().SlowMovement();
                if(style==AttackStyle.Pounce && victim.TryGetComponent<VenomStatus>(out var venom))venom.Apply();
            }
        }

        internal void Hit(bool shieldBash,int damage=1)
        {
            if (!Alive) return;
            health.TakeDamage(damage);
            if (!Alive)
            {
                ResetAttack();
                engaged = false;
                holdHitUntil = 0;
                ClearStun();
                GetComponent<CapsuleCollider>().enabled = false;
                if(animator.layerCount>1)animator.SetLayerWeight(1, 0f);
                if (animator.HasState(0, Death))
                {
                    // A distant or occluded enemy must still reach the end of its actual clip.
                    animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                    if(Dragon)Dragon.Fall();
                    else animator.CrossFadeInFixedTime(Death, .055f, 0, 0f);
                    watchingDeath = true;
                }
                else fadeStartsAt = Time.timeAsDouble + CorpseHold;
            }
            // Normal hits still deal full damage. A committed charge or enraged bear
            // can only be interrupted by control (bash, stun, or a change of target).
            else if (Dragon || Stunned || (!shieldBash && (holdHitUntil > 0 || charging || Enraged))) return;
            else if (shieldBash || pursuing || leapRoute != null || (animator.layerCount == 1 && elapsed < 0f))
            {
                if (shieldBash) guardReady = false;
                ResetAttack();
                pursuit = null;
                planIn = 0f;
                holdHitUntil = Time.timeAsDouble + (shieldBash ? .85f - HitReleaseBlend : .20f);
                if(animator.layerCount>1)animator.Play("Impact.Rest", 1, 0f);
                animator.CrossFadeInFixedTime(HitState, .045f, 0, 0f);
            }
            else if(animator.layerCount>1)animator.Play(Flinch, 1, 0f);
        }
        void Update()
        {
            if (stunnedUntil > 0 && !Stunned) ClearStun();
        }

        void LateUpdate()
        {
            if (watchingDeath)
            {
                var state = animator.GetCurrentAnimatorStateInfo(0);
                if (state.fullPathHash != Death || animator.IsInTransition(0) || state.normalizedTime < 1f) return;
                watchingDeath = false;
                animator.speed = 0f;
                fadeStartsAt = Time.timeAsDouble + CorpseHold;
            }
            if (Time.timeAsDouble < fadeStartsAt) return;
            float progress = (float)(Time.timeAsDouble - fadeStartsAt) / CorpseFadeSeconds;
            if (progress >= 1f)
            {
                fadeStartsAt = double.PositiveInfinity;
                gameObject.SetActive(false);
                corpseFade?.Release();
                corpseFade = null;
                return;
            }
            corpseFade ??= new CorpseFade(transform);
            corpseFade.SetOpacity(1f - Mathf.SmoothStep(0f, 1f, progress));
        }

        void OnDestroy()
        {
            corpseFade?.Release();
        }
    }
}
