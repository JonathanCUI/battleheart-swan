#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using Battleheart;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

// Drives the shipped pointer with synthetic eye rays and a tracked hand in a tabletop-sized scene.
public static class SwanSceneCheck
{
    const string Key = "BattleheartSwan.SceneCheck";
    static KnightOrders orders;
    static KnightPointer pointer;
    static Camera eye;
    static UnitHealth knight;
    static SupportHero archer, healer;
    static PlazaHealthDisplay display;
    static Transform knightPanel;
    static Transform healProjectile;
    static Animator healAnimator;
    static bool relaxedInFlight;
    static bool sawStaffRelease;
    static bool checkedPause, sparksMoved;
    static PointerFrame held;
    static Transform[] ribbon, sparks;
    static Vector3[] pathAtPinch, partyAtPinch, sparkScales;
    static Vector3 shotAtPinch;
    static double frozenClock, pauseStarted;
    static float frozenPose;
    static Transform arrow;
    static Vector3 enemyAtPinch;
    static bool checkedArrow;
    static int phase, received, healthBefore;
    static Vector3 initial;
    static Transform lastActor;
    static UnitHealth lastAlly;
    static SkeletonTarget lastEnemy;
    static double deadline,capturedAt;
    static Vector3 leftEdge,rightEdge;
    static SkeletonTarget rangeEnemy;
    static SkeletonTarget nearEnemy;
    static int nearHp;
    static float waitUntil;
    static Vector3 moveGoal;
    static UnitHealth rangeRecipient;
    static int enemyHp;

    public static void Run()
    {
        EditorSceneManager.OpenScene("Assets/DryStonePlaza/DryStonePlaza.unity");
        CheckStaffSwing();
        SessionState.SetBool(Key,true);
        EditorApplication.EnterPlaymode();
    }

    static void CheckStaffSwing()
    {
        var mage=Object.FindObjectsByType<SupportHero>(FindObjectsInactive.Include,FindObjectsSortMode.None).Single(s=>s.Healer);
        var data=new SerializedObject(mage);
        var clip=(AnimationClip)data.FindProperty("action").objectReferenceValue;
        var muzzle=(Transform)data.FindProperty("muzzle").objectReferenceValue;
        var model=Object.Instantiate(PrefabUtility.GetCorrespondingObjectFromSource(mage.gameObject));
        try
        {
            var tip=model.transform.Find(AnimationUtility.CalculateTransformPath(muzzle,mage.transform));
            float maxReach=float.NegativeInfinity;
            int peak=0, frames=Mathf.RoundToInt(clip.frameRate*clip.length);
            for(int frame=0;frame<=frames;frame++)
            {
                clip.SampleAnimation(model,frame/clip.frameRate);
                float reach=model.transform.InverseTransformPoint(tip.position).z;
                if(reach>maxReach) {maxReach=reach;peak=frame;}
            }
            Debug.Log($"BATTLEHEART_STAFF_PEAK {tip.name} frame={peak}/{frames} rate={clip.frameRate} forward={maxReach:F3}");
            Expect(Mathf.Abs(data.FindProperty("releasePhase").floatValue*frames-peak)<.5f,
                "The heal release marker must match the furthest forward staff-tip pose");
        }
        finally {Object.DestroyImmediate(model);}
    }

    [InitializeOnLoadMethod]
    static void Hook()
    {
        if (!SessionState.GetBool(Key,false)) return;
        deadline = EditorApplication.timeSinceStartup+150;
        EditorApplication.update += Poll;
    }

