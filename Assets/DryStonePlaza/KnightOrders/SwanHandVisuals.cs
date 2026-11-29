using ByteDance.PICO.XR;
using UnityEngine;
using UnityEngine.Rendering;

namespace Battleheart
{
    public sealed class SwanHandVisuals : MonoBehaviour
    {
        static readonly int Pinch = Shader.PropertyToID("_Pinch");
        readonly GameObject[] hands = new GameObject[2];
        readonly Material[] materials = new Material[2];
        readonly float[] highlights = new float[2];
        readonly bool[] seen = new bool[2];

        void Awake()
        {
            var shader = Resources.Load<Shader>("SwanBlueHand");
            if (!shader || !shader.isSupported) {
                Debug.LogError("Swan blue hands: hand shader unavailable.");
                return;
            }
            for (int side = 0; side < hands.Length; side++) {
                var source = Resources.Load<GameObject>(side == 0 ? "Prefabs/HandLeft" : "Prefabs/HandRight");
                if (!source) continue;
                // The SDK supplies wrist poses relative to the tracking origin.
                var hand = hands[side] = Instantiate(source, transform.parent, false);
                hand.name = side == 0 ? "Left blue hand" : "Right blue hand";
                hand.SetActive(false);
                var material = materials[side] = new Material(shader);
                var ray = hand.transform.Find("RayPose");
                foreach (var surface in hand.GetComponentsInChildren<Renderer>(true)) {
                    if (!(surface is SkinnedMeshRenderer skin) || (ray && surface.transform.IsChildOf(ray))) {
                        surface.forceRenderingOff = true;
                        continue;
                    }
                    var slots = skin.sharedMaterials;
                    for (int i = 0; i < slots.Length; i++) slots[i] = material;
                    skin.sharedMaterials = slots;
                    skin.shadowCastingMode = ShadowCastingMode.Off;
                    skin.receiveShadows = false;
                    skin.updateWhenOffscreen = true;
                    skin.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
                }
            }
            Debug.Log($"Swan blue hands: ready left={hands[0]!=null} right={hands[1]!=null}");
        }

        internal void SetPose(int side, bool tracked, ref HandJointLocations joints, bool pinched)
        {
            var hand = hands[side];
            if (!hand) return;
            const HandLocationStatus valid = HandLocationStatus.PositionValid | HandLocationStatus.OrientationValid;
            bool visible = tracked && joints.jointCount >= (int)HandJoint.JointMax &&
                joints.jointLocations.Length >= (int)HandJoint.JointMax &&
                (joints.jointLocations[(int)HandJoint.JointWrist].locationStatus & valid) == valid;
            if (hand.activeSelf != visible) hand.SetActive(visible);
            float highlight = visible ? Mathf.MoveTowards(highlights[side], pinched ? 1f : 0f,
                Time.unscaledDeltaTime * (pinched ? 20f : 15f)) : 0f;
            SetHighlight(side, highlight);
            if (visible && !seen[side]) {
                seen[side] = true;
                Debug.Log("Swan blue hands: tracking " + hand.name);
            }
        }

        void SetHighlight(int side, float value)
        {
            if (value == highlights[side]) return;
            highlights[side] = value;
            materials[side].SetFloat(Pinch, value);
        }

        internal void Hide()
        {
            for (int side = 0; side < hands.Length; side++) {
                if (hands[side]) hands[side].SetActive(false);
                SetHighlight(side, 0f);
            }
        }

        void OnDisable() => Hide();

        void OnDestroy()
        {
            foreach (var hand in hands) if (hand) Destroy(hand);
            foreach (var material in materials) if (material) Destroy(material);
        }
    }
}
