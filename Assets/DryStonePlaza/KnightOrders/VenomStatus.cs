using UnityEngine;

namespace Battleheart
{
    [RequireComponent(typeof(UnitHealth))]
    public sealed class VenomStatus : MonoBehaviour
    {
        [SerializeField] KnightOrders orders;
        [SerializeField] Transform bubbles;
        UnitHealth life;
        SupportHero support;
        int ticksLeft;
        internal bool Poisoned => ticksLeft > 0;
        float nextTick;
        const float Interval=1.30f;

        void Awake()
        {
            life=GetComponent<UnitHealth>();
            support=GetComponent<SupportHero>();
        }

        internal void Apply()
        {
            if(!life.Alive || !orders.isActiveAndEnabled)return;
            if(ticksLeft==0)nextTick=orders.BattleTime+Interval;
            ticksLeft=2;
            bubbles.gameObject.SetActive(true);
            Draw();
        }

        void Update()
        {
            if(ticksLeft==0)return;
            if(!life.Alive || !orders.isActiveAndEnabled){Clear();return;}
            Draw();
            if(orders.BattleTime<nextTick)return;
            nextTick+=Interval;
            float damage=orders.Combat.venom*orders.EnemyPower;
            if(support)support.ReceiveDamage(damage,true);
            else orders.ReceiveDamage(damage,true);
            if(--ticksLeft==0 || !life.Alive)Clear();
        }

        void Draw()
        {
            bubbles.position=transform.position;
            for(int i=0;i<bubbles.childCount;i++)
            {
                var bubble=bubbles.GetChild(i);
                float t=Mathf.Repeat(Time.time*.84f+i*.27f,1f);
                float a=Time.time*1.8f+i*2.4f;
                bubble.localPosition=new Vector3(.54f*Mathf.Cos(a),.36f+1.25f*t,.54f*Mathf.Sin(a));
                bubble.localScale=Vector3.one*((.17f+.07f*(i%2))*Mathf.Sin(Mathf.PI*t));
            }
        }

        void Clear()
        {
            ticksLeft=0;
            if(bubbles)bubbles.gameObject.SetActive(false);
        }
        void OnDisable()=>Clear();
    }
}
