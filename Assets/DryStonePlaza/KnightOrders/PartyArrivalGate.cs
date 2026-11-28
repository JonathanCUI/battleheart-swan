using UnityEngine;

namespace Battleheart
{
    public sealed class PartyArrivalGate : MonoBehaviour
    {
        [SerializeField] MeshRenderer seal, crest;
        [SerializeField] Transform[] motes;
        [SerializeField] PlazaHealthDisplay display;

        public struct Stroke
        {
            public float start, end, startAngle, sweep, tail, radius, falloff, lift, pitch, opacity;
            public Vector2 center;
        }

        // The mesh baker also uses this score: the tail must lie on the head's earlier path.
        public static readonly Stroke Lead = new Stroke {
            start=.012f, end=.91f, startAngle=196f, sweep=542f, tail=.265f, radius=.57f,
            falloff=.84f, lift=.064f, pitch=.84f, opacity=1f, center=new Vector2(.035f,-.028f)
        };
        public static readonly Stroke Chase = new Stroke {
            start=.145f, end=.865f, startAngle=118f, sweep=452f, tail=.248f, radius=.55f,
            falloff=.71f, lift=.105f, pitch=.73f, opacity=.91f, center=new Vector2(-.066f,.026f)
        };
        public static readonly Stroke Accent = new Stroke {
            start=.355f, end=.825f, startAngle=285f, sweep=341f, tail=.235f, radius=.47f,
            falloff=.61f, lift=.285f, pitch=.448f, opacity=.88f, center=new Vector2(.062f,.040f)
        };

        static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
        Material leadInk, chaseInk, accentInk;
        Transform accent;
        float height;
        Quaternion bearing;

        internal void Open(Vector3 origin, float modelHeight)
        {
            transform.position = origin;
            height = modelHeight;
            if (!leadInk)
            {
                leadInk = crest.material;
                chaseInk = seal.material;
                accent = motes[0];
                accentInk = accent.GetComponent<MeshRenderer>().material;
                accent.gameObject.SetActive(true);
                for (int i=1; i<motes.Length; i++) motes[i].gameObject.SetActive(false);
            }
            SetBearing();
            gameObject.SetActive(true);
            Draw(0f);
        }

        void SetBearing()
        {
            Vector3 right = Quaternion.Inverse(transform.rotation) * (display.ViewRotation() * Vector3.right);
            Vector3 forward = Vector3.Cross(right, Vector3.up);
            bearing = forward.sqrMagnitude > .001f ? Quaternion.LookRotation(forward) : Quaternion.identity;
        }

        internal void Draw(float t)
        {
            if (t < .035f) SetBearing();
            DrawStroke(crest.transform, leadInk, Lead, t);
            DrawStroke(seal.transform, chaseInk, Chase, t);
            DrawStroke(accent, accentInk, Accent, t);
        }

        static float Ease(float value,float start,float end) =>
            Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(start,end,value));

        void DrawStroke(Transform stroke, Material ink, Stroke flight, float t)
        {
            float u = Mathf.InverseLerp(flight.start, flight.end, t);
            // Continuous travel keeps the tip moving between its two accelerations.
            float progress = .465f*u + .245f*Ease(u,.025f,.255f) + .29f*Ease(u,.40f,.685f);
            float angle = flight.startAngle + flight.sweep * progress;
            float radius = flight.radius * Mathf.Exp(-flight.falloff * progress);
            float y = flight.lift + flight.pitch * progress;
            stroke.localPosition = bearing * new Vector3(flight.center.x,y,flight.center.y) * height;
            stroke.localRotation = bearing * Quaternion.Euler(0f,-angle,0f);
            stroke.localScale = height * new Vector3(radius,flight.pitch,radius);
            float launch = Ease(u,0f,.08f);
            float release = 1f-Ease(u,.80f,1f);
            float secondBeat = Ease(u,.39f,.53f)*(1f-Ease(u,.60f,.77f));
            float gain = flight.opacity * launch * release * (.90f + .10f*secondBeat);
            ink.SetColor(BaseColor,new Color(1f,1f,1f,gain));
        }

        internal void Close() => gameObject.SetActive(false);

        void OnDestroy()
        {
            if (leadInk) Destroy(leadInk);
            if (chaseInk) Destroy(chaseInk);
            if (accentInk) Destroy(accentInk);
        }
    }
}
