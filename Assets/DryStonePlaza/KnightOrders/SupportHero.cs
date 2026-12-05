using UnityEngine;

namespace Battleheart
{
    public sealed class SupportHero : MonoBehaviour
    {
        [SerializeField] KnightOrders orders;
        [SerializeField] bool healer;
        [SerializeField] Transform muzzle, projectile;
        [SerializeField] RecoveryEffect recovery;
        [SerializeField] AnimationClip action;
        [SerializeField, Range(0f,1f)] float releasePhase = .4f;
        [SerializeField, Min(.1f)] float castRange = 40f;
        [SerializeField, Min(.1f)] float archerAggroRange = 8f;
        static readonly int ActionState = Animator.StringToHash("Base Layer.Action");
        Animator animator;
        UnitHealth life, assignment, casting, inFlight;
        Vector3[] route;
        int waypoint;
        Vector3 flightDirection, approachPosition, flightPosition, arcOffset;
        float distanceFlown;
        float soleOffset, cooldown, castTime = -1f, nextPath;
        bool released, walkingToGround, autoHealing;
        float nextAssist;
        const int NormalArrowDamage=1, NormalHeal=1;
        Transform powerArrow;
        SkeletonTarget powerTarget;
        internal KnightOrders Orders => orders;
        internal bool Alive => life && life.Alive;
        internal bool Healer => healer;
        internal bool CanUseAimedShot => !healer && Alive && !powerTarget && assignment && assignment.isActiveAndEnabled &&
            assignment.Alive && InRange(assignment.transform);

