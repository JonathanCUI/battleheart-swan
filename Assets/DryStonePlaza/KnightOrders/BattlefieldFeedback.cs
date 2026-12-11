using System;
using UnityEngine;

namespace Battleheart
{
    public sealed class BattlefieldFeedback : MonoBehaviour
    {
        public enum Impact { Cut, Guard, Bash }

        [Serializable]
        sealed class Burst
        {
            public Transform root, core, slash, halo, sparks;
            [NonSerialized] public Impact kind;
            [NonSerialized] public float age;
        }

        [SerializeField] PlazaHealthDisplay display;
        [SerializeField] Transform skill;
        [SerializeField] Burst[] bursts;
        int nextBurst;

        void Awake() { if (skill) skill.gameObject.SetActive(false); }

        TauntStrokes taunt;

        internal void ShieldTap(Transform board, MeleeSurface shield, bool accent)
        {
            taunt ??= new TauntStrokes(board);
            taunt.Tap(shield, accent);
        }

        internal void TauntMark(Transform board, SkeletonTarget enemy)
        {
            taunt ??= new TauntStrokes(board);
            taunt.Mark(enemy);
        }

        internal void Strike(Transform attacker, Transform victim, Impact kind, Vector3 contact)
        {
            var burst = bursts[nextBurst];
            nextBurst = (nextBurst + 1) % bursts.Length;
            burst.kind = kind;
            burst.age = 0f;
            var towardsWeapon = Vector3.ProjectOnPlane(attacker.position - victim.position, transform.up).normalized;
            var view = display.ViewRotation();
            var point = transform.InverseTransformPoint(contact) - transform.InverseTransformDirection(view * Vector3.forward) * .10f;
            burst.root.localPosition = point;
            burst.root.rotation = view;
            float side = Vector3.Dot(towardsWeapon, view * Vector3.right) > 0f ? -1f : 1f;
            burst.root.Rotate(0f, 0f, side * (kind == Impact.Bash ? -12f : 22f));
            burst.root.gameObject.SetActive(true);
            DrawBurst(burst);
        }

        static void DrawBurst(Burst b)
        {
            bool heavy = b.kind == Impact.Bash;
            float t = b.age / (heavy ? .31f : .19f);
            if (t >= 1f) { b.root.gameObject.SetActive(false); return; }
            float fade = 1f - t;
            float size = heavy ? .64f : b.kind == Impact.Guard ? .36f : .44f;
            b.core.localScale = Vector3.one * (size * Mathf.Max(.008f, 1f - t * 2.1f));
            b.slash.localScale = new Vector3(size * (1f + .38f*t), size*fade*fade, 1f);
            b.halo.gameObject.SetActive(heavy && t < .84f);
            if (heavy) b.halo.localScale = Vector3.one * (size * (.35f + t));
            for (int i = 0; i < b.sparks.childCount; i++)
            {
                var spark = b.sparks.GetChild(i);
                var outward = spark.localRotation * Vector3.right;
                float spread = .22f + (.48f + (i % 3) * .11f) * (1f - fade*fade);
                spark.localPosition = outward * (size * spread);
                spark.localScale = new Vector3(size * (.20f + .05f*(i%3)) * fade, size*.049f*fade, 1f);
            }
        }

        void LateUpdate()
        {
            if (taunt != null) taunt.Draw(display.ViewRotation());
            foreach (var b in bursts)
                if (b.root.gameObject.activeSelf) { b.age += Time.deltaTime; DrawBurst(b); }
        }

        void OnDestroy() => taunt?.Dispose();

        void OnDisable()
        {
            if (skill) skill.gameObject.SetActive(false);
            taunt?.Hide();
            if (bursts != null)
                foreach (var b in bursts) if (b.root) b.root.gameObject.SetActive(false);
        }

    }
}
