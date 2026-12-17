using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

namespace Battleheart
{
    public sealed partial class KnightOrders
    {
        [SerializeField,Min(.1f)] float knightAggroRange = 6.5f;
        // Board units. At Swan tabletop scale these radii are 5.7 cm and 7.8 cm.
        const float DragAcquireRadius = 1.4f, DragReleaseRadius = 1.9f;
        const float DragSwitchBias = .45f;
        readonly List<UnitHealth> crowd = new List<UnitHealth>();
        readonly List<UnitHealth> present = new List<UnitHealth>();
        readonly Dictionary<Transform,float> radii = new Dictionary<Transform,float>();
        float nextAssist, nextKnightPath;

        void PrepareCrowd()
        {
            crowd.Clear();
            radii.Clear();
            crowd.AddRange(Party);
            if (enemies != null)
                foreach (var enemy in enemies)
                    if (enemy) crowd.Add(enemy.GetComponent<UnitHealth>());
            foreach (var unit in crowd)
            {
                if (!unit) continue;
                unit.Battlefield=this;
                var capsule = unit.GetComponent<CapsuleCollider>();
                float size = capsule ? board.InverseTransformVector(unit.transform.TransformVector(Vector3.right * capsule.radius)).magnitude : .47f;
                radii[unit.transform] = Mathf.Clamp(size + .075f, .44f, .70f);
            }
        }

        static float FlatSquare(Vector3 offset) => offset.x * offset.x + offset.z * offset.z;
        Vector3 LocalPosition(Transform unit) => board.InverseTransformPoint(unit.position);

        internal const float TauntRadius = 12f;
        internal const float TauntDuration = 5f;
        // Source preview frames 65–102 at 24 fps. The two contacts are at 74 and 90.
        const float TauntFramesPerSecond = 24f * 1.18f;
        const float FirstShieldTap = 9f / TauntFramesPerSecond;
        const float SecondShieldTap = 25f / TauntFramesPerSecond;
        const float TauntRecovery = 37f / TauntFramesPerSecond;
        static readonly int GroupTaunt = Animator.StringToHash("Base Layer.Group Taunt");
        float tauntTime = -1f;

        internal bool TryGroupTaunt()
        {
            if (!ready || EntryLocked || !health.isActiveAndEnabled || !health.Alive || health.Afraid || enemies == null)
                return false;

            var center = Position;
            double until = BattleTimeAsDouble + TauntDuration;
            bool hit = false;
            foreach (var enemy in enemies)
            {
                if (!enemy || !enemy.Alive || enemy.Flying || FlatSquare(LocalPosition(enemy.transform) - center) > TauntRadius * TauntRadius)
                    continue;

                enemy.Taunt(health, until);
                hit = true;
            }
            if (hit)
            {
                swingTime = -1f;
                bashing = false;
                hitIssued = true;
                if (Body) Body.ResetStroke();
                tauntTime = 0f;
                knight.CrossFadeInFixedTime(GroupTaunt, .10f, 0, 0f);
            }
            return hit;
        }

        void TickGroupTaunt(float dt)
        {
            float previous = tauntTime;
            tauntTime += dt;
            if (previous < FirstShieldTap) health.PlaySkillBurst(Mathf.Max(0f, FirstShieldTap - tauntTime));
            if (feedback)
            {
                if (previous < FirstShieldTap && tauntTime >= FirstShieldTap)
                {
                    feedback.ShieldTap(board, Body, false);
                    Sound.Burst(BattleCue.ShieldBurst, knight.transform);
                    Sound.At(BattleCue.ShieldTap, knight.transform.position);
                    foreach (var enemy in enemies)
                        if (enemy && enemy.Alive && enemy.Taunted) feedback.TauntMark(board, enemy);
                }
                if (previous < SecondShieldTap && tauntTime >= SecondShieldTap)
                {
                    feedback.ShieldTap(board, Body, true);
                    Sound.At(BattleCue.ShieldAccent, knight.transform.position);
                }
            }
            if (tauntTime < TauntRecovery) return;
            tauntTime = -1f;
            knight.CrossFadeInFixedTime(route != null ? Walk : Idle, .10f);
        }

        internal int ClosestParty(Vector3 from, float knightPenalty=0f)
        {
            int result = -1;
            float best = float.PositiveInfinity;
            for (int i = 0; i < Party.Length; i++)
            {
                var ally = Party[i];
                if (!ally || !ally.isActiveAndEnabled || !ally.Alive) continue;
                float distance = FlatSquare(LocalPosition(ally.transform) - from);
                // Wolves prefer an exposed support on entry. A knight who steps
                // far enough forward still intercepts them, as does a taunt.
                if (knightPenalty>0f && ally==KnightHealth)
                {
                    float adjusted=Mathf.Sqrt(distance)+knightPenalty;
                    distance=adjusted*adjusted;
                }
                if (distance >= best) continue;
                best = distance;
                result = i;
            }
            return result;
        }

