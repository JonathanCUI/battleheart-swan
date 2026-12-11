using UnityEngine;

namespace Battleheart
{
    [RequireComponent(typeof(ParticleSystem))]
    internal sealed class StaffHealFocus : MonoBehaviour
    {
        [SerializeField] Transform glow;
        [SerializeField] Transform ring;

        ParticleSystem burst;
        Transform tip;

        internal void Cast(Transform staffTip)
        {
            tip = staffTip;
            transform.position = tip.position;
            glow.localPosition = ring.localPosition = Vector3.zero;
            gameObject.SetActive(true);
            if (!burst) burst = GetComponent<ParticleSystem>();
            burst.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            burst.Play(true);
        }

        void LateUpdate()
        {
            if (!tip || !burst || !burst.IsAlive(true))
            {
                gameObject.SetActive(false);
                return;
            }

            // The sparks and ribbons keep their origin on the board as the hand lowers.
            glow.position = ring.position = tip.position;
        }
    }
}
