using UnityEngine;

namespace Battleheart
{
    // The purchased prefabs have several independent emitters and sometimes no root emitter.
    internal sealed class SpellEffect : MonoBehaviour
    {
        ParticleSystem[] emitters;
        TrailRenderer[] trails;
        float previousScale = 1f;
        Transform attachedTo;
        Vector3 contactOffset;

        internal static SpellEffect Create(Transform board, string asset, string label, float scale)
        {
            var prefab = Resources.Load<GameObject>("CombatVfx/" + asset);
            var instance = Instantiate(prefab, board, false);
            instance.name = label;
            instance.transform.localScale = Vector3.one * scale;
            var effect = instance.AddComponent<SpellEffect>();
            effect.emitters = instance.GetComponentsInChildren<ParticleSystem>(true);
            effect.trails = instance.GetComponentsInChildren<TrailRenderer>(true);
            foreach (var trail in effect.trails) trail.autodestruct = false;
            instance.SetActive(false);
            return effect;
        }

        internal static SpellEffect CreateAttached(Transform board, Transform anchor, string asset, float scale, float lift = 0f)
        {
            var effect = Create(board, asset, asset, scale);
            effect.transform.SetPositionAndRotation(anchor.position + board.TransformVector(Vector3.up * lift), board.rotation);
            effect.transform.SetParent(anchor, true);
            return effect;
        }

        internal void Play(float warmup = 1f / 60f)
        {
            gameObject.SetActive(true);
            float scale = transform.lossyScale.x;
            foreach (var trail in trails)
            {
                trail.widthMultiplier *= scale / previousScale;
                trail.minVertexDistance *= scale / previousScale;
                trail.Clear();
            }
            previousScale = scale;
            foreach (var emitter in emitters)
            {
                if (!emitter.gameObject.activeInHierarchy) continue;
                emitter.Simulate(warmup, false, true, false);
                emitter.Play(false);
            }
        }

        internal void Impact(Transform target, Vector3 point, Vector3 outward)
        {
            attachedTo = target;
            contactOffset = target.InverseTransformPoint(point);
            transform.SetPositionAndRotation(point, Quaternion.FromToRotation(Vector3.up, outward));
            Play();
        }

        internal void PlayMeteorRain(Vector3 point)
        {
            attachedTo = transform.parent;
            contactOffset = attachedTo.InverseTransformPoint(point);
            transform.localPosition = contactOffset;
            transform.localRotation = Quaternion.Euler(0, 45, 0);
            var shower = GetComponent<ParticleSystem>();
            var collision = shower.collision;
            collision.type = ParticleSystemCollisionType.Planes;
            collision.SetPlane(0, transform);
            gameObject.SetActive(true);
            shower.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            // The parent creates the tails on birth and the impacts on death.
            // Starting the children independently would burst at the cast origin.
            shower.Play(false);
        }

        void LateUpdate()
        {
            if (!attachedTo) return;
            transform.position = attachedTo.TransformPoint(contactOffset);
            foreach (var emitter in emitters)
                if (emitter.IsAlive(false)) return;
            attachedTo = null;
            gameObject.SetActive(false);
        }
    }
}
