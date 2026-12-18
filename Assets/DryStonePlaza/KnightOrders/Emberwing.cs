using UnityEngine;

namespace Battleheart
{
    internal sealed class Emberwing : MonoBehaviour
    {
        internal enum Phase { Approach, Entrance, Ready, Breath, Rise, Hover, Traverse, Volley, Descent, Recover, Roar, Fallen }
        internal Phase State { get; private set; }
        internal int Stage { get; private set; } = 1;
        internal bool Targetable => State != Phase.Approach && State != Phase.Entrance && State != Phase.Fallen;
        internal bool Airborne => State==Phase.Rise || State==Phase.Hover || State==Phase.Traverse ||
            State==Phase.Volley || (State==Phase.Descent && !hit);
        internal UnitHealth Life { get; private set; }
        internal bool Started { get; private set; }
        internal const float Takeoff=.65f,Return=.30f;
        const float Reach=8.7f, HalfAngle=27f, Meteor=1.68f, Slam=3.45f, Dread=5.55f;
        const float BreathTime=1.55f, DropTime=1.85f, SlamTime=1.78f, RoarTime=1.48f, Altitude=2.15f;
        const float EntryTime=5f, Glide=1.63f;
        KnightOrders orders;
        Transform board, jaw;
        Animator rig;
        CapsuleCollider capsule;
        SkeletonTarget actor;
        Vector3 nest,from,heading,destination;
        float age,delay,ceiling,nextRoar,side;
        bool hit;
        int salvo,perch,count,launched;
        float launchTime;
        readonly float[] firedAt=new float[3];
        readonly Vector3[] handles=new Vector3[3];
        readonly Vector3[] marks=new Vector3[3],origins=new Vector3[3];
        readonly DragonWarning[] warnings=new DragonWarning[3];
        readonly SpellEffect[] bolts=new SpellEffect[3],bursts=new SpellEffect[3];
        readonly ParticleSystem[] fire=new ParticleSystem[3];
        ParticleSystem ignition;
        bool breathing;
        readonly ParticleSystem[] wakes=new ParticleSystem[3];
        SpellEffect wind;

