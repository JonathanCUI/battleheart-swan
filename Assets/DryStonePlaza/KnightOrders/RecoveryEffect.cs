using UnityEngine;

namespace Battleheart
{
    public sealed class RecoveryEffect : MonoBehaviour
    {
        [SerializeField] PlazaHealthDisplay display;
        [SerializeField] Renderer ripple;
        [SerializeField] Transform[] motes;
        UnitHealth recipient;
        Material rippleInk;
        float age;
        const float Duration = .78f;
        static readonly int BaseColor = Shader.PropertyToID("_BaseColor");

        internal void Play(UnitHealth unit)
        {
            recipient = unit;
            age = 0f;
            if (!rippleInk) rippleInk = ripple.material;
            Draw();
            gameObject.SetActive(true);
        }

        void LateUpdate()
        {
            age += Time.deltaTime;
            if (!recipient || !recipient.Alive || age >= Duration)
            {
                gameObject.SetActive(false);
                return;
            }
            Draw();
        }

        void Draw()
        {
            transform.position = recipient.transform.position;
            float t = age / Duration;
            float spread = 1f - (1f-t)*(1f-t);
            ripple.transform.localPosition = Vector3.up * (.16f + .11f*spread);
            ripple.transform.localRotation = Quaternion.Euler(0f, 42f*spread, 0f);
            ripple.transform.localScale = Vector3.one * Mathf.Lerp(.48f,.94f,spread);
            rippleInk.SetColor(BaseColor,new Color(1f,1f,1f,1f-Mathf.SmoothStep(0f,1f,t)));

            var view = display.ViewRotation();
            var right = transform.InverseTransformDirection(view * Vector3.right);
            var towardEye = Vector3.ProjectOnPlane(transform.InverseTransformDirection(view * Vector3.back),Vector3.up).normalized;
            for (int i = 0; i < motes.Length; i++)
            {
                var mote = motes[i];
                float u = Mathf.Clamp01((t-i*.095f)/.8f);
                bool visible = u > 0f && u < 1f;
                if (visible != mote.gameObject.activeSelf) mote.gameObject.SetActive(visible);
                if (!visible) continue;
                float side = i == 0 ? -.64f : i == 1 ? .60f : -.25f;
                float x = side * (.68f + .32f * Mathf.Sin(u*Mathf.PI));
                mote.localPosition = right*x + towardEye*(.42f+i*.06f) +
                    Vector3.up*(.40f+i*.14f + u*(i==1?1.43f:1.20f));
                mote.rotation = view * Quaternion.Euler(0f,0f,side*(12f-20f*u));
                float envelope = Mathf.SmoothStep(0f,1f,Mathf.Min(u/.16f,(1f-u)/.42f));
                mote.localScale = Vector3.one * ((i==0 ? .44f : i==1 ? .34f : .25f) * envelope);
            }
        }

        void OnDestroy() { if (rippleInk) Destroy(rippleInk); }
    }
}
