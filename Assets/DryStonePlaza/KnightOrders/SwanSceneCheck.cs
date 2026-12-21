#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using Battleheart;
using AR=UnityEngine.XR.ARSubsystems;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

// Drives the shipped pointer with synthetic eye rays and a tracked hand in a tabletop-sized scene.
public static class SwanSceneCheck
{
    const string Key = "BattleheartSwan.SceneCheck";
    internal static bool IsRokidCheck => SessionState.GetBool(Key+".Rokid",false);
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
    static bool guideDismissed;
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

    [MenuItem("Battleheart/Check Rokid input")]
    public static void RunRokidInput()
    {
        var obj=new GameObject("Station Pro input check") { hideFlags=HideFlags.HideAndDontSave };
        try
        {
            var input=obj.AddComponent<SwanPointer>();
            var head=new Ray(Vector3.zero,Vector3.forward);
            var aim=new Ray(Vector3.right,Vector3.down);
            PointerFrame Read(bool select, bool tracked=true, bool cancel=false, int zoom=0) =>
                input.SampleRemote(head,tracked ? aim : (Ray?)null,select,cancel,zoom);
            Expect(!Read(true).valid,"Ignore Select held at startup");
            Expect(Read(false,zoom:1).zoomStep==1,"Right zooms when idle");
            var press=Read(true);
            Expect(press.remote && press.owner==2 && press.down && press.pinches==4 &&
                press.pinchEdges==4 && press.ray.direction==Vector3.down,"Station Pro Select starts a ray drag");
            var drag=Read(true,zoom:-1);
            Expect(drag.pinchEdges==0 && drag.down && drag.zoomStep==0,"No repeat or zoom during drag");
            Expect(!Read(true,false).valid && !Read(true).valid,"Lost controller cancels and requires neutral");
            Expect(!Read(false,false).valid && !Read(true,false).valid && !Read(true).valid,
                "A lost controller cannot aim with a hand or the head");
            Expect(Read(false).valid,"Neutral controller restarts the beam");
            Read(true);
            var cancelled=Read(true,cancel:true);
            Expect(cancelled.cancelSpell && !cancelled.valid && !Read(true).valid,"X cancels and disarms");
            input.RequestRecenter();
            Expect(input.ConsumeOriginChange() && !input.ConsumeOriginChange(),"One recenter per request");
            Expect(!input.CheckDoubleO(true,2) && !input.CheckDoubleO(true,2.1) &&
                !input.CheckDoubleO(false,2.15) && input.CheckDoubleO(true,2.21) &&
                !input.ConsumeOriginChange(),"O double-click centers only the ray, not the table");
            Expect(!input.CheckDoubleO(false,2.3) && !input.CheckDoubleO(true,2.4) &&
                !input.CheckDoubleO(false,2.5) && !input.CheckDoubleO(true,3) &&
                !input.CheckDoubleO(false,3.1) && input.CheckDoubleO(true,3.4),
                "O consumes a pair, expires a single press and allows a 400 ms double tap");
            input.Clear();
            var hand=new RokidHandInput();
            var point=new Vector3(.1f,-.2f,.45f);
            bool Filter(float gap,double time,int side,out bool pressed) =>
                hand.Filter(point,gap,side,time,out _,out pressed);
            Expect(!Filter(.01f,0,1,out _) && !Filter(.05f,.01,1,out _) &&
                Filter(.05f,.10,1,out bool heldOpen) && !heldOpen,"Require an open hand before grabbing");
            Expect(Filter(.01f,.11,1,out bool bounced) && !bounced &&
                Filter(.01f,.14,1,out bool pressed) && pressed,"Debounced grab");
            Expect(!Filter(float.NaN,.14,0,out _) && Filter(.04f,.15,1,out bool ending) && ending &&
                hand.Filter(Vector3.zero,.04f,1,.18,out var final,out bool released) &&
                !released && final==point,"Opening fingers freezes the other hand's last contact");
            Expect(!Filter(float.NaN,.2,1,out _) && !Filter(.01f,.24,1,out _),"Reopen after losing a hand");
            var sample=Read(false);
            sample.grabDown=3;
            input.FrameGrabEdges(ref sample);
            Expect(sample.grabEdges==3 && sample.valid && sample.ray.direction==aim.direction &&
                sample.pinchEdges==0,"Neither hand changes or clicks the controller ray");
            input.FrameGrabEdges(ref sample);
            Expect(sample.grabEdges==0 && Read(true).pinchEdges==4,"Hands never consume a controller press");
            Debug.Log("ROKID_INPUT_OK");
        }
        finally { Object.DestroyImmediate(obj); }
    }

    public static void Run()
    {
        EditorSceneManager.OpenScene("Assets/DryStonePlaza/DryStonePlaza.unity");
        CheckStaffSwing();
        SessionState.SetBool(Key,true);
        EditorApplication.EnterPlaymode();
    }

    public static void RunGroupTaunt() => RunJungle(".Taunt");
    public static void RunJungleHandle() => RunJungle(".Handle");
    public static void RunJungleHands() => RunJungle(".Hands");
    public static void RunJungleOrders() => RunJungle(".Orders");
    public static void RunRokidScene()
    {
        if (!Application.isBatchMode) throw new InvalidOperationException("Run this scene check in batch mode.");
        // Let the Editor finish startup callbacks before Play Mode reloads the domain.
        EditorApplication.delayCall+=()=>
        {
            try { RunRokidInput(); RunJungle(".Rokid"); }
            catch (Exception ex) { Debug.LogException(ex); Finish(1); }
        };
    }
    public static void RunMageVisuals() => RunJungle(".Fire");
    public static void RunBattleBanners() => RunJungle(".Banner");
    public static void RunJungleAuto() => RunJungle(".Auto");
    public static void RunJungleTactics() => RunJungle(".Tactics");
    public static void RunJungleEasy() => RunDifficulty(BattleDifficulty.Easy);
    public static void RunJungleHard() => RunDifficulty(BattleDifficulty.Hard);
    public static void RunJungleHardSpells()
    {
        SessionState.SetBool(Key+".Spells",true);
        RunJungleHard();
    }
    static void RunDifficulty(BattleDifficulty level)
    {
        SessionState.SetInt(Key+".Level",(int)level);
        RunJungleTactics();
    }
    public static void RunJungleWard()
    {
        SessionState.SetBool(Key+".Ward",true);
        RunJungleTactics();
    }

    static void RunJungle(string check)
    {
        EditorSceneManager.OpenScene("Assets/BattlefieldStudies/FlatJungle/FlatJungle.unity");
        if (check==".Fire") CheckStaffSwing(true);
        SessionState.SetBool(Key + check, true);
        SessionState.SetBool(Key, true);
        EditorApplication.EnterPlaymode();
    }

