using System;
using UnityEngine;

namespace Battleheart
{
    // The ribbon and sparks share one skinned mesh. Its joints sample fixed
    // times along the travelled path, so the spatial renderer only has to
    // synchronize ordinary transforms, including after the projectile vanishes.
    public sealed class ProjectileTrail : MonoBehaviour
    {
        [SerializeField] PlazaHealthDisplay display;
        [SerializeField] Transform[] spine, silk, sparks;
        [SerializeField] float lifetime = .32f;
        struct Mark
        {
            public Vector3 center, thread, forward;
            public static Mark Blend(Mark a,Mark b,float t) => new Mark {
                center=Vector3.Lerp(a.center,b.center,t), thread=Vector3.Lerp(a.thread,b.thread,t),
                forward=Vector3.Lerp(a.forward,b.forward,t)
            };
        }
        struct Ember { public Vector3 origin, drift, forward; public double born; public float roll, size; }
        const double Interval=1.0/96.0;
        const int Capacity=64;
        readonly Mark[] history=new Mark[Capacity];
        Transform source;
        Ember[] embers;
        double startTime, lastTime, nextSpark;
        long lastIndex;
        int emitted;
        float phase, detailScale, activeLifetime;
        Mark last;
        bool Magic => silk.Length!=0;

        public void Begin(Transform projectile)
        {
            source=projectile;
            // Projectiles and trail pools live under the same tabletop. Measure
            // in its space so changing the MR table scale never doubles the effect.
            float modelScale=transform.InverseTransformVector(source.TransformVector(Vector3.right)).magnitude;
            detailScale=Magic ? 1f : Mathf.Sqrt(Mathf.Clamp(modelScale,.05f,1f));
            activeLifetime=lifetime*detailScale;
            foreach(var row in spine) row.localScale=new Vector3(detailScale,1f,1f);
            startTime=lastTime=display.Orders.BattleTimeAsDouble;
            lastIndex=0;
            phase=Mathf.Repeat(phase+2.4f,Mathf.PI*2f);
            last=history[0]=ReadSource(startTime);
            if(embers==null) embers=new Ember[sparks.Length];
            for(int i=0;i<embers.Length;i++) embers[i].born=double.NegativeInfinity;
            emitted=0;
            nextSpark=Time.timeAsDouble+.037;
            Draw(startTime,Time.timeAsDouble);
            gameObject.SetActive(true);
        }
        public void Finish()
        {
            if(!source)return;
            Record(display.Orders.BattleTimeAsDouble,true);
            source=null;
        }
        Mark ReadSource(double now,bool finished=false)
        {
            var rotation=Quaternion.Inverse(transform.rotation)*source.rotation;
            var forward=rotation*Vector3.forward;
            // Join the luminous nock during flight. The final sample closes the short
            // distance to the arrow point when the body disappears on impact.
            float attachment=Magic?.12f:(finished?0f:1.12f);
            var p=transform.InverseTransformPoint(source.TransformPoint(Vector3.back*attachment));
            float angle=phase+(float)(now-startTime)*18.5f;
            var orbit=new Vector3(Mathf.Cos(angle),Mathf.Sin(angle),0f)*.17f;
            return new Mark{center=p,thread=p+rotation*orbit,forward=forward};
        }
        void Record(double now,bool finished=false)
        {
            var current=ReadSource(now,finished);
            long index=(long)Math.Floor((now-startTime)/Interval);
            // A suspended frame cannot require more than the visible history.
            long first=Math.Max(lastIndex+1,index-Capacity+1);
            for(long i=first;i<=index;i++)
            {
                double time=startTime+i*Interval;
                float t=(float)((time-lastTime)/Math.Max(.0000001,now-lastTime));
                history[(int)(i%Capacity)]=Mark.Blend(last,current,t);
            }
            lastIndex=index;last=current;lastTime=now;
        }

