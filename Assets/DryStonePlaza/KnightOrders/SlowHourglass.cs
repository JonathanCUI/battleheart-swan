using UnityEngine;

namespace Battleheart
{
    public sealed class SlowHourglass : MonoBehaviour
    {
        [SerializeField] SkinnedMeshRenderer face;
        [SerializeField] Transform upperSand, lowerSand, stream;
        static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
        Material ink;
        float opacity, age;

        internal void Present(float remaining, float dt)
        {
            if (remaining <= 0f && !gameObject.activeSelf) return;
            if (!gameObject.activeSelf)
            {
                if (!ink) ink = face.material;
                age = 0f;
                opacity = .28f;
                gameObject.SetActive(true);
            }
            age += dt;
            opacity = Mathf.MoveTowards(opacity, remaining > 0f ? 1f : 0f, dt * (remaining > 0f ? 7f : 5f));
            if (opacity <= 0f) { Hide(); return; }

            float settle = Mathf.SmoothStep(0f, 1f, age / .22f);
            transform.localRotation = Quaternion.Euler(0f, 0f, -16f * (1f - settle));
            transform.localScale = Vector3.one * (.54f * Mathf.Lerp(.83f, 1f, settle));
            ink.SetColor(BaseColor, new Color(1f, 1f, 1f, Mathf.SmoothStep(0f, 1f, opacity)));

            // Sand shrinks toward the neck above and fills from the base below.
            float top = Mathf.Sqrt(remaining);
            float pile = Mathf.Sqrt(1f - remaining);
            upperSand.localScale = new Vector3(top, top, 1f);
            lowerSand.localScale = new Vector3(pile, pile, 1f);
            float length = 1f - .66f * pile;
            stream.localScale = new Vector3(Mathf.Clamp01(remaining * 16f), length, 1f);
        }

        internal void Hide()
        {
            opacity = 0f;
            if (gameObject.activeSelf) gameObject.SetActive(false);
        }

        void OnDestroy() { if (ink) Destroy(ink); }
    }
}