        internal bool TryAimedShot()
        {
            if (!CanUseAimedShot || !assignment.TryGetComponent<SkeletonTarget>(out var enemy) || !enemy.Alive) return false;
            powerTarget=enemy;
            powerArrow.localPosition=Local(muzzle);
            var direction=Chest(assignment)-powerArrow.localPosition;
            if (direction.sqrMagnitude>.000001f) powerArrow.localRotation=Quaternion.LookRotation(direction);
            powerArrow.gameObject.SetActive(true);
            return true;
        }
        void FlyAimedShot(float dt)
        {
            if (!powerArrow || !powerArrow.gameObject.activeSelf) return;
            if (powerTarget && powerTarget.Alive)
            {
                var start=powerArrow.localPosition;
                var end=Local(powerTarget.transform)+Vector3.up*1.02f;
                var next=Vector3.MoveTowards(start,end,30f*dt);
                if (orders.SegmentClear(orders.Board.TransformPoint(start),orders.Board.TransformPoint(next),transform,powerTarget.transform))
                {
                    var step=next-start;
                    if (step.sqrMagnitude>1e-8f) powerArrow.localRotation=Quaternion.LookRotation(step);
                    powerArrow.localPosition=next;
                    if (next!=end) return;
                    powerTarget.Hit(false,3*NormalArrowDamage);
                    orders.Impact(transform,powerTarget.transform,powerArrow.position);
                    powerTarget.Provoke(this);
                }
            }
            powerArrow.gameObject.SetActive(false);
            powerTarget=null;
        }
        internal void HealParty()
        {
            foreach (var member in orders.Party)
                if (member && member.isActiveAndEnabled && member.Alive) member.Heal(3*NormalHeal);
        }
        internal void DelayAutoAssist(float until) => nextAssist = Mathf.Max(nextAssist,until);
        Vector3 Local(Transform t) => orders.Board.InverseTransformPoint(t.position);
        void Awake()
        {
            life = GetComponent<UnitHealth>();
            animator = GetComponent<Animator>();
            // Both launch points are animated bones, including when the player looks away.
            animator.cullingMode=AnimatorCullingMode.AlwaysAnimate;
        }
        void Start()
        {
            var p = Local(transform);
            if (orders.Surface(p,out var floor)) soleOffset = p.y-floor.y;
            if (!healer)
            {
                powerArrow=Instantiate(projectile,projectile.parent,false);
                powerArrow.name="Aimed Shot";
                powerArrow.localScale=Vector3.Scale(projectile.localScale,new Vector3(2.6f,2.6f,1.8f));
                powerArrow.GetComponent<ProjectileFlightArt>().CreateIndependentTrail();
            }
        }
        internal bool InRange(Transform target)
        {
            var delta = Local(target)-Local(transform);
            return delta.sqrMagnitude <= castRange*castRange && orders.ClearSight(transform,target);
        }
        internal bool Approach(Transform target,out Vector3 end)
        {
            var from = Local(transform);
            var to = Local(target);
            var offset = Vector3.ProjectOnPlane(from-to,Vector3.up);
            var side = offset.sqrMagnitude>.0001f ? offset.normalized : Vector3.back;
            float radius = Mathf.Min(offset.magnitude,castRange*.9f);
            // Try to regain sight at the current distance before considering a closer firing position.
            for (int ring=0;ring<3;ring++)
            {
                for (int i=0;i<12;i++)
                {
                    float angle = ((i+1)/2)*30f*(i%2==0 ? 1f : -1f);
                    var point = to + Quaternion.Euler(0f,angle,0f)*side*radius;
                    if (orders.TryPath(from,point,out end) && (end-to).sqrMagnitude<=castRange*castRange &&
                        orders.ClearSightFrom(end,transform,target)) return true;
                }
                radius=Mathf.Min(radius*.5f,8f);
            }
            end = default;
            return false;
        }
        internal void Order(SkeletonTarget enemy,UnitHealth ally,Vector3[] path)
        {
            autoHealing=false;
            if (healer && ally && assignment == ally) return;
            walkingToGround = !enemy && !ally && path != null;
            if (!walkingToGround || healer)
                assignment = enemy ? enemy.GetComponent<UnitHealth>() : ally;
            nextAssist=orders.BattleTime+.45f;
            castTime = -1f;
            casting = null;
            SetRoute(path);
            if (assignment) approachPosition = Local(assignment.transform);
        }
        void SetRoute(Vector3[] path)
        {
            bool stillWalking = route != null && path != null;
            route = path;
            waypoint = 1;
            if (!stillWalking) animator.CrossFadeInFixedTime(path != null ? "Base Layer.Walk" : "Base Layer.Idle",.10f);
        }
        void Update()
        {
            if (!orders) return;
            float dt=Time.deltaTime;
            Fly(dt);
            FlyAimedShot(dt);
            if (!Alive) return;
            if (!orders.isActiveAndEnabled || orders.EntryLocked) return;
            cooldown=Mathf.Max(0f,cooldown-dt);
            nextPath=Mathf.Max(0f,nextPath-dt);
            if (assignment && (!assignment.Alive || !assignment.isActiveAndEnabled))
            {
                assignment=null;
                if (!walkingToGround && route!=null) SetRoute(null);
            }
            if (autoHealing && assignment && assignment.Current==assignment.Maximum && castTime<0f)
            {
                assignment=null;
                if (route!=null) SetRoute(null);
            }
            if (!assignment && (!walkingToGround || !healer) && castTime<0f && orders.BattleTime>=nextAssist)
            {
                nextAssist=orders.BattleTime+.24f;
                if (healer)
                {
                    autoHealing=true;
                    assignment=orders.NearbyWoundedAlly(transform,castRange);
                    if (!assignment && life.Current<life.Maximum) assignment=life;
                }
                else
                {
                    var nearby=orders.NearbyEnemy(transform,archerAggroRange);
                    if (nearby) assignment=nearby.GetComponent<UnitHealth>();
                }
            }
            if (castTime>=0f)
            {
                if (healer) return; // The staff releases after the Animator writes its pose in this frame.
                castTime+=dt;
                if (!released && castTime>=action.length*releasePhase)
                {
                    released=true;
                    if (casting && casting.isActiveAndEnabled && casting.Alive && InRange(casting.transform)) Launch(casting);
                }
                if (castTime>=action.length) FinishCast();
                return;
            }
            if (assignment && !walkingToGround && !InRange(assignment.transform))
            {
                var p=Local(assignment.transform);
                if (nextPath<=0f && (route==null || (approachPosition-p).sqrMagnitude>1f))
                {
                    nextPath=.55f;
                    approachPosition=p;
                    SetRoute(Approach(assignment.transform,out _) ? orders.BoardCorners() : null);
                }
            }
            else if (assignment && !walkingToGround && route!=null) SetRoute(null);
            if (route!=null)
            {
                if (orders.March(transform,route,ref waypoint,dt*(healer?2.7f:3.65f)*life.MovementMultiplier,dt,soleOffset))
                { SetRoute(null); walkingToGround=false; }
                return;
            }
            if (walkingToGround || cooldown>0f || inFlight) return;
            var target=assignment;
            if (!target || !target.Alive || !InRange(target.transform)) return;
            var facing=Vector3.ProjectOnPlane(target.transform.position-transform.position,orders.Board.up);
            if (!orders.Turn(transform,facing,dt)) return;
            casting=target;
            castTime=0f;
            released=false;
            cooldown=action.length+(healer?1.05f:.38f);
            animator.CrossFadeInFixedTime(ActionState,.065f,0,0f);
        }
        void LateUpdate()
        {
            if (!healer || castTime<0f || !orders || orders.EntryLocked || !Alive) return;
            var pose=animator.IsInTransition(0) ? animator.GetNextAnimatorStateInfo(0) : animator.GetCurrentAnimatorStateInfo(0);
            if (pose.fullPathHash!=ActionState || pose.normalizedTime<releasePhase) return;
            if (casting && casting.isActiveAndEnabled && casting.Alive && InRange(casting.transform)) Launch(casting);
            FinishCast();
        }
        void FinishCast()
        {
            castTime=-1f;
            casting=null;
            SetRoute(null);
        }
        Vector3 Chest(UnitHealth unit) => Local(unit.transform)+Vector3.up*1.02f;
        void Launch(UnitHealth target)
        {
            inFlight=target;
            projectile.localPosition=flightPosition=Local(muzzle);
            var delta=Chest(target)-projectile.localPosition;
            flightDirection=delta.normalized;
            distanceFlown=0f;
            arcOffset=(Vector3.up*.90f+Vector3.Cross(Vector3.up,flightDirection)*.37f)*Mathf.Clamp01(delta.magnitude/4f);
            if(flightDirection.sqrMagnitude>.01f) projectile.localRotation=Quaternion.LookRotation(flightDirection,Vector3.up);
            projectile.gameObject.SetActive(true);
        }
        void Fly(float dt)
        {
            if (!projectile.gameObject.activeSelf) return;
            if (!inFlight || !inFlight.isActiveAndEnabled || !inFlight.Alive) { EndFlight(); return; }
            var p=flightPosition;
            var to=Chest(inFlight)-p;
            float step=(healer?7.5f:22f)*dt;
            flightDirection=to.normalized;
            float travel=Mathf.Min(step,to.magnitude);
            var delta=flightDirection*travel;
            var closest=p+flightDirection*Mathf.Clamp(Vector3.Dot(to,flightDirection),0f,travel);
            bool hit=(Chest(inFlight)-closest).sqrMagnitude<.28f*.28f;
            if (!healer && !orders.SegmentClear(orders.Board.TransformPoint(p),orders.Board.TransformPoint(hit?closest:p+delta),transform,inFlight.transform))
            { EndFlight(); return; }
            if (hit)
            {
                projectile.localPosition=closest;
                if (healer)
                {
                    inFlight.Heal(NormalHeal);
                    if (recovery) recovery.Play(inFlight);
                }
                else
                {
                    var enemy=inFlight.GetComponent<SkeletonTarget>();
                    var point=orders.Board.TransformPoint(closest);
                    if(enemy.DeflectArrow(orders.Board.TransformDirection(flightDirection),orders.Board))
                        orders.Deflection(transform,enemy.transform,point);
                    else
                    {
                        enemy.Hit(false,NormalArrowDamage);
                        orders.Impact(transform,enemy.transform,point);
                    }
                    enemy.Provoke(this);
                }
                EndFlight(); return;
            }
            flightPosition=p+delta;
            var visual=flightPosition;
            if (healer)
            {
                distanceFlown+=travel;
                float progress=distanceFlown/Mathf.Max(.001f,distanceFlown+(Chest(inFlight)-flightPosition).magnitude);
                visual+=arcOffset*(4f*progress*(1f-progress));
            }
            var tangent=visual-projectile.localPosition;
            if(tangent.sqrMagnitude>.000001f) projectile.localRotation=Quaternion.LookRotation(tangent,Vector3.up);
            projectile.localPosition=visual;

        }
        void EndFlight() { projectile.gameObject.SetActive(false); inFlight=null; }
        internal void Wound() => ReceiveDamage(1);
        internal void ReceiveDamage(int damage,bool venom=false)
        {
            if (!Alive) return;
            life.TakeDamage(damage,venom);
            if (!Alive)
            {
                GetComponent<CapsuleCollider>().enabled=false;
                assignment=casting=null; route=null; castTime=-1f;
                animator.CrossFadeInFixedTime("Base Layer.Death",.06f);
            }
        }
        void OnDisable()
        {
            if (projectile) EndFlight();
            if (powerArrow) powerArrow.gameObject.SetActive(false);
            powerTarget=null;
        }
    }
}