        internal static Emberwing Prepare(KnightOrders orders)
        {
            var go=Instantiate(Resources.Load<GameObject>("Emberwing"),orders.Board,false);
            go.name="烬翼";
            go.SetActive(false);
            var boss=go.AddComponent<Emberwing>();
            boss.board=orders.Board;
            boss.orders=orders;
            boss.actor=go.GetComponent<SkeletonTarget>();
            boss.Life=go.GetComponent<UnitHealth>();
            boss.rig=go.GetComponent<Animator>();
            boss.capsule=go.GetComponent<CapsuleCollider>();
            boss.ceiling=boss.capsule.center.y;
            boss.actor.Dragon=boss;
            orders.RegisterEnemy(boss.actor);
            foreach(var bone in go.GetComponentsInChildren<Transform>(true))
                if(bone.name=="jaw")boss.jaw=bone;
            return boss;
        }
        static Vector3 Flat(Vector3 p){p.y=0;return p;}
        Vector3 Local(Transform t)=>board.InverseTransformPoint(t.position);
        Vector3 Ground(Vector3 pos)=>orders.Surface(pos,out var p)?p:Flat(pos);
        Vector3 Aim()
        {
            int i=actor.Taunted && !Airborne ? 0 : orders.ClosestParty(nest);
            if(i<0)return heading;
            var d=Flat(Local(orders.Party[i].transform)-nest);
            return d.sqrMagnitude>.01f?d.normalized:heading;
        }
        internal void Arrive()
        {
            Started=true;
            foreach(var h in orders.Party)if(h.Alive && h.Current<h.Maximum)h.Heal(orders.Combat.arrivalHeal);
            float best=-1;
            foreach(var p in new[]{new Vector3(4.75f,0,1.50f),new Vector3(-4.75f,0,.12f)}){
                float nearest=100;
                foreach(var h in orders.Party)if(h.Alive)nearest=Mathf.Min(nearest,Flat(Local(h.transform)-p).sqrMagnitude);
                float score=Mathf.Min(nearest,14f)+(p.x>0?6f:0);
                if(score>best){nest=Ground(p);best=score;}
            }
            side=Mathf.Sign(nest.x);
            heading=-Flat(nest).normalized;
            BuildRoute();
            Inbound();
            capsule.enabled=false;
            gameObject.SetActive(true);
            Life.SetDragonPulse();
            orders.Sound.StartBoss();
            orders.Sound.At(BattleCue.DragonCry,transform.position,1.28f);
            var trail=Resources.Load<GameObject>("CombatVfx/MageFireboltWake");
            wind=SpellEffect.Create(board,"Par_TornadoOneShotSmall","Wing downwash",.88f);
            SetSpeed(wind,1.5f);
            var torch=Resources.Load<GameObject>("CombatVfx/FlameThrower").GetComponent<ParticleSystem>();
            for(int i=0;i<3;i++){
                warnings[i]=DragonWarning.Create(orders);
                var wake=wakes[i]=Instantiate(trail,board,false).GetComponent<ParticleSystem>();
                wake.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
                wake.transform.localScale=Vector3.one*1.03f;
                foreach(var emitter in wake.GetComponentsInChildren<ParticleSystem>(true)){
                    var main=emitter.main;
                    main.scalingMode=ParticleSystemScalingMode.Hierarchy;
                    main.customSimulationSpace=board;
                    main.simulationSpace=ParticleSystemSimulationSpace.Custom;
                    main.startDelay=.055f;
                }
                bolts[i]=SpellEffect.Create(board,"vfx_Projectile_Fireball03_Orange","Skyfire",.76f);
                bursts[i]=SpellEffect.Create(board,"Par_FireExplosion3_Explosion","Firefall",.39f);
                SetSpeed(bursts[i],1f);
                fire[i]=CreateJet(torch,i==1);
            }
            // This short inner flame fills the gap between the lips and the
            // fast-moving part of the plume during each change of head angle.
            ignition=CreateJet(torch,true);
            ignition.name="Breath ignition";
            foreach(Transform child in ignition.transform)child.gameObject.SetActive(false);
            var hot=ignition.main;
            hot.startSpeed=5.5f;
            hot.startSize3D=false;
            hot.startSize=.42f;
            ignition.GetComponent<ParticleSystemRenderer>().renderMode=ParticleSystemRenderMode.Billboard;
            hot.startLifetime=.105f;
            var size=ignition.sizeOverLifetime;
            size.enabled=false;
            Switch(Phase.Approach);
            rig.Play("Base Layer.Fly",0,0);rig.Update(0);
        }
        static void SetSpeed(SpellEffect effect,float speed)
        {
            foreach(var system in effect.GetComponentsInChildren<ParticleSystem>(true)){
                var main=system.main;
                main.simulationSpeed=speed;
                // Gravity in Unity is in metres. Match the miniature scale of these emitters.
                main.gravityModifierMultiplier*=effect.transform.lossyScale.y;
            }
        }
        void Switch(Phase state,string clip=null)
        {
            State=state;age=0;hit=false;
            if(clip!=null)rig.CrossFadeInFixedTime("Base Layer."+clip,.095f,0,0f);
        }
        void Face(Vector3 direction,float dt)
        {
            transform.localRotation=Quaternion.RotateTowards(transform.localRotation,Quaternion.LookRotation(direction),dt*300);
        }
        void Mark(int i,Vector3 at,float radius,bool cone=false,bool fear=false)
        {
            marks[i]=at;
            warnings[i].Show(at,heading,radius,cone?HalfAngle:180,fear);
        }
        void Warn()=>orders.Sound.At(BattleCue.DragonTell,transform.position,.87f);

        // Distances are in board space. The entrance runs along the front edge,
        // loops behind the party and flares into the landing animation.
        const int Steps=32;
        readonly Vector3[] arc=new Vector3[Steps*5+1];
        readonly float[] distance=new float[Steps*5+1];

