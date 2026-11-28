using UnityEngine;

namespace Battleheart
{
    public sealed class SlowShackle : MonoBehaviour
    {
        [SerializeField] UnitHealth wearer;
        [SerializeField] KnightOrders orders;
        [SerializeField] PlazaHealthDisplay display;
        [SerializeField] SlowFeedbackLook look;
        [SerializeField] Transform ribbon;
        [SerializeField] Transform[] joints;
        [SerializeField] SkinnedMeshRenderer wisp, veil, downstroke;

        [SerializeField] PairedDescent paired;
        bool UsePair => appearance == SlowFeedbackLook.Appearance.Paired && paired;

        static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
        Material wispInk, veilInk, downstrokeInk, activeInk;
        float elapsed, strength, sway;
        Vector3 lastBoardPosition;
        SlowFeedbackLook.Appearance appearance;

        internal bool UsesHourglass => look && look.Selected == SlowFeedbackLook.Appearance.Hourglass;

        internal void Show()
        {
            if (UsesHourglass || !orders.isActiveAndEnabled || gameObject.activeSelf) return;
            appearance = look.Selected;
            if (paired) paired.gameObject.SetActive(UsePair);
            ribbon.gameObject.SetActive(!UsePair);
            if (!UsePair) SelectRibbon();
            elapsed = sway = 0f;
            strength = UsePair ? .45f : .36f;
            lastBoardPosition = orders.Board.InverseTransformPoint(wearer.transform.position);
            gameObject.SetActive(true);
            Draw(0f);
        }

        void SelectRibbon()
        {
            bool useVeil = appearance == SlowFeedbackLook.Appearance.Veil;
            bool useArrow = appearance == SlowFeedbackLook.Appearance.Downstroke && downstroke;
            wisp.gameObject.SetActive(!useVeil && !useArrow);
            veil.gameObject.SetActive(useVeil);
            if (downstroke) downstroke.gameObject.SetActive(useArrow);

            if (useArrow) activeInk = Instance(downstroke, ref downstrokeInk);
            else if (useVeil) activeInk = Instance(veil, ref veilInk);
            else activeInk = Instance(wisp, ref wispInk);
        }

        static Material Instance(Renderer layer, ref Material ink)
        {
            if (!ink) ink = layer.material;
            return ink;
        }

        void LateUpdate()
        {
            if (!wearer.Alive || !orders.isActiveAndEnabled)
            {
                gameObject.SetActive(false);
                return;
            }
            bool slowed = wearer.MovementMultiplier < 1f;
            float dt = Time.deltaTime;
            strength = Mathf.MoveTowards(strength, slowed ? 1f : 0f, dt * (slowed ? (UsePair ? 8f : 6f) : 5f));
            if (strength <= 0f)
            {
                gameObject.SetActive(false);
                return;
            }
            elapsed += dt;
            Draw(dt);
        }

        void Draw(float dt)
        {
            transform.rotation = display.ViewRotation();
            if (UsePair)
            {
                paired.Draw(elapsed, strength);
                return;
            }
            var board = orders.Board;
            var point = board.InverseTransformPoint(wearer.transform.position);
            var right = board.InverseTransformDirection(transform.right);
            float lateralSpeed = Vector3.Dot(point - lastBoardPosition, right) / Mathf.Max(.001f, dt);
            sway = Mathf.Lerp(sway, Mathf.Clamp(-lateralSpeed * .075f, -.18f, .18f), 1f - Mathf.Exp(-7.5f * dt));
            lastBoardPosition = point;

            if (appearance == SlowFeedbackLook.Appearance.Downstroke && downstroke)
            {
                DrawDownstroke();
                return;
            }
            bool broad = appearance == SlowFeedbackLook.Appearance.Veil;
            // A single pass moves down the body. The soft ends meet at near-zero opacity.
            float period = broad ? 1.54f : 1.26f;
            float phase = Mathf.Repeat(elapsed / period + .15f, 1f);
            float fall = phase * (.64f + .36f * phase);
            float shoulder = broad ? -.13f : -.44f;
            float width = broad ? 1.06f : .47f;
            float height = broad ? .84f : .79f;
            float bend = Mathf.Sin(Mathf.PI * phase);
            ribbon.localPosition = new Vector3(shoulder - (broad ? .10f : .14f) * bend,
                Mathf.Lerp(.54f, -.40f, fall), -.75f);
            ribbon.localScale = new Vector3(width, height, 1f);
            // The head leads; the tail curls and drags a little as the wearer changes direction.
            for (int i = 0; i < joints.Length; i++)
            {
                float tail = i / (float)(joints.Length - 1);
                float flutter = Mathf.Sin(phase * 4.8f - tail * 2.2f);
                float drift = tail * (sway / width + .11f * flutter) - .043f * (1f-tail) * bend;
                joints[i].localPosition = new Vector3(drift, (tail - .5f) * (.86f + .24f * bend), 0f);
                float spread = broad ? .84f + .19f * bend + .10f * flutter : .88f + .16f * bend;
                joints[i].localScale = new Vector3(spread, 1f, 1f);
            }
            float arrive = Mathf.SmoothStep(0f, 1f, phase / .16f);
            float dissolve = Mathf.SmoothStep(0f, 1f, (1f - phase) / .31f);
            activeInk.SetColor(BaseColor, new Color(1f, 1f, 1f, strength * arrive * dissolve * (broad ? .78f : .91f)));
        }

        void DrawDownstroke()
        {
            const float period = 1.16f;
            float phase = Mathf.Repeat(elapsed / period + .07f, 1f);
            float open = Mathf.SmoothStep(0f, 1f, phase / .23f);
            float press = Mathf.SmoothStep(0f, 1f, (phase - .21f) / .34f);
            float lift = Mathf.SmoothStep(0f, 1f, (phase - .69f) / .31f);
            float weight = press * (1f - lift);
            float windup = open * (1f - press);
            ribbon.localPosition = new Vector3(-.57f - .036f * weight, .34f + .055f * windup - .67f * weight, -.75f);
            ribbon.localScale = new Vector3(.58f, .66f, 1f);

            // The point leads the push; the wider, higher rows of the feather follow it.
            for (int i = 0; i < joints.Length; i++)
            {
                float row = i / (float)(joints.Length - 1);
                float delayed = Mathf.SmoothStep(0f, 1f, (phase - .21f - .10f * row) / .34f);
                float drag = (press - delayed) * (1f - lift);
                float spread = 1f + row * (.30f * windup - .31f * weight);
                float height = row - .5f + .31f * drag + row * .13f * weight;
                joints[i].localPosition = new Vector3(row * sway * .72f, height, 0f);
                joints[i].localScale = new Vector3(spread, 1f, 1f);
            }
            // Leave one faint silhouette between pulses while the slow is still active.
            float settle = Mathf.SmoothStep(0f, 1f, (phase - .55f) / .25f);
            float visibility = .32f + .68f * open * (1f - settle);
            activeInk.SetColor(BaseColor, new Color(1f, 1f, 1f, strength * visibility));
        }

        void OnDestroy()
        {
            if (wispInk) Destroy(wispInk);
            if (veilInk) Destroy(veilInk);
            if (downstrokeInk) Destroy(downstrokeInk);
        }
    }
}
