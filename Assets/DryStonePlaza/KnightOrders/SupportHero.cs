using UnityEngine;

namespace Battleheart
{
    public sealed class SupportHero : MonoBehaviour
    {
        [SerializeField] KnightOrders orders;
        [SerializeField] bool healer;
        [SerializeField] bool fireMage;
        [SerializeField,Min(0)] float castCycle;
        [SerializeField] ParticleSystem spellImpact;
        internal bool FireMage => fireMage;

        [SerializeField] Transform muzzle;
        [Tooltip("Leave empty for a healer who restores health at the cast gesture.")]
        [SerializeField] Transform projectile;
        SpellEffect smallFireball, smallFireHit, pyroblast, pyroblastHit;
        ParticleSystem fireboltWake, pyroblastWake;
        MaterialPropertyBlock ignition;
        static readonly int IgnitedAt = Shader.PropertyToID("_IgnitedAt");
        [SerializeField] ParticleSystem staffFlare;
        StaffHealFocus healingFocus;
        [SerializeField] AnimationClip action;
        [SerializeField, Range(0f,1f)] float releasePhase = .4f;
        const float FireballSpeed = 12f; // Board units per combat second for both casts.
        static readonly int CastRate = Animator.StringToHash("CastRate");
        // The crossbow's loaded bolt disappears on source frame 16 (60-frame clip).
        const float CrossbowDeparture = 16f / 60f;
        static readonly int LiftRate = Animator.StringToHash("LiftRate");
        bool hasLiftRate, groupHealing;
        [SerializeField, Min(.1f)] float castRange = 40f;
        [SerializeField, Min(.1f)] float archerAggroRange = 8f;
        static readonly int ActionState = Animator.StringToHash("Base Layer.Action");
        Animator animator;
        UnitHealth life, assignment, casting, inFlight;
        Vector3[] route;
        int waypoint;
        Vector3 flightDirection, approachPosition, flightPosition, arcOffset;
        float distanceFlown;
        float soleOffset, cooldown, nextPath;
        bool playingAction, released, walkingToGround, autoHealing;
        float nextAssist;
        int NormalDamage => fireMage ? orders.Combat.fireball : orders.Combat.crossbow;
        int NormalHeal => orders.Combat.heal;
        Transform powerArrow;
        ParticleSystem aimedFlight, aimedImpact;
        Transform impactTarget;
        Vector3 localImpact;
        TrailRenderer[] aimedTrails;
        float trailScale = 1f, trailLifetime, trailRemaining;
        SkeletonTarget queuedShot, powerTarget;
        CapsuleCollider aimedBody;
        Vector3 boltAim, burstAim;
        internal KnightOrders Orders => orders;
        internal bool Alive => life && life.Alive;
        internal bool Healer => healer;
        internal bool CanUsePowerShot => !healer && Alive && !life.Afraid && powerArrow && !orders.EntryLocked && !queuedShot && !powerTarget && assignment && assignment.isActiveAndEnabled &&
            assignment.Alive && InRange(assignment.transform);

