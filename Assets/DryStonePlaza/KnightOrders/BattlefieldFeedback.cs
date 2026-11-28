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

        [SerializeField] KnightOrders orders;
        [SerializeField] PlazaHealthDisplay display;
        [SerializeField] Transform knight, beam, skill, skillLight, skillCharge;
        [SerializeField] Renderer moveConfirmation, attackConfirmation;
        [SerializeField] Burst[] bursts;
        Transform aim;
        Renderer ribbonSkin, ringSkin;
        Material gold;
        Renderer activeConfirmation;
        Material moveInk, attackInk, healInk, activeInk;
        float confirmationAge;
        static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
        int nextBurst;

        internal bool IsSkill(GameObject target) => target && skill.gameObject.activeInHierarchy && target.transform.IsChildOf(skill);

        internal void Aim(Transform target, Material tint, Transform ring)
        {
            if (target)
            {
                if (!ribbonSkin)
                {
                    ribbonSkin = beam.GetComponentInChildren<MeshRenderer>(true);
                    ringSkin = ring.GetComponent<MeshRenderer>();
                    gold = ringSkin.sharedMaterial;
                }
                var ink = tint ? tint : gold;
                if (ringSkin.sharedMaterial != ink) { ringSkin.sharedMaterial = ink; ribbonSkin.sharedMaterial = ink; }
            }
            aim = target;
            PositionBeam();
        }

        internal void Confirm(Transform endpoint, bool attack, Material healing=null)
        {
            StopConfirmation();
            var cue = attack ? attackConfirmation : moveConfirmation;
            if (!endpoint || !cue) return;
            if (attack && !attackInk) attackInk = cue.material;
            if (!attack && !moveInk) moveInk = cue.material;
            if (healing && !healInk) healInk = new Material(healing);
            activeInk = attack ? attackInk : healing ? healInk : moveInk;
            if (cue.sharedMaterial != activeInk) cue.sharedMaterial = activeInk;
            activeConfirmation = cue;
            confirmationAge = 0f;
            cue.transform.SetPositionAndRotation(endpoint.position, endpoint.rotation);
            AdvanceConfirmation(0f);
            cue.gameObject.SetActive(true);
        }

        void AdvanceConfirmation(float dt)
        {
            if (!activeConfirmation) return;
            bool attack = activeConfirmation == attackConfirmation;
            confirmationAge += dt;
            float t = confirmationAge / (attack ? .23f : .26f);
            if (t >= 1f) { StopConfirmation(); return; }
            float ease = 1f - (1f - t) * (1f - t);
            float scale = attack ? Mathf.Lerp(1f, .64f, ease) : Mathf.Lerp(.37f, .82f, ease);
            activeConfirmation.transform.localScale = Vector3.one * scale;
            float opacity = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.16f, 1f, t));
            activeInk.SetColor(BaseColor, new Color(1f, 1f, 1f, opacity));
        }

        void StopConfirmation()
        {
            if (activeConfirmation) activeConfirmation.gameObject.SetActive(false);
            activeConfirmation = null;
        }

        internal void ClearOrderFeedback()
        {
            ClearBeam();
            StopConfirmation();
        }

        internal void ClearBeam()
        {
            aim = null;
            if (beam) beam.gameObject.SetActive(false);
        }

        void PositionBeam()
        {
            if (!aim) { ClearBeam(); return; }
            var start = transform.InverseTransformPoint(orders.SelectionAnchor);
            var end = transform.InverseTransformPoint(orders.TargetAnchor);
            var full = end-start;
            float distance = full.magnitude;
            if (distance < .02f) { ClearBeam(); return; }
            // Connect to the two halos without crossing the figures' feet at close range.
            var direction = full/distance;
            float trim = Mathf.Min(1f,distance/1.64f);
            beam.localPosition = start + direction*(.73f*trim) + Vector3.up*.013f;
            beam.localRotation = Quaternion.LookRotation(direction, Vector3.up);
            beam.localScale = new Vector3(1f,1f,distance-1.38f*trim);
            beam.gameObject.SetActive(true);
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
            if (aim) PositionBeam();
            AdvanceConfirmation(Time.unscaledDeltaTime);
            foreach (var b in bursts)
                if (b.root.gameObject.activeSelf) { b.age += Time.deltaTime; DrawBurst(b); }
            bool selected = orders.Selected;
            if (skill.gameObject.activeSelf != selected) skill.gameObject.SetActive(selected);
            if (!selected) return;
            var view = display.ViewRotation();
            skill.rotation = view;
#if UNITY_EDITOR || UNITY_STANDALONE
            var camera = Camera.main;
            if (camera && !camera.stereoEnabled)
            {
                float depth = camera.nearClipPlane + .45f;
                skill.position = camera.ViewportToWorldPoint(new Vector3(.052f, .918f, depth));
                float height = camera.orthographic ? 2f*camera.orthographicSize : 2f*depth*Mathf.Tan(.5f*camera.fieldOfView*Mathf.Deg2Rad);
                skill.localScale = Vector3.one * (.112f * height / transform.lossyScale.x);
            }
#endif
            float charge = orders.ShieldReadiness;
            bool available = orders.HasEnemy && charge >= .999f;
            if (skillLight.gameObject.activeSelf != available) skillLight.gameObject.SetActive(available);
            skillCharge.gameObject.SetActive(charge < .999f);
            skillCharge.localScale = new Vector3(.72f * Mathf.Max(.015f, charge), .036f, 1f);
            skillCharge.localPosition = new Vector3((charge-1f)*.36f,-.48f,-.076f);
        }

        void OnDisable()
        {
            ClearOrderFeedback();
            if (skill) skill.gameObject.SetActive(false);
            if (bursts != null)
                foreach (var b in bursts) if (b.root) b.root.gameObject.SetActive(false);
        }

        void OnDestroy()
        {
            if (moveInk) Destroy(moveInk);
            if (attackInk) Destroy(attackInk);
            if (healInk) Destroy(healInk);
        }
    }
}