        void BuildRoute()
        {
            int index=0;
            void Curve(Vector3 a,Vector3 b,Vector3 end)
            {
                var start=arc[index];
                for(int i=1;i<=Steps;i++){
                    float t=(float)i/Steps,u=1-t;
                    index++;
                    arc[index]=u*u*u*start + 3*u*u*t*a + 3*u*t*t*b + t*t*t*end;
                    distance[index]=distance[index-1]+Vector3.Distance(arc[index-1],arc[index]);
                }
            }
            arc[0]=new Vector3(18,2.3f,-1.25f);
            Curve(new(10,2f,-2.7f),new(3,1.86f,-3.7f),new(-1,1.86f,-3.7f));
            Curve(new(-4.4f,1.86f,-3.7f),new(-7,1.68f,-2.3f),new(-7,1.5f,0));
            Curve(new(-7,1.32f,2.3f),new(-4.4f,1.12f,3.65f),new(-1,1.12f,3.65f));
            var landing=new Vector3(nest.x*side,nest.y,nest.z);
            float turn=landing.z+1.65f;
            Curve(new(2.4f,1.12f,3.65f),new(7.7f,1.1f,turn+2),new(7.7f,.88f,turn));
            Curve(new(7.7f,.66f,turn-1.28f),landing+new Vector3(1.46f,.24f,.22f),landing);
        }

        Vector3 PointAt(float s)
        {
            int low=0,high=arc.Length-1;
            while(high-low>1){
                int mid=(low+high)/2;
                if(distance[mid]<s)low=mid;else high=mid;
            }
            var p=Vector3.Lerp(arc[low],arc[high],Mathf.InverseLerp(distance[low],distance[high],s));
            p.x*=side;
            return p;
        }

        void Inbound()
        {
            // Integral of smoothstep: ease out of the dive, cruise, brake once.
            const float dive=1.3f,bonus=.64f,brake=1.62f;
            float approach=Mathf.Clamp(age,0,EntryTime);
            float fast=Mathf.Clamp01(approach/dive);
            float slow=Mathf.Clamp01((approach-EntryTime+brake)/brake);
            float integral(float t)=>t*t*t*(1-.5f*t);
            float length=distance[distance.Length-1];
            float progress=approach+bonus*dive*(fast-integral(fast))-brake*integral(slow);
            float s=length*progress/(EntryTime+.5f*(bonus*dive-brake));
            Vector3 point=PointAt(s);
            var course=Flat(PointAt(s+.9f)-PointAt(s-.45f));
            var incoming=Flat(point-PointAt(s-1.65f));
            var outgoing=Flat(PointAt(s+1.65f)-point);
            float ease=Mathf.SmoothStep(0,1,slow);
            float bank=Mathf.Clamp(-Vector3.SignedAngle(incoming,outgoing,Vector3.up)*.67f,-23f,23f)*(1-ease);
            var yaw=Quaternion.Slerp(Quaternion.LookRotation(course),Quaternion.LookRotation(heading),ease);
            var rot=yaw*Quaternion.AngleAxis(bank,Vector3.forward);
            // The flight clip carries the body above its root. Roll about the chest.
            var pivot=Vector3.up*4.3f;
            transform.SetLocalPositionAndRotation(point+pivot-rot*pivot,rot);
        }

