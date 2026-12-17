using UnityEngine;

namespace Battleheart
{
    // Fear temporarily takes over movement. Every leg uses the same navigation
    // and stride as a player command, with a short leash around the initial hit.
    internal sealed class PanicRun
    {
        const float Seconds=2.65f;
        readonly UnitHealth unit;
        readonly KnightOrders orders;
        readonly Animator rig;
        Vector3 home,away;
        Vector3[] route;
        float left;
        int corner,turn,seed;
        internal bool Active => left>0;

        internal PanicRun(UnitHealth hero)
        {
            unit=hero;
            orders=hero.Battlefield;
            rig=hero.GetComponent<Animator>();
        }

        internal void Start(Vector3 origin,int slot)
        {
            orders.InterruptForFear(unit);
            home=orders.Board.InverseTransformPoint(unit.transform.position);
            away=Vector3.ProjectOnPlane(home-origin,Vector3.up).normalized;
            if(away.sqrMagnitude<.1f)away=Vector3.back;
            left=Seconds;
            seed=slot;
            turn=0;
            Repick();
        }

        void Repick()
        {
            var from=orders.Board.InverseTransformPoint(unit.transform.position);
            route=null;
            for(int j=0;j<12;j++){
                float angle=turn==0 ? seed*27-32 : seed*71+turn*137+Mathf.Sin(turn*5+seed)*31;
                var point=home+Quaternion.Euler(0,angle+j*71,0)*away*(2.45f-.13f*j);
                if((point-from).sqrMagnitude<1.2f || !orders.TryPath(from,point,out _))continue;
                var path=orders.BoardCorners();
                if(path.Length<2)continue;
                route=path;corner=1;break;
            }
            if(turn==0 || route==null)rig.CrossFadeInFixedTime(route==null?"Base Layer.Idle":"Base Layer.Walk",.09f);
            turn++;
        }

        internal void Tick(float dt,float offset)
        {
            left-=dt;
            if(left<=0){
                route=null;
                rig.CrossFadeInFixedTime("Base Layer.Idle",.12f);
            }
            else if(route!=null && orders.March(unit.transform,route,ref corner,3.95f*dt*unit.MovementMultiplier,dt,offset))Repick();
        }
    }
}