    static void Expect(bool result,string message)
    {
        if (!result) throw new InvalidOperationException(message);
    }
    static void Poll()
    {
        try
        {
            Expect(EditorApplication.timeSinceStartup<deadline,"Timed out in check phase "+phase);
            if (!EditorApplication.isPlaying || Time.frameCount<2) return;
            if (!orders)
            {
                orders = Object.FindFirstObjectByType<KnightOrders>();
                pointer = orders.GetComponent<KnightPointer>();
                pointer.enabled=false; // Supply every input frame explicitly, including multi-frame holds.
                eye = Camera.main;
                eye.orthographic=false;
                eye.transform.SetPositionAndRotation(new Vector3(0,.48f,-.80f),Quaternion.Euler(31,0,0));
                eye.nearClipPlane=.025f;
                orders.Board.localScale=Vector3.one*KnightPointer.TableScale;
                orders.OrderIssued += (actor,enemy,ally) => { received++; lastActor=actor; lastEnemy=enemy; lastAlly=ally; };
                Physics.SyncTransforms();
            }
            if (orders.EntryLocked) return;
            if (phase==0)
            {
                Expect(orders.Party.Length==3,"Partner party should contain three heroes");
                knight=orders.KnightHealth;
                var supports=orders.Party.Select(h=>h.GetComponent<SupportHero>()).Where(s=>s).ToArray();
                archer=supports.Single(s=>!s.Healer);
                arrow=(Transform)new SerializedObject(archer).FindProperty("projectile").objectReferenceValue;
                healer=supports.Single(s=>s.Healer);
                healAnimator=healer.GetComponent<Animator>();
                healProjectile=(Transform)new SerializedObject(healer).FindProperty("projectile").objectReferenceValue;
                var staffTip=(Transform)new SerializedObject(healer).FindProperty("muzzle").objectReferenceValue;
                var marker=new SerializedObject(healer).FindProperty("releasePhase").floatValue;
                healProjectile.gameObject.AddComponent<SwanShotProbe>().launched=()=>
                {
                    var pose=healAnimator.GetCurrentAnimatorStateInfo(0);
                    sawStaffRelease=pose.IsName("Base Layer.Action") && pose.normalizedTime>=marker &&
                        pose.normalizedTime<marker+.06f && Vector3.Distance(staffTip.position,healProjectile.position)<.0001f;
                    Debug.Log($"BATTLEHEART_STAFF_RELEASE pose={pose.normalizedTime:F3} muzzleError={Vector3.Distance(staffTip.position,healProjectile.position):F6}");
                };
                display=orders.Board.GetComponentInChildren<PlazaHealthDisplay>();
                knightPanel=Panel(knight);
                CheckHandle();
                CheckBars();
                initial=knight.transform.position;
                var from=orders.Board.InverseTransformPoint(initial);
                var point=Vector3.zero;
                bool found=false;
                foreach (var offset in new[]{ Vector3.left,Vector3.back,Vector3.forward,Vector3.right })
                {
                    if (!orders.TryPath(from,from+offset*1.75f,out var end)) continue;
                    point=orders.Board.TransformPoint(end);
                    if (Physics.Raycast(Sight(point),out var hit) && orders.IsFloor(hit.collider)) { found=true;break; }
                }
                Expect(found,"Reachable ground in scene");
                Drag(knight.transform,point,true);
                Expect(received==0 && orders.Planning,"Tracking loss must cancel the gesture and keep planning");
                Drag(knight.transform,point,startOn:knightPanel);
                Expect(received==1 && !orders.Planning && lastActor==knight.transform && !lastEnemy && !lastAlly,"Ground order resumes play");
                phase=1;
            }
            else if (phase==1 && Vector3.Distance(initial,knight.transform.position)>.012f)
            {
                knight.TakeOneHit();
                healthBefore=knight.Current;
                CheckDragRadii(healer.transform,knight.transform,new[]{archer.transform});
                CheckDragRadii(healer.transform,archer.transform,new[]{knight.transform});
                int before=received;
                Drag(healer.transform,knightPanel.position);
                Expect(received==before+1 && lastActor==healer.transform && lastAlly==knight,"Directed heal");
                phase=2;
            }
            else if (phase==2)
            {
                if (healProjectile.gameObject.activeSelf)
                {
                    relaxedInFlight |= healAnimator.GetCurrentAnimatorStateInfo(0).IsName("Base Layer.Idle") ||
                        healAnimator.GetNextAnimatorStateInfo(0).IsName("Base Layer.Idle");
                    if (!checkedPause && BeginFlightCheck()) { phase=5; return; }
                }
                if (knight.Current<=healthBefore) return;
                Expect(sawStaffRelease,"Heal should leave the visible staff tip on its peak pose");
                Expect(checkedPause,"Exercise planning during an actual shot");
                Expect(relaxedInFlight,"Healer should return to idle while the healing projectile travels");
                var enemy=Object.FindObjectsByType<SkeletonTarget>(FindObjectsSortMode.None).FirstOrDefault(e=>e.Alive);
                if (!enemy) return;
                var others=Object.FindObjectsByType<SkeletonTarget>(FindObjectsSortMode.None)
                    .Where(e=>e!=enemy && e.Alive).Select(e=>e.transform).ToArray();
                CheckDragRadii(archer.transform,enemy.transform,others);
                int before=received;
                Drag(archer.transform,Body(enemy.transform));
                Expect(received==before+1 && lastActor==archer.transform && lastEnemy==enemy,"Directed attack");
                healthBefore=enemy.GetComponent<UnitHealth>().Current;
                phase=3;
            }
            else if (phase==5 || phase==6) PollFlightCheck();
            else if (phase==3 && !checkedArrow && arrow.gameObject.activeSelf && lastEnemy && lastEnemy.Alive)
            {
                var start=Body(archer.transform);
                held=new PointerFrame { valid=true,down=true,owner=0,ray=Sight(start) };
                pointer.Step(held);
                held.hand=(Body(lastEnemy.transform)-start)/2.25f;
                pointer.Step(held);
                Expect(orders.Planning && orders.ShowHealthOf(lastEnemy.transform),"Aim at an enemy while paused");
                CheckFacing(new[]{lastEnemy.GetComponent<UnitHealth>()});
                shotAtPinch=arrow.position;
                enemyAtPinch=lastEnemy.transform.position;
                pauseStarted=Time.timeAsDouble;
                phase=7;
            }
            else if (phase==7)
            {
                Expect(orders.Planning && arrow.gameObject.activeSelf && arrow.position==shotAtPinch &&
                    lastEnemy.transform.position==enemyAtPinch && lastEnemy.GetComponent<UnitHealth>().Current==healthBefore,
                    "Enemy and arrow stay still until the attack is committed");
                if (Time.timeAsDouble-pauseStarted<.35) return;
                held.down=false;
                int before=received;
                pointer.Step(held);
                Expect(!orders.Planning && received==before+1 && lastActor==archer.transform && lastEnemy,
                    "Releasing the attack preview should resume the arrow");
                checkedArrow=true;
                phase=3;
                Debug.Log("BATTLEHEART_ARROW_PAUSE_OK stopped enemy and arrow, upright enemy bar, live attack preview");
            }
            else if (phase==3 && (!lastEnemy || lastEnemy.GetComponent<UnitHealth>().Current<healthBefore))
            {
                Expect(checkedArrow,"Exercise planning during an actual arrow");
                phase=4;
                capturedAt=EditorApplication.timeSinceStartup;
            }
            else if (phase==4 && EditorApplication.timeSinceStartup>capturedAt+.55)
            {
                Look(knightPanel.position);
                SaveFrame();
                Debug.Log("BATTLEHEART_SCENE_OK three heroes, move, attack, healing, tracking loss, drag radii, idle after heal release");
                phase=8;
                EditorSceneManager.LoadSceneInPlayMode(orders.gameObject.scene.path,
                    new UnityEngine.SceneManagement.LoadSceneParameters(UnityEngine.SceneManagement.LoadSceneMode.Single));
            }
            else if (phase>=8) CheckCombatRanges();
        }
        catch(Exception ex) { Debug.LogException(ex); Finish(1); }
    }

