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
    static bool checkedSlowMotion, sparksMoved;
    static PointerFrame held;
    static Transform[] ribbon, sparks;
    static Vector3[] pathAtPinch, sparkScales;
    static Vector3 shotAtPinch;
    static double clockAtPinch, holdStarted;
    static Vector3 heroAtHold;
    static KnightRouteLine liveRoute;
    static Transform arrow;
    static bool checkedArrow;
    static int phase, received;
    static float healthBefore;
    static Vector3 initial;
    static Transform lastActor;
    static UnitHealth lastAlly;
    static SkeletonTarget lastEnemy;
    static double deadline,capturedAt;
    static Vector3 leftEdge,rightEdge;
    static SkeletonTarget rangeEnemy;
    static bool sawAimedRelease;
    static SkeletonTarget nearEnemy;
    static float nearHp;
    static float waitUntil;
    static Vector3 moveGoal;
    static UnitHealth rangeRecipient;
    static float enemyHp;

    public static void Run()
    {
        EditorSceneManager.OpenScene("Assets/DryStonePlaza/DryStonePlaza.unity");
        CheckStaffSwing();
        SessionState.SetBool(Key,true);
        EditorApplication.EnterPlaymode();
    }

    public static void RunGroupTaunt()
    {
        EditorSceneManager.OpenScene("Assets/BattlefieldStudies/FlatJungle/FlatJungle.unity");
        SessionState.SetBool(Key + ".Taunt", true);
        SessionState.SetBool(Key, true);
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
            if (SessionState.GetBool(Key + ".Taunt", false)) { CheckJungleTaunt(); return; }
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
                CheckSeatedPlacement();
                CheckFlatBoard();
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
                var source=orders.Board.InverseTransformPoint(knight.transform.position);
                var side=Vector3.Cross(Vector3.up,source-orders.Board.InverseTransformPoint(initial)).normalized;
                Vector3 destination=default;
                Expect(new[]{side,-side,Vector3.forward,Vector3.back}.Any(v=>orders.TryPath(source,source+v*2.25f,out destination)),
                    "Find a second destination while the knight is walking");
                heroAtHold=knight.transform.position;
                Expect(orders.Begin(51,knight.gameObject),"Re-grab the moving knight");
                orders.Aim(51,orders.Board.TransformPoint(destination));
                liveRoute=orders.Board.GetComponentInChildren<KnightRouteLine>(true);
                holdStarted=Time.unscaledTimeAsDouble;
                phase=20;
            }
            else if (phase==20)
            {
                if(Time.unscaledTimeAsDouble-holdStarted<.80) return;
                Expect(Marker("destinationRing").gameObject.activeInHierarchy && !Marker("selectedRing").gameObject.activeSelf,
                    "Held ground preview stays visible beyond the tap flash duration");
                Expect(Vector3.Distance(heroAtHold,knight.transform.position)>.001f,"The selected knight keeps walking");
                var board=orders.Board;
                var foot=board.InverseTransformPoint(knight.transform.position);
                var start=board.InverseTransformPoint(orders.DragAnchor);
                Expect(Vector2.Distance(new Vector2(start.x,start.z),new Vector2(foot.x,foot.z))<.002f,"Drag dot follows the knight");
                var stroke=liveRoute.LiveRenderer;
                var vertices=stroke.GetComponent<MeshFilter>().sharedMesh.vertices;
                var lineStart=(vertices[0]+vertices[1])*.5f;
                Expect(stroke.enabled && Vector3.ProjectOnPlane(lineStart-foot,Vector3.up).magnitude<.025f,
                    "The held path starts at the moving knight's foot dot with a stationary pointer");
                var moveStyle=GuideStyle(stroke);
                Expect(moveStyle.x>.3f && moveStyle.x<.55f && moveStyle.y>.85f && moveStyle.z==0f,
                    "Ground drag has a translucent continuous line and solid green caps");
                orders.End(51,true);
                Expect(!Marker("destinationRing").gameObject.activeSelf,"Cancelling removes the ground preview");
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
                    if (!checkedSlowMotion && BeginFlightCheck()) { phase=5; return; }
                }
                if (knight.Current<=healthBefore) return;
                Expect(sawStaffRelease,"Heal should leave the visible staff tip on its peak pose");
                Expect(checkedSlowMotion,"Exercise planning during an actual shot");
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
                pointer.Step(held);
                Expect(orders.Planning && orders.ShowHealthOf(lastEnemy.transform),"Aim at an enemy in slow motion");
                CheckFacing(new[]{lastEnemy.GetComponent<UnitHealth>()});
                shotAtPinch=arrow.position;
                holdStarted=Time.unscaledTimeAsDouble;
                phase=7;
            }
            else if (phase==7)
            {
                if(Time.unscaledTimeAsDouble-holdStarted<.12) return;
                Expect(orders.Planning && Mathf.Approximately(Time.timeScale,.2f) &&
                    (!arrow.gameObject.activeSelf || Vector3.Distance(arrow.position,shotAtPinch)>.0001f),
                    "The arrow advances during the held attack");
                SaveFrame("Swan-Attack-Preview");
                held.down=false;
                int before=received;
                pointer.Step(held);
                Expect(!orders.Planning && received==before+1 && lastActor==archer.transform && lastEnemy,
                    "Releasing the attack preview should resume the arrow");
                checkedArrow=true;
                phase=3;
                Debug.Log("BATTLEHEART_ARROW_SLOW_OK live arrow, upright enemy bar, live attack preview");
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
            else if (phase>=30) CheckSkills();
            else if (phase>=8) CheckCombatRanges();
        }
        catch(Exception ex) { Debug.LogException(ex); Finish(1); }
    }

    static Ray Sight(Vector3 target) => new Ray(eye.transform.position,target-eye.transform.position);
    static void CheckSeatedPlacement()
    {
        var board=orders.Board;
        var grip=board.GetComponentInChildren<BattlefieldHandle>().transform;
        var savedBoard=new Pose(board.position,board.rotation);
        var savedEye=new Pose(eye.transform.position,eye.transform.rotation);
        var scale=board.localScale;
        var localKnight=board.InverseTransformPoint(knight.transform.position);
        void CheckHome(Vector3 heading)
        {
            var expected=eye.transform.position+heading*.32f-Vector3.up*.29f;
            Expect(Vector3.Distance(grip.position,expected)<.0001f && Vector3.Angle(board.up,Vector3.up)<.05f &&
                Vector3.Angle(board.forward,heading)<.05f,"Level board and reachable grip at the current seated eye pose");
            Expect(Vector3.Distance(board.InverseTransformPoint(knight.transform.position),localKnight)<.0001f && received==0,
                "Placement preserves the encounter coordinates and issues no orders");
        }
        try
        {
            eye.transform.SetPositionAndRotation(new Vector3(1.7f,1.13f,-2.6f),Quaternion.Euler(35f,65f,9f));
            pointer.UpdateTablePlacement(false,0);
            pointer.UpdateTablePlacement(true,1);
            Expect(board.position==savedBoard.position,"No placement at startup before valid tracking settles");
            pointer.UpdateTablePlacement(true,1.3);
            CheckHome(Quaternion.Euler(0,65f,0)*Vector3.forward);
            board.position+=new Vector3(.8f,-.57f,.15f);
            board.localScale=scale*1.4f;
            var manual=board.position;
            eye.transform.SetPositionAndRotation(new Vector3(-1.2f,.98f,1.7f),Quaternion.Euler(90f,-75f,0));
            Expect(!pointer.UpdateTablePlacement(true,2) && board.position==manual,"Turning the head leaves the manually placed board fixed");

            ByteDance.PICO.XR.PXR_Plugin.System.RecenterSuccess.Invoke();
            pointer.UpdateTablePlacement(false,3);
            pointer.UpdateTablePlacement(true,3.3);
            eye.transform.position+=new Vector3(.62f,.4f,-.3f); // Runtime switches reference spaces after the key callback.
            pointer.UpdateTablePlacement(true,3.4);
            Expect(board.position==manual,"Ignore the old pose when the tracking origin changes");
            pointer.UpdateTablePlacement(true,3.7);
            CheckHome(Quaternion.Euler(0,-75f,0)*Vector3.forward);
            Expect(board.localScale==scale*1.4f,"System recenter preserves manual zoom");

            eye.transform.SetPositionAndRotation(Vector3.zero,Quaternion.identity);
            ByteDance.PICO.XR.PXR_Plugin.System.RecenterSuccess.Invoke();
            pointer.UpdateTablePlacement(true,5);
            pointer.UpdateTablePlacement(true,5.3);
            CheckHome(Vector3.forward); // A device-relative origin can legitimately be at zero.
            Debug.Log("BATTLEHEART_SEATED_HOME_OK tracked startup, two system notifications, live eye height, level yaw, retained zoom");
        }
        finally
        {
            board.SetPositionAndRotation(savedBoard.position,savedBoard.rotation);
            board.localScale=scale;
            eye.transform.SetPositionAndRotation(savedEye.position,savedEye.rotation);
            Physics.SyncTransforms();
        }
    }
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
    static void CheckFlatBoard()
    {
        var board=orders.Board;
        var mesh=board.Find("Command surface").GetComponent<MeshCollider>().sharedMesh;
        var vertices=mesh.vertices;
        var indices=mesh.triangles;
        for(int i=0;i<indices.Length;i+=3)
        {
            var a=vertices[indices[i]];
            var b=vertices[indices[i+1]];
            var c=vertices[indices[i+2]];
            if(Vector3.Cross(b-a,c-a).sqrMagnitude<.001f) continue;
            Expect(orders.Surface((a+b+c)/3f,out var floor) && Mathf.Abs(floor.y)<.001f,"A single tabletop interaction height");
        }
        var outside=mesh.bounds.min+new Vector3(.1f,0,.1f);
        Expect(!orders.Surface(outside,out _) && !orders.TryPath(Vector3.zero,outside,out _),"Empty space outside the paving rejects orders");
        var art=board.Find("Floor artwork");
        var steps=art.GetComponentsInChildren<Renderer>().Where(r=>r.name.Contains("Stairs")).ToArray();
        Expect(steps.Length>0 && steps.All(r=>r.bounds.size.y/board.lossyScale.y<.025f),"Stair artwork is flat");
        foreach(var r in steps)
        {
            var p=board.InverseTransformPoint(r.bounds.center);
            Expect(orders.Surface(p,out var floor) && Mathf.Abs(floor.y)<.001f,"Former steps share the command plane");
        }
        var showcases=board.Cast<Transform>().Where(t=>t.name.Contains("KayKit") || t.name.Contains("Werewolf")).ToArray();
        Expect(showcases.Length==2 && showcases.All(t=>!t.gameObject.activeSelf),"Both character showcases are hidden");
        Debug.Log("BATTLEHEART_FLAT_OK level floor and steps, hidden showcases");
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
            phase=30;
            EditorSceneManager.LoadSceneInPlayMode(orders.gameObject.scene.path,
                new UnityEngine.SceneManagement.LoadSceneParameters(UnityEngine.SceneManagement.LoadSceneMode.Single));
        }
    }

    static HeroSkillIcon Tap(UnitHealth unit,bool onBody=false)
    {
        int before=received;
        var panel=Panel(unit);
        var frame=new PointerFrame{valid=true,down=true,owner=0,handSource=DragHandSource.Palm,
            ray=Sight(onBody ? Body(unit.transform) : panel.position)};
        pointer.Step(frame);
        // This would have crossed the old 8 mm threshold while still pinched.
        frame.hand=Vector3.right*.014f;
        pointer.Step(frame);
        pointer.Step(frame);
        frame.hand=Vector3.right*.032f;
        pointer.Step(frame); // one outlier is not a drag
        frame.hand=Vector3.right*.012f;
        pointer.Step(frame);
        frame.valid=false;
        frame.awaitingHand=true;
        pointer.Step(frame);
        frame.valid=true;
        frame.awaitingHand=false;
        frame.handSource=DragHandSource.AimPose;
        frame.hand=Vector3.forward*.12f;
        pointer.Step(frame);
        pointer.Step(frame);
        frame.down=false;
        frame.hand+=Vector3.right*.06f;
        pointer.Step(frame);
        display.Refresh(0f);
        var icon=panel.GetComponentInChildren<HeroSkillIcon>();
        var ring=(Transform)new SerializedObject(orders).FindProperty("selectedRing").objectReferenceValue;
        Expect(received==before && !orders.Planning && orders.TapFeedbackHero==unit && ring.gameObject.activeSelf,
            "A tap survives held jitter, one bad sample, a brief gap, pose-source switch and opening fingers");
        Expect(icon && Vector3.Dot(icon.transform.up,Vector3.up)>.999f && icon.transform.position.y>panel.position.y,
            "Selected skill sits upright above its own bar");
        Look(icon.transform.position);
        Expect(icon.transform.Find("Gaze description").GetComponent<UnityEngine.UI.Image>().enabled,
            "Gazing at the selected icon shows the skill description after a noisy pinch");
        return icon;
    }
    static void PinchIcon(HeroSkillIcon icon)
    {
        var frame=new PointerFrame{valid=true,down=true,owner=0,ray=Sight(icon.transform.position)};
        pointer.Step(frame);
        frame.down=false;
        pointer.Step(frame);
    }
    static HeroSkillIcon wall,healIcon,shotIcon;
    static double wallAt;
    static SkeletonTarget tauntNear, tauntEdge, tauntOutside;

    static SkeletonTarget PlaceTauntEnemy(float distance, int preferred)
    {
        var unit = UnusedEnemy();
        var board = orders.Board;
        var center = board.InverseTransformPoint(knight.transform.position);
        unit.transform.position = board.TransformPoint(center + Vector3.right * distance);
        unit.gameObject.SetActive(true);
        unit.EnterBattle(preferred);
        unit.Tick(orders, 0f);
        Expect(unit.AttackTarget(orders) == orders.Party[preferred].transform, "Enemy must start on its assigned ally");
        return unit;
    }

    static void CheckJungleTaunt()
    {
        if (phase == 0)
        {
            orders.GetComponent<PlazaEncounter>().enabled = false;
            knight = orders.KnightHealth;
            display = orders.Board.GetComponentInChildren<PlazaHealthDisplay>();
            display.Refresh(0);
            wall = Panel(knight).GetComponentInChildren<HeroSkillIcon>();
            wall.Use();
            Expect(wall.Remaining == 0, "An empty cast preserves the cooldown");
            tauntNear = PlaceTauntEnemy(2f, 1);
            tauntEdge = PlaceTauntEnemy(KnightOrders.TauntRadius - .01f, 2);
            tauntOutside = PlaceTauntEnemy(KnightOrders.TauntRadius + .01f, 1);
            PinchIcon(wall);
            wallAt = Time.timeAsDouble;
            Expect(wall.Remaining == 10 && tauntNear.Taunted && tauntEdge.Taunted, "Pinch taunts all living enemies through the radius");
            Expect(tauntNear.AttackTarget(orders) == knight.transform && tauntEdge.AttackTarget(orders) == knight.transform &&
                !tauntOutside.Taunted && tauntOutside.AttackTarget(orders) == orders.Party[1].transform, "Only eligible targets switch");
            tauntOutside.transform.position = tauntNear.transform.position;
            wall.Use();
            Expect(!tauntOutside.Taunted, "The cast is a snapshot and the cooldown prevents immediate reapplication");
            tauntOutside.gameObject.SetActive(false);
            float hp = knight.Current;
            knight.TakeOneHit();
            Expect(knight.Current == hp - 1f, "Taunt no longer grants shield wall damage reduction");
            var caster = orders.Party.Select(p => p.GetComponent<SupportHero>()).Single(s => s && s.FireMage);
            Expect(Panel(caster.GetComponent<UnitHealth>()).GetComponentInChildren<HeroSkillIcon>() &&
                Resources.Load<Texture2D>("FireburstSkill"), "Jungle mage has his live skill and fireball art");
            // Other heroes' autonomous damage must not kill the witnesses during the timing checks.
            foreach (var member in orders.Party)
                if (member.TryGetComponent<SupportHero>(out var support)) support.enabled = false;
            tauntNear.gameObject.SetActive(false);
            phase = 1;
        }
        else if (phase == 1 && Time.timeAsDouble > wallAt + 1.0)
        {
            var ally = orders.Party[1].GetComponent<SupportHero>();
            tauntEdge.Provoke(ally);
            Expect(tauntEdge.Taunted && tauntEdge.AttackTarget(orders) == knight.transform, "Ally attacks cannot steal a taunted enemy");
            tauntEdge.transform.position = knight.transform.position + orders.Board.TransformVector(new Vector3(65f, 0f, 0f));
            Expect(tauntEdge.Taunted, "Leaving the cast radius does not break the existing taunt");
            phase = 2;
        }
        else if (phase == 2 && Time.timeAsDouble > wallAt + KnightOrders.TauntDuration + .1)
        {
            Expect(!tauntEdge.Taunted && wall.Remaining > 0, "Taunt expires independently of the ten-second cooldown");
            phase = 3;
        }
        else if (phase == 3 && wall.Remaining == 0)
        {
            tauntEdge.transform.position = orders.Party[1].transform.position = ReachableOffset(knight.transform, 4f);
            wall.Use();
            Expect(tauntEdge.Taunted, "Taunt can be used again");
            knight.TakeDamage(knight.Maximum);
            tauntEdge.Tick(orders, 0f);
            Expect(!tauntEdge.Taunted && tauntEdge.AttackTarget(orders) == orders.Party[1].transform,
                "When the warrior dies, enemies immediately reacquire a living ally");
            Debug.Log("BATTLEHEART_GROUP_TAUNT_OK FlatJungle: 2m, 11.99m and 12.01m; snapshot, retarget, duration, cooldown, death, mage icon");
            Finish(0);
        }
    }

    static void CheckSkills()
    {
        if (phase==30)
        {
            orders.GetComponent<PlazaEncounter>().enabled=false;
            knight=orders.KnightHealth;
            archer=orders.Party.Select(h=>h.GetComponent<SupportHero>()).Single(s=>s && !s.Healer);
            healer=orders.Party.Select(h=>h.GetComponent<SupportHero>()).Single(s=>s && s.Healer);
            display=orders.Board.GetComponentInChildren<PlazaHealthDisplay>();
            display.Refresh(0);
            wall=Panel(knight).GetComponentInChildren<HeroSkillIcon>();
            healIcon=Panel(healer.GetComponent<UnitHealth>()).GetComponentInChildren<HeroSkillIcon>();
            shotIcon=Panel(archer.GetComponent<UnitHealth>()).GetComponentInChildren<HeroSkillIcon>();
            Expect(!orders.TapFeedbackHero && wall && healIcon && shotIcon,"All three skills visible before the first tap");
            // Put a second icon on the same eye ray and switch which one is in front.
            var original=healIcon.transform.position;
            var ray=Sight(wall.transform.position);
            float depth=Vector3.Distance(ray.origin,wall.transform.position);
            bool Description(HeroSkillIcon icon) => icon.transform.Find("Gaze description").GetComponent<UnityEngine.UI.Image>().enabled;
            foreach (float offset in new[]{.015f,-.015f})
            {
                healIcon.transform.position=ray.GetPoint(depth+offset);
                Look(wall.transform.position);
                Expect(Description(wall)==(offset>0) && Description(healIcon)==(offset<0) && !Description(shotIcon),
                    "Only the nearer overlapping icon displays a description");
            }
            healIcon.transform.position=original;
            int before=received;
            Look(wall.transform.position);
            var witness = PlaceTauntEnemy(4f, 1);
            Expect(wall.Remaining==0 && !witness.Taunted,"Gaze alone must not activate a skill");
            PinchIcon(wall);
            wallAt=Time.timeAsDouble;
            Expect(!orders.TapFeedbackHero && witness.Taunted && wall.Remaining==10 && received==before,
                "Direct gaze-pinch taunts before selecting any hero");
            witness.gameObject.SetActive(false);
            Tap(knight,true);
            float hp=knight.Current;
            knight.TakeOneHit();
            Expect(knight.Current==hp-1f,"The shout does not reduce incoming damage");
            var ring=(Transform)new SerializedObject(orders).FindProperty("selectedRing").objectReferenceValue;
            var ringRenderer=ring.GetComponent<Renderer>();
            var properties=new MaterialPropertyBlock();
            int baseColor=Shader.PropertyToID("_BaseColor");
            float Alpha()
            {
                ringRenderer.GetPropertyBlock(properties);
                return properties.GetColor(baseColor).a;
            }
            float fullAlpha=Alpha();
            double tapTime=Time.unscaledTimeAsDouble;
            orders.RefreshTapFeedback(tapTime+.50);
            Expect(fullAlpha>.9f && Alpha()==fullAlpha && ring.gameObject.activeSelf,"Tap ring stays fully lit for half a real second");
            orders.RefreshTapFeedback(tapTime+.59);
            Expect(ring.gameObject.activeSelf && Mathf.Abs(Alpha()-fullAlpha*.5f)<.015f,"Tap ring visibly fades after the hold");
            Tap(healer.GetComponent<UnitHealth>());
            Expect(Alpha()==fullAlpha && orders.TapFeedbackHero==healer.GetComponent<UnitHealth>(),"A second tap restarts full brightness on its own hero");
            orders.RefreshTapFeedback(Time.unscaledTimeAsDouble+.69);
            Expect(!orders.TapFeedbackHero && !ring.gameObject.activeSelf && wall.isActiveAndEnabled &&
                healIcon.isActiveAndEnabled && shotIcon.isActiveAndEnabled,"Ring expires independently of the three icons");
            Tap(knight,true);
            Expect(orders.Begin(71,archer.gameObject),"Start dragging a different hero during the tap flash");
            var moveGoal=ReachableOffset(archer.transform,2f);
            orders.Aim(71,moveGoal);
            display.Refresh(0);
            var markers=new SerializedObject(orders);
            var destination=(Transform)markers.FindProperty("destinationRing").objectReferenceValue;
            var enemyMarker=(Transform)markers.FindProperty("enemyRing").objectReferenceValue;
            Expect(!ring.gameObject.activeSelf && destination.gameObject.activeInHierarchy && !enemyMarker.gameObject.activeSelf &&
                Vector3.ProjectOnPlane(destination.position-moveGoal,orders.Board.up).magnitude<.002f &&
                wall.isActiveAndEnabled && healIcon.isActiveAndEnabled && shotIcon.isActiveAndEnabled &&
                orders.Board.Find("Order line start").gameObject.activeSelf,"Ground drag shows a ring at the destination and a dot under the actor");
            orders.End(71,true);
            Expect(!orders.TapFeedbackHero && !ring.gameObject.activeSelf,"Cancelling a drag cannot restore an earlier tap flash");
            foreach (var member in orders.Party) member.TakeDamage(Mathf.Min(3,member.Maximum-1));
            var beforeHeal=orders.Party.Select(u=>u.Current).ToArray();
            var t=healIcon.transform;
            var poke=new PointerFrame{owner=-1,ray=Sight(eye.transform.position+Vector3.up),trackedTips=2,
                rightIndexTip=t.position-t.forward*.025f};
            pointer.Step(poke);
            poke.rightIndexTip=t.position+t.forward*.003f;
            pointer.Step(poke);
            Expect(healIcon.Remaining==10 && !orders.TapFeedbackHero && !ring.gameObject.activeSelf &&
                orders.Party.Select((u,i)=>u.Current==Mathf.Min(u.Maximum,beforeHeal[i]+3)).All(ok=>ok),
                "Direct fingertip poke heals the party without creating a tap flash");
            hp=healer.GetComponent<UnitHealth>().Current;
            healer.GetComponent<UnitHealth>().TakeOneHit();
            pointer.Step(poke);
            PinchIcon(healIcon);
            Expect(healer.GetComponent<UnitHealth>().Current==hp-1 && received==before,"Resting finger and cooldown pinch cannot heal twice");
            Tap(healer.GetComponent<UnitHealth>());
            Expect(wall.isActiveAndEnabled && wall.Remaining>0, "Changing selection preserves the taunt cooldown");
            Debug.Log("BATTLEHEART_SWAN_TAP_OK body and bar, held jitter, release jump, tracking gap, selected ring, icon and gaze description");
            PinchIcon(shotIcon);
            Expect(shotIcon.Remaining==0,"No enemy target spends no aimed-shot cooldown");
            rangeEnemy=UnusedEnemy();
            rangeEnemy.transform.position=ReachableOffset(archer.transform,4.5f);
            rangeEnemy.gameObject.SetActive(true);
            Physics.SyncTransforms();
            Issue(archer.transform,rangeEnemy.transform.position,rangeEnemy);
            display.Refresh(0);
            enemyHp=rangeEnemy.GetComponent<UnitHealth>().Current;
            PinchIcon(shotIcon);
            var arrow=orders.Board.Find("Aimed Shot");
            sawAimedRelease = false;
            Expect(arrow && !arrow.gameObject.activeSelf && shotIcon.Remaining==10 && !orders.TapFeedbackHero &&
                rangeEnemy.GetComponent<UnitHealth>().Current==enemyHp,"Press reserves the aimed shot before the crossbow releases");
            Tap(archer.GetComponent<UnitHealth>());
            phase=31;
        }
        else if (phase==31)
        {
            var arrow=orders.Board.Find("Aimed Shot");
            if (!sawAimedRelease && arrow.gameObject.activeSelf)
            {
                var anim=archer.GetComponent<Animator>();
                var pose=anim.IsInTransition(0) ? anim.GetNextAnimatorStateInfo(0) : anim.GetCurrentAnimatorStateInfo(0);
                var release=new SerializedObject(archer).FindProperty("releasePhase").floatValue;
                Expect(pose.IsName("Base Layer.Action") && pose.normalizedTime>=release,"Skill arrow waits for the release pose");
                sawAimedRelease=true;
            }
            if (rangeEnemy.GetComponent<UnitHealth>().Current==enemyHp) return;
            Expect(sawAimedRelease && orders.Board.Find("Hit_light(Clone)").GetComponent<ParticleSystem>().isPlaying,
                "The aimed shot flashes at impact in the same frame as damage");
            Expect(rangeEnemy.GetComponent<UnitHealth>().Current==Mathf.Max(0,enemyHp-3),"Aimed projectile deals three normal hits in one impact");
            phase=32;
        }
        else if (phase==32 && Time.timeAsDouble>wallAt+5.1)
        {
            Expect(wall.Remaining>0 && wall.Remaining<5, "The taunt cooldown continues after five seconds");
            phase=33;
        }
        else if (phase==33 && wall.Remaining==0 && shotIcon.Remaining==0 && healIcon.Remaining==0)
        {
            Expect(orders.Begin(79,healer.gameObject),"Start a held heal preview");
            orders.AimAt(79,knight.transform.position,null,knight);
            Expect(Marker("enemyRing").gameObject.activeInHierarchy,"Acquired ally gets a target endpoint");
            knight.transform.position=ReachableOffset(knight.transform,1.2f);
            holdStarted=Time.unscaledTimeAsDouble;
            phase=34;
        }
        else if (phase==34 && Time.unscaledTimeAsDouble-holdStarted>.8)
        {
            var targetRing=Marker("enemyRing");
            Expect(targetRing.gameObject.activeInHierarchy &&
                Vector3.ProjectOnPlane(targetRing.position-knight.transform.position,orders.Board.up).magnitude<.002f &&
                !orders.TapFeedbackHero,"Held endpoint stays on the moving ally even with a stationary pointer");
            var guide=orders.Board.GetComponentInChildren<KnightRouteLine>();
            var receipt=guide.LiveRenderer;
            SaveFrame("Swan-Target-Preview");
            orders.End(79,false);
            double released=Time.unscaledTimeAsDouble;
            Expect(!targetRing.gameObject.activeSelf && receipt.enabled && !guide.LiveRenderer &&
                GuideStyle(receipt).x>.95f,"Accepted heal preserves the complete stroke and makes it more opaque");
            var mesh=receipt.GetComponent<MeshFilter>().sharedMesh;
            var geometry=mesh.vertices;
            var radial=new System.Collections.Generic.List<Vector3>();
            mesh.GetUVs(0,radial);
            Expect(radial.Any(v=>v.z==0 && v.sqrMagnitude>.001f) && radial.Any(v=>v.z==3 && v.x>.2f) &&
                radial.Where(v=>v.z==1).Count(v=>v==new Vector3(0,0,1))==4,
                "Width expansion applies to the line and destination disc but never the origin disc");
            guide.RefreshReleases(released+.05);
            Expect(GuideStyle(receipt).z>.24f && GuideStyle(receipt).x>.9f,"Release thickens the line and enlarges the endpoint");
            SaveFrame("Swan-Order-Release");
            Expect(orders.Begin(80,knight.gameObject),"Hold a stationary pinch");
            guide.RefreshReleases(released+.14);
            var fade=GuideStyle(receipt);
            Expect(receipt.enabled && fade.x>.1f && fade.x<.6f && fade.x==fade.y &&
                geometry.SequenceEqual(mesh.vertices),"Complete receipt fades together at its committed pose during a new pinch");
            guide.RefreshReleases(released+.201);
            Expect(!receipt.enabled,"The entire receipt disappears after 200ms");
            holdStarted=Time.unscaledTimeAsDouble;
            phase=35;
        }
        else if (phase==35 && Time.unscaledTimeAsDouble-holdStarted>.6)
        {
            orders.End(80,false,true);
            Expect(!orders.TapFeedbackHero && !Marker("selectedRing").gameObject.activeSelf && !orders.Planning,
                "A long stationary pinch releases without a tap flash or a move");
            var priest=healer.GetComponent<UnitHealth>();
            priest.TakeDamage(priest.Maximum);
            display.Refresh(0);
            Expect(!healIcon.isActiveAndEnabled && wall.isActiveAndEnabled && shotIcon.isActiveAndEnabled,
                "Fallen hero's skill hides while the other two remain visible");
            Expect(!orders.TapFeedbackHero,"The last tap also expires in the live player loop");
            Expect(orders.Begin(81,knight.gameObject),"Preview one final ground move");
            orders.Aim(81,ReachableOffset(knight.transform,4.5f));
            var guide=orders.Board.GetComponentInChildren<KnightRouteLine>();
            var moveStroke=guide.LiveRenderer;
            var moveStyle=GuideStyle(moveStroke);
            Expect(Marker("destinationRing").gameObject.activeSelf && moveStyle.x<.55f && moveStyle.y==1f,
                "Move preview has an opaque start and end disc on the faded line");
            SaveFrame("Swan-Move-Preview");
            orders.End(81,false);
            guide.RefreshReleases(Time.unscaledTimeAsDouble+.04);
            var releaseStyle=GuideStyle(moveStroke);
            Expect(moveStroke.enabled && !guide.LiveRenderer && releaseStyle.x>.98f && releaseStyle.z>.2f,
                "Ground move retains the entire thicker accepted route");
            SaveFrame("Swan-Move-Release");
            CheckGuideCompositing();
            Debug.Log("BATTLEHEART_TAP_FLASH_OK 500ms hold, 180ms fade, retap, drag interruption, independent skill icons");
            Debug.Log("BATTLEHEART_ENDPOINT_OK solid round ground and target caps, tracking, release and cancel, quick tap only");
            Debug.Log("BATTLEHEART_GUIDE_OK muted red attack, bright green heal, pale green on detachment, 200ms receipt");
            Debug.Log("BATTLEHEART_ALWAYS_ON_SKILLS_OK three visible, direct casts, nearest hover, hide on death");
            Debug.Log("BATTLEHEART_SKILLS_OK tap/drag, gaze pinch, fingertip poke, group taunt, triple arrow and party heal, three 10s cooldowns");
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
        clockAtPinch=orders.BattleTimeAsDouble;
        holdStarted=Time.unscaledTimeAsDouble;
        shotAtPinch=healProjectile.position;
        pathAtPinch=ribbon.Select(t=>t.localPosition).ToArray();
        sparkScales=sparks.Select(t=>t.localScale).ToArray();
        return true;
    }
    static void PollFlightCheck()
    {
        if (phase==5) Expect(orders.Planning && Mathf.Approximately(Time.timeScale,.2f),"Planning uses twenty percent game speed");
        double elapsed=Time.unscaledTimeAsDouble-holdStarted;
        sparksMoved |= sparks.Where((t,i)=>t.localScale!=sparkScales[i]).Any();
        if (phase==5 && elapsed>.14)
        {
            double gameElapsed=orders.BattleTimeAsDouble-clockAtPinch;
            Expect(Math.Abs(gameElapsed/elapsed-.2)<.025,"Battle clock advances at one fifth of real time");
            Expect(!healProjectile.gameObject.activeSelf || Vector3.Distance(healProjectile.position,shotAtPinch)>.0001f,
                "Healing shot advances during planning");
            Expect(ribbon.Where((t,i)=>t.localPosition!=pathAtPinch[i]).Any(),"The projectile trail follows the moving shot");
            held.down=false;
            pointer.Step(held);
            Expect(!orders.Planning && orders.TapFeedbackHero==knight,"Releasing a tap flashes the knight's ring and restores game speed");
            phase=6;
        }
        else if (phase==6 && elapsed>.22)
        {
            Expect(sparksMoved,"Trail sparks should keep playing");
            var nextAlly=archer.GetComponent<UnitHealth>();
            Drag(healer.transform,Panel(nextAlly).position);
            Expect(!orders.Planning && lastAlly==nextAlly && Mathf.Approximately(Time.timeScale,1f),
                "Confirming the next order restores normal game speed");
            checkedSlowMotion=true;
            phase=2;
            Debug.Log("BATTLEHEART_PLANNING_OK 20 percent speed, moving hero and route, moving shot and trail, retry and commit");
        }
    }
    static Transform Marker(string field) => (Transform)new SerializedObject(orders).FindProperty(field).objectReferenceValue;

    static Vector4 GuideStyle(Renderer r)
    {
        var props=new MaterialPropertyBlock();
        r.GetPropertyBlock(props);
        return props.GetVector("_Style");
    }

    static Color GuideColor(Renderer renderer)
    {
        var props=new MaterialPropertyBlock();
        renderer.GetPropertyBlock(props);
        return props.GetColor("_Ink");
    }

    // Read back the real guide shader on black. During a fade, drawing a strip
    // behind a translucent cap makes its covered pixels brighter than the rest.
    static void CheckGuideCompositing()
    {
        const int size=192;
        var root=new GameObject("Isolated guide render check");
        root.transform.position=new Vector3(400,0,400);
        var guide=root.AddComponent<KnightRouteLine>();
        var cameraObject=new GameObject("Guide check camera");
        var cam=cameraObject.AddComponent<Camera>();
        cam.enabled=false;
        cam.stereoTargetEye=StereoTargetEyeMask.None;
        cam.clearFlags=CameraClearFlags.SolidColor;
        cam.backgroundColor=Color.black;
        cam.fieldOfView=38;
        cam.farClipPlane=4;
        cam.allowHDR=false;
        cam.allowMSAA=false;
        cam.transform.rotation=Quaternion.Euler(58,0,0);
        cam.transform.position=root.transform.position-cam.transform.forward*2;
        var rt=RenderTexture.GetTemporary(size,size,24,RenderTextureFormat.ARGB32,RenderTextureReadWrite.Linear);
        var pixels=new Texture2D(size,size,TextureFormat.RGBA32,false,true);
        var previous=RenderTexture.active;
        bool async=ShaderUtil.allowAsyncCompilation;
        var start=new Vector3(-.57f,0,0);
        var end=new Vector3(.18f,0,0);
        void Render()
        {
            cam.Render();
            RenderTexture.active=rt;
            pixels.ReadPixels(new Rect(0,0,size,size),0,0);
            pixels.Apply();
        }
        float Sample(float x,float z)
        {
            var point=cam.WorldToViewportPoint(root.transform.position+end+new Vector3(x,.004f,z));
            return pixels.GetPixel((int)(point.x*size),(int)(point.y*size)).maxColorComponent;
        }
        try
        {
            ShaderUtil.allowAsyncCompilation=false;
            cam.targetTexture=rt;
            foreach (var mode in new[]{"move","attack","heal"})
            {
                if (mode=="move") guide.DrawGround(start,Array.Empty<Vector3>(),end);
                else guide.DrawTarget(start,end,healing:mode=="heal");
                Render();
                Expect(Sample(.25f,0)>.2f && Sample(0,.25f)>.2f && Sample(.19f,.15f)>.2f &&
                    Sample(.29f,0)<.01f && Sample(0,.29f)<.01f && Sample(.22f,.22f)<.01f,
                    mode+" preview has the same filled board-space circle");
                guide.Confirm();
                double released=Time.unscaledTimeAsDouble;
                float previousBrightness=2f;
                foreach (double elapsed in new[]{.05,.10,.14,.17})
                {
                    guide.RefreshReleases(released+elapsed);
                    Render();
                    float cap=Sample(0,.14f);
                    Expect(cap>.015f && cap<previousBrightness && Sample(.31f,0)>.015f &&
                        Mathf.Abs(Sample(-.14f,0)-cap)<.015f && Mathf.Abs(Sample(0,0)-cap)<.015f &&
                        Mathf.Abs(Sample(-.45f,0)-cap)<.015f,
                        mode+" release has a growing, uniformly fading disc with no visible line end at "+elapsed);
                    previousBrightness=cap;
                }
                guide.RefreshReleases(released+.201);
                Render();
                Expect(Sample(0,0)<.01f && Sample(-.45f,0)<.01f,mode+" line and cap finish together");
            }
            Debug.Log("BATTLEHEART_GUIDE_COMPOSITE_OK equal preview radii, single-coverage caps at 50/100/140/170ms");
        }
        finally
        {
            cam.targetTexture=null;
            RenderTexture.active=previous;
            ShaderUtil.allowAsyncCompilation=async;
            RenderTexture.ReleaseTemporary(rt);
            Object.Destroy(pixels);
            Object.Destroy(cameraObject);
            Object.Destroy(root);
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
        var ring=Marker("enemyRing");
        Transform Probe(float offset)
        {
            var ray=new Ray(board.TransformPoint(center+side*offset+Vector3.up*8f),-board.up);
            return orders.AimDrag(owner,default,null,ray,eye.farClipPlane,false);
        }
        Expect(orders.Begin(owner,actor.gameObject),"Start radius check");
        Expect(Probe(1.7f)!=target,"Outer band must not acquire "+target.name);
        Expect(Probe(1.32f)==target,"Near miss should acquire "+target.name);
        Expect(Probe(1.78f)==target,"Small drift should retain "+target.name);
        var stroke=board.GetComponentInChildren<KnightRouteLine>().LiveRenderer;
        var snapStyle=GuideStyle(stroke);
        var snappedColor=GuideColor(stroke);
        bool healing=actor==healer.transform;
        Expect(healing ? snappedColor.g>snappedColor.r : snappedColor.r>snappedColor.g && snappedColor.r>snappedColor.b,
            "Target command color matches attack or heal");
        Expect(ring.gameObject.activeInHierarchy && !Marker("destinationRing").gameObject.activeSelf &&
            !ring.GetComponent<Renderer>().enabled && stroke.enabled && snapStyle.x>.8f && snapStyle.y==1f &&
            Vector3.ProjectOnPlane(ring.position-target.position,board.up).magnitude<.002f,
            "Only the filled endpoint marks the recipient throughout the retention band");
        Expect(Probe(2.1f)!=target,"Leaving the release radius must clear "+target.name);
        orders.Aim(owner,ReachableOffset(actor,3f));
        var groundColor=GuideColor(stroke);
        Expect(Marker("destinationRing").gameObject.activeSelf && groundColor.g>groundColor.r &&
            groundColor!=snappedColor && GuideStyle(stroke).x<.55f,"Dragging back onto ground restores the pale green stroke");
        Expect(Probe(1.32f)==target && Probe(1.78f)==target,"Reacquire for release");
        int before=received;
        orders.End(owner,false);
        Expect(stroke.enabled && GuideColor(stroke)==snappedColor,"Confirmed order retains the target color while fading");
        Expect(!ring.gameObject.activeSelf && !Marker("selectedRing").gameObject.activeSelf,
            "Drag release removes the preview without a tap flash");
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
        pointer.Step(frame);
        frame.down=false;
        frame.hand+=Vector3.right*.09f; // opening the hand cannot redirect a confirmed drag
        frame.valid=!loseTracking;
        pointer.Step(frame);
    }
    static void SaveFrame(string name="StonePlaza")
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
            File.WriteAllBytes("Builds/"+name+".png",image.EncodeToPNG());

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
        SessionState.SetBool(Key + ".Taunt",false);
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