        internal UnitHealth NearbyWoundedAlly(Transform actor, float range)
        {
            UnitHealth closest = null;
            float best = range * range;
            foreach (var unit in Party)
            {
                if (!unit || unit.transform == actor || !unit.isActiveAndEnabled || !unit.Alive || unit.Current==unit.Maximum) continue;
                float distance = FlatSquare(LocalPosition(unit.transform) - LocalPosition(actor));
                if (distance > best || !ClearSight(actor,unit.transform)) continue;
                best = distance;
                closest = unit;
            }
            return closest;
        }

        internal SkeletonTarget NearbyEnemy(Transform actor, float radius)
        {
            var from = LocalPosition(actor);
            var ranged=actor.GetComponent<SupportHero>();
            SkeletonTarget closest = null;
            float best = radius * radius;
            foreach (var enemy in enemies)
            {
                if (!enemy || !enemy.Alive || (!ranged && enemy.Flying)) continue;
                float distance = FlatSquare(LocalPosition(enemy.transform)-from);
                if (distance > best && (!enemy.Dragon || closest)) continue;
                if (ranged)
                {
                    if (!ranged.InRange(enemy.transform) && !ranged.Approach(enemy.transform,out _)) continue;
                }
                else if (!CanStrike(from,enemy) && !KnightApproach(enemy,out _)) continue;
                best = distance;
                closest = enemy;
            }
            return closest;
        }

        Transform PickDragTarget(Vector3 world, GameObject hit, Ray? localRay, float depth, bool floor)
        {
            bool healing = DraggingHealer;
            if (hit)
            {
                if (healing)
                {
                    var ally = hit.GetComponentInParent<UnitHealth>();
                    if (ally && ally.isActiveAndEnabled && ally.Alive && System.Array.IndexOf(Party,ally)>=0 &&
                        (ally.transform!=CommandActor || travelled)) return ally.transform;
                }
                else
                {
                    var enemy = hit.GetComponentInParent<SkeletonTarget>();
                    if (enemy && enemy.Alive && (commander || !enemy.Flying)) return enemy.transform;
                }
            }

            var point = board.InverseTransformPoint(world);
            Transform best = null;
            float bestScore = float.PositiveInfinity;
            int count = healing ? Party.Length : enemies.Length;
            for (int i=0; i<count; i++)
            {
                Transform candidate;
                if (healing)
                {
                    var ally = Party[i];
                    if (!ally || !ally.isActiveAndEnabled || !ally.Alive) continue;
                    // A deliberate return to the caster's feet after dragging out allows self-healing.
                    if (ally.transform==CommandActor && ally!=aimedAlly &&
                        (localRay.HasValue || !travelled || FlatSquare(point-CommandOrigin)>.38f*.38f)) continue;
                    candidate = ally.transform;
                }
                else
                {
                    var enemy = enemies[i];
                    if (!enemy || !enemy.Alive || (!commander && enemy.Flying)) continue;
                    candidate = enemy.transform;
                }
                bool held = candidate==Target;
                Vector3 feet=LocalPosition(candidate);
                float distance = localRay.HasValue ? DragDistance(feet, localRay.Value, depth, floor) :
                    Mathf.Sqrt(FlatSquare(point-feet));
                if (distance > (held ? DragReleaseRadius : DragAcquireRadius)) continue;
                // In a melee the press may already be inside a recipient's magnetic area.
                // Pulling away or strafing must still give the player a move command.
                if (!localRay.HasValue && candidate!=CommandActor && FlatSquare(feet-pressedAt)<=DragReleaseRadius*DragReleaseRadius)
                {
                    Vector3 travel=point-pressedAt;
                    Vector3 toward=feet-pressedAt;
                    float dot=travel.x*toward.x+travel.z*toward.z;
                    if (dot<=0f || (!held && dot*dot<.20f*FlatSquare(travel)*FlatSquare(toward))) continue;
                }
                float score = distance - (held ? DragSwitchBias : 0f);
                if (score >= bestScore) continue;
                bestScore = score;
                best = candidate;
            }
            return best;
        }

