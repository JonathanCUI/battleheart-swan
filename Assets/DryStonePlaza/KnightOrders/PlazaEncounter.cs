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
            [Min(0)] public float warning;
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
        internal TablePanel Panel { get; private set; }
        internal BattleBanner Banner => Panel as BattleBanner;
        // A replay click confirms the next round. Consume it once on scene reload.
        static string confirmedReplay;
        static BattleDifficulty replayDifficulty;
        internal BattleDifficulty Difficulty { get; private set; }
        bool replay;
        internal Emberwing Boss { get; private set; }
        CampHud progress;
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
            replay=confirmedReplay==gameObject.scene.path;
            Difficulty=replay ? replayDifficulty : BattleDifficulty.Medium;
            confirmedReplay=null;
            orders.EntryLocked=true;
            if (gameObject.scene.name=="FlatJungle" && waves.Length==6) Boss=Emberwing.Prepare(orders);
            reveals = new PartyMaterialization[heroes.Length];
            if (partyGate) partyGate.Close();
            if (additionalGates != null)
                foreach (var gate in additionalGates) if (gate) gate.Close();
            if(Boss)
            {
                foreach(var group in waves)
                {
                    var wolf=System.Array.Find(group.arrivals,a=>a.enemy.Style==SkeletonTarget.AttackStyle.WolfBite);
                    if(wolf==null)continue;
                    wolf.enemy.gameObject.SetActive(false);
                    Boss.PreparePack(wolf.enemy,GetComponentInChildren<PlazaHealthDisplay>(true) ??
                        FindFirstObjectByType<PlazaHealthDisplay>());
                    break;
                }
            }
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
            if (replay) { BeginBattle(now); return; }
            if (gameObject.scene.name=="FlatJungle") Panel=CampGuide.TryShow(orders.Board);
            if (!Panel) ShowCamp();
        }

        void ShowCamp()
        {
            Panel=BattleBanner.Show(orders.Board,BattleBanner.Page.Ready,Difficulty);
        }
        void BeginBattle(float now)
        {
            if (Banner) Difficulty=Banner.Selection;
            float strength=Difficulty==BattleDifficulty.Easy ? .8f : Difficulty==BattleDifficulty.Hard ? 1.25f : 1f;
            orders.EnemyPower=strength;
            foreach (var group in waves)
                foreach (var spawn in group.arrivals)
                    spawn.enemy.SetHealthScale(strength);
            if (Banner) Destroy(Banner.gameObject);
            Panel=null;
            orders.Sound.Begin();
            if(Boss){
                Boss.GetComponent<SkeletonTarget>().SetHealthScale(strength);
                progress=CampHud.Create(orders.Board,Boss);
            }
            orders.EntryLocked = false;
            playing = true;
            arrivalAt = waveAt = now + .95f;
            Debug.Log($"BATTLEHEART_BATTLE_BEGIN {Difficulty} strength={strength}");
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
                if (now<finishAt || reloading) return;
                if (!Banner) Panel=BattleBanner.Show(orders.Board,won?BattleBanner.Page.Victory:BattleBanner.Page.Defeat,Difficulty);
                else if (Banner.Confirmed) Replay();
                return;
            }
            if (!playing)
            {
                if (finishedHeroes<heroes.Length) UpdateHero(now);
                else if (Panel is CampGuide guide && guide.Finished)
                {
                    Destroy(guide.gameObject);
                    ShowCamp();
                }
                else if (Banner && Banner.Confirmed) BeginBattle(now);
                return;
            }
            bool alive=false;foreach(var p in orders.Party)alive|=p.Alive;
            if(!alive){End(false);return;}
            int active=0;
            foreach(var group in waves)foreach(var e in group.arrivals)if(e.enemy.Alive)active++;
            var current=waves[wave];
            if(entry<current.arrivals.Length)
            {
                var spawn=current.arrivals[entry];
                float warning=Mathf.Max(Warning,spawn.warning);
                if(!arriving && active<3 && now>=arrivalAt-warning)
                {
                    arriving=true;arrivalAt=Mathf.Max(arrivalAt,now+warning-Time.deltaTime);
                    var p=spawn.entrance;if(orders.Surface(p,out var ground))p.y=ground.y;
                    spawn.enemy.transform.position=orders.Board.TransformPoint(p);
                    PlayArrival(spawn.enemy.transform.position, enemyArrivals, "Loot_drop", .64f);
                }
                if(!arriving)return;
                if(now<arrivalAt)return;
                float knightPenalty=spawn.enemy.Style==SkeletonTarget.AttackStyle.WolfBite ? 1.35f : 0f;
                int closest=orders.ClosestParty(orders.Board.InverseTransformPoint(spawn.enemy.transform.position),knightPenalty);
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
            if(wave==waves.Length-1)
            {
                if(active!=0)return;
                if(!Boss){End(true);return;}
                if(!Boss.Started)
                {
                    if(now-clearAt>=1.4f)Boss.Arrive();
                }
                else if(!Boss.Life.Alive){if(!Boss.HasAdds)End(true);}
                else Boss.Advance(Time.deltaTime);
                return;
            }
            float rest=current.restAfterClear>0f?current.restAfterClear:2.1f;
            if((clearAt>=0 && now-clearAt>=rest) || (active==1 && now-waveAt>=current.reinforcementAfter))
            {wave++;if(progress)progress.SetWave(wave);entry=0;clearAt=-1;arrivalAt=now+Warning;waveAt=arrivalAt;}
        }
        void End(bool success)
        {
            finished=true;won=success;finishAt=orders.BattleTime+(success && Boss ? 3.8f : .75f);orders.EntryLocked=true;
            if (progress)progress.gameObject.SetActive(false);
            if(Boss && Boss.Started)Boss.StopAttacks();
            orders.Sound.End(success);
            orders.enabled=false;portal.gameObject.SetActive(false);
            foreach(var h in heroes){var s=h.GetComponent<SupportHero>();if(s)s.enabled=false;}
        }
        void Replay()
        {
            reloading=true;var scene=gameObject.scene;
            confirmedReplay=scene.path;
            replayDifficulty=Banner.Selection;
#if UNITY_EDITOR
            UnityEditor.SceneManagement.EditorSceneManager.LoadSceneInPlayMode(scene.path,new LoadSceneParameters(LoadSceneMode.Single));
#else
            SceneManager.LoadSceneAsync(scene.buildIndex,LoadSceneMode.Single);
#endif
        }
    }
}
