using UnityEngine;

namespace Battleheart
{
    [ExecuteAlways, DisallowMultipleComponent]
    public sealed class JungleBreeze : MonoBehaviour
    {
        [SerializeField, Range(0f, 2f)] float strength = 1f;
        [SerializeField, Min(0f)] float groundContactHeight;

        static readonly int Clock = Shader.PropertyToID("_JungleBreezeClock");
        static readonly int WorldToBoard = Shader.PropertyToID("_JungleBreezeWorldToBoard");
        static readonly int BoardToWorld = Shader.PropertyToID("_JungleBreezeBoardToWorld");
        static readonly int ContactRamp = Shader.PropertyToID("_JungleContactRamp");
        Matrix4x4 previousBoard;
        float previousContactHeight = -1f;
#if UNITY_EDITOR
        double nextPreview;
#endif

        void OnEnable()
        {
            previousBoard = Matrix4x4.zero;
            LateUpdate();
#if UNITY_EDITOR
            UnityEditor.EditorApplication.update += Preview;
#endif
        }

#if UNITY_EDITOR
        void Preview()
        {
            if (Application.isPlaying || Application.isBatchMode || UnityEditor.EditorApplication.isCompiling)
                return;
            double now = UnityEditor.EditorApplication.timeSinceStartup;
            if (now < nextPreview || UnityEditor.SceneView.lastActiveSceneView == null)
                return;
            nextPreview = now + 1d / 24d;
            LateUpdate();
            UnityEditor.SceneView.RepaintAll();
        }
#endif

        void LateUpdate()
        {
            var board = transform.localToWorldMatrix;
            if (board != previousBoard)
            {
                Shader.SetGlobalMatrix(WorldToBoard, transform.worldToLocalMatrix);
                Shader.SetGlobalMatrix(BoardToWorld, board);
            }
            if (board != previousBoard || previousContactHeight != groundContactHeight)
            {
                // Dot the plane with a world position to fade from the forest floor to the open air.
                var ramp = Vector4.zero;
                if (groundContactHeight > 0f)
                {
                    ramp = -transform.worldToLocalMatrix.GetRow(1) / groundContactHeight;
                    ramp.w += 1f;
                }
                Shader.SetGlobalVector(ContactRamp, ramp);
                previousContactHeight = groundContactHeight;
            }
            previousBoard = board;

            // All view, depth and shadow passes read the same time, including both XR eyes.
            var time = Application.isPlaying ? Time.unscaledTime : Time.realtimeSinceStartup;
            Shader.SetGlobalVector(Clock, new Vector4(time, strength, 0f, 0f));
        }

        void OnDisable()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.update -= Preview;
#endif
            Shader.SetGlobalVector(Clock, Vector4.zero);
            Shader.SetGlobalVector(ContactRamp, Vector4.zero);
        }
    }
}