    static Ray Sight(Vector3 target) => new Ray(eye.transform.position,target-eye.transform.position);
    static void CheckHandle()
    {
        var board=orders.Board;
        var handle=board.GetComponentInChildren<BattlefieldHandle>();
        var start=board.position;
        var scale=board.localScale;
        var ray=Sight(handle.transform.position);
        Expect(handle.GetComponent<Collider>().Raycast(ray,out var hit,2f),"Visible front grip");
        var anchor=board.InverseTransformPoint(hit.point);
        var localHero=board.InverseTransformPoint(knight.transform.position);
        var frame=new PointerFrame {ray=ray,valid=true,down=true,owner=0,pinches=1,pinchEdges=1,
            leftHand=new Vector3(-.08f,.1f,.35f),rightHand=new Vector3(.12f,.1f,.35f)};
        pointer.Step(frame);
        var delta=new Vector3(.045f,.02f,-.016f);
        frame.ray=Sight(eye.transform.position+Vector3.up);
        frame.pinchEdges=0; frame.leftHand+=delta;
        pointer.Step(frame);
        Expect(Vector3.Distance(board.position,start+delta)<.0001f && board.localScale==scale,"Single-hand translation after gaze leaves");
        frame.rightHand=frame.leftHand+Vector3.right*.20f;
        frame.pinches=3;frame.pinchEdges=2;
        pointer.Step(frame);
        var pivot=board.TransformPoint(anchor);
        frame.pinchEdges=0;frame.rightHand+=Vector3.right*.1f;
        pointer.Step(frame);
        Expect(Mathf.Abs(board.localScale.x-scale.x*1.5f)<.0001f &&
            Vector3.Distance(board.TransformPoint(anchor),pivot)<.0001f,"Two-hand scale around grip");
        frame.rightHand+=Vector3.right;
        pointer.Step(frame);
        Expect(Mathf.Abs(board.localScale.x-scale.x*2f)<.0001f,"Bounded scale");
        var after=board.position;
        frame.pinches=2;frame.down=false;
        pointer.Step(frame);
        Expect(board.position==after,"No jump when one hand releases");
        frame.rightHand+=delta;
        pointer.Step(frame);
        Expect(Vector3.Distance(board.position,after+delta)<.0001f,"Remaining hand translates");
        after=board.position;
        frame.pinches=0;frame.valid=false;
        pointer.Step(frame);
        frame.rightHand+=delta;
        pointer.Step(frame);
        Expect(board.position==after && !orders.Planning && received==0,"Tracking loss releases grip without issuing orders");
        Expect(Vector3.Distance(board.InverseTransformPoint(knight.transform.position),localHero)<.0001f,"Board motion preserves game coordinates");
        Expect(orders.Surface(localHero,out _) && orders.TryPath(localHero,localHero,out _),"Ground and navigation follow the transformed board");
        board.position=start;board.localScale=scale;
        Physics.SyncTransforms();
        display.Refresh(0);
        Debug.Log("BATTLEHEART_HANDLE_OK gaze grab, translation, anchored scaling, handoff, tracking loss");
    }
    static void FindFiringLane()
    {
        var nav=UnityEngine.AI.NavMesh.CalculateTriangulation().vertices;
        float xMin=nav.Min(p=>p.x),xMax=nav.Max(p=>p.x),width=xMax-xMin;
        var farSide=nav.Where(p=>p.x>xMax-width*.07f).OrderByDescending(p=>p.x).ToArray();
        foreach (var a in nav.Where(p=>p.x<xMin+width*.07f).OrderBy(p=>p.x))
        {
            if (!orders.Surface(a,out var left)) continue;
            foreach (var b in farSide)
            {
                if (!orders.Surface(b,out var right)) continue;
                var from=orders.Board.TransformPoint(left);
                var to=orders.Board.TransformPoint(right);
                var up=orders.Board.TransformVector(Vector3.up);
                if (!orders.SegmentClear(from+up*.85f,to+up,healer.transform,knight.transform) ||
                    !orders.SegmentClear(from+up*1.6f,to+up,healer.transform,knight.transform)) continue;
                leftEdge=from;rightEdge=to;
                Debug.Log($"BATTLEHEART_RANGE_LANE navWidth={width:F2} laneWidth={right.x-left.x:F2} distance={Vector3.Distance(left,right):F2}");
                return;
            }
        }
        throw new InvalidOperationException("No clear firing lane between the two edges");
    }
    static void CheckCombatRanges()
    {
        if (phase==8)
        {
            orders.GetComponent<PlazaEncounter>().enabled=false;
            knight=orders.KnightHealth;
            var supports=orders.Party.Select(u=>u.GetComponent<SupportHero>()).Where(s=>s);
            archer=supports.Single(s=>!s.Healer);
            healer=supports.Single(s=>s.Healer);
            arrow=(Transform)new SerializedObject(archer).FindProperty("projectile").objectReferenceValue;
            FindFiringLane();
            healer.transform.position=leftEdge;
            rangeRecipient=knight;
            rangeRecipient.transform.position=rightEdge;
            Physics.SyncTransforms();
            Expect(healer.InRange(rangeRecipient.transform),"Heal reach spans the arena");
            rangeRecipient.TakeOneHit();
            phase=9;
        }
        else if (phase==9)
        {
            Expect(Vector3.Distance(healer.transform.position,leftEdge)<.001f,"Healer walked to cast from the other edge");
            if (rangeRecipient.Current!=rangeRecipient.Maximum) return;
            if (rangeRecipient==knight)
            {
                knight.transform.position=archer.transform.position;
                rangeRecipient=archer.GetComponent<UnitHealth>();
                rangeRecipient.transform.position=rightEdge;
                Physics.SyncTransforms();
                rangeRecipient.TakeOneHit();
                return;
            }
            healer.transform.position=knight.transform.position+orders.Board.TransformVector(Vector3.forward*2f);
            rangeEnemy=UnusedEnemy();
            rangeEnemy.transform.position=leftEdge;
            rangeEnemy.gameObject.SetActive(true);
            Physics.SyncTransforms();
            Expect(archer.InRange(rangeEnemy.transform),"Archer reach spans the arena");
            var outside=archer.transform.position+orders.Board.TransformVector(Vector3.right*65f);
            rangeEnemy.transform.position=outside;
            Expect(!archer.InRange(rangeEnemy.transform) && !healer.InRange(rangeEnemy.transform),"Ranged reach must stay finite");
            rangeEnemy.transform.position=leftEdge;
            Physics.SyncTransforms();
            enemyHp=rangeEnemy.GetComponent<UnitHealth>().Current;
            waitUntil=orders.BattleTime+4f;
            phase=10;
        }
        else if (phase==10)
        {
            Expect(Vector3.Distance(archer.transform.position,rightEdge)<.001f,"Archer walked to attack from the other edge");
            Expect(!orders.HasEnemy,"Knight should not engage across the arena");
            Expect(!arrow.gameObject.activeSelf && rangeEnemy.GetComponent<UnitHealth>().Current==enemyHp,"No automatic shot across the map");
            if (orders.BattleTime<waitUntil) return;
            Issue(archer.transform,rangeEnemy.transform.position,rangeEnemy);
            phase=11;
        }
        else if (phase==11 && rangeEnemy.GetComponent<UnitHealth>().Current<enemyHp)
        {
            Expect(Vector3.Distance(archer.transform.position,rightEdge)<.001f,"Manual long shot from original position");
            nearEnemy=UnusedEnemy();
            nearEnemy.transform.position=ReachableOffset(archer.transform,4.5f);
            nearEnemy.gameObject.SetActive(true);
            Physics.SyncTransforms();
            nearHp=nearEnemy.GetComponent<UnitHealth>().Current;
            enemyHp=rangeEnemy.GetComponent<UnitHealth>().Current;
            moveGoal=ReachableOffset(archer.transform,1.6f);
            Issue(archer.transform,moveGoal);
            phase=12;
        }
        else if (phase==12 && rangeEnemy.GetComponent<UnitHealth>().Current<enemyHp)
        {
            Expect(Vector3.Distance(moveGoal,archer.transform.position)<.018f && nearEnemy.GetComponent<UnitHealth>().Current==nearHp,
                "Archer moves and resumes A despite closer B");
            Issue(archer.transform,nearEnemy.transform.position,nearEnemy);
            phase=13;
        }
        else if (phase==13 && nearEnemy.GetComponent<UnitHealth>().Current<nearHp)
        {
            while (nearEnemy.Alive) nearEnemy.Hit(false);
            rangeEnemy.transform.position=ReachableOffset(archer.transform,5f);
            Physics.SyncTransforms();
            enemyHp=rangeEnemy.GetComponent<UnitHealth>().Current;
            phase=14;
        }
        else if (phase==14 && rangeEnemy.GetComponent<UnitHealth>().Current<enemyHp)
        {
            archer.enabled=false;
            rangeEnemy.gameObject.SetActive(false);
            rangeEnemy=UnusedEnemy(rangeEnemy);
            rangeEnemy.transform.position=ReachableOffset(knight.transform,5f);
            rangeEnemy.gameObject.SetActive(true);
            Physics.SyncTransforms();
            enemyHp=rangeEnemy.GetComponent<UnitHealth>().Current;
            phase=15;
        }
        else if (phase==15 && orders.HasEnemy)
        {
            nearEnemy=UnusedEnemy();
            nearEnemy.transform.position=ReachableOffset(knight.transform,2.8f);
            nearEnemy.gameObject.SetActive(true);
            Physics.SyncTransforms();
            nearHp=nearEnemy.GetComponent<UnitHealth>().Current;
            Issue(knight.transform,ReachableOffset(knight.transform,1.6f));
            phase=16;
        }
        else if (phase==16 && rangeEnemy.GetComponent<UnitHealth>().Current<enemyHp)
        {
            Expect(nearEnemy.GetComponent<UnitHealth>().Current==nearHp,"Knight keeps target across a move and ignores closer enemy");
            Issue(knight.transform,nearEnemy.transform.position,nearEnemy);
            phase=17;
        }
        else if (phase==17 && nearEnemy.GetComponent<UnitHealth>().Current<nearHp)
        {
            Debug.Log("BATTLEHEART_RANGE_OK nearby aggro, manual distant shot, target retained across moves, manual switches and reacquisition");
            Finish(0);
        }
    }
    static SkeletonTarget UnusedEnemy(SkeletonTarget exclude=null) => orders.Board.GetComponentsInChildren<SkeletonTarget>(true)
        .Where(e=>!e.gameObject.activeSelf && e!=exclude && e.GetComponent<UnitHealth>().Alive)
        .OrderByDescending(e=>e.GetComponent<UnitHealth>().Current).First();
    static Vector3 ReachableOffset(Transform actor,float distance)
    {
        var origin=orders.Board.InverseTransformPoint(actor.position);
        for(int i=0;i<12;i++)
            if(orders.TryPath(origin,origin+Quaternion.Euler(0,i*30f,0)*Vector3.right*distance,out var end))
                return orders.Board.TransformPoint(end);
        throw new InvalidOperationException("Missing reachable test point near "+actor.name);
    }
    static void Issue(Transform actor,Vector3 point,SkeletonTarget enemy=null)
    {
        const int owner=23;
        int before=received;
        Expect(orders.Begin(owner,actor.gameObject),"Can select "+actor.name);
        orders.AimAt(owner,point,enemy);
        orders.End(owner,false);
        Expect(received==before+1 && lastEnemy==enemy && !orders.Planning,"Order committed for "+actor.name);
    }
    static Transform[] TrailJoints(SerializedObject trail,string name)
    {
        var array=trail.FindProperty(name);
        return Enumerable.Range(0,array.arraySize)
            .Select(i=>(Transform)array.GetArrayElementAtIndex(i).objectReferenceValue).ToArray();
    }
    static bool BeginFlightCheck()
    {
        if (ribbon==null)
        {
            var art=new SerializedObject(healProjectile.GetComponent<ProjectileFlightArt>());
            var trail=new SerializedObject(art.FindProperty("trail").objectReferenceValue);
            ribbon=TrailJoints(trail,"spine");
            sparks=TrailJoints(trail,"sparks");
        }
        if (Vector3.Distance(ribbon[0].localPosition,ribbon[ribbon.Length-1].localPosition)<.06f) return false;
        held=new PointerFrame { valid=true,down=true,owner=0,ray=Sight(knightPanel.position) };
        pointer.Step(held);
        Expect(orders.Planning,"Pinching a hero enters planning before dragging");
        frozenClock=orders.BattleTimeAsDouble;
        pauseStarted=Time.timeAsDouble;
        shotAtPinch=healProjectile.position;
        pathAtPinch=ribbon.Select(t=>t.localPosition).ToArray();
        sparkScales=sparks.Select(t=>t.localScale).ToArray();
        partyAtPinch=orders.Party.Select(u=>u.transform.position).ToArray();
        frozenPose=healAnimator.GetCurrentAnimatorStateInfo(0).normalizedTime;
        return true;
    }
    static void PollFlightCheck()
    {
        Expect(orders.Planning && orders.BattleTimeAsDouble==frozenClock,"Battle clock advanced before a valid order");
        Expect(healProjectile.gameObject.activeSelf && healProjectile.position==shotAtPinch &&
            knight.Current==healthBefore,"In-flight heal advanced while planning");
        Expect(orders.Party.Select((u,i)=>u.transform.position==partyAtPinch[i]).All(x=>x) &&
            Mathf.Abs(healAnimator.GetCurrentAnimatorStateInfo(0).normalizedTime-frozenPose)<.0001f,"Actor moved while planning");
        Expect(ribbon.Select((t,i)=>t.localPosition==pathAtPinch[i]).All(x=>x),"Paused trail changed its path");
        sparksMoved |= sparks.Where((t,i)=>t.localScale!=sparkScales[i]).Any();
        double elapsed=Time.timeAsDouble-pauseStarted;
        if (phase==5 && elapsed>.4)
        {
            held.down=false;
            pointer.Step(held);
            Expect(orders.Planning,"Releasing without a destination must keep planning");
            phase=6;
        }
        else if (phase==6 && elapsed>.85)
        {
            Expect(sparksMoved && sparks.Any(t=>t.localScale.sqrMagnitude>0f),"Trail sparks should keep playing");
            var nextAlly=archer.GetComponent<UnitHealth>();
            Drag(healer.transform,Panel(nextAlly).position);
            Expect(!orders.Planning && lastAlly==nextAlly && healProjectile.gameObject.activeSelf,
                "Changing the healer's assignment must preserve the first shot");
            checkedPause=true;
            phase=2;
            Debug.Log("BATTLEHEART_PLANNING_OK moving shot, stationary path and actors, live sparks, retry and commit");
        }
    }
    static void CheckDragRadii(Transform actor,Transform target,Transform[] competitors)
    {
        var board=orders.Board;
        var center=board.InverseTransformPoint(target.position);
        // Probe the open side of the target so a neighbour cannot claim the outer probe.
        Vector3 side=Enumerable.Range(0,16).Select(i=>Quaternion.Euler(0,i*22.5f,0)*Vector3.right)
            .OrderByDescending(d=>competitors.Select(t=>Vector3.ProjectOnPlane(
                center+d*2.1f-board.InverseTransformPoint(t.position),Vector3.up).sqrMagnitude)
                .DefaultIfEmpty(float.MaxValue).Min()).First();
        const int owner=17;
        Transform Probe(float offset)
        {
            var ray=new Ray(board.TransformPoint(center+side*offset+Vector3.up*8f),-board.up);
            return orders.AimDrag(owner,default,null,ray,eye.farClipPlane,false);
        }
        Expect(orders.Begin(owner,actor.gameObject),"Start radius check");
        Expect(Probe(1.7f)!=target,"Outer band must not acquire "+target.name);
        Expect(Probe(1.32f)==target,"Near miss should acquire "+target.name);
        Expect(Probe(1.78f)==target,"Small drift should retain "+target.name);
        Expect(Probe(2.1f)!=target,"Leaving the release radius must clear "+target.name);
        Expect(Probe(1.32f)==target && Probe(1.78f)==target,"Reacquire for release");
        int before=received;
        orders.End(owner,false);
        Expect(received==before+1 && lastActor==actor &&
            (lastAlly ? lastAlly.transform : lastEnemy ? lastEnemy.transform : null)==target,
            "Release in the outer band must commit "+target.name);
    }
    static Transform Panel(UnitHealth unit)
    {
        var bars=new SerializedObject(display).FindProperty("bars");
        for (int i=0;i<bars.arraySize;i++)
        {
            var bar=bars.GetArrayElementAtIndex(i);
            if (bar.FindPropertyRelative("health").objectReferenceValue==unit)
                return (Transform)bar.FindPropertyRelative("panel").objectReferenceValue;
        }
        throw new InvalidOperationException("Missing health bar for "+unit.name);
    }
    static void Look(Vector3 point) => pointer.Step(new PointerFrame { ray=Sight(point), owner=-1 });
    static bool Glows(UnitHealth unit,Transform panel)
    {
        var block=new MaterialPropertyBlock();
        panel.Find("Bar frame").GetComponent<Renderer>().GetPropertyBlock(block);
        var overlay=(SkinnedMeshRenderer)new SerializedObject(unit).FindProperty("overlay").objectReferenceValue;
        float opacity=overlay.sharedMaterial.GetColor("_BaseColor").a;
        return block.GetColor("_BaseColor")==PlazaHealthDisplay.FocusColor && overlay.gameObject.activeInHierarchy &&
            opacity>.02f && opacity<.10f;
    }
    static void CheckFacing(UnitHealth[] units)
    {
        var cam=eye.transform;
        var originalPosition=cam.position;
        var originalRotation=cam.rotation;
        display.Refresh(0);
        var anchors=units.Select(u=>Panel(u).position).ToArray();
        foreach (var offset in new[]{Vector3.zero,new Vector3(.55f,.2f,.58f),new Vector3(-.4f,.35f,1.2f)})
        {
            cam.SetPositionAndRotation(originalPosition+offset,Quaternion.Euler(72,128,46));
            display.Refresh(0);
            for (int i=0;i<units.Length;i++)
            {
                var panel=Panel(units[i]);
                var toward=Vector3.ProjectOnPlane(cam.position-panel.position,Vector3.up).normalized;
                Expect(panel.gameObject.activeInHierarchy && Vector3.Distance(panel.position,anchors[i])<.0001f,"Fixed visible bar");
                Expect(Vector3.Dot(panel.up,Vector3.up)>.9999f && Vector3.Dot(-panel.forward,toward)>.9999f,"Vertical camera-facing bar");
            }
        }
        cam.SetPositionAndRotation(originalPosition,originalRotation);
        display.Refresh(0);
    }
    static void CheckBars()
    {
        CheckFacing(orders.Party);
        var cam=eye.transform;
        foreach (var unit in orders.Party)
        {
            var panel=Panel(unit);
            Look(Body(unit.transform));
            Expect(Glows(unit,panel),"Body gaze highlights model and bar: "+unit.name);
            Look(panel.position);
            Expect(Glows(unit,panel),"Bar gaze highlights model and bar: "+unit.name);
            Look(cam.position+Vector3.up);
            Expect(!Glows(unit,panel),"Gaze exit clears focus");
        }
        Expect(received==0,"Looking at party issues no order");
        Debug.Log("BATTLEHEART_HERO_FOCUS_OK three heroes: stable anchor, upright yaw, body and bar hover without hands");
    }
    static Vector3 Body(Transform actor)
    {
        foreach (var col in actor.GetComponentsInChildren<Collider>())
        {
            if (!col.enabled || !col.gameObject.activeInHierarchy) continue;
            if (Physics.Raycast(Sight(col.bounds.center),out var hit) && hit.transform.IsChildOf(actor)) return hit.point;
        }
        throw new InvalidOperationException("No visible hit on "+actor.name);
    }
    static void Drag(Transform actor,Vector3 target,bool loseTracking=false,Transform startOn=null)
    {
        Physics.SyncTransforms();
        Vector3 start=startOn ? startOn.position : Body(actor);
        var frame=new PointerFrame { valid=true, down=true, owner=0, ray=Sight(start) };
        pointer.Step(frame);
        frame.hand=(target-start)/2.25f;
        pointer.Step(frame);
        frame.down=false;
        frame.valid=!loseTracking;
        pointer.Step(frame);
    }
    static void SaveFrame()
    {
        var rt=RenderTexture.GetTemporary(960,720,24,RenderTextureFormat.ARGB32,RenderTextureReadWrite.sRGB);
        bool wasAsync=ShaderUtil.allowAsyncCompilation;
        var previous=RenderTexture.active;
        var priorTarget=eye.targetTexture;
        var image=new Texture2D(960,720,TextureFormat.RGB24,false);
        try
        {
            ShaderUtil.allowAsyncCompilation=false;
            eye.allowHDR=false;
            eye.targetTexture=rt;
            eye.Render(); // Initialize URP lighting buffers for the new offscreen target.
            eye.Render();
            RenderTexture.active=rt;
            image.ReadPixels(new Rect(0,0,960,720),0,0);image.Apply();
            Directory.CreateDirectory("Builds");
            File.WriteAllBytes("Builds/StonePlaza.png",image.EncodeToPNG());

        }
        finally
        {
            eye.targetTexture=priorTarget;RenderTexture.active=previous;
            ShaderUtil.allowAsyncCompilation=wasAsync;
            RenderTexture.ReleaseTemporary(rt);Object.Destroy(image);
        }
    }
    static void Finish(int code)
    {
        SessionState.SetBool(Key,false);
        EditorApplication.update-=Poll;
        EditorApplication.Exit(code);
    }
}

// Observe the launch before the projectile takes its first flight step.
sealed class SwanShotProbe : MonoBehaviour
{
    internal Action launched;
    void OnEnable() => launched?.Invoke();
}
#endif

