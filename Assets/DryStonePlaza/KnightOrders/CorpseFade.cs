using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Battleheart
{
    // Instances exist only during the fade. Other enemies can use the same original materials.
    sealed class CorpseFade
    {
        static readonly int Opacity = Shader.PropertyToID("_Opacity");
        static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
        readonly List<(Renderer renderer, Material[] original)> restored = new();
        readonly List<Material> bodies = new();
        readonly List<(Material material, Color color)> translucent = new();

        internal CorpseFade(Transform enemy)
        {
            var shader = Resources.Load<Shader>("CombatRendering/CorpseFade");
            foreach (var renderer in enemy.GetComponentsInChildren<Renderer>())
            {
                if (!renderer.enabled || !(renderer is MeshRenderer || renderer is SkinnedMeshRenderer)) continue;
                var originals = renderer.sharedMaterials;
                var fading = (Material[])originals.Clone();
                for (int i = 0; i < fading.Length; i++)
                {
                    var original = originals[i];
                    if (!original || !original.HasProperty(BaseColor)) continue;
                    if (original.renderQueue >= (int)RenderQueue.Transparent)
                    {
                        // Includes the baked contact-shadow decal under a skeleton.
                        fading[i] = new Material(original);
                        translucent.Add((fading[i], original.GetColor(BaseColor)));
                    }
                    else
                    {
                        // Preserve the grove lighting as a body fades, including the metal rim.
                        bool grove = original.shader.name == "Battleheart/Amber Grove";
                        var material = new Material(grove ? original.shader : shader);
                        material.CopyPropertiesFromMaterial(original);
                        material.renderQueue = (int)RenderQueue.Transparent;
                        if (grove)
                        {
                            material.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
                            material.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
                            material.SetInt("_ZWrite", 0);
                            material.SetShaderPassEnabled("ShadowCaster", false);
                            material.SetShaderPassEnabled("DepthOnly", false);
                        }
                        else if (original.shader.name == "Universal Render Pipeline/Simple Lit")
                            material.EnableKeyword("_CORPSE_SIMPLE_LIT");
                        bodies.Add(material);
                        fading[i] = material;
                    }
                }
                restored.Add((renderer, originals));
                renderer.sharedMaterials = fading;
            }
        }

        internal void SetOpacity(float opacity)
        {
            foreach (var material in bodies) material.SetFloat(Opacity, opacity);
            foreach (var slot in translucent)
            {
                var color = slot.color;
                color.a *= opacity;
                slot.material.SetColor(BaseColor, color);
            }
        }

        internal void Release()
        {
            foreach (var slot in restored) if (slot.renderer) slot.renderer.sharedMaterials = slot.original;
            foreach (var material in bodies) Object.Destroy(material);
            foreach (var slot in translucent) Object.Destroy(slot.material);
        }
    }
}
