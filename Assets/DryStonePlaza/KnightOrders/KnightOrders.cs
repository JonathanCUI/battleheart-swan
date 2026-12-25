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
        [SerializeField, Range(0f,1f)] float frontalHeavyGuard;
        [System.Serializable]
        internal sealed class SkillCooldowns
        {
            [Min(1)] public int taunt=10, aimedShot=10, fireburst=10, groupHeal=10;
            [Min(1)] public int ward=10, flame=10, rally=10;
            internal int Palm(PlayerSpell spell) => spell==PlayerSpell.Ward ? ward :
                spell==PlayerSpell.Flame ? flame : rally;
        }
        [SerializeField] SkillCooldowns cooldowns=new SkillCooldowns();
        internal SkillCooldowns Cooldowns => cooldowns;
        // FlatJungle authors these in the scene. Keep the original point scale in older boards.
        [System.Serializable]
        internal sealed class CombatValues
        {
            [Min(1)] public int sword=1, crossbow=1, fireball=1, heal=1;
            [Min(1)] public int rain=2, rallyBonus=1;
            [Min(1)] public int skeleton=1, wolf=1, boar=1, charge=2, goblin=1;
            [Min(1)] public int spider=1, venom=1, orc=2, bear=2;
            [Min(1)] public int arrivalHeal=3, breath=1, landing=2;
            [Min(.1f)] public float volley=1.5f;

            internal int Strike(SkeletonTarget.AttackStyle style, bool charging) => style switch
            {
                SkeletonTarget.AttackStyle.WolfBite => wolf,
                SkeletonTarget.AttackStyle.BoarCharge => charging ? charge : boar,
                SkeletonTarget.AttackStyle.FlailPair => goblin,
                SkeletonTarget.AttackStyle.Pounce => spider,
                SkeletonTarget.AttackStyle.HeavyChop => orc,
                SkeletonTarget.AttackStyle.BearSwipe => bear,
                _ => skeleton
            };
        }
        [SerializeField] CombatValues combat=new CombatValues();
        internal CombatValues Combat => combat;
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
        SupportHero commander;
        UnitHealth aimedAlly;
        Transform CommandActor => commander ? commander.transform : knight.transform;
        Vector3 CommandOrigin => board.InverseTransformPoint(CommandActor.position);
        bool ActorAlive => commander ? commander.isActiveAndEnabled && commander.Alive : health && health.isActiveAndEnabled && health.Alive;
        internal Transform Board => board;
        internal event System.Action<Transform,SkeletonTarget,UnitHealth> OrderIssued;
        internal UnitHealth KnightHealth => health;
        internal UnitHealth[] Party { get; private set; }
        internal bool EntryLocked { get; set; }
        internal float EnemyPower { get; set; } = 1f;
        internal bool Planning { get; private set; }
        const float PlanningSpeed = .2f;
        const float CastStopHold = .18f;
        const float CastStopRecovery = .09f;
        float normalTimeScale = 1f;
        float castStopAge = -1f;
        int castStopFrame;
        // Capture has a fixed frame step even when a frame takes longer to render offscreen.
        internal static float PresentationStep => Time.captureDeltaTime > 0f
            ? Time.captureDeltaTime : Mathf.Min(Time.unscaledDeltaTime, .05f);
        internal double BattleTimeAsDouble => Time.timeAsDouble;
        internal float BattleTime => (float)BattleTimeAsDouble;

        bool trackingPaused;
        internal void PauseForTracking(bool paused)
        {
            if (trackingPaused==paused) return;
            if (paused && !Planning && castStopAge<0) normalTimeScale=Time.timeScale;
            trackingPaused=paused;
            ApplyBattleSpeed();
        }

        void SetPlanning(bool value)
        {
            if (Planning==value) return;
            if (value && castStopAge < 0f) normalTimeScale = Time.timeScale;
            Planning = value;
            ApplyBattleSpeed();
        }

        internal void EmphasizeSkillRelease()
        {
            if (!ready || !isActiveAndEnabled || castStopAge >= 0f || Time.timeScale == 0f) return;
            if (!Planning) normalTimeScale = Time.timeScale;
            castStopAge = 0f;
            castStopFrame = Time.frameCount;
            ApplyBattleSpeed();
        }

        // One owner composes the drag slow-down and the skill beat, in either order.
        void ApplyBattleSpeed()
        {
            float factor = 1f;
            if (castStopAge >= 0f)
            {
                factor = Mathf.SmoothStep(0f, 1f, (castStopAge - CastStopHold) / CastStopRecovery);
                if (castStopAge >= CastStopHold + CastStopRecovery) castStopAge = -1f;
            }
            Time.timeScale = trackingPaused ? 0 : normalTimeScale * (Planning ? PlanningSpeed : 1f) * factor;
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
        bool bashQueued, bashing;
        float bashCooldown;
        static readonly int ShieldBash = Animator.StringToHash("Base Layer.Shield Bash");
        static readonly int ShieldRecoil = Animator.StringToHash("Impact.Flinch");
        const float StandOff = 1.22f, Reach = 1.48f;
        bool previewValid, hasPoint, dragging, travelled, ready;
        const float TapMaxPress = .4f, TapHold = .5f, TapFade = .18f;
        double pressBeganAt, tappedAt;
        internal UnitHealth TapFeedbackHero { get; private set; }
        Renderer tapRenderer;
        MaterialPropertyBlock tapProperties;
        Color tapColor;
        static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
        Transform dragDot;
        internal bool DraggingHealer => dragging && commander && commander.Healer;
        internal bool HasEnemy => opponent && opponent.Alive;
        internal Vector3 DragAnchor => dragDot.position;
        internal bool ShowHealthOf(Transform unit) => !feedback || (unit == CommandActor && dragging) || (aimedAlly && aimedAlly.transform == unit) ||
            (aimedEnemy && aimedEnemy.transform == unit) || (opponent && opponent.transform == unit);
        long owner;
        static readonly int Idle = Animator.StringToHash("Base Layer.Idle");
        static readonly int Walk = Animator.StringToHash("Base Layer.Walk");
        static readonly int Attack = Animator.StringToHash("Base Layer.Attack");
        Vector3 Position => board.InverseTransformPoint(knight.transform.position);

        internal void RegisterEnemy(SkeletonTarget boss)
        {
            System.Array.Resize(ref enemies,enemies.Length+1);
            enemies[enemies.Length-1]=boss;
        }

        internal BattleAudio Sound { get; private set; }

        void Awake() => Sound = gameObject.AddComponent<BattleAudio>();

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
            tapRenderer=selectedRing.GetComponent<Renderer>();
            tapColor=tapRenderer.sharedMaterial.GetColor(BaseColor);
            tapProperties ??= new MaterialPropertyBlock();
            if (!dragDot)
            {
                dragDot=new GameObject("Order line start").transform;
                dragDot.SetParent(board,false);
            }
            dragDot.gameObject.SetActive(false);
            // The guide draws its own solid endpoints at these anchors.
            destinationRing.GetComponent<Renderer>().enabled=false;
            if (enemyRing) enemyRing.GetComponent<Renderer>().enabled=false;
            destinationRing.gameObject.SetActive(false);
            if (enemyRing) enemyRing.gameObject.SetActive(false);
            ready = true;
        }

        void OnDisable()
        {
            if (Planning || trackingPaused || castStopAge >= 0f)
            {
                trackingPaused=false;
                castStopAge = -1f;
                Planning = false;
                ApplyBattleSpeed();
            }
            ready = false;
            TapFeedbackHero = null;
            if (dragDot) dragDot.gameObject.SetActive(false);
            dragging = false;
            hasPoint = false;
            route = null;
            movingToGround = false;
            aimedEnemy = opponent = null;
            swingTime = -1f;
            tauntTime = -1f;
            bashQueued = bashing = false;
            if (enemyRing) enemyRing.gameObject.SetActive(false);
            if (selectedRing) selectedRing.gameObject.SetActive(false);
            if (destinationRing) destinationRing.gameObject.SetActive(false);
            if (routeLine) routeLine.ClearAll();
            if (instance.valid) instance.Remove();
        }

        void OnDestroy()
        {
            if (dragDot) Destroy(dragDot.gameObject);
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
            var selected=target.GetComponentInParent<UnitHealth>();
            if(selected && selected.Afraid)return false;
            if (!ready || dragging || !target) return false;
            var member = target.GetComponentInParent<SupportHero>();
            if (member ? (!member.Alive || member.Orders != this) : (!health.Alive || !target.transform.IsChildOf(knight.transform))) return false;
            commander = member;
            SetPlanning(true);
            owner = pointer;
            dragging = true;
            pressBeganAt=Time.unscaledTimeAsDouble;
            hasPoint = previewValid = travelled = false;
            pressedAt = CommandOrigin;
            Sound.At(BattleCue.Command, CommandActor.position);
            aimedAlly = null;
            aimedEnemy = null;
            TapFeedbackHero=null;
            RefreshTapFeedback(Time.unscaledTimeAsDouble);
            if (routeLine) routeLine.Clear();
            ShowDragStart();
            DrawUnsnappedStart();
            return true;
        }

        public void Aim(long pointer, Vector3 world)
        {
            AimAt(pointer, world, null);
        }

        void ShowDragStart()
        {
            Place(dragDot,CommandOrigin,.055f);
            if (!dragDot.gameObject.activeSelf) dragDot.gameObject.SetActive(true);
        }

        internal void RefreshTapFeedback(double now)
        {
            var hero=TapFeedbackHero;
            float age=(float)(now-tappedAt);
            if (!hero || !hero.isActiveAndEnabled || !hero.Alive || EntryLocked || age>=TapHold+TapFade)
            {
                TapFeedbackHero=null;
                if (selectedRing.gameObject.activeSelf) selectedRing.gameObject.SetActive(false);
                return;
            }
            Place(selectedRing,board.InverseTransformPoint(hero.transform.position),.055f);
            var color=tapColor;
            color.a*=1f-Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(TapHold,TapHold+TapFade,age));
            tapProperties.SetColor(BaseColor,color);
            tapRenderer.SetPropertyBlock(tapProperties);
            if (!selectedRing.gameObject.activeSelf) selectedRing.gameObject.SetActive(true);
        }

        internal void AimSpatial(long pointer, Vector3 world, GameObject hit)
        {
            AimDrag(pointer,world,hit,null,float.PositiveInfinity,true);
        }

        internal void AimBoard(long pointer, Vector3 local)
        {
            if (!dragging || owner!=pointer) return;
            var world=board.TransformPoint(local);
            // Do not let a chest, friendly model or piece of scenery occlude a ground order.
            var recipient=PickDragTarget(world,null,null,float.PositiveInfinity,true);
            if (recipient)
            {
                if (DraggingHealer) AimAt(pointer,recipient.position,null,recipient.GetComponent<UnitHealth>());
                else AimAt(pointer,recipient.position,recipient.GetComponent<SkeletonTarget>());
                return;
            }
            // A few millimetres of overshoot at the rim should still have a visible, reachable endpoint.
            if (NavMesh.SamplePosition(NavOrigin+local,out var near,.55f,WalkMask))
                Aim(pointer,board.TransformPoint(near.position-NavOrigin));
            else Miss(pointer);
        }

        internal Transform AimDrag(long pointer, Vector3 world, GameObject hit, Ray? worldRay, float worldDepth, bool floor)
        {
            if (!dragging || owner != pointer) return null;
            ShowDragStart();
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
            if (!dragDot.gameObject.activeSelf) ShowDragStart();
            var local = board.InverseTransformPoint(world);
            if (!float.IsFinite(local.x) || !float.IsFinite(local.y) || !float.IsFinite(local.z)) { Miss(pointer); return; }
            if ((enemy && (!enemy.Alive || (!commander && enemy.Flying) || (commander && commander.Healer))) || (ally && !ally.Alive)) { Miss(pointer); return; }
            if (hasPoint && aimedAlly == ally && aimedEnemy == enemy && (enemy || (local - lastPoint).sqrMagnitude < .0025f)) return;
            aimedAlly = ally;
            aimedEnemy = enemy;
            lastPoint = local;
            hasPoint = true;
            travelled |= ally || enemy || new Vector2(local.x - pressedAt.x, local.z - pressedAt.z).sqrMagnitude > .1f * .1f;
            RefreshAim();
        }

        void RefreshAim()
        {
            previewOrigin = CommandOrigin;
            previewTarget = Target ? Target.position : default;
            Vector3 end=default;
            previewValid = travelled && ResolveOrder(out end);
            if (previewValid)
                DrawOrderPreview(end,Target ? null : BoardCorners());
            else DrawUnsnappedStart();
        }

        void DrawOrderPreview(Vector3 end,Vector3[] path)
        {
            var target=Target;
            var marker=target && enemyRing ? enemyRing : destinationRing;
            Place(marker,target ? board.InverseTransformPoint(target.position) : end,target ? .077f : .065f);
            ShowDragEndpoint(marker);
            if (!routeLine) return;
            var from=board.InverseTransformPoint(DragAnchor);
            var to=board.InverseTransformPoint(marker.position);
            if (target) routeLine.DrawTarget(from,to,healing: aimedAlly != null);
            else routeLine.DrawGround(from,path,to);
        }

        void DrawUnsnappedStart()
        {
            ShowDragEndpoint(null);
            if (routeLine && dragDot.gameObject.activeSelf) routeLine.DrawStart(board.InverseTransformPoint(DragAnchor));
        }

        void ShowDragEndpoint(Transform endpoint)
        {
            destinationRing.gameObject.SetActive(endpoint==destinationRing);
            if (enemyRing) enemyRing.gameObject.SetActive(endpoint==enemyRing);
        }

        Vector3 previewOrigin, previewTarget;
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
            if (!aimedEnemy.Alive || aimedEnemy.Flying) return false;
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
            if(enemy.Flying)return false;
            var target = board.InverseTransformPoint(enemy.transform.position);
            var delta = target - local;
            if (Mathf.Abs(delta.y) > .7f || delta.x * delta.x + delta.z * delta.z > reach * reach) return false;
            var from = board.TransformPoint(local + Vector3.up * .9f);
            return SegmentClear(from,board.TransformPoint(target+Vector3.up*.9f),knight.transform,enemy.transform);
        }

        internal bool EnemySlotFree(SkeletonTarget actor,Vector3 point,bool planning=true) => SlotFree(actor.transform,point,planning);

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
            DrawUnsnappedStart();
        }

        public void End(long pointer, bool cancel, bool stationaryRelease=false)
        {
            if (!dragging || pointer != owner) return;
            dragging = false;
            // End slow motion even if the hand was lost, the destination was outside the
            // board or the intended target died between preview and release.
            SetPlanning(false);
            if (!cancel && ActorAlive && stationaryRelease)
            {
                double releasedAt=Time.unscaledTimeAsDouble;
                if (releasedAt-pressBeganAt<=TapMaxPress)
                {
                    TapFeedbackHero=commander ? commander.GetComponent<UnitHealth>() : health;
                    tappedAt=releasedAt;
                }
            }
            else if (!cancel && ActorAlive && hasPoint && travelled && ResolveOrder(out var end))
            {
                var corners = attackFromHere ? null : BoardCorners();
                if (attackFromHere || corners.Length >= 2)
                {
                    ShowDragStart();
                    DrawOrderPreview(end,corners);
                    if (commander) commander.Order(aimedEnemy,aimedAlly,corners);
                    else CommitKnight(corners);
                    if (routeLine) routeLine.Confirm();
                    Sound.At(BattleCue.Command, board.TransformPoint(end));
                    OrderIssued?.Invoke(CommandActor,aimedEnemy,aimedAlly);
                    Debug.Log("BATTLEHEART_ORDER " + CommandActor.name + " -> " +
                        (aimedAlly ? "heal " + aimedAlly.name : aimedEnemy ? "attack " + aimedEnemy.name : "move"));
                }
            }
            aimedAlly = null;
            aimedEnemy = null;
            dragDot.gameObject.SetActive(false);
            ShowDragEndpoint(null);
            RefreshTapFeedback(Time.unscaledTimeAsDouble);
            if (routeLine) routeLine.Clear();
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
            if (route != null && !wasMoving && tauntTime < 0f) knight.CrossFadeInFixedTime(Walk, .12f);
        }

        void Place(Transform ring, Vector3 point, float lift)
        {
            if (Surface(point, out var ground)) point.y = ground.y;
            ring.SetPositionAndRotation(board.TransformPoint(point + Vector3.up*(lift+.027f)),board.rotation);
        }

        void Update()
        {
            if (castStopAge >= 0f && Time.frameCount != castStopFrame)
            {
                castStopAge += PresentationStep;
                ApplyBattleSpeed();
            }
            TickCombat(Time.deltaTime);
        }

        internal void InterruptForFear(UnitHealth victim)
        {
            if(dragging && CommandActor==victim.transform)End(owner,true);
            if(victim!=health){victim.GetComponent<SupportHero>().BreakForFear();return;}
            tauntTime=-1f;
            hitIssued=true;
            opponent=null;
            swingTime=-1f;
            bashQueued=bashing=movingToGround=false;
            route=null;
            if(Body)Body.ResetStroke();
        }

        void TickCombat(float dt)
        {
            bashCooldown = Mathf.Max(0f, bashCooldown - dt);
            if(health.Afraid)health.Panic.Tick(dt,soleOffset);
            else if (tauntTime >= 0f && health.Alive) TickGroupTaunt(dt);
            else TickKnight(dt);
            if (enemies != null)
                foreach (var enemy in enemies)
                    if (enemy) enemy.Tick(this, dt);
        }

        void TickKnight(float dt)
        {
            if (!EntryLocked && health.Alive)
            {
                if(opponent && opponent.Flying)
                {
                    if(movingToGround)opponent=null;
                    else {route=null; FinishAttack();}
                    nextAssist=0f;
                }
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
        }

        void Advance(float dt)
        {
            if (March(knight.transform, route, ref waypoint, speed*health.MovementMultiplier*dt, dt, soleOffset))
            {
                route = null;
                movingToGround = false;
                if (!opponent) knight.CrossFadeInFixedTime(Idle, .14f);
            }
        }

        internal bool March(Transform actor, Vector3[] route, ref int waypoint, float budget, float dt, float offset)
        {
            var local = board.InverseTransformPoint(actor.position);
            var initialBudget = budget;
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
            {
                Sound.Walk(actor, initialBudget - budget);
                Turn(actor,board.rotation*heading,dt);
            }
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
            if (!ready || !Body) return;
            if (!EntryLocked) SpaceUnits(Time.deltaTime);
            if (health.Alive && !hitIssued && swingTime >= 0f && opponent && opponent.Alive && opponent.Body && CanStrike(Position, opponent, Reach+.28f))
            {
                // The Paladin raises the sword behind his back, then chops forward.
                // These windows only arm the edge. Geometry decides if damage occurs.
                if (Body.Touch(opponent.Body, bashing, bashing ? ShieldBash : Attack,
                    bashing ? .24f : .48f, bashing ? .45f : .74f, out var point))
                {
                    hitIssued = true;
                    opponent.Hit(bashing, health.AttackDamage(combat.sword));
                    Sound.Strike(point);
                    if (feedback) feedback.Strike(knight.transform, opponent.transform, bashing ? BattlefieldFeedback.Impact.Bash : BattlefieldFeedback.Impact.Cut, point);
                }
            }
            foreach (var enemy in enemies) if (enemy) enemy.CheckBlade(this);
            if (Planning && !ActorAlive)
            {
                if (dragging) End(owner,true);
                SetPlanning(false);
            }
            RefreshTapFeedback(Time.unscaledTimeAsDouble);
            if (dragging && dragDot.gameObject.activeSelf)
            {
                Place(dragDot,CommandOrigin,.055f);
                if (!hasPoint && routeLine) routeLine.DrawStart(board.InverseTransformPoint(DragAnchor));
            }
            if (!dragging || !hasPoint) return;
            if ((aimedAlly && !aimedAlly.Alive) || (aimedEnemy && !aimedEnemy.Alive))
                Miss(owner);
            else if (CommandOrigin != previewOrigin || (Target && Target.position != previewTarget))
                RefreshAim();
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

        internal void ReceiveStrikeFrom(SkeletonTarget source, Vector3 point,int damage,bool heavy)
        {
            if (!health.Alive) return;
            // The shield faces with the knight. Flanking attacks, bites and venom bypass this passive.
            var toward=Vector3.ProjectOnPlane(source.transform.position-knight.transform.position,BoardUp);
            bool blocked=heavy && frontalHeavyGuard>0f && Vector3.Dot(knight.transform.forward,toward.normalized)>=.5f;
            ReceiveDamage(damage*EnemyPower*(blocked ? 1f-frontalHeavyGuard : 1f));
            if (feedback) feedback.Strike(source.transform, knight.transform,
                blocked || frontalHeavyGuard<=0 ? BattlefieldFeedback.Impact.Guard : BattlefieldFeedback.Impact.Cut, point);
        }

        internal void TakeHit() => ReceiveDamage(1);
        internal void ReceiveDamage(float damage,bool venom=false)
        {
            if (!health.Alive) return;
            health.TakeDamage(damage,venom);
            if (health.Alive)
            {
                if(!venom && tauntTime < 0f)knight.Play(ShieldRecoil, 1, 0f);
                return;
            }
            route = null;
            opponent = null;
            swingTime = -1f;
            tauntTime = -1f;
            bashQueued = bashing = false;
            knight.SetLayerWeight(1, 0f);
            knight.CrossFadeInFixedTime("Base Layer.Death", .07f, 0, 0f);
            if (commander) return;
            aimedEnemy = null;
            aimedAlly = null;
            dragging = hasPoint = previewValid = false;
            if (routeLine) routeLine.Clear();
            dragDot.gameObject.SetActive(false);
            ShowDragEndpoint(null);
            RefreshTapFeedback(Time.unscaledTimeAsDouble);
        }

        public bool IsFloor(Collider target) => surfaces.Contains(target);
    }
}
