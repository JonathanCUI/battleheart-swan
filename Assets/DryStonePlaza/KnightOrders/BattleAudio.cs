using System.Collections.Generic;
using UnityEngine;
using Style = Battleheart.SkeletonTarget.AttackStyle;

namespace Battleheart
{
    // Each entry matches one clip under Resources/Bastion. Variations are contiguous.
    internal enum BattleCue
    {
        Battle, Victory, Arrival1, Arrival2, Arrival3, Arrival4,
        ArmorEntry, WolfEntry, BruteEntry, BearEntry, ArmorFall, Fall, HeavyFall,
        Grass1, Grass2, Grass3, Grass4, Grass5,
        Strike1, Strike2, Strike3, Strike4, Strike5, Strike6,
        ShieldBurst, ShieldTap, ShieldAccent,
        Bow, ArrowHit, BowBurst, AimedShot, AimedHit,
        Firebolt, FireHit, MageBurst, Pyroblast, PyroHit,
        Heal1, Heal2, Heal3, Heal4, Heal5, RiderBurst, PartyHeal,
        Command, Palm, PickSpell, Ward, Rally, RainCast, RainHits, Emberwing, DragonTell, DragonCry, DragonImpact
    }

    // Owned by the encounter so the last hit and cadence can finish after orders stop.
    [DisallowMultipleComponent]
    internal sealed class BattleAudio : MonoBehaviour
    {
        const float ScoreVolume = .66f;
        readonly AudioSource[] voices = new AudioSource[12];
        readonly Dictionary<Transform, float> strides = new Dictionary<Transform, float>();
        AudioClip[] clips;
        AudioSource score, outgoing;
        Camera viewer;
        int grass, strike, heal;
        double clock, nextStep, nextStrike, duckUntil;
        float duckLevel = 1f;
        bool finished;

        AudioSource Source()
        {
            var voice = gameObject.AddComponent<AudioSource>();
            voice.playOnAwake = false;
            voice.spatialBlend = 0f;
            return voice;
        }

        void Awake()
        {
            var names = System.Enum.GetNames(typeof(BattleCue));
            clips = new AudioClip[names.Length];
            for (int i = 0; i < names.Length; i++)
            {
                clips[i] = Resources.Load<AudioClip>("Bastion/" + names[i]);
                if (!clips[i]) Debug.LogError("Missing Bastion audio clip " + names[i], this);
            }
            score = Source();
            score.loop = true;
            score.priority = 32;
            score.clip = clips[(int)BattleCue.Battle];
            for (int i = 0; i < voices.Length; i++) voices[i] = Source();
        }

        internal void Begin()
        {
            score.volume = 0f;
            if (score.clip) score.Play();
        }

        internal void StartBoss()
        {
            outgoing=score;
            score=Source();
            score.loop=true;
            score.priority=32;
            score.volume=0;
            score.clip=clips[(int)BattleCue.Emberwing];
            score.Play();
        }

        internal void End(bool won)
        {
            if (finished) return;
            if (won) Play(BattleCue.Victory, .8f);
            finished = true;
        }

        void Update()
        {
            // Keep accents and fades in sync through hit stops and fixed-rate recording.
            float dt = KnightOrders.PresentationStep;
            clock += dt;
            if(outgoing)
            {
                outgoing.volume=Mathf.MoveTowards(outgoing.volume,0f,dt*1.65f);
                if(outgoing.volume<=0){outgoing.Stop();outgoing=null;}
            }
            if (clock >= duckUntil) duckLevel = 1f;
            float target = finished ? 0f : ScoreVolume * duckLevel;
            float speed = finished ? 2.6f : target < score.volume ? 4f : 1.5f;
            score.volume = Mathf.MoveTowards(score.volume, target, dt * speed);
            if (finished && !outgoing && score.volume == 0f)
            {
                score.Stop();
                enabled = false;
            }
        }

        // The board can be turned and rescaled in MR. Use the viewer's left/right,
        // leaving distance attenuation off so tabletop scale does not change levels.
        internal void At(BattleCue cue, Vector3 point, float gain = 1f)
        {
            if (!viewer || !viewer.isActiveAndEnabled) viewer = Camera.main;
            float pan = 0f;
            if (viewer)
            {
                var direction = (point - viewer.transform.position).normalized;
                pan = Mathf.Clamp(Vector3.Dot(viewer.transform.right, direction), -.55f, .55f);
            }
            Play(cue, .73f * gain, pan);
        }

        void Play(BattleCue cue, float volume, float pan = 0f)
        {
            var clip = clips[(int)cue];
            if (finished || !clip) return;
            var voice = voices[0];
            foreach (var candidate in voices)
            {
                if (!candidate.isPlaying) { voice = candidate; break; }
                if (candidate.volume < voice.volume) voice = candidate;
            }
            if (voice.isPlaying && voice.volume > volume) return;
            voice.Stop();
            voice.clip = clip;
            voice.volume = volume;
            voice.panStereo = pan;
            voice.Play();
        }

        internal void Burst(BattleCue cue, Transform hero)
        {
            duckLevel = .61f;
            duckUntil = clock + .19;
            At(cue, hero.position, .88f);
        }

        internal void Arrive(int slot, Vector3 point) => At(BattleCue.Arrival1 + slot % 4, point);
        internal void Heal(Vector3 point) => At(BattleCue.Heal1 + heal++ % 5, point);

        internal void EnemyEntry(Style style, Vector3 point)
        {
            var cue = style switch
            {
                Style.WolfBite or Style.Pounce => BattleCue.WolfEntry,
                Style.BearSwipe => BattleCue.BearEntry,
                Style.HeavyChop or Style.BoarCharge => BattleCue.BruteEntry,
                _ => BattleCue.ArmorEntry
            };
            At(cue, point);
        }

        internal void Fall(UnitHealth unit)
        {
            var cue = BattleCue.Fall;
            if (unit.TryGetComponent<SkeletonTarget>(out var enemy))
                cue = enemy.Dragon ? BattleCue.DragonCry : enemy.Style switch
                {
                    Style.HeavyChop or Style.BearSwipe or Style.BoarCharge => BattleCue.HeavyFall,
                    Style.Sword or Style.FlailPair => BattleCue.ArmorFall,
                    _ => BattleCue.Fall
                };
            At(cue, unit.transform.position);
        }

        internal void Strike(Vector3 point)
        {
            if (clock < nextStrike) return;
            nextStrike = clock + .042;
            At(BattleCue.Strike1 + strike++ % 6, point, .87f);
        }

        internal void Walk(Transform actor, float distance)
        {
            strides.TryGetValue(actor, out float progress);
            progress += distance;
            strides[actor] = progress % .74f;
            if (progress < .74f || clock < nextStep) return;
            nextStep = clock + .115;
            At(BattleCue.Grass1 + grass++ % 5, actor.position, .68f);
        }
    }
}