        void Breath()
        {
            heading=Aim();
            Switch(Phase.Breath,"Attack_ground");
            Mark(0,nest,Reach,true);Warn();
        }
        // The jaw moves only the source. Once born, flame, smoke and embers travel
        // in board space, even while the dragon lifts its head or the table is moved.
        ParticleSystem CreateJet(ParticleSystem prefab,bool core)
        {
            var source=Instantiate(prefab,board,false);
            source.name=core?"Breath core":"Breath fringe";
            source.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
            source.transform.localScale=Vector3.one;
            foreach(var ps in source.GetComponentsInChildren<ParticleSystem>()){
                var main=ps.main;
                main.playOnAwake=false;
                main.simulationSpace=ParticleSystemSimulationSpace.Custom;
                main.customSimulationSpace=board;
                main.scalingMode=ParticleSystemScalingMode.Hierarchy;
                main.gravityModifier=0f;
                bool flame=ps==source,smoke=ps.name=="Smoke";
                var damping=ps.limitVelocityOverLifetime;
                damping.enabled=false;
                var shape=ps.shape;
                shape.radius=.08f;
                shape.angle=flame && core?5.5f:9f;
                var emission=ps.emission;
                if(flame){
                    main.startSize=core?1.55f:1.96f;
                    main.startLifetime=new ParticleSystem.MinMaxCurve(.44f,.52f);
                    main.startSpeed=new ParticleSystem.MinMaxCurve(11.5f,14.25f);
                    main.startColor=Color.white;
                    // A hot stream at the jaws cools to ember red as it clears the cone.
                    var heat=new Gradient();
                    heat.SetKeys(new[]{
                        new GradientColorKey(core?new Color(1,.87f,.48f):new Color(1,.67f,.24f),0),
                        new GradientColorKey(core?new Color(1,.71f,.23f):new Color(1,.43f,.12f),.4f),
                        new GradientColorKey(new Color(1,.32f,.08f),.78f),
                        new GradientColorKey(new Color(.8f,.14f,.035f),1)
                    },new[]{new GradientAlphaKey(1,0),new GradientAlphaKey(.84f,.52f),new GradientAlphaKey(0,1)});
                    var tint=ps.colorOverLifetime;
                    tint.enabled=true;
                    tint.color=heat;
                    var glow=new MaterialPropertyBlock();
                    glow.SetFloat("_AddIntensity",core?2.55f:1.62f);
                    ps.GetComponent<ParticleSystemRenderer>().SetPropertyBlock(glow);
                    emission.rateOverTime=core?146:94;
                }else{
                    main.startSize=smoke?1.45f:.25f;
                    main.startLifetime=new ParticleSystem.MinMaxCurve(.45f,.66f);
                    main.startSpeed=new ParticleSystem.MinMaxCurve(9f,13f);
                    emission.rateOverTime=smoke?(core?8:3):(core?48:25);
                }
            }
            return source;
        }
        // Midpoint of the lips, measured at the two centreline vertices on
        // Emberwing's head and jaw. The jaw transform alone is the hinge.
        Vector3 Mouth()
        {
            var upper=jaw.parent.TransformPoint(0,-.3332f,.6844f);
            var lower=jaw.TransformPoint(0,-.3211f,.4813f);
            return board.InverseTransformPoint((upper+lower)*.5f);
        }
        static readonly int Bite=Animator.StringToHash("Attack_ground");
        static readonly int Spit=Animator.StringToHash("Attack_fly");

