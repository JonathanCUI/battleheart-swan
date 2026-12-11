using UnityEngine;
using UnityEngine.Rendering;

namespace Battleheart
{
    // All casts on a board contribute to one light dip, including simultaneous casts.
    [DefaultExecutionOrder(420)]
    internal sealed class CastAccentLight : MonoBehaviour
    {
        Light sun;
        Color ambient;
        SphericalHarmonicsL2 probe;
        float sunlight, requested, applied;

        internal void Accent(float strength) => requested = Mathf.Max(requested, strength);

        void LateUpdate()
        {
            if (!Mathf.Approximately(applied, requested))
            {
                if (applied == 0f)
                {
                    sun = RenderSettings.sun;
                    ambient = RenderSettings.ambientLight;
                    probe = RenderSettings.ambientProbe;
                    if (sun) sunlight = sun.intensity;
                }
                SetStrength(requested);
            }
            requested = 0f;
        }

        void SetStrength(float strength)
        {
            float fill = Mathf.Lerp(1f, .22f, strength);
            if (sun) sun.intensity = sunlight * Mathf.Lerp(1f, .30f, strength);
            RenderSettings.ambientLight = new Color(ambient.r * fill, ambient.g * fill, ambient.b * fill, ambient.a);
            RenderSettings.ambientProbe = probe * fill;
            applied = strength;
        }

        void OnDisable()
        {
            if (applied > 0f) SetStrength(0f);
            requested = 0f;
        }
    }
}