        internal bool TryPowerShot()
        {
            if (!CanUsePowerShot || !assignment.TryGetComponent<SkeletonTarget>(out var enemy) || !enemy.Alive) return false;
            queuedShot = enemy;
            if (fireMage)
            {
                aimedBody=enemy.GetComponent<CapsuleCollider>();
                burstAim=TargetPoint(aimedBody,enemy.transform);
            }
            walkingToGround = false;
            if (route != null) SetRoute(null);
            return true;
        }
        void LaunchPowerShot(SkeletonTarget enemy)
        {
            life.PlaySkillBurst();
            orders.Sound.Burst(fireMage ? BattleCue.MageBurst : BattleCue.BowBurst, transform);
            orders.Sound.At(fireMage ? BattleCue.Pyroblast : BattleCue.AimedShot, muzzle.position);
            powerTarget = enemy;
            aimedBody = enemy.GetComponent<CapsuleCollider>();
            powerArrow.localPosition=Local(muzzle);
            var direction=PowerAimPoint()-powerArrow.localPosition;
            if (direction.sqrMagnitude>.000001f) powerArrow.localRotation=Quaternion.LookRotation(direction);
            if (pyroblast)
            {
                pyroblast.Play();
                Ignite(pyroblastWake, powerArrow);
                Debug.Log("BATTLEHEART_FIREBALL greater launch");
            }
            else powerArrow.gameObject.SetActive(true);
            if (aimedFlight)
            {
                float scale = aimedFlight.transform.lossyScale.x;
                foreach (var trail in aimedTrails)
                {
                    trail.widthMultiplier *= scale / trailScale;
                    trail.minVertexDistance *= scale / trailScale;
                    trail.Clear();
                    trail.emitting = true;
                }
                trailScale = scale;
                trailRemaining = 0f;
                aimedFlight.Simulate(.035f, true, true, false);
                aimedFlight.Play(true);
            }
        }
        Vector3 TargetPoint(CapsuleCollider body,Transform target) => body && body.enabled
            ? orders.Board.InverseTransformPoint(body.bounds.center)
            : Local(target) + Vector3.up * 1.02f;

        Vector3 PowerAimPoint()
        {
            if (powerTarget.Alive) burstAim=TargetPoint(aimedBody,powerTarget.transform);
            return burstAim;
        }

        // If an ally got the kill, finish the visible cast at the last known point.
        // No damage, stun or automatic retargeting on this path.
        bool FinishMiss(Transform shot, ParticleSystem wake, SpellEffect impact, Vector3 end, float dt)
        {
            shot.localPosition=Vector3.MoveTowards(shot.localPosition,end,FireballSpeed*dt);
            wake.transform.SetPositionAndRotation(shot.position,shot.rotation);
            if (shot.localPosition!=end) return false;
            impact.Impact(orders.Board,shot.position,-shot.forward);
            Debug.Log("BATTLEHEART_FIREBALL lost target, visual impact only");
            return true;
        }

        void FlyAimedShot(float dt)
        {
            if (!powerArrow || !powerArrow.gameObject.activeSelf) return;
            if (trailRemaining > 0f)
            {
                trailRemaining -= dt;
                if (trailRemaining <= 0f) powerArrow.gameObject.SetActive(false);
                return;
            }
            if (fireMage && (!powerTarget || !powerTarget.Alive))
            {
                if (!FinishMiss(powerArrow,pyroblastWake,pyroblastHit,burstAim,dt)) return;
            }
            else if (powerTarget && powerTarget.Alive)
            {
                var start=powerArrow.localPosition;
                var end=PowerAimPoint();
                var next=Vector3.MoveTowards(start,end,(fireMage ? FireballSpeed : 30f)*dt);
                bool contact = next == end;
                if (SurfaceContact(aimedBody, start, ref next)) contact = true;
                if (orders.SegmentClear(orders.Board.TransformPoint(start),orders.Board.TransformPoint(next),transform,powerTarget.transform))
                {
                    var step=next-start;
                    if (step.sqrMagnitude>1e-8f) powerArrow.localRotation=Quaternion.LookRotation(step);
                    powerArrow.localPosition=next;
                    if (pyroblastWake) pyroblastWake.transform.SetPositionAndRotation(powerArrow.position, powerArrow.rotation);
                    if (!contact) return;
                    powerTarget.Hit(false,life.AttackDamage(3*NormalDamage));
                    orders.Sound.At(fireMage ? BattleCue.PyroHit : BattleCue.AimedHit, powerArrow.position);
                    if (fireMage)
                    {
                        Debug.Log("BATTLEHEART_FIREBALL greater hit");
                        pyroblastHit.Impact(powerTarget.transform, powerArrow.position, -powerArrow.forward);
                        if (powerTarget.Alive) powerTarget.Stun(orders.Board, 3f);
                    }
                    else if (aimedImpact)
                    {
                        impactTarget = powerTarget.transform;
                        localImpact = impactTarget.InverseTransformPoint(powerArrow.position);
                        aimedImpact.transform.SetPositionAndRotation(powerArrow.position,powerArrow.rotation);
                        aimedImpact.Simulate(1f/60f, true, true, false);
                        aimedImpact.Play(true);
                    }
                    else ShowImpact(powerTarget,powerArrow.position);
                    powerTarget.Provoke(this);
                }
            }
            powerTarget=null;
            aimedBody=null;
            if (pyroblastWake) pyroblastWake.Stop(true, ParticleSystemStopBehavior.StopEmitting);
            if (aimedFlight)
            {
                aimedFlight.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                foreach (var trail in aimedTrails) trail.emitting = false;
                trailRemaining = trailLifetime;
            }
            else powerArrow.gameObject.SetActive(false);
        }
        internal void BreakForFear()
        {
            queuedShot=null;
            casting=null;
            walkingToGround=playingAction=groupHealing=false;
            route=null;
            if(healingFocus)healingFocus.gameObject.SetActive(false);
        }
        internal void HealParty()
        {
            if(life.Afraid)return;
            // A command during an ordinary lift can use the crest already on its way.
            bool reuseLift = playingAction && !released && ActionPose().fullPathHash == ActionState;
            groupHealing = true;
            casting = null;
            if (!reuseLift) StartAction();
            else UpdateLiftRate(ActionPose().normalizedTime);
            cooldown = CastInterval;
        }

