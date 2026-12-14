using UnityEngine;

namespace Battleheart
{
    // The clearing, lamps and canopy projection move together when the MR board moves.
    [ExecuteAlways, DisallowMultipleComponent, DefaultExecutionOrder(460)]
    public sealed class GroveSun : MonoBehaviour
    {
        [SerializeField] Light keyLight;
        [SerializeField, Min(.001f)] float baseIntensity = 1;
        [SerializeField] float clearingYaw = 12.002228f;
        static readonly int Stage = Shader.PropertyToID("_GroveWorldToStage");
        static readonly int Key = Shader.PropertyToID("_GroveKey");
        // Side light keeps the tall canopy shadow along the back of the clearing.
        const float SunElevation = 38f * Mathf.Deg2Rad;
        static readonly Vector3 ToSun = new Vector3(Mathf.Cos(SunElevation), Mathf.Sin(SunElevation), 0f);
        Matrix4x4 previous;
        float previousYaw;

        void OnEnable()
        {
            previous = Matrix4x4.zero;
            LateUpdate();
        }

        void LateUpdate()
        {
            var board = transform.localToWorldMatrix;
            if (previous != board || previousYaw != clearingYaw)
            {
                Quaternion axis = Quaternion.Euler(0, clearingYaw, 0);
                Shader.SetGlobalMatrix(Stage, Matrix4x4.Rotate(Quaternion.Inverse(axis)) * transform.worldToLocalMatrix);
                if (keyLight)
                    keyLight.transform.rotation = transform.rotation * axis * Quaternion.LookRotation(-ToSun, Vector3.up);
                previous = board;
                previousYaw = clearingYaw;
            }

            // Share the encounter's short cast accent without changing the MR background.
            Shader.SetGlobalFloat(Key, keyLight ? Mathf.Clamp(keyLight.intensity / Mathf.Max(.001f,baseIntensity), .1f, 2f) : 1f);
        }

        void OnDisable() => Shader.SetGlobalFloat(Key, 1f);
    }
}
