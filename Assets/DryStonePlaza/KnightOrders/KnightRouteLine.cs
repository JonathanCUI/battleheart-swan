using System.Collections.Generic;
using UnityEngine;

namespace Battleheart
{
    public sealed class KnightRouteLine : MonoBehaviour
    {
        const float Width = .155f, Step = .28f, Lift = .095f;
        const float FootRadius = .73f, EndRadius = .13f;
        readonly List<Vector3> curve = new List<Vector3>(32);
        Transform[] pieces;
        Vector3[] ground;
        float[] heights;
        int count;

        void Prepare()
        {
            if (pieces != null) return;
            pieces = new Transform[transform.childCount];
            ground = new Vector3[pieces.Length+1];
            heights = new float[pieces.Length+1];
            for (int i = 0; i < pieces.Length; i++) pieces[i] = transform.GetChild(i);
        }

        public void Clear()
        {
            for (int i = 0; i < count; i++) pieces[i].gameObject.SetActive(false);
            count = 0;
        }

        static float Distance(Vector3 a, Vector3 b) => new Vector2(a.x-b.x,a.z-b.z).magnitude;

        void RoundCorners(Vector3 start, Vector3[] path, int next)
        {
            curve.Clear();
            curve.Add(start);
            for (int i = next; i < path.Length-1; i++)
            {
                var corner = path[i];
                var a = i == next ? start : path[i-1];
                var b = path[i+1];
                float before = Distance(a,corner), after = Distance(corner,b);
                float trim = Mathf.Min(.20f, .22f*Mathf.Min(before,after));
                if (trim < .01f) { curve.Add(corner); continue; }
                var entry = Vector3.Lerp(corner,a,trim/before);
                var exit = Vector3.Lerp(corner,b,trim/after);
                curve.Add(entry);
                curve.Add(.25f*entry + .5f*corner + .25f*exit);
                curve.Add(exit);
            }
            curve.Add(path[path.Length-1]);
        }

        public void Draw(KnightOrders plaza, Vector3 start, Vector3[] path, int next)
        {
            Prepare();
            int oldCount = count;
            count = 0;
            RoundCorners(start,path,next);
            float total = 0f;
            for (int i = 1; i < curve.Count; i++) total += Distance(curve[i-1],curve[i]);
            float begin = Mathf.Min(FootRadius,total), end = total-EndRadius;
            if (end > begin && pieces.Length > 0)
            {
                count = Mathf.Min(pieces.Length,Mathf.CeilToInt((end-begin)/Step));
                int edge = 1;
                float passed = 0f;
                float length = Distance(curve[0],curve[1]);
                for (int i = 0; i <= count; i++)
                {
                    float along = Mathf.Lerp(begin,end,(float)i/count);
                    while (edge < curve.Count-1 && passed+length < along)
                    {
                        passed += length;
                        edge++;
                        length = Distance(curve[edge-1],curve[edge]);
                    }
                    var p = Vector3.Lerp(curve[edge-1],curve[edge],(along-passed)/Mathf.Max(.0001f,length));
                    if (plaza.Surface(p,out var solid)) p = solid;
                    ground[i] = p + Vector3.up*Lift;
                }
                SmoothHeights(plaza);
                for (int i = 0; i < count; i++) SetPiece(i,ground[i]);
            }
            for (int i = count; i < oldCount; i++) pieces[i].gameObject.SetActive(false);
        }

        void SmoothHeights(KnightOrders plaza)
        {
            float a = plaza.RingHeightAt(ground[0],false);
            float b = plaza.RingHeightAt(ground[count],true);
            float relief = 0f, crown = 0f;
            for (int i = 0; i <= count; i++)
            {
                heights[i] = ground[i].y;
                float t = (float)i/count;
                float offset = heights[i]-Mathf.Lerp(a,b,t);
                relief = Mathf.Max(relief,Mathf.Abs(offset));
                crown = Mathf.Max(crown,(offset-.038f)/Mathf.Max(.28f,4f*t*(1f-t)));
            }
            // Bridge the narrow seams between individual cobbles. Follow actual
            // height changes on stairs and long slopes, with the two halos as anchors.
            for (int i = 1; i < count; i++)
            {
                float t = (float)i/count;
                if (relief < .27f)
                    ground[i].y = Mathf.Lerp(a,b,t) + Mathf.Min(crown,.14f)*4f*t*(1f-t);
                else
                {
                    float smooth = (heights[Mathf.Max(i-2,0)] + 4f*heights[i-1] + 6f*heights[i] +
                        4f*heights[i+1] + heights[Mathf.Min(i+2,count)])/16f;
                    ground[i].y = Mathf.Max(heights[i]-.05f,smooth);
                }
            }
            ground[0].y = a;
            ground[count].y = b;
        }

        void SetPiece(int i, Vector3 a)
        {
            var b = ground[i+1];
            var tangent = b-a;
            var t = pieces[i];
            if (tangent.sqrMagnitude < .000001f) { t.gameObject.SetActive(false); return; }
            t.localPosition = (a+b)*.5f;
            t.localRotation = Quaternion.LookRotation(tangent,Vector3.up);
            t.localScale = new Vector3(Width,1f,tangent.magnitude);
            if (!t.gameObject.activeSelf) t.gameObject.SetActive(true);
        }

    }
}
