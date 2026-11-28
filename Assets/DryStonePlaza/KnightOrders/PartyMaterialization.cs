using UnityEngine;

namespace Battleheart
{
    public sealed class PartyMaterialization : MonoBehaviour
    {
        [SerializeField] SkinnedMeshRenderer body, apparition;
        [SerializeField] MeshRenderer contactShadow;
        [SerializeField] float height;

        static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
        const float Cutoff = .17f;
        Material[] phases;
        Color[] tints;
        Material shadowInk;
        Color shadowColor;
        bool complete;

        internal float Height => height;
        internal static float Front(float t)
        {
            float u = Mathf.InverseLerp(.025f, .91f, t);
            return Mathf.Lerp(-.105f, 1.055f, Mathf.Lerp(u, u * u * (3f - 2f * u), .20f));
        }

        internal void Begin()
        {
            if (phases == null)
            {
                apparition.shadowCastingMode = body.shadowCastingMode;
                apparition.receiveShadows = body.receiveShadows;
                phases = apparition.materials;
                tints = new Color[phases.Length];
                for (int i = 0; i < phases.Length; i++) tints[i] = phases[i].GetColor(BaseColor);
                shadowInk = contactShadow.material;
                shadowColor = shadowInk.GetColor(BaseColor);
            }
            complete = false;
            body.gameObject.SetActive(false);
            apparition.gameObject.SetActive(true);
            contactShadow.gameObject.SetActive(true);
            Draw(0f);
        }

        internal void Draw(float t)
        {
            if (complete) return;
            if (t >= .94f) { Finish(); return; }
            float front = Front(t);
            for (int i = 0; i < phases.Length; i++)
            {
                // The three colored sections share a continuous height/noise field with
                // the blue edge and the sparse filaments just ahead of it.
                float advance = i < 3 ? 0f : i < 6 ? .026f : .112f;
                Color color = tints[i];
                color.a = Mathf.Clamp01(Cutoff / (.96f - .77f * Mathf.Min(front + advance, 1.02f)));
                phases[i].SetColor(BaseColor, color);
            }
            Color shadow = shadowColor;
            shadow.a *= Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.17f, .51f, t));
            shadowInk.SetColor(BaseColor, shadow);
        }

        internal void Finish()
        {
            if (complete) return;
            body.gameObject.SetActive(true);
            apparition.gameObject.SetActive(false);
            contactShadow.gameObject.SetActive(true);
            if (shadowInk) shadowInk.SetColor(BaseColor, shadowColor);
            complete = true;
        }

        void OnDestroy()
        {
            if (phases != null) foreach (var material in phases) if (material) Destroy(material);
            if (shadowInk) Destroy(shadowInk);
        }
    }
}
