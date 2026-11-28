using UnityEngine;

namespace Battleheart
{
    public sealed class SlowFeedbackLook : ScriptableObject
    {
        public enum Appearance
        {
            [InspectorName("肩侧流光")] Wisp,
            [InspectorName("下沉薄雾")] Veil,
            [InspectorName("流金沙漏")] Hourglass,
            [InspectorName("下压箭羽")] Downstroke,
            [InspectorName("双侧下落")] Paired
        }

        [SerializeField, InspectorName("三名队员的减速外观")] Appearance selected;
        public Appearance Selected => selected;
    }
}
