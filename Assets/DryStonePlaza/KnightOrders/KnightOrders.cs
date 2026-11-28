using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

namespace Battleheart
{
    [DefaultExecutionOrder(-30)]
    public sealed partial class KnightOrders : MonoBehaviour
    {
        [SerializeField] Transform board;
        [SerializeField] Animator knight;
        [SerializeField] NavMeshData paths;
        [SerializeField] Collider[] walkable;
        [SerializeField] Transform selectedRing, destinationRing;
        [SerializeField] KnightRouteLine routeLine;
        [SerializeField] BattlefieldFeedback feedback;
        [SerializeField] Transform enemyRing;
        [SerializeField] SkeletonTarget[] enemies;
        [SerializeField] AnimationClip swordSwing;
        [SerializeField] AnimationClip shieldBash;
        [SerializeField, HideInInspector] int knightHealth = 9;
        [SerializeField, Min(.1f)] float speed = 3.2f;

        // Query in game metres. The visible board may be scaled, tilted or moved in MR.
        static readonly Vector3 NavOrigin = new Vector3(0, -200, 0);
        const int WalkMask = 1;
        readonly RaycastHit[] hits = new RaycastHit[48];
        readonly HashSet<Collider> surfaces = new HashSet<Collider>();
        NavMeshDataInstance instance;
        NavMeshPath previewPath;
        Vector3[] route;
        bool movingToGround;
        Vector3 lastPoint, pressedAt;
        int waypoint;
        float soleOffset;
        SkeletonTarget aimedEnemy, opponent;
        [SerializeField] SupportHero[] companions;
        [SerializeField] Material healingLine;
        SupportHero commander;
        UnitHealth aimedAlly;
        Transform CommandActor => commander ? commander.transform : knight.transform;
        Vector3 CommandOrigin => board.InverseTransformPoint(CommandActor.position);
        bool ActorSelected => selected && (commander ? commander.Alive : health && health.Alive);
        internal Transform Board => board;
        internal event System.Action<Transform,SkeletonTarget,UnitHealth> OrderIssued;
        internal UnitHealth KnightHealth => health;
        internal UnitHealth[] Party { get; private set; }
        internal bool EntryLocked { get; set; }
        internal bool Planning { get; private set; }
        double pausedAt, totalPaused;
        internal double BattleTimeAsDouble => (Planning ? pausedAt : Time.timeAsDouble)-totalPaused;
        internal float BattleTime => (float)BattleTimeAsDouble;