        // Read the fully animated bones, after the Animator has evaluated this
        // frame. Measure signed opening so the head toss cannot trigger a cast.
        void LateUpdate()
        {
            if(!orders.enabled || (State!=Phase.Breath && State!=Phase.Volley)){
                StopBreath();
                return;
            }
            var pose=rig.IsInTransition(0)?rig.GetNextAnimatorStateInfo(0):rig.GetCurrentAnimatorStateInfo(0);
            float opening=Mathf.DeltaAngle(0,jaw.localEulerAngles.x);
            if(State==Phase.Volley){
                if(hit)return;
                if(pose.shortNameHash==Spit && opening>=30f){
                    if(launched==0)launchTime=age;
                    if(launched<count && age>=launchTime+.16f*launched){
                        Launch(launched);
                        launched++;
                    }
                }
                for(int i=0;i<launched;i++)Fly(i,Mathf.InverseLerp(firedAt[i],DropTime,age));
                return;
            }
            if(pose.shortNameHash!=Bite || opening<26f){
                StopBreath();
                return;
            }
            Vector3 mouth=Mouth();
            float sweep=3.3f*Mathf.Sin((age-1.1f)*6);
            for(int i=0;i<fire.Length;i++){
                var jet=fire[i];
                var ray=Quaternion.Euler(0,(i-1)*16.5f+sweep,0)*heading;
                var end=nest+ray*(i==1?8.15f:7.3f)+Vector3.up*.24f;
                jet.transform.SetLocalPositionAndRotation(mouth,Quaternion.LookRotation(end-mouth));
                if(!breathing)jet.Play(true);
            }
            ignition.transform.SetLocalPositionAndRotation(Vector3.Lerp(mouth,Local(jaw),.22f),fire[1].transform.localRotation);
            if(!breathing)ignition.Play(false);
            breathing=true;
        }
        void StopBreath()
        {
            if(!breathing)return;
            breathing=false;
            ignition.Stop(false,ParticleSystemStopBehavior.StopEmitting);
            foreach(var jet in fire)jet.Stop(true,ParticleSystemStopBehavior.StopEmitting);
        }
        void Volley()
        {
            count=0;
            for(int i=0;i<orders.Party.Length && count<2;i++){
                var h=orders.Party[(i+salvo)%orders.Party.Length];
                if(!h.Alive)continue;
                var p=Ground(Local(h.transform));
                bool distinct=true;
                for(int j=0;j<count;j++)if(Flat(p-marks[j]).sqrMagnitude<1.65f)distinct=false;
                if(distinct)Mark(count++,p,Meteor);
            }
            salvo++;
            launched=0;
            var center=count>1?(marks[0]+marks[1])*.5f:marks[0];
            var aim=Flat(center-nest);
            if(aim.sqrMagnitude>.01f)heading=aim.normalized;
            Switch(Phase.Volley);Warn();
        }
        void Launch(int i)
        {
            var mouth=origins[i]=Mouth();
            firedAt[i]=age;
            var forward=(mouth-Local(jaw)).normalized;
            // Leave the jaws in the direction of the muzzle, then fan out
            // toward the marked positions. Set the pose before warming any FX.
            var path=marks[i]-mouth;
            handles[i]=mouth+Vector3.Slerp(forward,path.normalized,.14f)*path.magnitude*.52f;
            Fly(i,0);
            bolts[i].Play(.016f);
            wakes[i].Play(true);
        }
        void Fly(int i,float t)
        {
            var a=Vector3.Lerp(origins[i],handles[i],t);
            var b=Vector3.Lerp(handles[i],marks[i],t);
            var bolt=bolts[i].transform;
            // The fireball fits the open jaws before it grows in flight.
            bolt.localScale=Vector3.one*Mathf.SmoothStep(.24f,.69f,(age-firedAt[i])/.22f);
            bolt.SetLocalPositionAndRotation(Vector3.Lerp(a,b,t),Quaternion.LookRotation(b-a));
            wakes[i].transform.SetPositionAndRotation(bolt.position,bolt.rotation);
        }
        void Burst(int i)
        {
            bolts[i].gameObject.SetActive(false);
            wakes[i].Stop(true,ParticleSystemStopBehavior.StopEmitting);
            bursts[i].Impact(board,board.TransformPoint(marks[i]+Vector3.up*.055f),board.up);
        }
        void Resolve(int n,float damage,bool fear=false)
        {
            for(int slot=0;slot<orders.Party.Length;slot++){
                var h=orders.Party[slot];
                if(!h.Alive)continue;
                for(int i=0;i<n;i++){
                    if(!warnings[i].Contains(Local(h.transform)))continue;
                    float dealt=damage*orders.EnemyPower;
                    if(fear)h.Frighten(nest,slot);
                    else if(h==orders.KnightHealth)orders.ReceiveDamage(dealt);
                    else if(h.TryGetComponent<SupportHero>(out var member))member.ReceiveDamage(dealt);
                    break;
                }
            }
            for(int i=0;i<n;i++)warnings[i].Hide();
            hit=true;
            if(!fear)orders.Sound.At(BattleCue.DragonImpact,board.TransformPoint(marks[0]),1.05f);
        }
        void Land()
        {
            transform.localPosition=nest;
            Resolve(1,orders.Combat.landing);
            wind.Impact(board,board.TransformPoint(nest+Vector3.up*.025f),board.up);
        }
        void Idle(float t){delay=t;Switch(Phase.Ready,"Idle");}
        // P2 only. Reserve the next reinforcement for a telegraphed entrance,
        // cancel that reservation at 30%, and leave existing wolves in play.
        readonly SkeletonTarget[] pack=new SkeletonTarget[3];
        SkeletonTarget incoming;
        SpellEffect gate;
        float spawnIn;
        int wave;
        internal bool HasAdds {
            get {foreach(var wolf in pack)if(wolf && wolf.Alive)return true;return false;}
        }
        internal void PreparePack(SkeletonTarget wolf,PlazaHealthDisplay hud)
        {
            for(int i=0;i<pack.Length;i++){
                var next=pack[i]=Instantiate(wolf,wolf.transform.parent,false);
                next.name="灰狼 "+(i+1);
                orders.RegisterEnemy(next);
                hud.RegisterReinforcement(next,wolf);
            }
        }
        void Reinforcements(float dt)
        {
            spawnIn-=dt;
            if(spawnIn>0)return;
            if(incoming){
                var point=Local(incoming.transform);
                int index=orders.ClosestParty(point);
                if(index<0)return;
                var dir=Flat(Local(orders.Party[index].transform)-point);
                if(dir.sqrMagnitude>.0001f)incoming.transform.localRotation=Quaternion.LookRotation(dir);
                incoming.Reinforce(index,orders.EnemyPower);
                orders.Sound.EnemyEntry(incoming.Style,incoming.transform.position);
                incoming=null;
                spawnIn=8.5f;
                return;
            }
            int active=0;
            foreach(var member in pack)if(member && member.Alive)active++;
            spawnIn=.4f;
            if(active>=2)return;
            foreach(var wolf in pack){
                if(!wolf || wolf.gameObject.activeSelf)continue;
                var point=Ground(new Vector3((wave++%2==0?1:-1)*6.5f,0,-.55f));
                incoming=wolf;
                incoming.transform.position=board.TransformPoint(point);
                if(!gate)gate=SpellEffect.Create(board,"Loot_drop","Pack arrival",.64f);
                gate.Impact(board,incoming.transform.position,board.up);
                spawnIn=.64f;
                break;
            }
        }
        void Soar()
        {
            Stage=2;
            spawnIn=1.65f;
            Switch(Phase.Rise,"Start_flying");
            orders.Sound.At(BattleCue.DragonCry,transform.position);
        }
        void ChangePerch()
        {
            from=transform.localPosition;
            Vector3 point=(perch++%4) switch {
                0=>new Vector3(-side*5.3f,0,.55f),
                1=>new Vector3(side*3.9f,0,-2.3f),
                2=>new Vector3(-side*3.55f,0,2.45f),
                _=>new Vector3(side*5.1f,0,1.0f)
            };
            nest=Ground(point);
            destination=nest+Vector3.up*Altitude;
            Switch(Phase.Traverse,"Fly");
        }
        void CrossBoard(float dt)
        {
            float t=Mathf.Clamp01(age/Glide);
            float arc=4*t*(1-t);
            var turn=Vector3.Cross(Vector3.up,Flat(destination-from).normalized);
            var bend=Vector3.up*.67f+turn*1.94f;
            transform.localPosition=Vector3.Lerp(from,destination,Mathf.SmoothStep(0,1,t))+arc*bend;
            if(t<.62f){
                var dir=Flat(destination-from+(1-2*t)*bend*4);
                var facing=Quaternion.LookRotation(dir)*Quaternion.AngleAxis(19*arc,Vector3.forward);
                transform.localRotation=Quaternion.RotateTowards(transform.localRotation,facing,dt*236);
            }
            else Face(Aim(),dt);
        }
        void Descend()
        {
            Stage=3;
            incoming=null;
            if(gate)gate.gameObject.SetActive(false);
            from=transform.localPosition;
            var flat=Flat(from);
            nest=Ground(new Vector3(Mathf.Clamp(flat.x,-4.25f,4.25f),0,Mathf.Clamp(flat.z,-1.3f,1.5f)));
            foreach(var area in warnings)area.Hide();
            Switch(Phase.Descent,"Fly");
            Mark(0,nest,Slam);Warn();
        }
        void Roar()
        {
            Switch(Phase.Roar,"Attack_ground");
            Mark(0,nest,Dread,false,true);
            Warn();
        }