        float CastInterval => castCycle > 0 ? castCycle : action.length + (healer ? 1.05f : .38f);

        void StartAction()
        {
            if (fireMage) animator.SetFloat(CastRate, 1f);
            playingAction = true;
            released = false;
            UpdateLiftRate(0f);
            animator.CrossFadeInFixedTime(ActionState, healer ? .04f : .065f, 0, 0f);
        }

        void UpdateLiftRate(float phase)
        {
            if (!hasLiftRate) return;
            // Ease back to authored speed before the single crest and its lowering motion.
            float blend = Mathf.InverseLerp(releasePhase - .22f, releasePhase - .065f, phase);
            animator.SetFloat(LiftRate, Mathf.SmoothStep(groupHealing ? 3.6f : 2.9f, 1f, blend));
        }

        void LightHealingStaff()
        {
            var tip = staffFlare ? staffFlare.transform : muzzle;
            if (!tip) return;
            if (!healingFocus)
            {
                var prefab = Resources.Load<GameObject>("CombatVfx/HealHit").GetComponent<StaffHealFocus>();
                healingFocus = Instantiate(prefab, orders.Board, false);
                healingFocus.transform.localScale = Vector3.one * .29f;
            }
            healingFocus.Cast(tip);
        }
        internal void DelayAutoAssist(float until) => nextAssist = Mathf.Max(nextAssist,until);
        Vector3 Local(Transform t) => orders.Board.InverseTransformPoint(t.position);
        void Awake()
        {
            life = GetComponent<UnitHealth>();
            animator = GetComponent<Animator>();
            if (healer && animator.runtimeAnimatorController)
                foreach (var parameter in animator.parameters)
                    if (parameter.nameHash == LiftRate && parameter.type == AnimatorControllerParameterType.Float)
                        hasLiftRate = true;
            // Both launch points are animated bones, including when the player looks away.
            animator.cullingMode=AnimatorCullingMode.AlwaysAnimate;
        }
        // The flame shader stretches the back of the volume down the flight axis.
        // Keep its culling bounds and diameter independent of the particle scales.
        static void AttachFireCore(MeshRenderer source, SpellEffect shot, float diameter)
        {
            var core = Instantiate(source, shot.transform, false);
            core.localBounds = new Bounds(Vector3.back*.85f,new Vector3(2f,2f,3.8f));
            core.transform.localPosition = Vector3.zero;
            core.transform.localRotation = Quaternion.identity;
            core.transform.localScale = Vector3.one * (diameter / shot.transform.localScale.x);
        }