        void EmitSparks(double pathTime,double effectTime,bool paused)
        {
            double cadence=Magic?.060:.041;
            nextSpark=Math.Max(nextSpark,effectTime-activeLifetime);
            while(nextSpark<=effectTime)
            {
                // In planning mode, emit along the visible, stationary ribbon.
                double tail=Math.Max(startTime,pathTime-activeLifetime);
                double stamp=paused ? tail+(lastTime-tail)*Mathf.Repeat(emitted*.618f,1f)
                    : Math.Clamp(pathTime-(effectTime-nextSpark),tail,lastTime);
                var sample=Sample(stamp);
                int slot=emitted++%embers.Length;
                float angle=phase+emitted*2.40f;
                var orientation=Quaternion.LookRotation(sample.forward.normalized,Vector3.up);
                var lateral=orientation*new Vector3(Mathf.Cos(angle),Mathf.Sin(angle),0f);
                embers[slot]=new Ember{origin=sample.center+lateral*(Magic?.065f:.075f), forward=sample.forward,
                    drift=lateral*(Magic?.69f:.55f)+Vector3.up*(Magic?.94f:.14f),
                    born=nextSpark,roll=angle*Mathf.Rad2Deg,size=1f+.24f*Mathf.Sin(angle)};
                nextSpark+=cadence;
            }
        }
        Mark Sample(double time)
        {
            double position=Math.Max(0.0,(time-startTime)/Interval);
            long index=Math.Max(lastIndex-Capacity+1,(long)position);
            if(index>=lastIndex)
            {
                double stamp=startTime+lastIndex*Interval;
                return Mark.Blend(history[(int)(lastIndex%Capacity)],last,(float)((time-stamp)/Math.Max(.0000001,lastTime-stamp)));
            }
            return Mark.Blend(history[(int)(index%Capacity)],history[(int)((index+1)%Capacity)],(float)(position-index));
        }
        void LateUpdate()
        {
            bool paused=display.Orders.Planning;
            double pathTime=paused && source ? lastTime : display.Orders.BattleTimeAsDouble;
            double effectTime=Time.timeAsDouble;
            if(source && !paused) Record(pathTime);
            if(!source && pathTime-lastTime>=activeLifetime) {gameObject.SetActive(false);return;}
            if(source || paused) EmitSparks(pathTime,effectTime,paused);
            Draw(pathTime,effectTime);
        }
        void Draw(double now,double effectTime)
        {
            var view=Quaternion.Inverse(transform.rotation)*display.ViewRotation();
            var eye=view*Vector3.back;
            for(int i=0;i<spine.Length;i++)
            {
                float age=(float)i/(spine.Length-1);
                double stamp=now-age*activeLifetime;
                double t=Math.Max(startTime,Math.Min(lastTime,stamp));
                var mark=Sample(t);
                var before=Sample(Math.Max(startTime,t-Interval));
                var after=Sample(Math.Min(lastTime,t+Interval));
                Pose(spine[i],mark.center,after.center-before.center,mark.forward,eye,view);
                if(!Magic)
                {
                    // Unfurl behind the point and release at impact. Samples outside
                    // the travelled interval must not fan out at the muzzle or target.
                    float release=Mathf.Clamp01((float)(stamp-startTime)/.025f);
                    float end=source?1f:Mathf.Clamp01((float)(lastTime-stamp)/.026f);
                    float flutter=1f+.075f*Mathf.Sin((float)(t-startTime)*41f+phase)*Mathf.Sin(age*Mathf.PI);
                    spine[i].localScale=new Vector3(detailScale*release*end*flutter,1f,1f);
                }
                if(Magic)
                {
                    float elapsed=(float)(now-t)/activeLifetime;
                    var lift=Vector3.up*(.13f*elapsed*elapsed);
                    Pose(silk[i],mark.thread+lift,after.thread-before.thread,mark.forward,eye,view);
                }
            }
            for(int i=0;i<sparks.Length;i++)
            {
                var ember=embers[i];
                float t=(float)((effectTime-ember.born)/(activeLifetime*.90f));
                if(t>=1f || t<0f)
                {
                    sparks[i].localScale=Vector3.zero;
                    continue;
                }
                float envelope=Mathf.SmoothStep(0f,1f,Mathf.Clamp01(t/.12f))*(1f-t);
                var point=ember.origin+ember.drift*(t*activeLifetime);
                if(Magic)
                {
                    sparks[i].localPosition=point;
                    sparks[i].localRotation=view*Quaternion.AngleAxis(ember.roll+t*30f,Vector3.forward);
                }
                else Pose(sparks[i],point,ember.forward,ember.forward,eye,view);
                sparks[i].localScale=Vector3.one*(ember.size*envelope*detailScale);
            }
        }
        static void Pose(Transform joint,Vector3 p,Vector3 tangent,Vector3 fallback,Vector3 eye,Quaternion view)
        {
            var forward=tangent.sqrMagnitude>.000001f ? tangent.normalized : fallback.normalized;
            var across=Vector3.Cross(eye,forward);
            if(across.sqrMagnitude<.0001f)across=Vector3.ProjectOnPlane(view*Vector3.right,forward);
            joint.localPosition=p;
            joint.localRotation=Quaternion.LookRotation(forward,Vector3.Cross(forward,across));
        }
    }
}
