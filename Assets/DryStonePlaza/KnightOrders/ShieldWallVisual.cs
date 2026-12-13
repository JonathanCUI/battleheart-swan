using UnityEngine;

namespace Battleheart
{
    internal sealed class ShieldWallVisual : MonoBehaviour
    {
        UnitHealth wearer;

        internal static ShieldWallVisual Create(UnitHealth wearer, Transform board)
        {
            var prefab = Resources.Load<GameObject>("CombatVfx/Par_YellowShield");
            var shell = Instantiate(prefab, board, false);
            var body = wearer.GetComponent<CapsuleCollider>();
            Vector3 center = wearer.transform.position + board.TransformVector(Vector3.up);
            float height = 2f;
            if (body && body.direction == 1)
            {
                center = body.transform.TransformPoint(body.center);
                height = board.InverseTransformVector(body.transform.TransformVector(Vector3.up * body.height)).magnitude;
            }

            shell.transform.position = center;
            shell.transform.localScale = Vector3.one * (height * .27f);
            shell.transform.SetParent(wearer.transform, true);
            var visual = shell.AddComponent<ShieldWallVisual>();
            visual.wearer = wearer;
            SpellAccent.Create(board, PlayerSpell.Ward, wearer, shell.transform);
            return visual;
        }

        void LateUpdate()
        {
            if (!wearer || !wearer.Shielded)
                gameObject.SetActive(false);
        }
    }
}
