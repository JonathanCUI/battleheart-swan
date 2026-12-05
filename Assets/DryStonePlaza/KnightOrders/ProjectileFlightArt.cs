using UnityEngine;

namespace Battleheart
{
    // The parent projectile supplies the pose and lifetime. These render-only
    // children stay in board units, including when the MR table moves or tilts.
    public sealed class ProjectileFlightArt : MonoBehaviour
    {
        [SerializeField] PlazaHealthDisplay display;
        [SerializeField] Transform glow, leaves;
        [SerializeField] ProjectileTrail trail;
        float age;

        internal void CreateIndependentTrail()
        {
            trail=Instantiate(trail,trail.transform.parent,false);
            trail.name="Aimed Shot trail";
            trail.gameObject.SetActive(false);
        }

        void OnEnable()
        {
            age = 0f;
            if (trail) trail.Begin(transform);
            Draw();
        }

        void LateUpdate()
        {
            age += Time.deltaTime;
            Draw();
        }

        void OnDisable() { if (trail) trail.Finish(); }

        void Draw()
        {
            var view = display.ViewRotation();
            if (leaves)
            {
                glow.rotation = view;
                leaves.localRotation = Quaternion.AngleAxis(27f + age*315f,Vector3.forward);
                float beat = 1f + .08f*Mathf.Sin(age*18f);
                glow.localScale = Vector3.one*beat;
                return;
            }
            // Keep the drawn point aimed along the shot in the viewer's plane.
            var normal=view*Vector3.forward;
            var along=Vector3.ProjectOnPlane(transform.forward,normal);
            glow.rotation=along.sqrMagnitude>.0001f
                ? Quaternion.LookRotation(normal,Vector3.Cross(normal,along)) : view;
            float foreshorten=Mathf.Clamp(along.magnitude,.18f,1f);
            glow.localScale=new Vector3(foreshorten,1f,1f);
        }
    }
}
