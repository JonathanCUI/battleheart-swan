using UnityEngine;

namespace Battleheart
{
    [RequireComponent(typeof(Animator), typeof(CapsuleCollider))]
    public sealed class SkeletonTarget : MonoBehaviour
    {
        public enum AttackStyle { Sword, FlailPair, HeavyChop, Grasp, Pounce }
        [SerializeField] AttackStyle style;
        [SerializeField] AnimationClip followUp;
        static readonly int SecondAttack=Animator.StringToHash("Base Layer.Follow Up");
        bool secondSwing;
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

        internal bool Reserves(Vector3 goal,float gap)
        {
            var path=leapRoute ?? pursuit;
            if (path==null || path.Length==0) return false;
            var delta=path[path.Length-1]-goal;
            return delta.x*delta.x+delta.z*delta.z<gap*gap;
        }
        float retireAt;
        Vector3 fallenPosition;
        UnitHealth health;
        Animator animator;
        internal MeleeSurface Body { get; private set; }
        static readonly int Attack = Animator.StringToHash("Base Layer.Attack");
        bool engaged, contact;
        SupportHero challenger;
        Vector3[] pursuit;
        int nextCorner;
        float planIn;
        internal void Provoke(SupportHero source)
        {
            if (invading || !Alive || (engaged && !challenger)) return;
            if(elapsed>=0f)return;
            if (challenger != source) { pursuit = null; planIn = 0f; }
            challenger = source;
            engaged = true;
        }
        bool CloseTo(SupportHero ally,KnightOrders orders) => ally && ally.Alive &&
            (orders.Board.InverseTransformPoint(ally.transform.position)-orders.Board.InverseTransformPoint(transform.position)).sqrMagnitude<=1.6f*1.6f &&
            orders.ClearSight(transform,ally.transform);

        internal void EnterBattle(int preferred)
        {
            invading=true;entryTarget=preferred;guardReady=style==AttackStyle.Sword;
        }
        internal bool DeflectArrow(Vector3 incoming,Transform board)
        {
            if(!guardReady || elapsed>=0f || recovery>0f || !Alive)return false;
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
                    if (!pursuing) animator.CrossFadeInFixedTime("Base Layer.Pursue",.14f);
                    pursuing=true;
                    pursuit=orders.BoardCorners();
                    nextCorner=1;
                }
                else if (pursuit==null && pursuing) { pursuing=false; animator.CrossFadeInFixedTime("Base Layer.Idle",.16f); }
            }
            if (pursuit!=null && orders.March(transform,pursuit,ref nextCorner,dt*advanceSpeed,dt,0f))
            {
                pursuit=null;
                planIn=0f;
            }
        }
        float elapsed = -1f, recovery;
        static readonly int Flinch = Animator.StringToHash("Impact.Flinch");
        public bool Alive => isActiveAndEnabled && health && health.Alive;

        void Awake()
        {
            animator = GetComponent<Animator>();
            Body = GetComponent<MeleeSurface>();
            health = UnitHealth.FindOrCreate(gameObject, hitsToDefeat);
        }

        internal void Engage()
        {
            if (!Alive || (engaged && !challenger)) return;
            ResetAttack();challenger=null; pursuit=null;planIn=0f;pursuing=false;
            engaged = true;
            recovery = Mathf.Max(recovery, .24f);
        }

        internal void Tick(KnightOrders knight, float dt)
        {
            if (!Alive || !counterSwing) return;
            recovery = Mathf.Max(0f, recovery - dt);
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
            var target=challenger?challenger.transform:knight.KnightHealth.transform;
            var here=knight.Board.InverseTransformPoint(transform.position);
            var offset=Vector3.ProjectOnPlane(here-knight.Board.InverseTransformPoint(target.position),Vector3.up);
            if(elapsed>=0f)
            {
                AdvanceAttack(knight,dt);
                return;
            }
            bool inReach=challenger?CloseTo(challenger,knight):knight.InEnemyReach(this);
            float spacing=knight.StandDistance(transform,target,standOff);
            bool needsSlot=invading && (offset.magnitude>spacing+.13f || !knight.EnemySlotFree(this,here,false));
            bool pounce=style==AttackStyle.Pounce && recovery<=0 && offset.magnitude<=2.75f &&
                offset.magnitude>spacing+.12f && TryLeap(knight,here,target,offset);
            if (!pounce && (!inReach || needsSlot) && (invading || challenger))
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
            elapsed=-1f;leapRoute=null;secondSwing=false;pursuing=false;animator.speed=1f;
        }

        void AdvanceAttack(KnightOrders orders,float dt)
        {
            var clip=secondSwing && followUp?followUp:counterSwing;
            elapsed+=dt;
            // Hold the raised axe briefly. Both the direction and the spider's landing are committed.
            bool windup=style==AttackStyle.HeavyChop && elapsed>clip.length*.15f && elapsed<clip.length*.15f+.52f;
            animator.speed=windup?.10f:(style==AttackStyle.FlailPair?1.32f:1f);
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
                        style==AttackStyle.Pounce?1.55f:style==AttackStyle.FlailPair?1.45f:.98f;
                    animator.CrossFadeInFixedTime("Base Layer.Idle",.12f);
                }
            }
        }

        internal void CheckBlade(KnightOrders knight)
        {
            if (contact || !Body || !engaged || elapsed < 0f || !Alive) return;
            var target=challenger ? challenger.transform : knight.KnightHealth.transform;
            var offset=knight.Board.InverseTransformVector(target.position-transform.position);
            if (Mathf.Abs(offset.y)>.75f || offset.x*offset.x+offset.z*offset.z>1.83f*1.83f ||
                !knight.ClearSight(transform,target)) return;
            var victim=challenger ? challenger.GetComponent<MeleeSurface>() : knight.Body;
            float open=challenger?Mathf.Min(.16f,contactWindow.x):contactWindow.x;
            float close=challenger?Mathf.Max(.70f,contactWindow.y):contactWindow.y;
            if (victim && Body.Touch(victim, false, strikeState, open, close, out var point))
            {
                contact = true;
                int damage=style==AttackStyle.HeavyChop?2:1;
                if (challenger) { challenger.ReceiveDamage(damage); knight.Impact(transform,challenger.transform,point); }
                else knight.ReceiveStrikeFrom(this,point,damage);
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
                if(invading){retireAt=health.BattleTime+2.8f;fallenPosition=transform.localPosition;}
                GetComponent<CapsuleCollider>().enabled = false;
                if(animator.layerCount>1)animator.SetLayerWeight(1, 0f);
                animator.CrossFadeInFixedTime("Base Layer.Death", .055f, 0, 0f);
            }
            else if (shieldBash)
            {
                guardReady=false;
                ResetAttack();
                recovery = .85f;
                if(animator.layerCount>1)animator.Play("Impact.Rest", 1, 0f);
                animator.CrossFadeInFixedTime("Base Layer.Hit", .045f, 0, 0f);
            }
            else if(animator.layerCount>1)animator.Play(Flinch, 1, 0f);
            else if(elapsed<0f)
            {ResetAttack();recovery=.19f; animator.CrossFadeInFixedTime("Base Layer.Hit",.045f);}
        }
        void Update()
        {
            if(retireAt<=0 || health.BattleTime<retireAt-.55f)return;
            float t=Mathf.InverseLerp(retireAt-.55f,retireAt,health.BattleTime);
            transform.localPosition=fallenPosition+Vector3.down*(1.1f*Mathf.SmoothStep(0,1,t));
            if(t>=1)gameObject.SetActive(false);
        }
    }
}