        ParticleSystem CreateWake(SpellEffect shot)
        {
            // Leave cooling wisps behind on the board even when the missile despawns.
            var wake = Instantiate(Resources.Load<GameObject>("CombatVfx/MageFireboltWake"), orders.Board, false).GetComponent<ParticleSystem>();
            wake.transform.localScale = shot.transform.localScale;
            foreach (var emitter in wake.GetComponentsInChildren<ParticleSystem>())
            {
                var main = emitter.main;
                main.customSimulationSpace = orders.Board;
                main.simulationSpace = ParticleSystemSimulationSpace.Custom;
            }
            return wake;
        }
        void Ignite(ParticleSystem wake, Transform shot)
        {
            // Start as a compact spark at the tip. The plume grows as the shot travels.
            var core=shot.GetComponentInChildren<MeshRenderer>();
            if (core)
            {
                ignition.SetFloat(IgnitedAt,Time.time);
                core.SetPropertyBlock(ignition);
            }
            wake.transform.SetPositionAndRotation(shot.position, shot.rotation);
            wake.Play(true);
        }
        void Start()
        {
            var p = Local(transform);
            if (orders.Surface(p,out var floor)) soleOffset = p.y-floor.y;
            if (fireMage)
            {
                ignition = new MaterialPropertyBlock();
                if (projectile) projectile.gameObject.SetActive(false);
                smallFireball = SpellEffect.Create(orders.Board, "vfx_Projectile_Trail01_Orange", "Mage firebolt", 1.04f);
                pyroblast = SpellEffect.Create(orders.Board, "vfx_Projectile_Trail01_Orange", "Greater firebolt", 1.58f);
                fireboltWake = CreateWake(smallFireball);
                pyroblastWake = CreateWake(pyroblast);
                smallFireHit = SpellEffect.Create(orders.Board, "vfx_Hit_Fireball03_Orange", "Firebolt impact", .49f);
                pyroblastHit = SpellEffect.Create(orders.Board, "vfx_Hit_Fireball03_Orange", "Pyroblast impact", .77f);
                var core = projectile ? projectile.GetComponentInChildren<MeshRenderer>(true) : null;
                if (core)
                {
                    AttachFireCore(core, smallFireball, .46f);
                    AttachFireCore(core, pyroblast, .79f);
                }
                else Debug.LogError("MageFireball is missing its flame volume", this);
                projectile = smallFireball.transform;
                powerArrow = pyroblast.transform;
            }
            else if (!healer)
            {
                powerArrow = new GameObject("Aimed Shot").transform;
                powerArrow.SetParent(orders.Board, false);
                powerArrow.gameObject.SetActive(false);
                aimedFlight = Instantiate(Resources.Load<GameObject>("CombatVfx/Projectiles_light").GetComponent<ParticleSystem>(), powerArrow, false);
                // The library arrow points along local +X. Battle projectiles travel along +Z.
                aimedFlight.transform.localRotation = Quaternion.Euler(0f, -90f, 0f);
                aimedFlight.transform.localScale = Vector3.one * .36f;
                aimedImpact = Instantiate(Resources.Load<GameObject>("CombatVfx/Hit_light"), orders.Board, false).GetComponent<ParticleSystem>();
                aimedImpact.transform.localScale = Vector3.one * .34f;
                aimedTrails = aimedFlight.GetComponentsInChildren<TrailRenderer>(true);
                foreach (var trail in aimedTrails)
                {
                    trail.time *= .42f;
                    trailLifetime = Mathf.Max(trailLifetime, trail.time);
                }
            }
        }
        internal bool InRange(Transform target)
        {
            var delta = Local(target)-Local(transform);
            if (target.TryGetComponent<Emberwing>(out var dragon) && dragon.Airborne)delta.y=0;
            return delta.sqrMagnitude <= castRange*castRange && orders.ClearSight(transform,target);
        }
        internal bool Approach(Transform target,out Vector3 end)
        {
            var from = Local(transform);
            var to = Local(target);
            if(target.TryGetComponent<Emberwing>(out var dragon) && dragon.Airborne)to.y=from.y;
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
            if (queuedShot && enemy == queuedShot && path == null) return;
            queuedShot = null;
            if (healer && ally && assignment == ally) return;
            walkingToGround = !enemy && !ally && path != null;
            if (!walkingToGround || healer)
                assignment = enemy ? enemy.GetComponent<UnitHealth>() : ally;
            nextAssist=orders.BattleTime+.45f;
            if (!groupHealing) playingAction = false;
            casting = null;
            SetRoute(path);
            if (assignment) approachPosition = Local(assignment.transform);
        }
        void SetRoute(Vector3[] path)
        {
            bool stillWalking = route != null && path != null;
            route = path;
            waypoint = 1;
            if (!stillWalking && !groupHealing) animator.CrossFadeInFixedTime(path != null ? "Base Layer.Walk" : "Base Layer.Idle",.10f);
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
            if(life.Afraid){life.Panic.Tick(dt,soleOffset);return;}
            if (queuedShot && !fireMage && (!queuedShot.Alive || !InRange(queuedShot.transform))) queuedShot = null;
            if (assignment && (!assignment.Alive || !assignment.isActiveAndEnabled))
            {
                assignment=null;
                if (!walkingToGround && route!=null) SetRoute(null);
            }
            if (autoHealing && assignment && assignment.Current==assignment.Maximum && !playingAction)
            {
                assignment=null;
                if (route!=null) SetRoute(null);
            }
            if (!assignment && (!walkingToGround || !healer) && !playingAction && orders.BattleTime>=nextAssist)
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
            if (queuedShot || playingAction) return;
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
            if (fireMage)
            {
                regularTargetBody=target.GetComponent<CapsuleCollider>();
                boltAim=TargetPoint(regularTargetBody,target.transform);
            }
            cooldown=CastInterval;
            StartAction();
        }
        AnimatorStateInfo ActionPose() => animator.IsInTransition(0)
            ? animator.GetNextAnimatorStateInfo(0) : animator.GetCurrentAnimatorStateInfo(0);

