using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Battleheart
{
    [DefaultExecutionOrder(-60)]
    public sealed class PlazaEncounter : MonoBehaviour
    {
        [System.Serializable] sealed class Arrival
        {
            public SkeletonTarget enemy;
            public Vector3 entrance;
            public int preferredHero;
        }
        [System.Serializable] sealed class Wave
        {
            public Arrival[] arrivals;
            public float spacing, reinforcementAfter, restAfterClear;
        }
        [SerializeField] KnightOrders orders;
        [SerializeField] Transform[] heroes;
        [SerializeField] Wave[] waves;
        [SerializeField] Transform portal, result;
        [SerializeField] GameObject victory,defeat;
        [SerializeField] PlazaHealthDisplay display;
        [SerializeField] PartyArrivalGate partyGate;
        [SerializeField] PartyArrivalGate[] additionalGates;
        PartyMaterialization[] reveals;
        readonly List<SpellEffect> arrivals = new List<SpellEffect>();
        readonly List<SpellEffect> enemyArrivals = new List<SpellEffect>();
        int startedHeroes, finishedHeroes, wave, entry;
        float since,arrivalAt,waveAt,clearAt=-1,finishAt;
        bool arriving,playing,finished,won,reloading;
        const float MaterializeTime=1.17f, HeroStartInterval=.30f, Warning=.48f;
        void Awake()
        {
            orders.EntryLocked=true;
            reveals = new PartyMaterialization[heroes.Length];
            if (partyGate) partyGate.Close();
            if (additionalGates != null)
                foreach (var gate in additionalGates) if (gate) gate.Close();
            for (int i = 0; i < heroes.Length; i++)
            {
                var actor = heroes[i];
                actor.gameObject.SetActive(false);
                reveals[i] = actor.GetComponent<PartyMaterialization>();
                if (actor.TryGetComponent<SupportHero>(out var member)) member.enabled = false;
            }
            foreach(var group in waves)foreach(var e in group.arrivals)e.enemy.gameObject.SetActive(false);
            portal.gameObject.SetActive(false);result.gameObject.SetActive(false);
        }
        void Start()
        {
            since = orders.BattleTime;
            orders.Sound.Begin();
            UpdateHero(since);
        }

        void UpdateHero(float now)
        {
            for (int i = finishedHeroes; i < heroes.Length; i++)
            {
                float elapsed = now - since - i * HeroStartInterval;
                if (elapsed < 0f) break;
                var actor = heroes[i];
                var reveal = reveals[i];
                if (i == startedHeroes)
                {
                    if (reveal) reveal.Begin();
                    orders.Sound.Arrive(i, actor.position);
                    PlayArrival(actor.position, arrivals, "HCFX_Energy_03", .48f);
                    if (reveal) actor.gameObject.SetActive(true);
                    startedHeroes++;
                }
                float t = Mathf.Clamp01(elapsed / MaterializeTime);
                if (reveal) reveal.Draw(t);
                else if (t >= .34f) actor.gameObject.SetActive(true);
                if (t < 1f) continue;
                if (reveal) reveal.Finish();
                finishedHeroes++;
            }
            if (finishedHeroes != heroes.Length) return;
            orders.EntryLocked = false;
            playing = true;
            arrivalAt = waveAt = now + 3f;
            foreach (var ally in heroes)
            {
                if (!ally.TryGetComponent<SupportHero>(out var support)) continue;
                support.DelayAutoAssist(arrivalAt);
                support.enabled = true;
            }
        }
        void PlayArrival(Vector3 position, List<SpellEffect> pool, string asset, float scale)
        {
            foreach (var effect in pool)
                if (!effect.gameObject.activeSelf)
                {
                    effect.Impact(orders.Board, position, orders.BoardUp);
                    return;
                }
            var next = SpellEffect.Create(orders.Board, asset, asset, scale);
            pool.Add(next);
            next.Impact(orders.Board, position, orders.BoardUp);
        }
        void Update()
        {
            float now=orders.BattleTime;
            if(finished)
            {
                if(now>=finishAt){result.gameObject.SetActive(true);result.rotation=display.ViewRotation();}
                return;
            }
            if (!playing) { UpdateHero(now); return; }
            bool alive=false;foreach(var p in orders.Party)alive|=p.Alive;
            if(!alive){End(false);return;}
            int active=0;
            foreach(var group in waves)foreach(var e in group.arrivals)if(e.enemy.Alive)active++;
            var current=waves[wave];
            if(entry<current.arrivals.Length)
            {
                var spawn=current.arrivals[entry];
                if(!arriving && active<3 && now>=arrivalAt-Warning)
                {
                    arriving=true;arrivalAt=Mathf.Max(arrivalAt,now+Warning-Time.deltaTime);
                    var p=spawn.entrance;if(orders.Surface(p,out var ground))p.y=ground.y;
                    spawn.enemy.transform.position=orders.Board.TransformPoint(p);
                    PlayArrival(spawn.enemy.transform.position, enemyArrivals, "Loot_drop", .64f);
                }
                if(!arriving)return;
                if(now<arrivalAt)return;
                int closest=orders.ClosestParty(orders.Board.InverseTransformPoint(spawn.enemy.transform.position));
                if (closest<0) return;
                var target=orders.Party[closest].transform;
                Vector3 face=Vector3.ProjectOnPlane(target.position-spawn.enemy.transform.position,orders.BoardUp);
                if(face.sqrMagnitude>.00001f)spawn.enemy.transform.rotation=Quaternion.LookRotation(face,orders.BoardUp);
                spawn.enemy.gameObject.SetActive(true);spawn.enemy.EnterBattle(closest);
                orders.Sound.EnemyEntry(spawn.enemy.Style, spawn.enemy.transform.position);
                arriving=false;entry++;arrivalAt=now+current.spacing;
                return;
            }
            if(active==0 && clearAt<0)clearAt=now;
            if(wave==waves.Length-1){if(active==0)End(true);return;}
            float rest=current.restAfterClear>0f?current.restAfterClear:2.1f;
            if((clearAt>=0 && now-clearAt>=rest) || (active==1 && now-waveAt>=current.reinforcementAfter))
            {wave++;entry=0;clearAt=-1;arrivalAt=now+Warning;waveAt=arrivalAt;}
        }
        void End(bool success)
        {
            finished=true;won=success;finishAt=orders.BattleTime+.75f;orders.EntryLocked=true;
            orders.Sound.End(success);
            orders.enabled=false;portal.gameObject.SetActive(false);
            foreach(var h in heroes){var s=h.GetComponent<SupportHero>();if(s)s.enabled=false;}
            victory.SetActive(won);defeat.SetActive(!won);
        }
        internal bool RestartFrom(GameObject hit)
        {
            if(!finished || reloading || !result.gameObject.activeSelf || !hit || !hit.transform.IsChildOf(result))return false;
            reloading=true;var scene=gameObject.scene;
#if UNITY_EDITOR
            UnityEditor.SceneManagement.EditorSceneManager.LoadSceneInPlayMode(scene.path,new LoadSceneParameters(LoadSceneMode.Single));
#else
            SceneManager.LoadSceneAsync(scene.buildIndex,LoadSceneMode.Single);
#endif
            return true;
        }
    }
}