        internal void Advance(float dt)
        {
            if (!Life.Alive || dt<=0)return;
            float ratio=Life.Current/Life.Maximum;
            if(Stage==2){
                if(ratio<=Return){
                    // A projectile already in flight resolves on its original mark.
                    if(State!=Phase.Volley || launched==0 || hit)Descend();
                }
                else Reinforcements(dt);
            }
            float old=age;age+=dt;
            bool cross(float t)=>old<t && age>=t;
            if(Stage==3)nextRoar-=dt;
            switch(State)
            {
                case Phase.Approach:
                    Inbound();
                    if(cross(EntryTime-1.76f)){Mark(0,nest,Slam);Warn();}
                    if(age>EntryTime-1.76f)warnings[0].Draw((age-EntryTime+1.76f)/2.28f);
                    if(age>=EntryTime){transform.localPosition=nest;Switch(Phase.Entrance,"Landing");}
                    break;
                case Phase.Entrance:
                    Face(Aim(),dt);
                    if(!hit)warnings[0].Draw((age+1.76f)/2.28f);
                    if(cross(.52f))Land();
                    if(age>=1.46f){capsule.enabled=true;Idle(.60f);}
                    break;
                case Phase.Ready:
                    Face(Aim(),dt);
                    if(Stage==1 && ratio<=Takeoff){Soar();break;}
                    if(age<delay)break;
                    if(Stage==3 && nextRoar<=0)Roar();
                    else Breath();
                    break;
                case Phase.Breath:
                    Face(heading,dt);
                    if(!hit)warnings[0].Draw(age/BreathTime);
                    if(cross(BreathTime))Resolve(1,orders.Combat.breath);
                    if(cross(2.22f))Resolve(1,orders.Combat.breath);
                    if(age>=3.18f)Idle(Stage==3?.68f:1.04f);
                    break;
                case Phase.Rise:
                    transform.localPosition=nest+Vector3.up*Mathf.SmoothStep(0,Altitude,(age-.32f)/1.51f);
                    if(age>=1.94f)ChangePerch();
                    break;
                case Phase.Traverse:
                    CrossBoard(dt);
                    if(age>=Glide){transform.localPosition=destination;Switch(Phase.Hover);}
                    break;
                case Phase.Hover:
                    Face(Aim(),dt);
                    if(age>=.38f)Volley();
                    break;
                case Phase.Volley:
                    if(age<.64f)Face(heading,dt);
                    if(cross(.64f))rig.CrossFadeInFixedTime("Base Layer.Attack_fly",.12f,0,0f);
                    if(cross(1.57f))rig.CrossFadeInFixedTime("Base Layer.Fly",.14f,0,0f);
                    if(!hit)for(int i=0;i<count;i++)warnings[i].Draw(age/DropTime);
                    if(cross(DropTime)){
                        for(int i=0;i<launched;i++)Burst(i);
                        for(int i=launched;i<count;i++)warnings[i].Hide();
                        if(launched>0)Resolve(launched,orders.Combat.volley);
                        else hit=true;
                    }
                    if(age>2.46f)ChangePerch();
                    break;
                case Phase.Descent:
                    Face(Aim(),dt);
                    transform.localPosition=Vector3.Lerp(from,nest,Mathf.SmoothStep(0,1,age/1.51f));
                    if(!hit)warnings[0].Draw(age/SlamTime);
                    if(cross(1.04f))rig.CrossFadeInFixedTime("Base Layer.Landing",.10f,0,0f);
                    if(cross(SlamTime))Land();
                    if(age>2.43f)Idle(.40f);
                    break;
                case Phase.Roar:
                    if(!hit)warnings[0].Draw(age/RoarTime);
                    if(cross(1.05f))orders.Sound.At(BattleCue.DragonCry,transform.position,1.34f);
                    if(cross(RoarTime)){
                        Resolve(1,0,true);
                        nextRoar=9.5f;
                    }
                    if(age>2.82f)Idle(.55f);
                    break;
            }
            float lift=State==Phase.Rise?Mathf.SmoothStep(0,1,(age-.24f)/.81f)
                    :State==Phase.Descent?Mathf.SmoothStep(1,0,(age-1.04f)/.74f):Airborne?1:0;
            capsule.center=Vector3.up*(ceiling+lift*2.95f/transform.localScale.y);
        }
        internal void StopAttacks()
        {
            StopBreath();
            if(gate)gate.gameObject.SetActive(false);
            foreach(var mark in warnings)if(mark)mark.Hide();
            foreach(var wake in wakes)if(wake)wake.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
            foreach(var shot in bolts)if(shot)shot.gameObject.SetActive(false);
        }
        internal void Fall()
        {
            StopAttacks();
            bool landing=Airborne;
            Switch(Phase.Fallen,landing?"Landing":"Death");
            if(landing)Invoke(nameof(FinishFall),.71f);
        }
        void FinishFall()=>rig.CrossFadeInFixedTime("Base Layer.Death",.11f,0,0f);
    }
}