        void SetPlanning(bool value)
        {
            if (Planning==value) return;
            if (value) pausedAt=Time.timeAsDouble;
            else totalPaused+=Time.timeAsDouble-pausedAt;
            Planning=value;
            foreach (var unit in crowd)
                if (unit) unit.PauseAnimation(value);
        }
        Transform Target => aimedAlly ? aimedAlly.transform : aimedEnemy ? aimedEnemy.transform : null;
        internal void Impact(Transform from,Transform to,Vector3 point) =>
            feedback.Strike(from,to,BattlefieldFeedback.Impact.Cut,point);
        internal void Deflection(Transform from,Transform to,Vector3 point) =>
            feedback.Strike(from,to,BattlefieldFeedback.Impact.Guard,point);
        float swingTime = -1f;
        bool hitIssued;
        internal MeleeSurface Body { get; private set; }
        UnitHealth health;
        const float BashCooldownSeconds = 3f;
        internal float ShieldReadiness => 1f - Mathf.Clamp01(bashCooldown / BashCooldownSeconds);
        bool bashQueued, bashing;
        float bashCooldown;
        static readonly int ShieldBash = Animator.StringToHash("Base Layer.Shield Bash");
        static readonly int ShieldRecoil = Animator.StringToHash("Impact.Flinch");
        const float StandOff = 1.22f, Reach = 1.48f;
        bool previewValid, hasPoint, dragging, travelled, ready;
        bool selected;
        internal bool Selected => !commander && ActorSelected;
        internal bool DraggingHealer => dragging && commander && commander.Healer;
        internal bool HasEnemy => opponent && opponent.Alive;
        internal Vector3 SelectionAnchor => selectedRing.position;
        internal Vector3 TargetAnchor => enemyRing.position;
        internal float RingHeightAt(Vector3 point, bool destination)
        {
            var ring = destination ? destinationRing : selectedRing;
            var p = board.InverseTransformPoint(ring.position);
            if (Mathf.Abs(p.y-point.y) > .5f || (new Vector2(p.x-point.x,p.z-point.z)).sqrMagnitude > 1.2f) return point.y;
            var n = board.InverseTransformDirection(ring.up);
            return p.y - (n.x*(point.x-p.x) + n.z*(point.z-p.z))/Mathf.Max(.1f,n.y);
        }
        internal bool ShowHealthOf(Transform unit) => !feedback || (unit == CommandActor && ActorSelected) || (aimedAlly && aimedAlly.transform == unit) ||
            (aimedEnemy && aimedEnemy.transform == unit) || (opponent && opponent.transform == unit);
        long owner;
        static readonly int Idle = Animator.StringToHash("Base Layer.Idle");
        static readonly int Walk = Animator.StringToHash("Base Layer.Walk");
        static readonly int Attack = Animator.StringToHash("Base Layer.Attack");
        Vector3 Position => board.InverseTransformPoint(knight.transform.position);

        void OnEnable()
        {
            if (!board || !knight || !paths || !selectedRing || !destinationRing) return;
            health = UnitHealth.FindOrCreate(knight.gameObject, knightHealth);
            Body = knight.GetComponent<MeleeSurface>();
            var members = new List<UnitHealth> { health };
            if (companions != null) foreach (var member in companions) if (member) members.Add(member.GetComponent<UnitHealth>());
            Party = members.ToArray();
            PrepareCrowd();
            surfaces.Clear();
            foreach (var item in walkable) if (item) surfaces.Add(item);
            instance = NavMesh.AddNavMeshData(paths, NavOrigin, Quaternion.identity);
            if (!instance.valid) return;
            previewPath = new NavMeshPath();
            var p = Position;
            soleOffset = Surface(p, out var floor) ? p.y - floor.y : 0f;
            selectedRing.gameObject.SetActive(false);
            destinationRing.gameObject.SetActive(false);
            ready = true;
        }

        void OnDisable()
        {
            SetPlanning(false);
            ready = false;
            selected = false;
            if (feedback) feedback.ClearOrderFeedback();
            dragging = false;
            hasPoint = false;
            route = null;
            movingToGround = false;
            aimedEnemy = opponent = null;
            swingTime = -1f;
            bashQueued = bashing = false;
            if (enemyRing) enemyRing.gameObject.SetActive(false);
            if (selectedRing) selectedRing.gameObject.SetActive(false);
            if (destinationRing) destinationRing.gameObject.SetActive(false);
            if (routeLine) routeLine.Clear();
            if (instance.valid) instance.Remove();
        }