        static float DragDistance(Vector3 feet, Ray ray, float depth, bool floor)
        {
            const float bottom=.22f, top=1.55f;
            // Closest approach between the hand-directed ray and a vertical segment on the miniature.
            var origin=ray.origin;
            var dir=ray.direction;
            float horizontal=FlatSquare(dir);
            float along=horizontal>.00001f
                ? ((feet.x-origin.x)*dir.x+(feet.z-origin.z)*dir.z)/horizontal
                : Vector3.Dot(feet+Vector3.up*((bottom+top)*.5f)-origin,dir);
            float height=Mathf.Clamp(origin.y+dir.y*along-feet.y,bottom,top);
            var axisPoint=feet+Vector3.up*height;
            along=Vector3.Dot(axisPoint-origin,dir);
            if (along<0f || (!floor && along>depth+.38f)) return float.PositiveInfinity;
            var closest=ray.GetPoint(Mathf.Min(along,depth));
            axisPoint.y=feet.y+Mathf.Clamp(closest.y-feet.y,bottom,top);
            return Vector3.Distance(closest,axisPoint);
        }

        bool KnightApproach(SkeletonTarget enemy, out Vector3 end)
        {
            var from = Position;
            if(enemy.Flying){end=from;return false;}
            var to = LocalPosition(enemy.transform);
            var side = Vector3.ProjectOnPlane(from-to,Vector3.up).normalized;
            if (side.sqrMagnitude < .01f) side = Vector3.back;
            for (int i=0; i<12; i++)
            {
                float angle=((i+1)/2)*30f*(i%2==0 ? -1f : 1f);
                var goal=to+Quaternion.Euler(0f,angle,0f)*side*StandDistance(knight.transform,enemy.transform,StandOff);
                if (TryPath(from,goal,out end) && SlotFree(knight.transform,end) && CanStrike(end,enemy)) return true;
            }
            end=from;
            return false;
        }

        internal float StandDistance(Transform a,Transform b,float usual) =>
            Mathf.Max(usual,radii[a]+radii[b]+.04f);

        bool SlotFree(Transform actor, Vector3 goal,bool planning=true)
        {
            foreach (var other in crowd)
            {
                if (!other || !other.isActiveAndEnabled || !other.Alive || other.transform == actor) continue;
                float gap = radii[actor]+radii[other.transform];
                var delta=LocalPosition(other.transform)-goal;
                if (Mathf.Abs(delta.y)<.8f && FlatSquare(delta)<gap*gap*.94f) return false;
                var foe = other.GetComponent<SkeletonTarget>();
                if (planning && foe && foe.Reserves(goal,gap*.94f)) return false;
            }
            return true;
        }

        void SpaceUnits(float dt)
        {
            present.Clear();
            foreach (var unit in crowd)
                if (unit && unit.isActiveAndEnabled && unit.Alive) present.Add(unit);
            for (int i=0;i<present.Count;i++)
                for (int j=i+1;j<present.Count;j++)
                {
                    var a=present[i].transform;
                    var b=present[j].transform;
                    var from=LocalPosition(a);
                    var to=LocalPosition(b);
                    if (Mathf.Abs(from.y-to.y)>.80f) continue;
                    var delta=Vector3.ProjectOnPlane(to-from,Vector3.up);
                    float gap=radii[a]+radii[b];
                    float distance=delta.magnitude;
                    if (distance>=gap-.01f) continue;
                    var direction=distance>.001f ? delta/distance : Quaternion.Euler(0f,(i*79+j*43)%360,0f)*Vector3.right;
                    var shift=direction*Mathf.Min((gap-distance)*.5f,2.2f*dt);
                    Separate(a,from,-shift);
                    Separate(b,to,shift);
                }
        }

        void Separate(Transform unit, Vector3 from, Vector3 step)
        {
            if (unit.TryGetComponent<SkeletonTarget>(out var enemy) && enemy.MovementLocked) return;
            if (!NavMesh.SamplePosition(NavOrigin+from,out var start,.5f,WalkMask)) return;
            var goal=from+step;
            if (NavMesh.Raycast(start.position,NavOrigin+goal,out _,WalkMask) || !Surface(goal,out var floor)) return;
            if (!Surface(from,out var originalFloor)) return;
            goal.y=floor.y+(from.y-originalFloor.y);
            goal.y=Mathf.Clamp(goal.y,from.y-.035f,from.y+.035f);
            unit.position=board.TransformPoint(goal);
        }

        internal bool Turn(Transform unit, Vector3 worldDirection, float dt, float tolerance=9f)
        {
            var direction=Vector3.ProjectOnPlane(worldDirection,board.up);
            if (direction.sqrMagnitude<1e-10f) return true;
            var goal=Quaternion.LookRotation(direction,board.up);
            float angle=Quaternion.Angle(unit.rotation,goal);
            float step=Mathf.Min(420f*dt,angle*(1f-Mathf.Exp(-12f*dt)));
            unit.rotation=Quaternion.RotateTowards(unit.rotation,goal,step);
            return angle-step<=tolerance;
        }
    }
}
