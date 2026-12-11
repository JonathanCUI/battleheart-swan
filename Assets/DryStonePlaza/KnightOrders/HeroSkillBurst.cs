using UnityEngine;

namespace Battleheart
{
    [DefaultExecutionOrder(360)]
    public sealed class HeroSkillBurst : MonoBehaviour
    {
        internal const float ApproachTime = .20f;
        const float Recovery = .31f;
        static readonly int BurstAge = Shader.PropertyToID("_BurstAge");
        static readonly int RayDelay = Shader.PropertyToID("_RayDelay");
        static readonly int Energy = Shader.PropertyToID("_Energy");
        MaterialPropertyBlock rayProperties;
        CastAccentLight boardLight;
        SkinnedMeshRenderer caster, rim;
        Transform chest, neck;
        MeshRenderer rays;
        Material rimInk;
        float remainingToRelease;
        float flashAge;
        int flashFrame;
        int preparedFrame;
        bool released;

        internal static HeroSkillBurst Create(Transform hero, Transform board, SkinnedMeshRenderer skin)
        {
            var root = new GameObject("Hero skill release");
            root.SetActive(false);
            root.transform.SetParent(board, false);
            root.transform.SetPositionAndRotation(hero.position, board.rotation);
            root.transform.localScale = Vector3.one * .91f;
            root.transform.SetParent(hero, true);
            var burst = root.AddComponent<HeroSkillBurst>();
            if (!board.TryGetComponent(out burst.boardLight))
                burst.boardLight = board.gameObject.AddComponent<CastAccentLight>();
            burst.caster = skin;
            burst.rayProperties = new MaterialPropertyBlock();
            var prefab = Resources.Load<GameObject>("HeroCast/ReleaseRays");
            burst.rays = Instantiate(prefab, root.transform, false).GetComponent<MeshRenderer>();
            if (skin)
            {
                var bones = skin.bones;
                // The mounted healer's human torso shares a skeleton with the deer.
                burst.chest = System.Array.Find(bones, b => b && b.name == "chest_man")
                    ?? System.Array.Find(bones, b => b && b.name == "chest")
                    ?? System.Array.Find(bones, b => b && b.name == "bip_spine_2");
                if (!burst.chest)
                {
                    burst.chest = System.Array.Find(bones, b => b && b.name == "body");
                    burst.neck = System.Array.Find(bones, b => b && b.name == "neck");
                }
                burst.rimInk = new Material(Resources.Load<Shader>("CombatRendering/CastRim"));
                burst.rim = UnitHealth.CreateTintOverlay(skin, burst.rimInk);
                burst.rim.name = "Skill light on caster";
                // Relight the actual costume so the accent preserves faces and painted markings.
                var slots = skin.sharedMaterials;
                var look = new MaterialPropertyBlock();
                for (int i = 0; i < slots.Length; i++)
                {
                    var source = slots[i];
                    if (!source) continue;
                    var tex = source.mainTexture;
                    var scale = source.mainTextureScale;
                    var offset = source.mainTextureOffset;
                    look.SetTexture("_BaseMap", tex ? tex : Texture2D.whiteTexture);
                    look.SetVector("_BaseMap_ST", new Vector4(scale.x, scale.y, offset.x, offset.y));
                    look.SetColor("_BaseColor", source.HasProperty("_BaseColor") ? source.GetColor("_BaseColor") : Color.white);
                    burst.rim.SetPropertyBlock(look, i);
                }
            }
            return burst;
        }

        // The attack owns this clock. An interrupted wind-up cannot produce a release flash.
        internal void Prepare(float remaining)
        {
            rayProperties.SetFloat(RayDelay, 0f);
            preparedFrame = Time.frameCount;
            released = false;
            remainingToRelease = remaining;
            if (!gameObject.activeSelf)
            {
                gameObject.SetActive(true);
                Draw(-remaining);
            }
        }

        internal void Play()
        {
            // Instant casts show the converging rays during the hold; the core flashes on release.
            bool hasLeadIn = gameObject.activeSelf && !released && preparedFrame >= Time.frameCount - 1;
            rayProperties.SetFloat(RayDelay, hasLeadIn ? 0f : .12f);
            released = true;
            flashAge = 0f;
            flashFrame = Time.frameCount;
            gameObject.SetActive(true);
            Draw(0f);
        }

        void LateUpdate()
        {
            // The wind-up follows the animation. The light finishes while combat is held.
            if (released && Time.frameCount != flashFrame) flashAge += KnightOrders.PresentationStep;
            float age = released ? flashAge : -remainingToRelease;
            if ((!released && preparedFrame != Time.frameCount) || age >= Recovery)
                gameObject.SetActive(false);
            else Draw(age);
        }

        void Draw(float age)
        {
            var center = chest ? (neck ? Vector3.Lerp(chest.position, neck.position, .52f) : chest.position)
                : caster ? caster.bounds.center : transform.TransformPoint(Vector3.up * 1.18f);
            rays.transform.position = center;
            rayProperties.SetFloat(BurstAge, age);
            rays.SetPropertyBlock(rayProperties);

            float rise = Mathf.SmoothStep(0f, 1f, (age + ApproachTime) / .065f);
            float recover = 1f - Mathf.SmoothStep(0f, 1f, (age - .12f) / .18f);
            boardLight.Accent(rise * recover);
            if (rim)
            {
                float peak = 1f - Mathf.SmoothStep(0f, 1f, Mathf.Abs(age) / .072f);
                rimInk.SetFloat(Energy, rise * (.48f * recover + .66f * peak));
                rim.gameObject.SetActive(true);
            }
        }

        void OnDisable() { if (rim) rim.gameObject.SetActive(false); }
        void OnDestroy()
        {
            if (rim) Destroy(rim.gameObject);
            if (rimInk) Destroy(rimInk);
        }
    }
}
