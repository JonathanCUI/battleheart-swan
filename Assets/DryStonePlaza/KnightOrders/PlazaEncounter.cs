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
        [SerializeField] Transform portal, circle, rays, result;
        [SerializeField] MeshRenderer circleSurface,raySurface;
        [SerializeField] Material partyLight,enemyLight;
        [SerializeField] GameObject victory,defeat;
        [SerializeField] PlazaHealthDisplay display;
        [SerializeField] PartyArrivalGate partyGate;
        [SerializeField] PartyArrivalGate[] additionalGates;
        PartyMaterialization[] reveals;
        PartyArrivalGate[] gates;
        int startedHeroes, finishedHeroes, wave, entry;
        float startInterval;
        float since,arrivalAt,waveAt,clearAt=-1,finishAt;
        bool arriving,playing,finished,won,reloading;
        const float MaterializeTime=1.17f, HeroStartInterval=.30f, Warning=.48f;
        void Awake()
        {
            orders.EntryLocked=true;
            reveals = new PartyMaterialization[heroes.Length];
            gates = new PartyArrivalGate[heroes.Length];
            startInterval = HeroStartInterval;
            for (int i = 0; i < heroes.Length; i++)
            {
                var actor = heroes[i];
                actor.gameObject.SetActive(false);
                reveals[i] = actor.GetComponent<PartyMaterialization>();
                if (actor.TryGetComponent<SupportHero>(out var member)) member.enabled = false;
                gates[i] = i > 0 && additionalGates != null && i <= additionalGates.Length
                    ? additionalGates[i - 1] : partyGate;
                // Older scenes may share one gate or use the floor portal.
                if (!gates[i] || System.Array.IndexOf(gates, gates[i], 0, i) >= 0)
                    startInterval = MaterializeTime + .18f;
                if (gates[i]) gates[i].Close();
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
                float elapsed = now - since - i * startInterval;
                if (elapsed < 0f) break;
                var actor = heroes[i];
                var reveal = reveals[i];
                var gate = gates[i];
                if (i == startedHeroes)
                {
                    if (reveal) reveal.Begin();
                    if (gate) gate.Open(actor.position, reveal ? reveal.Height : 1.75f);
                    else BeginPortal(actor.position, true);
                    if (reveal) actor.gameObject.SetActive(true);
                    startedHeroes++;
                }
                float t = Mathf.Clamp01(elapsed / MaterializeTime);
                if (gate) gate.Draw(t);
                else DrawPortal(t);
                if (reveal) reveal.Draw(t);
                else if (t >= .34f) actor.gameObject.SetActive(true);
                if (t < 1f) continue;
                if (reveal) reveal.Finish();
                if (gate) gate.Close();
                else portal.gameObject.SetActive(false);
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
        void BeginPortal(Vector3 position,bool friendly)
        {
            portal.position=position;portal.gameObject.SetActive(true);
            circleSurface.sharedMaterial=raySurface.sharedMaterial=friendly?partyLight:enemyLight;
            DrawPortal(0);
        }
        void DrawPortal(float t)
        {
            float size=Mathf.Sin(t*Mathf.PI);float open=Mathf.SmoothStep(0,1,Mathf.Clamp01(t/.34f));
            float shut=1f-Mathf.SmoothStep(0,1,Mathf.InverseLerp(.67f,1,t));
            circle.localScale=Vector3.one*(.14f+.86f*open)*shut;
            circle.localRotation=Quaternion.Euler(0,t*94,0);
            rays.localScale=new Vector3(open*shut,size*size,open*shut);
            rays.localRotation=Quaternion.Euler(0,-t*62,0);
        }
        void Update()
        {
            if (orders.Planning) return;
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
                    BeginPortal(spawn.enemy.transform.position,false);
                }
                if(!arriving)return;
                DrawPortal(Mathf.Clamp01(1f-(arrivalAt-now)/Warning));
                if(now<arrivalAt)return;
                int closest=orders.ClosestParty(orders.Board.InverseTransformPoint(spawn.enemy.transform.position));
                if (closest<0) return;
                var target=orders.Party[closest].transform;
                Vector3 face=Vector3.ProjectOnPlane(target.position-spawn.enemy.transform.position,orders.BoardUp);
                if(face.sqrMagnitude>.00001f)spawn.enemy.transform.rotation=Quaternion.LookRotation(face,orders.BoardUp);
                spawn.enemy.gameObject.SetActive(true);spawn.enemy.EnterBattle(closest);
                portal.gameObject.SetActive(false);arriving=false;entry++;arrivalAt=now+current.spacing;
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