    static void CheckStaffSwing(bool fire=false)
    {
        var mage=Object.FindObjectsByType<SupportHero>(FindObjectsInactive.Include,FindObjectsSortMode.None).Single(s=>fire?s.FireMage:s.Healer);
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
                "Cast release must match the furthest forward staff-tip pose");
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
            if (IsRokidCheck) { CheckRokidScene(); return; }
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
                if (SessionState.GetBool(Key+".Banner",false)) PrepareBannerCheck();
                orders.OrderIssued += (actor,enemy,ally) => { received++; lastActor=actor; lastEnemy=enemy; lastAlly=ally; };
                Physics.SyncTransforms();
            }
            if (orders.GetComponent<PlazaEncounter>()?.Panel is CampGuide guide)
            {
                if (!guide.Interactive) return;
                Expect(!guideDismissed,"Guide must not reopen during the same launch");
                Expect(orders.EntryLocked && received==0,"Guide must block battle orders");
                int page=guide.Index;
                bool skip=SessionState.GetBool(Key+".Handle",false);
                var target=guide.transform.Find(skip?"Skip or previous":"Next or enter camp").position;
                Look(target);
                Expect(guide.Index==page && guide.Interactive,"Looking alone must not turn the page");
                pointer.Step(new PointerFrame{ray=Sight(target),owner=0,valid=true,down=true,pinchEdges=1,pinches=1});
                Look(target);
                if (skip || page==2)
                {
                    Expect(!guide.Interactive && !CampGuide.TryShow(orders.Board),"Guide closes once per launch");
                    guideDismissed=true;
                    Debug.Log(skip ? "BATTLEHEART_GUIDE_SKIP_OK" : "BATTLEHEART_GUIDE_COMPLETE_OK");
                }
                else Expect(guide.Index==page+1,"One page per pinch");
                return;
            }
            if (SessionState.GetBool(Key+".Banner",false)) { CheckBanners(); return; }
            if (SessionState.GetBool(Key+".Handle",false))
            {
                var menu=orders.GetComponent<PlazaEncounter>().Banner;
                if (phase==0)
                {
                    if (!menu || !menu.Interactive) return;
                    Expect(guideDismissed,"Startup guide before the camp menu");
                    knight=orders.KnightHealth;
                    display=orders.Board.GetComponentInChildren<PlazaHealthDisplay>();
                    CheckSeatedPlacement();
                    var grip=orders.Board.GetComponentInChildren<BattlefieldHandle>().transform;
                    orders.Board.position+=eye.transform.position+Vector3.forward*.32f-Vector3.up*.29f-grip.position;
                    Physics.SyncTransforms();
                    CheckHandle();
                    Expect(menu.Interactive && orders.EntryLocked,"Grip does not confirm the start panel");
                    ConfirmBanner(menu,true);
                    phase=1;
                    return;
                }
                if (orders.EntryLocked) return;
                CheckHandle();
                Debug.Log("BATTLEHEART_JUNGLE_HANDLE_OK before and during combat");
                Finish(0);
                return;
            }
            if (SessionState.GetBool(Key+".Auto",false) || SessionState.GetBool(Key+".Tactics",false))
            {
                CheckEncounter(SessionState.GetBool(Key+".Tactics",false));
                return;
            }
            if (orders.EntryLocked)
            {
                var menu=orders.GetComponent<PlazaEncounter>().Banner;
                if (menu && menu.Interactive) ConfirmBanner(menu,true);
                return;
            }
            if (SessionState.GetBool(Key + ".Fire", false)) { CheckMageVisuals(); return; }
            if (SessionState.GetBool(Key + ".Hands", false)) { CheckJungleHands(); return; }
            if (SessionState.GetBool(Key + ".Orders", false)) { CheckTableDrag(); return; }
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
                Expect(received==0 && !orders.Planning,"Tracking loss cancels the gesture and restores the battle clock");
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
                held.hand=RemoteDrag(archer.transform,lastEnemy.transform.position);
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

    static void CheckPlaneSnap(Transform board)
    {
        var saved=board.position;
        var planes=pointer.Planes;
        var bottom=RokidTablePlanes.Bottom(board);
        var rotation=board.rotation;
        var scale=board.localScale;
        var handle=board.GetComponentInChildren<BattlefieldHandle>();
        void Plane(ulong id,float below,float side=0,AR.PlaneAlignment alignment=AR.PlaneAlignment.HorizontalUp,
            AR.TrackingState state=AR.TrackingState.Tracking)
        {
            var pose=new Pose(bottom-Vector3.up*below+board.right*side,rotation);
            planes.Observe(new AR.BoundedPlane(new AR.TrackableId(id,9),AR.TrackableId.invalidId,
                pose,Vector2.zero,Vector2.one,alignment,state,IntPtr.Zero,AR.PlaneClassifications.None));
        }
        try
        {
            Plane(1,.101f);
            Plane(2,-.01f);
            Plane(3,.04f,.65f);
            Plane(4,.04f,0,AR.PlaneAlignment.Vertical);
            Plane(5,.04f,0,AR.PlaneAlignment.HorizontalUp,AR.TrackingState.Limited);
            planes.Preview(board,null,false,0);
            Expect(!planes.Showing,"Never display scanned planes on an idle board");
            planes.Preview(board,null,true,.1);
            Expect(planes.Showing && !planes.Ready,"Out-of-range surfaces appear only during a grab");
            Expect(!planes.Snap(board,null) && board.position==saved && !planes.Showing,
                "No snap beyond 10 cm, above the board, outside an edge, on a wall or on a lost plane");
            Plane(6,.10f);
            planes.Preview(board,null,true,.2);
            Expect(planes.Showing && planes.Ready,"Snap preview turns green at the release threshold");
            Expect(planes.Snap(board,null) && Vector3.Distance(board.position,saved-Vector3.up*.1f)<.0001f,
                "Base snaps at exactly 10 cm");
            board.position=saved;
            Plane(7,.065f);
            Physics.SyncTransforms();
            var aim=Sight(handle.transform.position);
            var down=new PointerFrame { remote=true, valid=true, owner=2, ray=aim,
                handSide=-1, down=true, pinches=4, pinchEdges=4 };
            handle.Step(down,12,eye.transform.position);
            Expect(handle.Held && board.position==saved,"No snap during grip drag");
            planes.Preview(board,null,handle.Held,.3);
            handle.Cancel();
            planes.Preview(board,null,handle.Held,.31);
            Expect(!planes.Showing && board.position==saved && !handle.Snapped,"Cancelling the grip cannot snap");
            handle.Step(down,12,eye.transform.position);
            down.down=false;
            down.pinchEdges=down.pinches=0;
            handle.Step(down,12,eye.transform.position);
            Expect(handle.Snapped && Vector3.Distance(board.position,saved-Vector3.up*.065f)<.0001f &&
                board.rotation==rotation && board.localScale==scale,"Release picks the nearest support and preserves yaw");
            handle.Zoom(1);
            Expect(Mathf.Abs(RokidTablePlanes.Bottom(board).y-bottom.y+.065f)<.0001f,"Zoom preserves contact");
            // The Rokid provider supplies polygon vertices and a zero size.
            // Drive the full preview and release paths after the native buffer is freed.
            planes.Stop();
            board.position=saved;
            board.localScale=scale;
            var zeroSize=new AR.BoundedPlane(new AR.TrackableId(8,9),AR.TrackableId.invalidId,
                new Pose(bottom-Vector3.up*.05f,rotation),Vector2.zero,Vector2.zero,
                AR.PlaneAlignment.HorizontalUp,AR.TrackingState.Tracking,IntPtr.Zero,AR.PlaneClassifications.None);
            using (var boundary=new Unity.Collections.NativeArray<Vector2>(new[] {
                new Vector2(-.2f,-.2f),new Vector2(-.2f,.4f),new Vector2(.4f,-.2f) },Unity.Collections.Allocator.Temp))
                planes.Observe(zeroSize,boundary);
            board.position=saved+rotation*new Vector3(.18f,0,.18f);
            planes.Preview(board,null,true,.5);
            Expect(planes.Showing && !planes.Ready && !float.IsFinite(planes.Gap) && !planes.Snap(board,null),
                "The empty corner of a zero-size plane's polygon is not a table");
            board.position=saved+Vector3.up*.15f;
            planes.Preview(board,null,true,.6);
            Expect(planes.Showing && !planes.Ready && Mathf.Abs(planes.Gap-.20f)<.0001f,
                "The placement hint uses actual distance above the polygon");
            board.position=saved;
            planes.Preview(board,null,true,.7);
            Expect(planes.Showing && planes.Ready && planes.Snap(board,null) && !planes.Showing &&
                Mathf.Abs(RokidTablePlanes.Bottom(board).y-bottom.y+.05f)<.0001f,
                "A Rokid zero-size polygon supports preview and snap");
            using (var empty=new Unity.Collections.NativeArray<Vector2>(3,Unity.Collections.Allocator.Temp))
                planes.Observe(zeroSize,empty);
            planes.Preview(board,null,true,.9);
            Expect(!planes.Showing && !planes.Snap(board,null),"A collapsed outline cannot reuse the previous polygon");
            Debug.Log("ROKID_SNAP_OK held-only preview, range, nearest, release, cancel, zoom, zero-size polygon, gap");
        }
        finally
        {
            planes.Stop();
            handle.Cancel();
            handle.Snapped=false;
            board.position=saved;
            board.localScale=scale;
            Physics.SyncTransforms();
        }
    }

    static void CheckRokidScene()
    {
        if (!orders)
        {
            orders=Object.FindAnyObjectByType<KnightOrders>();
            eye=Camera.main;
            pointer=orders.GetComponent<KnightPointer>();
            orders.OrderIssued+=(actor,enemy,ally)=>{ received++; lastActor=actor; };
        }
        var encounter=orders.GetComponent<PlazaEncounter>();
        var input=eye.GetComponent<SwanPointer>();
        void Aim(Vector3 target,bool select=false,bool cancel=false,int zoom=0)
        {
            // Deliberately offset the ray from the eye to catch depth/parallax mistakes.
            var origin=eye.transform.position+new Vector3(.09f,-.12f,.08f);
            pointer.Step(input.SampleRemote(Sight(target),new Ray(origin,target-origin),select,cancel,zoom));
        }
        void Grab(Vector3 at,bool closed,Vector3 controller,int side=0,bool select=false)
        {
            var frame=input.SampleRemote(Sight(controller),Sight(controller),select,false,0);
            frame.trackedGrabs=1<<side;
            frame.grabDown=closed ? 1<<side : 0;
            frame.leftHand=frame.rightHand=at;
            input.FrameGrabEdges(ref frame);
            pointer.Step(frame);
        }
        void Click(Vector3 target)
        {
            Aim(target);
            Aim(target,true);
            Aim(target);
        }
        if (phase==0)
        {
            if (!(encounter.Panel is CampGuide guide) || !guide.Interactive) return;
            pointer.enabled=false; // Keep the Editor mouse out of simulated controller frames.
            var enter=guide.transform.Find("Enter camp").position;
            Aim(enter);
            Expect(guide.Interactive && orders.EntryLocked,"Hover must not dismiss the Station guide");
            var cursor=GameObject.Find("Station Pro cursor");
            Expect(cursor && Vector3.Distance(cursor.transform.position,enter)<.01f,"Cursor on Enter camp");
            var beam=cursor.GetComponentInChildren<RokidRayVisual>();
            Vector3[] points=null;
            Expect(beam && beam.GetComponent<UnityEngine.XR.Interaction.Toolkit.Interactors.Visuals.XRInteractorLineVisual>().enabled &&
                beam.GetLinePoints(ref points,out int count) && count==2 &&
                Vector3.Distance(points[0],points[1])>.15f && Vector3.Distance(points[1],enter)<.025f,
                "Rokid SDK beam spans the scene and terminates at the guide");
            var models=new RokidHandVisual(eye);
            var joints=new Vector3[26];
            joints[0]=Vector3.forward*.4f;
            for (int f=0;f<5;f++)
                for (int j=0;j<4;j++)
                    joints[2+5*f+j]=new Vector3((2-f)*.019f,.07f+j*.021f,.4f);
            models.DrawJoints(0,joints,false);
            models.DrawJoints(1,joints,true);
            Expect(models.VisibleMask==3,"Render open and pinching hand models");
            models.DrawJoints(1,null,false);
            Expect(models.VisibleMask==1,"Remove only the hand that loses tracking");
            models.Hide();
            Expect(models.VisibleMask==0,"Hide hands when tracking stops");
            models.Dispose();
            Grab(enter+Vector3.up*.2f,true,enter);
            Expect(guide.Interactive,"A remote pinch cannot click the controller target");
            Grab(enter,false,enter);
            Grab(enter,true,enter+Vector3.right*.18f);
            Grab(enter,false,enter);
            Expect(!guide.Interactive && received==0,"Grab the menu button with a separate controller ray");
            phase=1;
            return;
        }
        if (phase==1)
        {
            var menu=encounter.Banner;
            if (!menu || !menu.Interactive) return;
            var easy=menu.OptionPosition(BattleDifficulty.Easy);
            var other=menu.OptionPosition(BattleDifficulty.Hard);
            var poke=new PointerFrame { remote=true, handSide=-1, owner=2, ray=Sight(other),trackedTips=2,
                rightIndexTip=easy-menu.transform.forward*.025f };
            pointer.Step(poke);
            poke.trackedTips=0;
            pointer.Step(poke);
            poke.trackedTips=2;
            poke.rightIndexTip=easy+menu.transform.forward*.003f;
            pointer.Step(poke);
            Expect(menu.Selection==BattleDifficulty.Easy && orders.EntryLocked,"Index poke selects without a ray");
            Expect(!menu.TryPoke(poke),"Resting finger cannot press twice");
            Aim(other);

            Click(menu.ButtonPosition);
            phase=2;
            return;
        }
        if (orders.EntryLocked) return;
        Expect(encounter.Difficulty==BattleDifficulty.Easy,"Difficulty applied");
        if (phase==3)
        {
            Expect(received==1,"Exactly one move");
            if (Vector3.Distance(initial,knight.transform.position)<.008f) return;
            var start=knight.transform.position;
            var destination=ReachableOffset(knight.transform,4f);
            Grab(start+Vector3.up*.012f,true,start,1);
            Grab(destination+Vector3.up*.012f,true,start,1);
            Grab(destination+Vector3.up*.012f,true,start,1);
            Grab(destination+Vector3.up*.012f,false,start,1);
            Expect(received==2 && !orders.Planning,"Direct grab issues exactly one more command on release");
            Debug.Log("ROKID_SCENE_OK controller beam plus direct grabs, guide, difficulty, zoom, recenter, tracking loss, cancel, empty cast, hand shield, two-tap spell, knight move");
            Finish(0);
            return;
        }
        var board=orders.Board;
        var grip=board.GetComponentInChildren<BattlefieldHandle>().transform;
        CheckPlaneSnap(board);
        var pivot=grip.position;
        Aim(pivot,zoom:1);
        Expect(Mathf.Abs(board.localScale.x-KnightPointer.TableScale*1.05f)<.00001f &&
            Vector3.Distance(grip.position,pivot)<.0001f,"Zoom around grip");
        input.RequestRecenter();
        eye.transform.position+=Vector3.right*.03f;
        double now=Time.unscaledTimeAsDouble;
        Expect(pointer.UpdateTablePlacement(true,now),"Wait for stable pose");
        pointer.UpdateTablePlacement(true,now+.25);
        Expect(Vector3.Distance(grip.position,pivot+Vector3.right*.03f)<.0001f &&
            Mathf.Abs(board.localScale.x-KnightPointer.TableScale*1.05f)<.00001f,"Recenter preserves zoom");
        Aim(pivot);
        Aim(pivot,zoom:-1);
        knight=orders.KnightHealth;
        display=board.GetComponentInChildren<PlazaHealthDisplay>();
        display.Refresh(0);
        var bar=Panel(knight).position;
        initial=knight.transform.position;
        var goal=ReachableOffset(knight.transform,4f);
        orders.PauseForTracking(true);
        Expect(Time.timeScale==0,"Missing tracking pauses battle");
        orders.PauseForTracking(false);
        Expect(Mathf.Approximately(Time.timeScale,1),"Battle clock recovers");
        Aim(bar);
        var cursorOnBar=GameObject.Find("Station Pro cursor");
        Expect(cursorOnBar && Vector3.Distance(cursorOnBar.transform.position,bar)<.012f,"Cursor follows bar depth");
        Aim(bar,true);
        Expect(orders.Planning && Mathf.Approximately(Time.timeScale,.2f),"Grab knight bar");
        Aim(goal,true);
        Aim(goal,true,true);
        Aim(goal);
        Expect(!orders.Planning && received==0 && Mathf.Approximately(Time.timeScale,1f),"X cancels order");
        Aim(bar);
        Aim(bar,true);
        Aim(goal,true);
        Expect(orders.Planning,"Simulate pose loss during drag");
        pointer.Step(input.SampleRemote(Sight(goal),null,true,false,0));
        Aim(bar,true);
        Expect(!orders.Planning && received==0 && Mathf.Approximately(Time.timeScale,1f),
            "No command or new drag while Select is held across a tracking gap");
        Aim(bar);
        var ward=board.Find("Palm spells/Ward").position;
        var recipients=new System.Collections.Generic.List<UnitHealth>();
        bool triedEmpty=false;
        for (int x=-12;x<=12 && !triedEmpty;x+=4)
        {
            if (!orders.Surface(new Vector3(x,0,4),out var floor)) continue;
            orders.FindSpellTargets(PlayerSpell.Ward,floor,recipients,true);
            if (recipients.Count!=0) continue;
            Grab(ward,true,bar);
            Grab(board.TransformPoint(floor)+Vector3.up*.04f,true,bar);
            Grab(board.TransformPoint(floor)+Vector3.up*.04f,false,bar);
            triedEmpty=true;
        }
        Expect(triedEmpty && !knight.Shielded,"Empty preview must not apply a shield or consume its cooldown");
        Grab(ward,true,bar);
        Expect(!orders.Planning && !pointer.WaitingForTarget && cursorOnBar.activeSelf &&
            Vector3.Distance(cursorOnBar.transform.position,bar)<.012f,
            "The controller stays on the hero while a hand holds a spell");
        Grab(initial+Vector3.up*.04f,true,bar);
        Grab(initial+Vector3.up*.04f,false,bar);
        Expect(knight.Shielded && received==0,"Cast shield on knight without moving him");
        var rally=board.Find("Palm spells/Rally").position;
        Click(rally);
        Expect(pointer.WaitingForTarget && !knight.Inspired,"Select spell without casting");
        Click(initial);
        Expect(!pointer.WaitingForTarget && knight.Inspired,"Second click casts the spell");
        Grab(initial+Vector3.up*.012f,true,ward,1);
        Expect(orders.Planning && !pointer.WaitingForTarget,"Direct hand can grab hero away from the ray");
        Grab(goal+Vector3.up*.012f,true,bar,1,true);
        Grab(goal+Vector3.up*.012f,true,bar,1,true);
        Aim(goal);
        Expect(!orders.Planning && received==0,"Tracking loss cancels a grab even with a controller present");
        Grab(goal,false,bar,1);
        Grab(grip.position,true,bar,1);
        Expect(grip.GetComponent<BattlefieldHandle>().Held,"Direct hand holds the grip");
        Grab(grip.position,false,bar,1);
        Expect(!grip.GetComponent<BattlefieldHandle>().Held,"Opening fingers releases the grip");
        Click(bar);
        Expect(pointer.WaitingForTarget && orders.Planning,"Tap to pick a hero");
        Aim(goal,cancel:true);
        Expect(!pointer.WaitingForTarget && !orders.Planning && received==0,"Cancel two-tap command");
        Aim(bar);
        Aim(bar,true);
        Aim(goal,true);
        Aim(goal);
        Expect(received==1 && lastActor==knight.transform && !orders.Planning,"Release commits knight move");
        phase=3;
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
            var expected=eye.transform.position+heading*KnightPointer.GripForward-Vector3.up*KnightPointer.GripBelowEyes;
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
            board.localScale=scale*1.2f;
            var manual=board.position;
            eye.transform.SetPositionAndRotation(new Vector3(-1.2f,.98f,1.7f),Quaternion.Euler(90f,-75f,0));
            Expect(!pointer.UpdateTablePlacement(true,2) && board.position==manual,"Turning the head leaves the manually placed board fixed");

            eye.GetComponent<SwanPointer>().RequestRecenter();
            pointer.UpdateTablePlacement(false,3);
            pointer.UpdateTablePlacement(true,3.3);
            eye.transform.position+=new Vector3(.62f,.4f,-.3f); // Runtime switches reference spaces after the key callback.
            pointer.UpdateTablePlacement(true,3.4);
            Expect(board.position==manual,"Ignore the old pose when the tracking origin changes");
            pointer.UpdateTablePlacement(true,3.7);
            CheckHome(Quaternion.Euler(0,-75f,0)*Vector3.forward);
            Expect(board.localScale==scale*1.2f,"System recenter preserves manual zoom");

            var handle=grip.GetComponent<BattlefieldHandle>();
            pointer.Step(new PointerFrame{ray=Sight(grip.position),owner=0,valid=true,down=true,
                pinches=3,pinchEdges=3,leftHand=Vector3.left*.1f,rightHand=Vector3.right*.1f});
            Expect(handle.Held,"Both hands can grab together");
            eye.transform.SetPositionAndRotation(Vector3.zero,Quaternion.Euler(0,55,0));
            eye.GetComponent<SwanPointer>().TrackingOriginUpdated(null);
            pointer.UpdateTablePlacement(true,5);
            Expect(!handle.Held,"Unity recenter cancels a two-hand grab");
            var beforeTurn=board.position;
            eye.transform.rotation=Quaternion.identity;
            pointer.UpdateTablePlacement(true,5.25);
            Expect(board.position==beforeTurn,"Wait for the new yaw even without a position jump");
            pointer.UpdateTablePlacement(true,5.55);
            CheckHome(Vector3.forward); // A device-relative origin can legitimately be at zero.
            Expect(board.localScale==scale*1.2f,"Unity recenter preserves manual zoom");
            Debug.Log("BATTLEHEART_SEATED_HOME_OK tracked startup, controller and Unity events, live eye height, level yaw, retained zoom");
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
        var start=new Pose(board.position,board.rotation);
        var scale=board.localScale;
        var ray=Sight(handle.transform.TransformPoint(Vector3.right*1.7f));
        Expect(handle.GetComponent<Collider>().Raycast(ray,out var hit,2f),"Visible front grip");
        var anchor=board.InverseTransformPoint(hit.point);
        var localHero=board.InverseTransformPoint(knight.transform.position);
        var frame=new PointerFrame {ray=ray,valid=true,down=true,owner=0,pinches=1,pinchEdges=1,
            leftHand=new Vector3(-.08f,.1f,.35f),rightHand=new Vector3(.12f,.1f,.35f)};
        pointer.Step(frame);
        var delta=new Vector3(.13f,.02f,-.016f);
        frame.ray=Sight(eye.transform.position+Vector3.up);
        frame.pinchEdges=0; frame.leftHand+=delta;
        void Settle()
        {
            int steps=Mathf.CeilToInt(.6f/Mathf.Clamp(Time.unscaledDeltaTime,.0005f,.05f));
            for(int i=0;i<steps;i++) pointer.Step(frame);
            var forward=Vector3.ProjectOnPlane(handle.transform.position-eye.transform.position,Vector3.up);
            Expect(Vector3.Angle(board.forward,forward)<.15f && Vector3.Angle(board.up,Vector3.up)<.05f,
                "Level grip and board face the player's position after the gaze leaves");
        }
        Settle();
        Expect(Vector3.Distance(board.TransformPoint(anchor),hit.point+delta)<.0001f &&
            board.localScale==scale && Quaternion.Angle(board.rotation,start.rotation)>10f,"Off-centre grab follows the hand while turning");
        frame.rightHand=frame.leftHand+Vector3.right*.20f;
        frame.pinches=3;frame.pinchEdges=2;
        pointer.Step(frame);
        var pivot=board.TransformPoint(anchor);
        frame.pinchEdges=0;frame.rightHand+=Vector3.right*.02f;
        Settle();
        Expect(Mathf.Abs(board.localScale.x-scale.x*1.1f)<.0001f &&
            Vector3.Distance(board.TransformPoint(anchor),pivot)<.0001f,"Two-hand scale around grip");
        frame.rightHand+=Vector3.right;
        Settle();
        Expect(Mathf.Abs(board.localScale.x-scale.x*1.25f)<.0001f,"Upper limit 125%");
        frame.rightHand=frame.leftHand+Vector3.right*.2f;
        Settle();
        Expect(Mathf.Abs(board.localScale.x-scale.x)<.0001f,"Original span restores 100% after exceeding the limit");
        frame.rightHand=frame.leftHand+Vector3.right*.1f;
        Settle();
        Expect(Mathf.Abs(board.localScale.x-scale.x*.75f)<.0001f &&
            Vector3.Distance(board.TransformPoint(anchor),pivot)<.0001f,"Lower limit 75%, fixed pick point");
        var after=new Pose(board.position,board.rotation);
        frame.pinches=2;frame.down=false;
        pointer.Step(frame);
        Expect(board.position==after.position && board.rotation==after.rotation,"No jump when one hand releases");
        frame.rightHand-=delta*2f;
        Settle();
        Expect(Vector3.Distance(board.TransformPoint(anchor),pivot-delta*2f)<.0001f,"Remaining hand translates");
        after=new Pose(board.position,board.rotation);
        frame.awaitingHand=true;frame.owner=1;frame.pinches=0;
        pointer.Step(frame);
        frame.awaitingHand=false;frame.pinches=2;frame.rightHand+=delta;
        pointer.Step(frame);
        Expect(handle.Held && board.position==after.position,"Transient loss rebases without a jump");
        frame.pinches=0;frame.valid=false;
        pointer.Step(frame);
        frame.rightHand+=delta;
        eye.transform.position+=delta;
        pointer.Step(frame);
        eye.transform.position-=delta;
        Expect(!handle.Held && board.position==after.position && board.rotation==after.rotation && !orders.Planning && received==0,
            "Released grip stays fixed as the viewer moves and issues no orders");
        Expect(Vector3.Distance(board.InverseTransformPoint(knight.transform.position),localHero)<.0001f,"Board motion preserves game coordinates");
        Expect(orders.Surface(localHero,out _) && orders.TryPath(localHero,localHero,out _),"Ground and navigation follow the transformed board");
        board.SetPositionAndRotation(start.position,start.rotation);board.localScale=scale;
        Physics.SyncTransforms();
        display.Refresh(0);
        Debug.Log("BATTLEHEART_HANDLE_OK gaze grab, level facing, anchored 75-125% scaling, handoff, tracking loss");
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
        Expect(icon.Focused && !icon.Description.isActiveAndEnabled,
            "A brief look highlights only the icon");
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
    static float[] beforeHeal;
    static int ordersAtPoke;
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
        if (phase==1 || phase==2) Look(wall.transform.position);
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
            Expect(Math.Abs(wall.Remaining-14)<.001 && tauntNear.Taunted && tauntEdge.Taunted, "Pinch taunts all living enemies through the radius");
            Expect(tauntNear.AttackTarget(orders) == knight.transform && tauntEdge.AttackTarget(orders) == knight.transform &&
                !tauntOutside.Taunted && tauntOutside.AttackTarget(orders) == orders.Party[1].transform, "Only eligible targets switch");
            tauntOutside.transform.position = tauntNear.transform.position;
            wall.Use();
            Expect(!tauntOutside.Taunted, "The cast is a snapshot and the cooldown prevents immediate reapplication");
            tauntOutside.gameObject.SetActive(false);
            float hp = knight.Current;
            knight.TakeOneHit();
            Expect(knight.Current == hp - 1f, "Taunt no longer grants shield wall damage reduction");
            Expect(knight.Maximum==100,"Jungle knight health");
            var offset=knight.transform.forward*.08f;
            tauntNear.transform.position=knight.transform.position+offset;
            int light=orders.Combat.wolf, heavy=orders.Combat.bear;
            orders.ReceiveStrikeFrom(tauntNear,knight.transform.position,light,false);
            Expect(knight.Current==hp-1-light,"A frontal bite is not guarded on the new scale");
            float beforeHeavy=knight.Current;
            orders.ReceiveStrikeFrom(tauntNear,knight.transform.position,heavy,true);
            Expect(Mathf.Approximately(beforeHeavy-knight.Current,heavy*.65f),"Frontal heavy strike uses 35% guard");
            tauntNear.transform.position=knight.transform.position-offset;
            orders.ReceiveStrikeFrom(tauntNear,knight.transform.position,heavy,true);
            Expect(Mathf.Approximately(beforeHeavy-knight.Current,heavy*1.65f),"Rear strike bypasses frontal guard");
            knight.Heal(Mathf.CeilToInt(knight.Maximum));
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
            Expect(wall.Focused && !wall.Description.isActiveAndEnabled,"A one-second glance during cooldown stays clear");
            var ally = orders.Party[1].GetComponent<SupportHero>();
            tauntEdge.Provoke(ally);
            Expect(tauntEdge.Taunted && tauntEdge.AttackTarget(orders) == knight.transform, "Ally attacks cannot steal a taunted enemy");
            tauntEdge.transform.position = knight.transform.position + orders.Board.TransformVector(new Vector3(65f, 0f, 0f));
            Expect(tauntEdge.Taunted, "Leaving the cast radius does not break the existing taunt");
            phase = 2;
        }
        else if (phase == 2 && Time.timeAsDouble > wallAt + KnightOrders.TauntDuration + .1)
        {
            var digits=wall.transform.Find("Seconds").GetComponent<UnityEngine.UI.Text>();
            Expect(wall.Description.isActiveAndEnabled && digits.enabled && digits.fontSize<32,"Sustained look reveals the small timer");
            Look(eye.transform.position+Vector3.up);
            Expect(!wall.Description.isActiveAndEnabled && !digits.enabled,"Looking away clears both timer and card");
            Expect(!tauntEdge.Taunted && wall.Remaining > 0, "Taunt expires independently of the skill cooldown");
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
            foreach (float offset in new[]{.015f,-.015f})
            {
                healIcon.transform.position=ray.GetPoint(depth+offset);
                Look(wall.transform.position);
                Expect(wall.Focused==(offset>0) && healIcon.Focused==(offset<0) && !shotIcon.Focused,
                    "Only the nearer overlapping icon starts a dwell");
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
            foreach (var member in orders.Party) member.TakeDamage(Mathf.Min(3*orders.Combat.heal,member.Maximum-1));
            beforeHeal=orders.Party.Select(u=>u.Current).ToArray();
            var t=healIcon.transform;
            var poke=new PointerFrame{owner=-1,ray=Sight(eye.transform.position+Vector3.up),trackedTips=2,
                rightIndexTip=t.position-t.forward*.025f};
            pointer.Step(poke);
            poke.rightIndexTip=t.position+t.forward*.003f;
            pointer.Step(poke);
            Expect(healIcon.Remaining==10 && !orders.TapFeedbackHero && !ring.gameObject.activeSelf &&
                orders.Party.Select(u=>u.Current).SequenceEqual(beforeHeal),
                "Fingertip poke starts group healing without a tap flash or premature health change");
            ordersAtPoke=before;
            pointer.Step(poke);
            PinchIcon(healIcon);
            phase=36;
        }
        else if (phase==36)
        {
            if (orders.Party.Select(u=>u.Current).SequenceEqual(beforeHeal))
            {
                Expect(healIcon.Remaining>8,"Group healing must reach the staff release pose");
                return;
            }
            Expect(orders.Party.Select((u,i)=>u.Current==Mathf.Min(u.Maximum,beforeHeal[i]+3*orders.Combat.heal)).All(ok=>ok),
                "Group heal restores triple the normal heal per living hero when the staff releases");
            var priest=healer.GetComponent<UnitHealth>();
            float healed=priest.Current;
            priest.TakeOneHit();
            PinchIcon(healIcon);
            Expect(priest.Current==healed-1 && received==ordersAtPoke,"Resting finger and cooldown pinch cannot heal twice");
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
            Expect(rangeEnemy.GetComponent<UnitHealth>().Current==Mathf.Max(0,enemyHp-3*orders.Combat.crossbow),"Aimed projectile deals three normal hits in one impact");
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
        .Where(e=>!e.Dragon && !e.gameObject.activeSelf && e!=exclude && e.GetComponent<UnitHealth>().Alive)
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
        Debug.Log($"BATTLEHEART_HERO_FOCUS_OK {orders.Party.Length} heroes: stable anchor, upright yaw, body and bar hover without hands");
    }

    static void ChooseLevel(BattleBanner menu,BattleDifficulty level,bool poke=false)
    {
        var center=menu.OptionPosition(level);
        Look(center);
        if (poke)
        {
            foreach (float depth in new[]{-.02f,.004f})
                pointer.Step(new PointerFrame{ray=Sight(menu.ButtonPosition),owner=-1,trackedTips=2,
                    rightIndexTip=center+menu.transform.forward*depth});
        }
        else pointer.Step(new PointerFrame{ray=Sight(center),owner=0,valid=true,down=true,pinchEdges=1,pinches=1});
        Look(center);
        Expect(menu.Selection==level && menu.Interactive && orders.EntryLocked,"Choose difficulty without starting battle");
    }
    static void ConfirmBanner(BattleBanner menu,bool mouse)
    {
        int bit=mouse ? 4 : 1;
        var ray=Sight(menu.ButtonPosition);
        pointer.Step(new PointerFrame{ray=ray,owner=mouse?2:0,mouse=mouse,valid=true,down=true,pinches=bit,pinchEdges=bit});
        pointer.Step(new PointerFrame{ray=ray,owner=mouse?2:0,mouse=mouse,valid=true});
        Expect(!menu.Interactive,"Click accepted only once");
    }
    static void CheckPanelMotion(Transform board)
    {
        var facing=new TablePanelFacing();
        const float dt=1f/90;
        Quaternion Sample(float yaw,float tilt,bool hold=false) =>
            facing.Update(board,board.position,board.position-board.rotation*Quaternion.Euler(tilt,yaw,0)*Vector3.forward,dt,hold);
        var initial=Sample(0,12);
        for (int i=0;i<60;i++) Sample(5,15);
        for (int i=0;i<9;i++) Sample(28,25);
        Expect(Quaternion.Angle(initial,Sample(0,12))<.1f,"Small head shifts and short glances leave panels still");
        for (int i=0;i<45;i++) Sample(32,26,true);
        Expect(Quaternion.Angle(initial,Sample(32,26,true))<.1f,"The focused button stays still");
        var previous=initial;
        for (int i=0;i<230;i++)
        {
            var current=Sample(32,26);
            Expect(Quaternion.Angle(previous,current)<.36f,"Panel motion stays speed limited at 90 Hz");
            previous=current;
        }
        Expect(Quaternion.Angle(previous,board.rotation*Quaternion.Euler(26,32,0))<3.5f,
            "Sustained changes of seat gradually bring the panel around");
    }

    static void PrepareBannerCheck()
    {
        var board=orders.Board;
        var grip=board.GetComponentInChildren<BattlefieldHandle>().transform;
        board.position+=eye.transform.position+Vector3.forward*.32f-Vector3.up*.29f-grip.position;
        eye.transform.rotation=Quaternion.Euler(23,0,0);
        eye.fieldOfView=42;
        eye.clearFlags=CameraClearFlags.SolidColor;
        eye.backgroundColor=Color.clear;
        eye.farClipPlane=12;
        // Shorten the first round in memory only. Use the real win and replay paths.
        if (phase!=0) return;
        CheckPanelMotion(board);
        var encounter=new SerializedObject(orders.GetComponent<PlazaEncounter>());
        var waves=encounter.FindProperty("waves");
        waves.arraySize=1;
        waves.GetArrayElementAtIndex(0).FindPropertyRelative("arrivals").arraySize=1;
        encounter.ApplyModifiedPropertiesWithoutUndo();
    }
    static void CheckBanners()
    {
        var menu=orders.GetComponent<PlazaEncounter>().Banner;
        var active=orders.Board.GetComponentsInChildren<SkeletonTarget>().FirstOrDefault(s=>s.Alive);
        if (phase==0)
        {
            Expect(orders.EntryLocked && !active,"No enemies before confirmation");
            if (!menu || !menu.Interactive) return;
            Expect(guideDismissed,"Startup guide before difficulty selection");
            Expect(orders.Party.All(p=>p.isActiveAndEnabled && p.Alive),"All four heroes ready");
            Expect(menu.Selection==BattleDifficulty.Medium,"Fresh session defaults to medium");
            Look(menu.OptionPosition(BattleDifficulty.Hard));
            Expect(menu.Selection==BattleDifficulty.Medium,"Looking alone never changes difficulty");
            ChooseLevel(menu,BattleDifficulty.Hard);
            ChooseLevel(menu,BattleDifficulty.Easy,true);
            pointer.Step(new PointerFrame{ray=Sight(menu.transform.Find("Ready").position),owner=1,valid=true,down=true,pinchEdges=2});
            Expect(menu.Interactive && received==0,"Title does not confirm or issue orders");
            waitUntil=orders.BattleTime+3.4f;
            phase=1;
        }
        else if (phase==1)
        {
            Expect(orders.EntryLocked && !active && menu.Interactive,"Waiting and looking alone must never begin combat");
            Look(menu.ButtonPosition);
            if (orders.BattleTime<waitUntil) return;
            SaveFrame("Jungle-Ready");
            ConfirmBanner(menu,false);
            phase=2;
        }
        else if (phase==2 && active)
        {
            Expect(!orders.EntryLocked && !menu && received==0,"Confirmed and first monster spawned");
            Expect(orders.EnemyPower==.8f && active.GetComponent<UnitHealth>().CapacityScale==.8f,"Easy scales attack and health");
            active.Hit(false,100);
            phase=3;
        }
        // Shortening the wave array after Awake still leaves the final dragon.
        // Resolve it like the first enemy so this menu test reaches victory.
        else if (phase==3 && active && active.Dragon && active.Dragon.Targetable)
        {
            active.Hit(false,1000);
        }
        else if (phase==3 && menu && menu.Interactive)
        {
            Expect(menu.transform.Find("Victory") && menu.transform.Find("Replay"),"Victory banner");
            Expect(menu.Selection==BattleDifficulty.Easy,"Replay retains difficulty by default");
            ChooseLevel(menu,BattleDifficulty.Hard);
            SaveFrame("Jungle-Won");
            foreach(float depth in new[]{-.025f,.004f})
                pointer.Step(new PointerFrame{ray=Sight(orders.Board.position),owner=-1,trackedTips=2,
                    rightIndexTip=menu.ButtonPosition+menu.transform.forward*depth});
            Expect(!menu.Interactive,"Finger poke confirms replay");
            phase=4;
        }
        else if (phase==4 && active)
        {
            Expect(!menu && !orders.EntryLocked && orders.Party.All(p=>p.Alive),"One-click replay with fresh party");
            Expect(orders.EnemyPower==1.25f && active.GetComponent<UnitHealth>().CapacityScale==1.25f,"Replay uses only the new multiplier");
            foreach (var member in orders.Party) member.TakeDamage(100);
            phase=5;
        }
        else if (phase==5 && menu && menu.Interactive)
        {
            Expect(menu.transform.Find("Defeat") && menu.transform.Find("Replay"),"Defeat banner");
            SaveFrame("Jungle-Lost");
            Debug.Log("BATTLEHEART_BANNER_OK no early spawn, gaze, pinch, victory, poke replay, defeat");
            Finish(0);
        }
    }

    static SupportHero fireCaster;
    static Transform bolt, blast;
    static Vector3 launchPoint;
    static float castAt,launchAt,impactAt;
    static void CheckLaunch(Transform shot)
    {
        launchAt=orders.BattleTime;
        launchPoint=shot.localPosition;
        var data=new SerializedObject(fireCaster);
        var tip=(Transform)data.FindProperty("muzzle").objectReferenceValue;
        var pose=fireCaster.GetComponent<Animator>().GetCurrentAnimatorStateInfo(0);
        Debug.Log($"BATTLEHEART_CAST {shot.name} windup={launchAt-castAt:F3}s frame={pose.normalizedTime*50:F2} tip={tip.name} offset={Vector3.Distance(tip.position,shot.position):F5}");
        Expect((tip.position-shot.position).sqrMagnitude<1e-8f && Mathf.Abs(pose.normalizedTime-.28f)<.001f &&
            launchAt-castAt>.40f && launchAt-castAt<.65f,"Full windup followed by launch at the staff tip");
    }
    static bool photographed;
    static void CheckMageVisuals()
    {
        var board=orders.Board;
        if (phase==0)
        {
            orders.GetComponent<PlazaEncounter>().enabled=false;
            var urp=UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline as UnityEngine.Rendering.Universal.UniversalRenderPipelineAsset;
            Expect(urp && urp.supportsSoftShadows && urp.mainLightShadowmapResolution>=2048 &&
                Object.FindObjectsByType<Light>(FindObjectsSortMode.None).Any(l=>l.isActiveAndEnabled &&
                    l.type==LightType.Directional && l.shadows==LightShadows.Soft),"Jungle has filtered main light shadows");
            Time.captureDeltaTime=1f/60;
            var grip=board.GetComponentInChildren<BattlefieldHandle>().transform;
            board.position+=eye.transform.position+Vector3.forward*.32f-Vector3.up*.29f-grip.position;
            eye.transform.rotation=Quaternion.Euler(23,0,0);
            eye.fieldOfView=42;
            eye.clearFlags=CameraClearFlags.SolidColor;
            eye.backgroundColor=Color.clear;
            eye.farClipPlane=12;
            display=board.GetComponentInChildren<PlazaHealthDisplay>();
            fireCaster=orders.Party.Select(p=>p.GetComponent<SupportHero>()).Single(s=>s && s.FireMage);
            int slot=0;
            foreach(var member in orders.Party)
            {
                var support=member.GetComponent<SupportHero>();
                if (support==fireCaster) continue;
                if (support) support.DelayAutoAssist(orders.BattleTime+20);
                var p=board.InverseTransformPoint(member.transform.position);
                member.transform.position=board.TransformPoint(new Vector3(-5+2.7f*slot++,p.y,2.5f));
            }
            var from=board.InverseTransformPoint(fireCaster.transform.position);
            fireCaster.transform.position=board.TransformPoint(new Vector3(-4.5f,from.y,-2.2f));
            fireCaster.transform.rotation=Quaternion.LookRotation(board.right,board.up);
            rangeEnemy=UnusedEnemy();
            var spawn=new Vector3(4.5f,0,-2.2f);
            Physics.SyncTransforms();
            Expect(orders.Surface(spawn,out var floor),"Fireball test target is on the board");
            spawn.y=floor.y;
            rangeEnemy.transform.position=board.TransformPoint(spawn);
            rangeEnemy.gameObject.SetActive(true);
            rangeEnemy.EnterBattle(Array.IndexOf(orders.Party,fireCaster.GetComponent<UnitHealth>()));
            rangeEnemy.Tick(orders,0f);
            Physics.SyncTransforms();
            display.Refresh(0);
            enemyHp=rangeEnemy.GetComponent<UnitHealth>().Current;
            bolt=board.Find("Mage firebolt");
            blast=board.Find("Greater firebolt");
            bolt.gameObject.AddComponent<SwanShotProbe>().launched=()=>CheckLaunch(bolt);
            blast.gameObject.AddComponent<SwanShotProbe>().launched=()=>CheckLaunch(blast);
            SaveFrame("Jungle-Shadow");
            Expect(fireCaster.InRange(rangeEnemy.transform),"Mage can reach the test target");
            castAt=orders.BattleTime;
            Issue(fireCaster.transform,rangeEnemy.transform.position,rangeEnemy);
            waitUntil=orders.BattleTime+6;
            phase=1;
            return;
        }
        Expect(orders.BattleTime<waitUntil,"Mage did not complete both casts");
        var shot=phase==1?bolt:blast;
        var start=launchPoint;
        if (shot.gameObject.activeSelf && orders.BattleTime-launchAt<.01f)
            SaveFrame(phase==1?"Jungle-BoltLaunch":"Jungle-BurstLaunch");
        if(shot.gameObject.activeSelf && !photographed && Vector3.Distance(start,shot.localPosition)>1.4f)
        {
            var core=shot.GetComponentInChildren<MeshRenderer>();
            Expect(core && core.enabled && core.sharedMaterial && core.sharedMaterial.shader.isSupported &&
                core.sharedMaterial.GetTexture("_Noise") && core.GetComponent<MeshFilter>().sharedMesh.vertexCount>0,
                shot.name+" has a live flame volume during flight");
            var speed=Vector3.Distance(start,shot.localPosition)/(orders.BattleTime-launchAt);
            Expect(Mathf.Abs(speed-12f)<.15f,"Fireball travels at constant combat speed: "+speed);
            float diameter=core.transform.lossyScale.x/board.lossyScale.x;
            Expect(phase==1 ? diameter>=.35f && diameter<=.5f : diameter>=.65f,"Distinct fireball sizes");
            Debug.Log($"BATTLEHEART_MAGE_VISUAL {shot.name} travel={Vector3.Distance(start,shot.localPosition):F2} diameter={diameter:F2}");
            SaveFrame(phase==1?"Jungle-Firebolt":"Jungle-Fireburst");
            var zoom=eye.fieldOfView;
            eye.fieldOfView=22;
            SaveFrame(phase==1?"Flame-Bolt":"Flame-Burst");
            eye.fieldOfView=zoom;
            photographed=true;
        }
        float hp=rangeEnemy.GetComponent<UnitHealth>().Current;
        if(hp==enemyHp)return;
        if(impactAt==0)impactAt=orders.BattleTime;
        if(orders.BattleTime-impactAt<.064f)return;
        var impact=board.Find(phase==1?"Firebolt impact":"Pyroblast impact");
        Expect(impact.gameObject.activeSelf && impact.GetComponentsInChildren<ParticleSystem>().Any(p=>p.particleCount>0),"Active impact particles");
        SaveFrame(phase==1?"Jungle-Hit":"Jungle-PyroHit");
        Debug.Log($"BATTLEHEART_MAGE_HIT {shot.name} enemy={rangeEnemy.name} damage={enemyHp-hp}");
        Expect(photographed && enemyHp-hp==(phase==1?1:3)*orders.Combat.fireball,"Visible mage projectile with the correct damage");
        if(phase==1)
        {
            enemyHp=hp;
            photographed=false;
            impactAt=0;
            castAt=orders.BattleTime;
            Expect(fireCaster.TryPowerShot(),"Mage can queue a powered shot");
            phase=2;
            return;
        }
        Time.captureDeltaTime=0;
        Debug.Log("BATTLEHEART_MAGE_OK both fireballs travelled and hit");
        Finish(0);
    }

    static bool magePowerReleased, mageBoltReleased;
    // The MR camera does not provide a scene depth texture. Particles can simulate
    // normally yet be completely transparent on GLES when depth fading is enabled.
    static void CheckRainMaterials(Transform rain)
    {
        var renderers=rain.GetComponentsInChildren<ParticleSystemRenderer>(true);
        Expect(renderers.Length>0,"Missing fire rain renderers");
        foreach (var r in renderers)
        {
            if (!r.enabled || r.renderMode==ParticleSystemRenderMode.None) continue;
            var mat=r.sharedMaterial;
            Expect(mat && mat.shader.isSupported,"Unsupported fire rain material on "+r.name);
            if (mat.HasProperty("Boolean_BB495B7B")) // HCFX Use SoftParticleFactor
                Expect(mat.GetFloat("Boolean_BB495B7B")==0,"Fire rain needs scene depth on "+r.name);
        }
    }

    static void CheckSpellMesh(Transform root,PlayerSpell spell)
    {
        var renderer=root.GetComponentsInChildren<SpellAccent>().Single(a=>a.name==spell+" accent").GetComponent<MeshRenderer>();
        Expect(renderer.enabled && renderer.sharedMaterial.shader.isSupported &&
            renderer.GetComponent<MeshFilter>().sharedMesh.vertexCount>0,"Visible mesh for "+spell);
    }

    // Feed measured physical offsets, independent of the remote-drag helper.
    // The preview, release and actual path must agree, regardless of where the eyes go next.
    static void CheckTableDrag()
    {
        var board=orders.Board;
        var marker=Marker("destinationRing");
        if (phase==1)
        {
            Expect(orders.BattleTime<waitUntil,"Mage did not reach the previewed position");
            if(Vector3.ProjectOnPlane(fireCaster.transform.position-moveGoal,board.up).magnitude>.004f) return;
            var enemy=UnusedEnemy();
            enemy.transform.position=fireCaster.transform.position+board.TransformVector(Vector3.right*1.02f);
            enemy.gameObject.SetActive(true);
            Physics.SyncTransforms();
            display.Refresh(0f);
            var frame=new PointerFrame {valid=true,down=true,owner=1,hasPinchPosition=true,
                hand=fireCaster.transform.position+board.up*.032f,ray=Sight(Panel(knight).position)};
            pointer.Step(frame);
            frame.hand-=board.right*.013f;
            pointer.Step(frame);
            pointer.Step(frame);
            Expect(marker.gameObject.activeSelf,"Backing away in melee must not snap to the enemy");
            frame.down=false;
            pointer.Step(frame);
            Expect(lastActor==fireCaster.transform && !lastEnemy && !orders.Planning,"Near pinch overrides distant gaze");
            Debug.Log("BATTLEHEART_DRAG_OK 4 heroes, bar/body, fingertip and gaze, early pinch, height/head drift, lost tracking, edge cancel, mage walk and retreat");
            Finish(0);
            return;
        }
        orders.GetComponent<PlazaEncounter>().enabled=false;
        display=board.GetComponentInChildren<PlazaHealthDisplay>();
        knight=orders.KnightHealth;
        fireCaster=orders.Party.Select(p=>p.GetComponent<SupportHero>()).Single(s=>s && s.FireMage);
        var grip=board.GetComponentInChildren<BattlefieldHandle>().transform;
        board.position+=eye.transform.position+Vector3.forward*.32f-Vector3.up*.29f-grip.position;
        Physics.SyncTransforms();
        display.Refresh(0);
        var away=Sight(eye.transform.position+Vector3.up);
        foreach (var member in orders.Party)
        {
            foreach (bool bar in new[]{true,false})
            {
                var frame=new PointerFrame {valid=true,down=true,owner=bar ? 0 : 1,
                    ray=Sight(bar ? Panel(member).position : Body(member.transform))};
                pointer.Step(frame);
                Expect(orders.Planning && Vector3.ProjectOnPlane(orders.DragAnchor-member.transform.position,board.up).magnitude<.002f,
                    "Capture "+member.name+" from "+(bar?"bar":"body"));
                frame.ray=away;
                frame.hand=board.up*.075f;
                pointer.Step(frame);
                pointer.Step(frame);
                Expect(!marker.gameObject.activeSelf,"Lifting the hand cannot move a unit");
                frame.hand+=board.right*.036f;
                pointer.Step(frame);
                pointer.Step(frame);
                var preview=marker.position;
                Expect(marker.gameObject.activeSelf && Vector3.ProjectOnPlane(preview-member.transform.position-board.right*.036f,board.up).magnitude<.003f,
                    "36 mm from feet regardless of grab height: "+member.name);
                var head=eye.transform.position;
                eye.transform.position+=board.right*.055f;
                pointer.Step(frame);
                eye.transform.position=head;
                Expect(Vector3.Distance(preview,marker.position)<.001f,"Head motion moved the preview");
                frame.valid=false;
                frame.awaitingHand=true;
                pointer.Step(frame);
                frame.awaitingHand=false;
                frame.valid=true;
                frame.hand+=Vector3.forward*.06f;
                pointer.Step(frame);
                Expect(orders.Planning && Vector3.Distance(preview,marker.position)<.001f,"Tracking recovery jumped");
                frame.valid=false;
                pointer.Step(frame);
                Expect(received==0 && !orders.Planning && Mathf.Approximately(Time.timeScale,1f),"Tracking loss left slow motion active");
            }
        }
        var mage=fireCaster.GetComponent<UnitHealth>();
        // Simulate a small saccade off the visible bar just as thumb and index meet.
        var panel=Panel(mage);
        Look(panel.position);
        var justOutside=Sight(panel.position+panel.right*.028f);
        Debug.Log($"BATTLEHEART_GAZE_TEST drift={Vector3.Angle(Sight(panel.position).direction,justOutside.direction):F2} hit={(Physics.Raycast(justOutside,out var outside) ? outside.collider.name : "none")}");
        pointer.Step(new PointerFrame { valid=true,down=true,owner=0,ray=justOutside });
        Expect(orders.Planning && Vector3.ProjectOnPlane(orders.DragAnchor-mage.transform.position,board.up).magnitude<.002f,
            "Small gaze drift during pinch should retain the highlighted caster");
        pointer.Step(new PointerFrame { valid=true,owner=0,ray=away });
        Expect(orders.TapFeedbackHero==mage && received==0,"A noisy tap cannot move the mage");
        var input=new PointerFrame{valid=true,down=true,owner=0,ray=away};
        pointer.Step(input);
        Expect(!orders.Planning,"Empty pinch started an order");
        input.ray=Sight(Panel(mage).position);
        pointer.Step(input);
        Expect(orders.Planning,"A pinch slightly ahead of gaze was dropped");
        input.hand=board.right*.9f;
        pointer.Step(input);
        pointer.Step(input);
        input.down=false;
        pointer.Step(input);
        Expect(!orders.Planning && received==0 && Mathf.Approximately(Time.timeScale,1f),"Off-board drag must end cleanly");
        input=new PointerFrame{valid=true,down=true,owner=1,hasPinchPosition=true,ray=away,
            hand=mage.transform.position+board.up*.034f};
        pointer.Step(input);
        input.hand+=board.right*.082f+board.up*.033f;
        pointer.Step(input);
        pointer.Step(input);
        moveGoal=mage.transform.position+board.right*.082f;
        Expect(marker.gameObject.activeSelf && Vector3.ProjectOnPlane(marker.position-moveGoal,board.up).magnitude<.003f,
            "Near grab must stay one to one on a longer move");
        input.down=false;
        input.hand-=board.right*.09f;
        pointer.Step(input);
        Expect(received==1 && lastActor==mage.transform && !lastEnemy && !lastAlly,"Release must issue exactly one mage move");
        waitUntil=orders.BattleTime+3;
        phase=1;
    }

    // Drive the headset path through the same gaze and hand frames that the game consumes.
    static void CheckJungleHands()
    {
        var board=orders.Board;
        if (phase==0)
        {
            Expect(orders.Party.Length==4,"Four heroes enter the jungle");
            knight=orders.KnightHealth;
            display=board.GetComponentInChildren<PlazaHealthDisplay>();
            CheckSeatedPlacement();
            var grip=board.GetComponentInChildren<BattlefieldHandle>().transform;
            board.position+=eye.transform.position+Vector3.forward*.32f-Vector3.up*.29f-grip.position;
            eye.transform.rotation=Quaternion.Euler(23,0,0);
            Physics.SyncTransforms();
            display.Refresh(0);
            SaveFrame("Swan-Jungle-Seated");
            CheckHandle();
            CheckBars();
            foreach (var hero in orders.Party)
            {
                Tap(hero);
                var icon=Tap(hero,true);
                double now=Time.unscaledTimeAsDouble;
                icon.SetGazeFocus(true,now+1.95);
                Expect(!icon.Description.isActiveAndEnabled,"No card before two seconds");
                icon.SetGazeFocus(false,now+1.96);
                icon.SetGazeFocus(true,now+2);
                icon.SetGazeFocus(true,now+3.99);
                Expect(!icon.Description.isActiveAndEnabled,"Interrupted looks do not add together");
                icon.SetGazeFocus(true,now+4.01);
                Expect(icon.Description.isActiveAndEnabled,"Two seconds opens the card");
                display.Refresh(0);
                if (hero.TryGetComponent<SupportHero>(out var support) && support.Healer)
                    Expect(icon.Cooldown==18,"Group healing cooldown");
                var card=icon.Description.rectTransform;
                float width=card.TransformVector(Vector3.right*card.rect.width).magnitude;
                Expect(width>Vector3.Distance(card.position,eye.transform.position)*.32f,"Large seated skill description");
                Look(card.position);
                pointer.Step(new PointerFrame{valid=true,owner=0,down=true,pinchEdges=1,ray=Sight(card.position)});
                Look(card.position);
                Expect(icon.Description.isActiveAndEnabled && icon.Remaining==0,"Reading the description preserves focus without casting");
                if (hero==knight) SaveFrame("Swan-Skill-Readable");
            }
            waitUntil=orders.BattleTime+6f;
            phase=1;
            return;
        }
        if (phase==1)
        {
            rangeEnemy=board.GetComponentsInChildren<SkeletonTarget>().FirstOrDefault(e=>e.Alive);
            Expect(orders.BattleTime<waitUntil,"First jungle enemy arrives on schedule");
            if (!rangeEnemy) return;
            enemyHp=rangeEnemy.GetComponent<UnitHealth>().Current;
            SaveFrame("Swan-Jungle-Wave");
            var supports=orders.Party.Select(u=>u.GetComponent<SupportHero>()).Where(s=>s).ToArray();
            healer=supports.Single(s=>s.Healer);
            archer=supports.Single(s=>!s.Healer && !s.FireMage);
            var mage=supports.Single(s=>s.FireMage);
            board.Find("Greater firebolt").gameObject.AddComponent<SwanShotProbe>().launched=()=>magePowerReleased=true;
            board.Find("Mage firebolt").gameObject.AddComponent<SwanShotProbe>().launched=()=>mageBoltReleased=true;
            Drag(knight.transform,ReachableOffset(knight.transform,3.5f));
            Expect(received==1 && !lastEnemy && !lastAlly && !orders.Planning,"Jungle knight moves on ground");
            knight.TakeOneHit();
            Drag(healer.transform,Panel(knight).position);
            Expect(received==2 && lastAlly==knight && lastActor==healer.transform,"Mounted healer targets the knight");
            foreach (var attacker in new[]{archer,mage})
            {
                int before=received;
                Drag(attacker.transform,Body(rangeEnemy.transform));
                Expect(received==before+1 && lastEnemy==rangeEnemy && lastActor==attacker.transform,
                    "Attack by "+attacker.name);
                var icon=Panel(attacker.GetComponent<UnitHealth>()).GetComponentInChildren<HeroSkillIcon>();
                PinchIcon(icon);
                Expect(!icon.Description.isActiveAndEnabled && !icon.transform.Find("Seconds").GetComponent<UnityEngine.UI.Text>().enabled,
                    "Immediate cast leaves the view clear");
                Expect(Math.Abs(icon.Remaining-(attacker.FireMage ? 15 : 12))<.001,"Skill pinch after target assignment: "+attacker.name+" "+icon.Remaining);
            }
            held=new PointerFrame {owner=-1,ray=Sight(eye.transform.position+Vector3.up),palmMenu=true,
                spellPalm=eye.transform.position+new Vector3(-.14f,-.18f,.37f)};
            pointer.Step(held);
            holdStarted=Time.unscaledTimeAsDouble;
            phase=2;
            return;
        }
        if (phase==6)
        {
            Expect(orders.BattleTime<waitUntil,"Timed out waiting for the first jungle hit");
            if (rangeEnemy && rangeEnemy.GetComponent<UnitHealth>().Current>=enemyHp) return;
            CheckSpellMesh(knight.transform,PlayerSpell.Ward);
            Expect(knight.GetComponentsInChildren<SpellEffect>().Any(f=>f.name=="Fog_speedFast" &&
                f.GetComponentsInChildren<ParticleSystem>().Any(ps=>ps.IsAlive())) &&
                !knight.GetComponentsInChildren<SpellAccent>().Any(f=>f.name=="Rally accent"),"Only the original attack buff particles play");
            // The crossbow and palm spell can hit before the staff reaches its peak.
            if (!magePowerReleased || board.Find("Greater firebolt").gameObject.activeSelf) return;
            Expect(board.Find("Pyroblast impact").gameObject.activeSelf,"Fireburst finishes even if the other attacker got the kill");
            var mage=orders.Party.Single(u=>u.TryGetComponent<SupportHero>(out var s) && s.FireMage);
            var bear=PlaceTauntEnemy(6f,0);
            Issue(mage.transform,bear.transform.position,bear);
            healer.ReceiveDamage(100);
            waitUntil=orders.BattleTime+7;
            phase=7;
            return;
        }
        if (phase==7)
        {
            Expect(orders.BattleTime<waitUntil,"Timed out checking recovery and effect expiry");
            var mage=orders.Party.Single(u=>u.TryGetComponent<SupportHero>(out var s) && s.FireMage);
            var state=mage.GetComponent<Animator>().GetCurrentAnimatorStateInfo(0);
            Expect(!state.IsName("Base Layer.Action") || state.normalizedTime<.44f,"Mage skips the recoil after firing");
            if (!mageBoltReleased || knight.Shielded || knight.Inspired || orders.BattleTime<waitUntil-5.7f) return;
            Expect(!knight.GetComponentInChildren<SpellAccent>(),"Shield and rally expire with their buffs");
            var origin=healer.transform.InverseTransformPoint(healer.transform.Find("bones/bones2").position);
            Expect(!healer.Alive && origin.y>.2f && origin.y<.55f,"Fallen mount stays above ground");
            SaveFrame("Swan-Jungle-Fallen");
            Debug.Log("BATTLEHEART_JUNGLE_FX_OK rider landing, mage and empowered shot, spell visuals, buff expiry");
            Debug.Log("BATTLEHEART_JUNGLE_HANDS_OK seated, grip, four heroes, first wave, ground, attack, damage, heal, palm spells, release and tracking gap");
            Finish(0);
            return;
        }
        if (Time.unscaledTimeAsDouble-holdStarted<.15) return;
        pointer.Step(held);
        var menu=eye.transform.Find("Palm spells");
        Expect(menu.gameObject.activeInHierarchy,"Open palm shows the spell menu");
        if (phase==2) SaveFrame("Swan-Jungle-Palm");
        // Casting closes the menu. Let each new open palm pass its dwell time.
        if (phase<=4)
        {
            var spell=(PlayerSpell)(phase-2);
            var hand=held;
            hand.valid=hand.down=hand.rightPinchTracked=true;
            hand.owner=1;
            hand.pinches=hand.pinchEdges=2;
            hand.rightHand=menu.Find(spell.ToString()).position;
            pointer.Step(hand);
            hand.pinchEdges=0;
            var target=spell==PlayerSpell.Flame ? rangeEnemy.transform : knight.transform;
            hand.rightHand=target.position+Vector3.up*.18f;
            pointer.Step(hand);
            var area=board.Find("Player spell ground/Aim radius").GetComponent<UnityEngine.UI.Image>();
            Expect(area.enabled && !orders.Planning,"Pinch and drag projects "+spell+" onto the jungle");
            if (spell==PlayerSpell.Ward)
            {
                SaveFrame("Swan-Jungle-Ward");
                pointer.Step(new PointerFrame { owner=1,awaitingHand=true });
                Expect(area.enabled,"A brief hand tracking gap preserves the visible spell preview");
                pointer.Step(hand);
            }
            hand.pinches=0;
            hand.down=false;
            if (spell!=PlayerSpell.Rally)
            {
                hand.rightPinchTracked=false;
                hand.rightAimTracked=true;
            }
            hand.rightHand+=Vector3.right*.25f;
            pointer.Step(hand);
            Expect(!area.enabled && received==4,"Spells cannot issue a hero order");
            if (spell==PlayerSpell.Ward) Expect(knight.Shielded,"Release applies the shield at the last preview");
            if (spell==PlayerSpell.Rally) Expect(knight.Inspired,"Release inspires the previewed hero");
            if (spell==PlayerSpell.Flame)
            {
                var rain=board.Find("Player meteor rain");
                Expect(rain && rain.gameObject.activeSelf,"Fire rain started");
                CheckRainMaterials(rain);
                CheckSpellMesh(board,PlayerSpell.Flame);
            }
            pointer.Step(held);
            holdStarted=Time.unscaledTimeAsDouble;
            phase++;
            return;
        }
        Look(eye.transform.position+Vector3.up);
        Expect(!menu.gameObject.activeSelf,"Closing the palm dismisses the spell menu");
        waitUntil=orders.BattleTime+4f;
        phase=6;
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
    static Vector3 RemoteDrag(Transform actor,Vector3 target)
    {
        Vector3 displacement=Vector3.ProjectOnPlane(target-actor.position,orders.Board.up);
        float distance=displacement.magnitude;
        return distance<=.045f ? displacement : displacement.normalized*(.045f+(distance-.045f)/1.65f);
    }
    static void Drag(Transform actor,Vector3 target,bool loseTracking=false,Transform startOn=null)
    {
        Physics.SyncTransforms();
        Vector3 start=startOn ? startOn.position : Body(actor);
        var frame=new PointerFrame { valid=true, down=true, owner=0, ray=Sight(start) };
        pointer.Step(frame);
        frame.hand=RemoteDrag(actor,target);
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
    // Run the real encounter at a fixed step. No kills, time skips or health edits.
    static SkeletonTarget[] roster, actors;
    static bool[] seen;
    static float startTime, nextDecision;
    static int entries, peak;
    static int bossStage, reinforcements;
    static SkeletonTarget[] pack;
    static bool[] wolfActive;
    static bool wardCast;
    static PlayerSpell pendingSpell;
    static Vector3 spellTarget;
    static readonly double[] nextPalm=new double[3];
    static SkeletonTarget lastFocus;
    static string TeamHealth() => string.Join("/",orders.Party.Select(p=>p.Current.ToString("0.##")));
    static void CheckEncounter(bool tactics)
    {
        var encounter=orders.GetComponent<PlazaEncounter>();
        var menu=encounter.Banner;
        var boss=encounter.Boss;
        if (phase==0)
        {
            Time.captureDeltaTime=1f/60f;
            if (!menu || !menu.Interactive) return;
            display=orders.Board.GetComponentInChildren<PlazaHealthDisplay>();
            knight=orders.KnightHealth;
            var supports=orders.Party.Select(p=>p.GetComponent<SupportHero>()).Where(s=>s).ToArray();
            healer=supports.Single(s=>s.Healer);
            archer=supports.Single(s=>!s.Healer && !s.FireMage);
            fireCaster=supports.Single(s=>s.FireMage);
            actors=orders.Board.GetComponentsInChildren<SkeletonTarget>(true);
            var waves=new SerializedObject(orders.GetComponent<PlazaEncounter>()).FindProperty("waves");
            var scheduled=new System.Collections.Generic.HashSet<SkeletonTarget>();
            for (int w=0;w<waves.arraySize;w++)
            {
                var arrivals=waves.GetArrayElementAtIndex(w).FindPropertyRelative("arrivals");
                for(int a=0;a<arrivals.arraySize;a++)
                {
                    var item=arrivals.GetArrayElementAtIndex(a);
                    var enemy=(SkeletonTarget)item.FindPropertyRelative("enemy").objectReferenceValue;
                    Expect(enemy && scheduled.Add(enemy),"Missing or repeated enemy in wave "+(w+1));
                    Expect(orders.Surface(item.FindPropertyRelative("entrance").vector3Value,out _),"Off-board entrance "+enemy.name);
                }
            }
            Expect(boss && scheduled.Count==16 && scheduled.IsSubsetOf(actors),"All 16 enemies must be scheduled once");
            roster=actors.Where(scheduled.Contains).ToArray();
            seen=new bool[roster.Length];
            pack=actors.Where(e=>!scheduled.Contains(e) && !e.Dragon).ToArray();
            Expect(pack.Length==3 && pack.All(e=>e.Style==SkeletonTarget.AttackStyle.WolfBite),"Boss wolf pool");
            wolfActive=new bool[pack.Length];
            var level=(BattleDifficulty)SessionState.GetInt(Key+".Level",(int)BattleDifficulty.Medium);
            if (menu.Selection!=level) ChooseLevel(menu,level);
            Debug.Log("FLOW_ROSTER level="+level+" baseHp="+scheduled.Sum(e=>e.GetComponent<UnitHealth>().Maximum));
            ConfirmBanner(menu,false);
            startTime=orders.BattleTime;
            phase=1;
            return;
        }
        float time=orders.BattleTime-startTime;
        if (entries==0 && !orders.EntryLocked)
        {
            var level=(BattleDifficulty)SessionState.GetInt(Key+".Level",(int)BattleDifficulty.Medium);
            float expected=level==BattleDifficulty.Hard ? 1.25f : level==BattleDifficulty.Easy ? .8f : 1f;
            Expect(orders.EnemyPower==expected && boss.Life.CapacityScale==expected &&
                roster.All(e=>e.GetComponent<UnitHealth>().CapacityScale==expected),
                "Difficulty applies to all enemy health and attack");
            Expect(orders.Party.All(p=>p.CapacityScale==1f),"Hero health remains unchanged");
        }
        Expect(time<240,"Battle stalled at "+entries+" enemies, HP "+TeamHealth());
        int active=0;
        SkeletonTarget flank=null;
        for(int i=0;i<roster.Length;i++)
        {
            var e=roster[i];
            if(!e || !e.gameObject.activeInHierarchy || !e.Alive) continue;
            if (!seen[i])
            {
                seen[i]=true;
                Debug.Log($"FLOW_ENTRY {++entries} {time:F2} {e.name} target={e.AttackTarget(orders)?.name} hp={TeamHealth()}");
            }
            if(e.Style==SkeletonTarget.AttackStyle.Pounce ||
                (!flank && (e.Style==SkeletonTarget.AttackStyle.WolfBite || e.Style==SkeletonTarget.AttackStyle.FlailPair)))
                flank=e;
            active++;
        }
        peak=Mathf.Max(peak,active);
        Expect(peak<=3,"More than three threats at once");
        if(boss.Started)
        {
            if(bossStage!=boss.Stage)
            {
                bossStage=boss.Stage;
                Debug.Log($"FLOW_BOSS stage={bossStage} time={time:F2} health={boss.Life.Current} hp={TeamHealth()}");
            }
            if(boss.Targetable) active++;
            for(int i=0;i<pack.Length;i++)
            {
                bool alive=pack[i].Alive;
                if(alive && !wolfActive[i])
                {
                    reinforcements++;
                    Expect(pack[i].GetComponent<UnitHealth>().CapacityScale==orders.EnemyPower,"Wolf difficulty");
                    Debug.Log($"FLOW_WOLF {reinforcements} time={time:F2} hp={TeamHealth()}");
                }
                wolfActive[i]=alive;
                if(alive) active++;
            }
        }
        if(menu && menu.Interactive)
        {
            bool win=menu.transform.Find("Victory");
            Debug.Log($"FLOW_RESULT tactics={tactics} ward={wardCast} win={win} time={time:F2} entries={entries} peak={peak} hp={TeamHealth()} boss={boss.Life.Current} wolves={reinforcements}");
            Expect(win ? entries==16 && active==0 && !boss.Life.Alive && !boss.HasAdds : orders.Party.All(p=>!p.Alive),"Unexpected end condition");
            Expect(!SessionState.GetBool(Key+".Ward",false) || wardCast,"Ward not exercised");
            Finish(0);
            return;
        }
        if(!tactics || orders.EntryLocked) return;
        if(phase==2)
        {
            if(Time.unscaledTimeAsDouble-holdStarted<.16) return;
            pointer.Step(held);
            var hand=held;
            hand.valid=hand.down=hand.rightPinchTracked=true;
            hand.owner=1;
            hand.pinches=hand.pinchEdges=2;
            hand.rightHand=eye.transform.Find("Palm spells/"+pendingSpell).position;
            pointer.Step(hand);
            hand.pinchEdges=0;
            hand.rightHand=spellTarget+orders.Board.up*.18f;
            pointer.Step(hand);
            hand.pinches=0;
            hand.down=false;
            pointer.Step(hand);
            if (pendingSpell==PlayerSpell.Ward)
            {
                Expect(knight.Shielded,"Palm ward reached the knight");
                wardCast=true;
            }
            nextPalm[(int)pendingSpell]=Time.timeAsDouble+orders.Cooldowns.Palm(pendingSpell);
            Look(eye.transform.position+Vector3.up);
            phase=1;
            return;
        }
        if(time<nextDecision) return;
        bool spells=SessionState.GetBool(Key+".Spells",false);
        nextDecision=time+(spells && entries>=13 ? .75f : 1.2f);
        bool CastPalm(PlayerSpell spell,Vector3 target)
        {
            if (Time.timeAsDouble<nextPalm[(int)spell]) return false;
            pendingSpell=spell;
            spellTarget=target;
            held=new PointerFrame {owner=-1,ray=Sight(eye.transform.position+Vector3.up),palmMenu=true,
                spellPalm=eye.transform.position+new Vector3(-.14f,-.18f,.37f)};
            pointer.Step(held);
            holdStarted=Time.unscaledTimeAsDouble;
            phase=2;
            return true;
        }
        if(SessionState.GetBool(Key+".Ward",false) && !wardCast && entries>=15 && knight.Alive &&
            (knight.Current<=knight.Maximum*.5f || entries==16) && CastPalm(PlayerSpell.Ward,knight.transform.position)) return;
        bool Use(UnitHealth owner)
        {
            if(!owner.Alive) return false;
            var icon=Panel(owner).GetComponentInChildren<HeroSkillIcon>(true);
            if(icon.Remaining>0) return false;
            icon.Use();
            return icon.Remaining>0;
        }
        if(orders.Party.Where(p=>p.Alive).Sum(p=>p.Maximum-p.Current)>=4*orders.Combat.heal && Use(healer.GetComponent<UnitHealth>())) return;
        if(flank && lastFocus!=flank && archer.Alive)
        {
            Issue(archer.transform,flank.transform.position,flank);
            lastFocus=flank;
            return;
        }
        // Save palm spells for the last wave. Shield the tank when the bear arrives.
        if (spells && active>0 && entries>=13)
        {
            var ranged=(archer.transform.position+fireCaster.transform.position)*.5f;
            if (entries>=14 && knight.Alive && CastPalm(PlayerSpell.Ward,knight.transform.position)) return;
            if (archer.Alive && CastPalm(PlayerSpell.Rally,ranged)) return;
            if (active>=2)
            {
                var center=Vector3.zero;
                    foreach (var e in actors) if (e && e.Alive) center+=e.transform.position;
                if (CastPalm(PlayerSpell.Flame,center/active)) return;
            }
        }
        if(active>=2 && Use(knight)) return;
        if(active>0 && entries>=3 && fireCaster.CanUsePowerShot && Use(fireCaster.GetComponent<UnitHealth>())) return;
        if(active>0 && entries>=2 && archer.CanUsePowerShot) Use(archer.GetComponent<UnitHealth>());
    }

    static void Finish(int code)
    {
        SessionState.EraseInt(Key+".Level");
        SessionState.SetBool(Key+".Spells",false);
        SessionState.SetBool(Key+".Auto",false);
        SessionState.SetBool(Key+".Tactics",false);
        SessionState.SetBool(Key+".Ward",false);
        SessionState.SetBool(Key,false);
        SessionState.SetBool(Key + ".Taunt",false);
        SessionState.SetBool(Key + ".Handle",false);
        SessionState.SetBool(Key + ".Hands",false);
        SessionState.SetBool(Key + ".Orders",false);
        SessionState.SetBool(Key + ".Fire",false);
        SessionState.SetBool(Key + ".Banner",false);
        SessionState.SetBool(Key + ".Rokid",false);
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