        void LateUpdate()
        {
            if (impactTarget)
            {
                if (impactTarget.gameObject.activeInHierarchy && aimedImpact.IsAlive(true))
                    aimedImpact.transform.position = impactTarget.TransformPoint(localImpact);
                else impactTarget = null;
            }
            if (!orders || orders.EntryLocked || !Alive || life.Afraid) return;
            if (queuedShot)
            {
                var enemy = queuedShot;
                if (enemy.Alive ? InRange(enemy.transform) : fireMage)
                {
                    if (fireMage && enemy.Alive) burstAim=TargetPoint(aimedBody,enemy.transform);
                    var aim=fireMage ? orders.Board.TransformPoint(burstAim) : enemy.transform.position;
                    bool facing = orders.Turn(transform, aim-transform.position, Time.deltaTime);
                    if (!facing && !(fireMage && playingAction)) return;
                    // Empower an in-progress wind-up, or play one from the beginning.
                    // Both mage shots leave stick_2 at its measured peak (frame 14/50).
                    if (fireMage)
                    {
                        if (!playingAction) { StartAction(); return; }
                        var windup = ActionPose();
                        if (windup.fullPathHash != ActionState || windup.normalizedTime + 1e-5f < releasePhase) return;
                    }
                    SetReleasePose(fireMage ? releasePhase : CrossbowDeparture);
                    playingAction = released = true;
                    casting = null;
                    cooldown = CastInterval;
                    queuedShot = null;
                    LaunchPowerShot(enemy);
                    if (fireMage) FinishCast();
                    return;
                }
                queuedShot = null;
            }
            if (!playingAction) return;
            if (fireMage && casting && casting.Alive) boltAim=TargetPoint(regularTargetBody,casting.transform);
            var pose = ActionPose();
            if (pose.fullPathHash != ActionState) return;
            var marker = releasePhase;
            UpdateLiftRate(pose.normalizedTime);
            if (pose.normalizedTime + 1e-5f < marker) return;
            bool directHeal = healer && !projectile;
            if (!released)
            {
                if (fireMage) SetReleasePose(marker);
                released = true;
                if (groupHealing)
                {
                    animator.Play(ActionState, 0, marker);
                    animator.Update(0f);
                    life.PlaySkillBurst();
                    orders.Sound.Burst(BattleCue.RiderBurst, transform);
                    orders.Sound.At(BattleCue.PartyHeal, transform.position);
                    if (directHeal) LightHealingStaff();
                    foreach (var member in orders.Party)
                        if (member && member.isActiveAndEnabled && member.Alive) member.Heal(3 * NormalHeal);
                }
                else if (fireMage && casting && !casting.Alive) Launch(casting);
                else if (casting && casting.isActiveAndEnabled && casting.Alive && InRange(casting.transform))
                {
                    if (directHeal)
                    {
                        casting.Heal(NormalHeal);
                        orders.Sound.Heal(casting.transform.position);
                        LightHealingStaff();
                    }
                    else Launch(casting);
                }
            }
            if (fireMage || (healer && !directHeal) || pose.normalizedTime >= (healer ? .96f : 1f))
                FinishCast();
        }

