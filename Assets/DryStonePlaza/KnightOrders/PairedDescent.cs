using UnityEngine;

namespace Battleheart
{
    public sealed class PairedDescent : MonoBehaviour
    {
        [SerializeField] MeshRenderer left, right;
        static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
        Material leftInk, rightInk;
        float leftHeight, rightHeight;

        void Awake()
        {
            leftInk = left.material;
            rightInk = right.material;
            leftHeight = left.transform.localScale.y;
            rightHeight = right.transform.localScale.y;
        }

        internal void Draw(float elapsed, float strength)
        {
            float phase = elapsed / .78f;
            Fall(left.transform, leftInk, leftHeight, Mathf.Repeat(phase + .17f, 1f), strength);
            Fall(right.transform, rightInk, rightHeight, Mathf.Repeat(phase + .63f, 1f), strength);
        }

        static void Fall(Transform mark, Material ink, float height, float phase, float strength)
        {
            float fall = phase * (.65f + .35f * phase);
            var position = mark.localPosition;
            position.y = Mathf.Lerp(.53f, -.48f, fall);
            mark.localPosition = position;

            // Horizontal spacing and width are authored independently of the vertical motion.
            var scale = mark.localScale;
            scale.y = height * (1f + .09f * fall);
            mark.localScale = scale;
            float appear = Mathf.SmoothStep(0f, 1f, phase / .14f);
            float vanish = Mathf.SmoothStep(0f, 1f, (1f - phase) / .25f);
            ink.SetColor(BaseColor, new Color(1f, 1f, 1f, strength * appear * vanish));
        }

        void OnDestroy()
        {
            if (leftInk) Destroy(leftInk);
            if (rightInk) Destroy(rightInk);
        }
    }
}