        internal bool Surface(Vector3 local, out Vector3 result)
        {
            var origin = board.TransformPoint(new Vector3(local.x, 12f, local.z));
            var count = Physics.RaycastNonAlloc(origin, -board.up, hits, board.TransformVector(Vector3.up * 25f).magnitude,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            float nearest = float.PositiveInfinity;
            result = local;
            for (int i = 0; i < count; i++)
            {
                var h = hits[i];
                if (h.distance >= nearest || !surfaces.Contains(h.collider) || Vector3.Dot(h.normal, board.up) < .42f) continue;
                result = board.InverseTransformPoint(h.point);
                nearest = h.distance;
            }
            return !float.IsPositiveInfinity(nearest);
        }

        public bool Begin(long pointer, GameObject target)
        {
            if(EntryLocked || !target || !target.activeInHierarchy)return false;
            if (ready && !dragging && feedback && feedback.IsSkill(target))
            {
                if (Selected && HasEnemy && !bashing && bashCooldown <= 0f)
                {
                    bashQueued = true;
                    SetPlanning(false);
                }
                return false;
            }
            if (!ready || dragging || !target) return false;
            var member = target.GetComponentInParent<SupportHero>();
            if (member ? (!member.Alive || member.Orders != this) : (!health.Alive || !target.transform.IsChildOf(knight.transform))) return false;
            commander = member;
            selected = true;
            SetPlanning(true);
            if (feedback) feedback.ClearOrderFeedback();
            owner = pointer;
            dragging = true;
            hasPoint = previewValid = travelled = false;
            pressedAt = CommandOrigin;
            aimedAlly = null;
            aimedEnemy = null;
            ShowEnemy(null);
            Place(selectedRing, CommandOrigin, .055f);
            selectedRing.gameObject.SetActive(true);
            destinationRing.gameObject.SetActive(false);
            if (routeLine) routeLine.Clear();
            return true;
        }

        public void Aim(long pointer, Vector3 world)
        {
            AimAt(pointer, world, null);
        }

        internal void AimSpatial(long pointer, Vector3 world, GameObject hit)
        {
            AimDrag(pointer,world,hit,null,float.PositiveInfinity,true);
        }

        internal Transform AimDrag(long pointer, Vector3 world, GameObject hit, Ray? worldRay, float worldDepth, bool floor)
        {
            if (!dragging || owner != pointer) return null;
            Ray? localRay=null;
            float depth=float.PositiveInfinity;
            if (worldRay.HasValue)
            {
                var direction=board.InverseTransformVector(worldRay.Value.direction);
                localRay=new Ray(board.InverseTransformPoint(worldRay.Value.origin),direction.normalized);
                depth=direction.magnitude*worldDepth;
            }
            var target=PickDragTarget(world,hit,localRay,depth,floor);
            if (target)
            {
                if (DraggingHealer) AimAt(pointer,target.position,null,target.GetComponent<UnitHealth>());
                else AimAt(pointer,target.position,target.GetComponent<SkeletonTarget>());
                return previewValid ? target : null;
            }
            if (floor) Aim(pointer,world);
            else Miss(pointer);
            return null;
        }

        internal void AimAt(long pointer, Vector3 world, SkeletonTarget enemy, UnitHealth ally=null)
        {
            if (!dragging || owner != pointer) return;
            var local = board.InverseTransformPoint(world);
            if (!float.IsFinite(local.x) || !float.IsFinite(local.y) || !float.IsFinite(local.z)) { Miss(pointer); return; }
            if ((enemy && (!enemy.Alive || (commander && commander.Healer))) || (ally && !ally.Alive)) { Miss(pointer); return; }
            if (hasPoint && aimedAlly == ally && aimedEnemy == enemy && (enemy || (local - lastPoint).sqrMagnitude < .0025f)) return;
            aimedAlly = ally;
            aimedEnemy = enemy;
            lastPoint = local;
            hasPoint = true;
            travelled |= ally || enemy || new Vector2(local.x - pressedAt.x, local.z - pressedAt.z).sqrMagnitude > .75f * .75f;
            RefreshAim();
        }

        void RefreshAim()
        {
            Vector3 end = default;
            previewValid = travelled && ResolveOrder(out end);
            if (previewValid)
            {
                if (!Target) Place(destinationRing, end, .065f);
                if (routeLine)
                {
                    if (attackFromHere || (feedback && Target)) routeLine.Clear();
                    else routeLine.Draw(this, CommandOrigin, BoardCorners(), 1);
                }
            }
            else if (routeLine) routeLine.Clear();
            destinationRing.gameObject.SetActive(previewValid && !Target);
            ShowEnemy(previewValid ? Target : null);
            if (feedback) feedback.Aim(previewValid ? Target : null, aimedAlly ? healingLine : null,enemyRing);
        }

        bool attackFromHere;
        bool ResolveOrder(out Vector3 end)
        {
            attackFromHere = false;
            if (!Target) return TryPath(CommandOrigin,lastPoint,out end);
            if (commander)
            {
                end = CommandOrigin;
                if ((aimedAlly && !aimedAlly.Alive) || (aimedEnemy && !aimedEnemy.Alive)) return false;
                attackFromHere = commander.InRange(Target);
                return attackFromHere || commander.Approach(Target,out end);
            }
            end = Position;
            if (!aimedEnemy.Alive) return false;
            if (CanStrike(end, aimedEnemy)) { attackFromHere = true; return true; }
            return KnightApproach(aimedEnemy,out end);
        }

        internal bool ClearSight(Transform actor,Transform target) => ClearSightFrom(board.InverseTransformPoint(actor.position),actor,target);
        internal bool ClearSightFrom(Vector3 point,Transform actor,Transform target)
        {
            var start=board.TransformPoint(point+Vector3.up*1.12f);
            return SegmentClear(start,target.position+board.TransformVector(Vector3.up*1.05f),actor,target);
        }
        internal bool SegmentClear(Vector3 start,Vector3 end,Transform actor,Transform target)
        {
            var delta=end-start;
            if (delta.sqrMagnitude<1e-10f) return true;
            int count=Physics.RaycastNonAlloc(start,delta.normalized,hits,delta.magnitude,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
            for (int i=0;i<count;i++)
            {
                var part=hits[i].collider.transform;
                if (!part.IsChildOf(actor) && !part.IsChildOf(target) && !part.GetComponentInParent<UnitHealth>()) return false;
            }
            return true;
        }

        internal SupportHero NearbySupport(Transform enemy)
        {
            if (companions==null) return null;
            foreach(var ally in companions)
                if(ally && ally.Alive && (board.InverseTransformPoint(ally.transform.position)-board.InverseTransformPoint(enemy.position)).sqrMagnitude<2.35f && ClearSight(enemy,ally.transform)) return ally;
            return null;
        }

        bool CanStrike(Vector3 local, SkeletonTarget enemy,float reach=Reach)
        {
            var target = board.InverseTransformPoint(enemy.transform.position);
            var delta = target - local;
            if (Mathf.Abs(delta.y) > .7f || delta.x * delta.x + delta.z * delta.z > reach * reach) return false;
            var from = board.TransformPoint(local + Vector3.up * .9f);
            return SegmentClear(from,board.TransformPoint(target+Vector3.up*.9f),knight.transform,enemy.transform);
        }

        internal bool EnemySlotFree(SkeletonTarget actor,Vector3 point,bool planning=true) => SlotFree(actor.transform,point,planning);

        void ShowEnemy(Transform enemy)
        {
            if (!enemyRing) return;
            bool show = enemy;
            if (show) Place(enemyRing, board.InverseTransformPoint(enemy.transform.position), .077f);
            enemyRing.gameObject.SetActive(show);
        }

        internal Vector3[] BoardCorners()
        {
            var corners = previewPath.corners;
            for (int i = 0; i < corners.Length; i++) corners[i] -= NavOrigin;
            return corners;
        }

        internal bool TryPath(Vector3 start, Vector3 point, out Vector3 end)
        {
            end = default;
            if (!Surface(point, out var ground) ||
                !NavMesh.SamplePosition(NavOrigin + ground, out var to, .43f, WalkMask) ||
                !NavMesh.SamplePosition(NavOrigin + start, out var from, .85f, WalkMask)) return false;
            end = to.position - NavOrigin;
            if (new Vector2(end.x - ground.x, end.z - ground.z).sqrMagnitude > .22f * .22f ||
                !NavMesh.CalculatePath(from.position, to.position, WalkMask, previewPath) ||
                previewPath.status != NavMeshPathStatus.PathComplete) return false;
            return true;
        }

        public void Miss(long pointer)
        {
            if (!dragging || pointer != owner) return;
            hasPoint = previewValid = false;
            aimedAlly = null;
            aimedEnemy = null;
            ShowEnemy(null);
            if (feedback) feedback.ClearBeam();
            destinationRing.gameObject.SetActive(false);
            if (routeLine) routeLine.Clear();
        }

        public void End(long pointer, bool cancel)
        {
            if (!dragging || pointer != owner) return;
            dragging = false;
            bool committed = false;
            if (!cancel && hasPoint && previewValid && ResolveOrder(out var end))
            {
                var corners = attackFromHere ? null : BoardCorners();
                if (attackFromHere || corners.Length >= 2)
                {
                    if (commander) commander.Order(aimedEnemy,aimedAlly,corners);
                    else CommitKnight(corners);
                    committed = true;
                    SetPlanning(false);
                    OrderIssued?.Invoke(CommandActor,aimedEnemy,aimedAlly);
                    Debug.Log("BATTLEHEART_ORDER " + CommandActor.name + " -> " +
                        (aimedAlly ? "heal " + aimedAlly.name : aimedEnemy ? "attack " + aimedEnemy.name : "move"));
                    if (feedback)
                    {
                        var marker = Target ? enemyRing : destinationRing;
                        if (!Target) Place(marker,end,.065f);
                        feedback.Confirm(marker,aimedEnemy != null, aimedAlly ? healingLine : null);
                    }
                }
            }
            aimedAlly = null;
            aimedEnemy = null;
            selectedRing.gameObject.SetActive(ActorSelected && !committed);
            if(selectedRing.gameObject.activeSelf) Place(selectedRing,CommandOrigin,.055f);
            destinationRing.gameObject.SetActive(false);
            ShowEnemy(null);
            if (routeLine) routeLine.Clear();
            if (feedback) feedback.ClearBeam();
        }

        void CommitKnight(Vector3[] corners)
        {
            bool wasMoving = route != null;
            if (opponent != aimedEnemy) bashQueued = false;
            else if (aimedEnemy && shieldBash && bashCooldown <= 0f && !bashing) bashQueued = true;
            if (opponent != aimedEnemy || !attackFromHere) swingTime = -1f;
            if (swingTime < 0f) bashing = false;
            if (aimedEnemy) opponent = aimedEnemy;
            nextAssist = BattleTime + .40f;
            route = corners;
            movingToGround = corners!=null && !aimedEnemy;
            waypoint = 1;
            if (route != null && !wasMoving) knight.CrossFadeInFixedTime(Walk, .12f);
        }

        void Place(Transform ring, Vector3 point, float lift)
        {
            if (ring.gameObject.activeSelf)
            {
                var offset = board.InverseTransformPoint(ring.position) - point;
                if (offset.x*offset.x + offset.z*offset.z < .000015f) return;
            }
            if (Surface(point, out var bottom)) point = bottom;
            float radius = ring == destinationRing ? .31f : .77f;
            float Height(Vector3 d) => Surface(point + d*radius,out var p) ? Mathf.Clamp(p.y-point.y,-.25f,.25f) : 0f;
            float l = Height(Vector3.left), r = Height(Vector3.right);
            float b = Height(Vector3.back), f = Height(Vector3.forward);
            var normal = Vector3.RotateTowards(Vector3.up,new Vector3(l-r,2f*radius,b-f).normalized,8f*Mathf.Deg2Rad,0f);
            float clearance = Mathf.Clamp(Mathf.Max(l+r,b+f)*.5f,0f,.13f);
            ring.SetPositionAndRotation(board.TransformPoint(point + Vector3.up*(lift+.027f+clearance)),
                board.rotation * Quaternion.FromToRotation(Vector3.up,normal));
        }

        void Update()
        {
            if (!Planning) TickCombat(Time.deltaTime);
        }

        void TickCombat(float dt)
        {
            bashCooldown = Mathf.Max(0f, bashCooldown - dt);
            if (!EntryLocked && health.Alive)
            {
                if (opponent && !opponent.Alive && (route != null || swingTime < 0f))
                {
                    if (movingToGround) opponent=null;
                    else { route=null; FinishAttack(); }
                }
                if (!opponent && BattleTime>=nextAssist)
                {
                    nextAssist=BattleTime+.22f;
                    opponent=NearbyEnemy(knight.transform,knightAggroRange);
                }
                if (opponent && !movingToGround && route != null && BattleTime>=nextKnightPath)
                {
                    nextKnightPath=BattleTime+.24f;
                    if (CanStrike(Position,opponent)) route=null;
                    else if (FlatSquare(route[route.Length-1]-LocalPosition(opponent.transform))>Reach*Reach &&
                        KnightApproach(opponent,out _)) {route=BoardCorners(); waypoint=1;}
                }
            }
            if (route != null) Advance(dt);
            if (opponent && route == null) Fight(dt);
            if (enemies != null)
                foreach (var enemy in enemies)
                    if (enemy) enemy.Tick(this, dt);
            if (commander && selectedRing.gameObject.activeSelf)
            {
                if (commander.Alive) Place(selectedRing,CommandOrigin,.055f);
                else selectedRing.gameObject.SetActive(false);
            }
        }

        void Advance(float dt)
        {
            if (March(knight.transform, route, ref waypoint, speed*health.MovementMultiplier*dt, dt, soleOffset))
            {
                route = null;
                movingToGround = false;
                if (!opponent) knight.CrossFadeInFixedTime(Idle, .14f);
            }
            if (!commander && selectedRing.gameObject.activeSelf) Place(selectedRing,Position,.055f);
        }

        internal bool March(Transform actor, Vector3[] route, ref int waypoint, float budget, float dt, float offset)
        {
            var local = board.InverseTransformPoint(actor.position);
            // Round short corners only when the diagonal remains on the walkable mesh.
            if (waypoint+1 < route.Length && FlatSquare(route[waypoint]-local)<.50f*.50f)
            {
                var beyond=Vector3.MoveTowards(route[waypoint],route[waypoint+1],.44f);
                if (NavMesh.SamplePosition(NavOrigin+local,out var start,.5f,WalkMask) &&
                    !NavMesh.Raycast(start.position,NavOrigin+beyond,out _,WalkMask))
                    route[waypoint]=beyond;
            }
            Vector3 heading = Vector3.zero;
            while (waypoint < route.Length && budget > 0f)
            {
                var delta = route[waypoint] - local;
                delta.y = 0f;
                float distance = delta.magnitude;
                if (distance > .001f)
                {
                    heading = delta / distance;
                    float step = Mathf.Min(distance, budget);
                    local += heading * step;
                    budget -= step;
                    if (step < distance) break;
                }
                waypoint++;
            }
            if (Surface(local, out var ground)) local.y = ground.y + offset;
            actor.position = board.TransformPoint(local);
            if (heading.sqrMagnitude > .1f)
                Turn(actor,board.rotation*heading,dt);
            return waypoint >= route.Length;
        }

        void Fight(float dt)
        {
            if (!swordSwing || (!opponent.Alive && swingTime < 0f))
            {
                FinishAttack();
                return;
            }
            if (swingTime < 0f)
            {
                if (!CanStrike(Position, opponent))
                {
                    if (BattleTime<nextKnightPath) return;
                    nextKnightPath=BattleTime+.24f;
                    if (KnightApproach(opponent,out _))
                    {
                        route=BoardCorners();waypoint=1;knight.CrossFadeInFixedTime(Walk,.10f);return;
                    }
                    // An occupied approach can open again. Keep the live target while waiting.
                    if (!knight.GetCurrentAnimatorStateInfo(0).IsName("Base Layer.Idle"))
                        knight.CrossFadeInFixedTime(Idle,.10f);
                    return;
                }
                var direction = Vector3.ProjectOnPlane(opponent.transform.position - knight.transform.position, board.up);
                if (!Turn(knight.transform,direction,dt)) return;
                opponent.Engage();
                bashing = bashQueued && shieldBash;
                bashQueued = false;
                if (bashing) bashCooldown = BashCooldownSeconds;
                knight.CrossFadeInFixedTime(bashing ? ShieldBash : Attack, .065f, 0, 0f);
                swingTime = 0f;
                hitIssued = false;
                if (Body) Body.ResetStroke();
            }
            swingTime += dt;
            float clipLength = bashing ? shieldBash.length : swordSwing.length;
            if (swingTime < clipLength + .12f) return;
            swingTime = -1f;
            bashing = false;
            if (!opponent.Alive) FinishAttack();
        }

        void LateUpdate()
        {
            if (!ready || !Body || Planning) return;
            if (!EntryLocked) SpaceUnits(Time.deltaTime);
            if (health.Alive && !hitIssued && swingTime >= 0f && opponent && opponent.Alive && opponent.Body && CanStrike(Position, opponent, Reach+.28f))
            {
                // The Paladin raises the sword behind his back, then chops forward.
                // These windows only arm the edge. Geometry decides if damage occurs.
                if (Body.Touch(opponent.Body, bashing, bashing ? ShieldBash : Attack,
                    bashing ? .24f : .48f, bashing ? .45f : .74f, out var point))
                {
                    hitIssued = true;
                    opponent.Hit(bashing);
                    if (feedback) feedback.Strike(knight.transform, opponent.transform, bashing ? BattlefieldFeedback.Impact.Bash : BattlefieldFeedback.Impact.Cut, point);
                }
            }
            foreach (var enemy in enemies) if (enemy) enemy.CheckBlade(this);
        }

        void FinishAttack()
        {
            opponent = null;
            swingTime = -1f;
            bashQueued = bashing = false;
            knight.CrossFadeInFixedTime(Idle, .12f);
        }

        internal bool InEnemyReach(SkeletonTarget enemy) =>
            ready && health.Alive && enemy.Alive && CanStrike(Position, enemy);

        internal Vector3 KnightPosition => knight.transform.position;
        internal Vector3 BoardUp => board.up;

        internal void ReceiveStrikeFrom(SkeletonTarget source, Vector3 point,int damage=1)
        {
            if (!health.Alive) return;
            ReceiveDamage(damage);
            if (feedback) feedback.Strike(source.transform, knight.transform, BattlefieldFeedback.Impact.Guard, point);
        }

        internal void TakeHit() => ReceiveDamage(1);
        internal void ReceiveDamage(int damage,bool venom=false)
        {
            if (!health.Alive) return;
            health.TakeDamage(damage,venom);
            if (health.Alive)
            {
                if(!venom)knight.Play(ShieldRecoil, 1, 0f);
                return;
            }
            route = null;
            opponent = null;
            swingTime = -1f;
            bashQueued = bashing = false;
            knight.SetLayerWeight(1, 0f);
            knight.CrossFadeInFixedTime("Base Layer.Death", .07f, 0, 0f);
            if (commander) return;
            aimedEnemy = null;
            aimedAlly = null;
            selected = false;
            if (feedback) feedback.ClearOrderFeedback();
            dragging = hasPoint = previewValid = false;
            if (routeLine) routeLine.Clear();
            ShowEnemy(null);
            selectedRing.gameObject.SetActive(false);
            destinationRing.gameObject.SetActive(false);
        }

        public bool IsFloor(Collider target) => surfaces.Contains(target);
    }
}