        void SetReleasePose(float phase)
        {
            // Only hold the outgoing cast. Idle, movement and death keep their normal rates.
            if (fireMage) animator.SetFloat(CastRate, 0f);
            animator.Play(ActionState, 0, phase);
            animator.Update(0f);
        }

        void FinishCast()
        {
            playingAction = false;
            casting = null;
            groupHealing = false;
            animator.CrossFadeInFixedTime(route != null ? "Base Layer.Walk" : "Base Layer.Idle", fireMage ? .34f : .10f);
        }
        CapsuleCollider regularTargetBody;
        Vector3 Chest(UnitHealth unit)
        {
            if (unit.Alive) boltAim=TargetPoint(regularTargetBody,unit.transform);
            return boltAim;
        }

        bool SurfaceContact(CapsuleCollider body, Vector3 start, ref Vector3 end)
        {
            if (!body || !body.enabled) return false;
            Vector3 origin = orders.Board.TransformPoint(start);
            Vector3 travel = orders.Board.TransformPoint(end) - origin;
            // In slow motion a tabletop step can be shorter than Vector3.normalized's cutoff.
            float distance = travel.magnitude;
            if (distance <= 1e-6f ||
                !body.Raycast(new Ray(origin, travel / distance), out var hit, distance)) return false;
            end = orders.Board.InverseTransformPoint(hit.point);
            return true;
        }
        void Launch(UnitHealth target)
        {
            inFlight=target;
            if (!healer) orders.Sound.At(fireMage ? BattleCue.Firebolt : BattleCue.Bow, muzzle.position);
            regularTargetBody = fireMage ? target.GetComponent<CapsuleCollider>() : null;
            projectile.localPosition=flightPosition=Local(muzzle);
            var delta=Chest(target)-projectile.localPosition;
            flightDirection=delta.normalized;
            distanceFlown=0f;
            arcOffset=(Vector3.up*.90f+Vector3.Cross(Vector3.up,flightDirection)*.37f)*Mathf.Clamp01(delta.magnitude/4f);
            if(flightDirection.sqrMagnitude>.01f) projectile.localRotation=Quaternion.LookRotation(flightDirection,Vector3.up);
            if (smallFireball)
            {
                smallFireball.Play();
                Debug.Log("BATTLEHEART_FIREBALL normal launch");
                Ignite(fireboltWake, projectile);
            }
            else projectile.gameObject.SetActive(true);
        }
        void Fly(float dt)
        {
            if (!projectile || !projectile.gameObject.activeSelf) return;
            if (fireMage && (!inFlight || !inFlight.Alive))
            {
                if (FinishMiss(projectile,fireboltWake,smallFireHit,boltAim,dt)) EndFlight();
                return;
            }
            if (!inFlight || !inFlight.isActiveAndEnabled || !inFlight.Alive) { EndFlight(); return; }
            var p=flightPosition;
            var to=Chest(inFlight)-p;
            float step=(healer?7.5f:fireMage?FireballSpeed:22f)*dt;
            flightDirection=to.normalized;
            float travel=Mathf.Min(step,to.magnitude);
            var delta=flightDirection*travel;
            var closest=p+flightDirection*Mathf.Clamp(Vector3.Dot(to,flightDirection),0f,travel);
            bool hit = fireMage ? travel >= to.magnitude : (Chest(inFlight)-closest).sqrMagnitude<.28f*.28f;
            if (SurfaceContact(regularTargetBody, p, ref closest)) hit = true;
            if (!healer && !orders.SegmentClear(orders.Board.TransformPoint(p),orders.Board.TransformPoint(hit?closest:p+delta),transform,inFlight.transform))
            { EndFlight(); return; }
            if (hit)
            {
                projectile.localPosition=closest;
                if (healer)
                {
                    inFlight.Heal(NormalHeal);
                    orders.Sound.Heal(inFlight.transform.position);
                }
                else
                {
                    var enemy=inFlight.GetComponent<SkeletonTarget>();
                    var point=orders.Board.TransformPoint(closest);
                    if(!fireMage && enemy.DeflectArrow(orders.Board.TransformDirection(flightDirection),orders.Board))
                    {
                        orders.Deflection(transform,enemy.transform,point);
                        orders.Sound.At(BattleCue.ShieldTap, point, .54f);
                    }
                    else
                    {
                        enemy.Hit(false,life.AttackDamage(NormalDamage));
                        if (fireMage) Debug.Log("BATTLEHEART_FIREBALL normal hit");
                        orders.Sound.At(fireMage ? BattleCue.FireHit : BattleCue.ArrowHit, point);
                        ShowImpact(enemy,point);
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
            if (fireboltWake) fireboltWake.transform.SetPositionAndRotation(projectile.position, projectile.rotation);

        }
        void ShowImpact(SkeletonTarget enemy,Vector3 point)
        {
            if (smallFireHit)
            {
                smallFireHit.Impact(enemy.transform, point, -projectile.forward);
                return;
            }
            if (!spellImpact) { orders.Impact(transform,enemy.transform,point); return; }
            spellImpact.transform.position=point;
            spellImpact.gameObject.SetActive(true);
            spellImpact.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
            spellImpact.Play(true);
        }
        void EndFlight()
        {
            if (fireboltWake)
            {
                fireboltWake.transform.position = projectile.position;
                fireboltWake.Stop(true, ParticleSystemStopBehavior.StopEmitting);
            }
            projectile.gameObject.SetActive(false);
            inFlight = null;
        }
        internal void Wound() => ReceiveDamage(1);
        internal void ReceiveDamage(float damage,bool venom=false)
        {
            if (!Alive) return;
            life.TakeDamage(damage,venom);
            if (!Alive)
            {
                GetComponent<CapsuleCollider>().enabled=false;
                assignment=casting=null; route=null; playingAction = false;
                queuedShot = null;
                groupHealing = false;
                animator.CrossFadeInFixedTime("Base Layer.Death",.06f);
            }
        }
        void OnDisable()
        {
            if (healingFocus) healingFocus.gameObject.SetActive(false);
            if (projectile) EndFlight();
            if (fireboltWake) fireboltWake.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            if (pyroblastWake) pyroblastWake.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            if (powerArrow) powerArrow.gameObject.SetActive(false);
            if (smallFireHit) smallFireHit.gameObject.SetActive(false);
            if (pyroblastHit) pyroblastHit.gameObject.SetActive(false);
            if (aimedImpact) aimedImpact.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
            impactTarget=null;
            queuedShot=powerTarget=null;
            groupHealing = false;
            aimedBody=null;
            playingAction = false;
        }
        void OnDestroy()
        {
            if (healingFocus) Destroy(healingFocus.gameObject);
            if (smallFireball) Destroy(smallFireball.gameObject);
            if (fireboltWake) Destroy(fireboltWake.gameObject);
            if (pyroblastWake) Destroy(pyroblastWake.gameObject);
            if (smallFireHit) Destroy(smallFireHit.gameObject);
            if (pyroblastHit) Destroy(pyroblastHit.gameObject);
            if (powerArrow) Destroy(powerArrow.gameObject);
            if (aimedImpact) Destroy(aimedImpact.gameObject);
        }
    }
}
