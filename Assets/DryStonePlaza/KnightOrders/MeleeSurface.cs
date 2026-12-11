using UnityEngine;

namespace Battleheart
{
    [RequireComponent(typeof(Animator))]
    public sealed class MeleeSurface : MonoBehaviour
    {
        [SerializeField] SkinnedMeshRenderer skin;
        [SerializeField] Mesh damageGeometry;
        [SerializeField] Transform weapon, shield;
        [SerializeField] Vector3[] bladeRim, shieldRim;
        [SerializeField] Material white;
        int[] bodyTriangles;
        Vector3[] bindVertices, vertices;
        BoneWeight[] weights;
        Matrix4x4[] bindPoses, skinning;
        Transform[] bones;
        Animator animator;
        Vector3[] previous, current;
        float previousPhase = -1f;
        Transform posingLimb, posingRig;
        Vector3 rigBase, limbBase, rigOffset, limbOffset;
        bool poseApplied;
        int poseFrame;
        float release;
        internal Material HitTint => white;
        internal SkinnedMeshRenderer Skin => skin;

        internal bool TryGetShieldContact(out Vector3 contact)
        {
            contact = default;
            if (!shield || !weapon || shieldRim == null || shieldRim.Length == 0 ||
                bladeRim == null || bladeRim.Length == 0) return false;
            Vector3 center = Vector3.zero;
            foreach (var vertex in shieldRim) center += vertex;
            center = shield.TransformPoint(center / shieldRim.Length);
            // The blade crosses the shield face. Locate the nearest point along its posed edge.
            float best = float.PositiveInfinity;
            Vector3 from = weapon.TransformPoint(bladeRim[bladeRim.Length - 1]);
            foreach (var vertex in bladeRim)
            {
                Vector3 to = weapon.TransformPoint(vertex);
                Vector3 edge = to - from;
                float t = Mathf.Clamp01(Vector3.Dot(center - from, edge) / Mathf.Max(edge.sqrMagnitude, 1e-12f));
                Vector3 point = from + t * edge;
                float distance = (point - center).sqrMagnitude;
                if (distance < best) { best = distance; contact = point; }
                from = to;
            }
            contact = Vector3.Lerp(center, contact, .5f);
            return true;
        }

        void Awake()
        {
            animator = GetComponent<Animator>();
            int capacity = Mathf.Max(bladeRim?.Length ?? 0, shieldRim?.Length ?? 0);
            previous = new Vector3[capacity];
            current = new Vector3[capacity];
            bindVertices = damageGeometry.vertices;
            vertices = new Vector3[bindVertices.Length];
            bodyTriangles = damageGeometry.triangles;
            weights = damageGeometry.boneWeights;
            bindPoses = damageGeometry.bindposes;
            bones = skin.bones;
            skinning = new Matrix4x4[bindPoses.Length];
        }
        void OnDisable()
        {
            RemovePose();
            release=0f;
            ResetStroke();
        }

        // Remove only the previous render-frame offset before the Animator samples its next pose.
        void Update() => RemovePose();

        void RemovePose()
        {
            if (!poseApplied) return;
            posingRig.localPosition=rigBase;
            if (posingLimb!=posingRig) posingLimb.localPosition=limbBase;
            poseApplied=false;
        }

        void ApplyPose(float weight)
        {
            rigBase=posingRig.localPosition;
            limbBase=posingLimb.localPosition;
            posingRig.position+=rigOffset*weight;
            if (posingLimb!=posingRig) posingLimb.position+=limbOffset*weight;
            poseApplied=true;
        }

        void LateUpdate()
        {
            if (poseFrame==Time.frameCount || release<=0f) return;
            release=Mathf.Max(0f,release-Time.deltaTime);
            if (release>0f) ApplyPose(Mathf.SmoothStep(0f,1f,release/.12f));
        }

        bool GuideContact(MeleeSurface defender, Transform joint, Vector3[] rim, float blend, out Vector3 point)
        {
            // Select an actual posed body vertex and a point on the visible striking edge.
            // Distribute the short reach correction over the lean and attacking limb.
            point=default;
            float closest=float.PositiveInfinity;
            int edge=0;
            var intoSkin=defender.skin.transform.worldToLocalMatrix*joint.localToWorldMatrix;
            for (int i=0;i<rim.Length;i++)
            {
                var tip=intoSkin.MultiplyPoint3x4(rim[i]);
                foreach (var vertex in defender.vertices)
                {
                    float d=(vertex-tip).sqrMagnitude;
                    if (d>=closest) continue;
                    closest=d;edge=i;point=vertex;
                }
            }
            point=defender.skin.transform.TransformPoint(point);
            var correction=(point-joint.TransformPoint(rim[edge]))*blend;
            posingRig=joint;
            while(posingRig.parent && posingRig.parent!=transform) posingRig=posingRig.parent;
            posingLimb=joint.parent && joint.parent!=transform ? joint.parent : joint;
            if (!posingRig.parent || posingRig==transform) return false;
            var planar=Vector3.ProjectOnPlane(correction,transform.up);
            rigOffset=posingRig==posingLimb ? correction : planar*.58f;
            limbOffset=correction-rigOffset;
            ApplyPose(1f);
            release=.12f;
            poseFrame=Time.frameCount;
            // Both points now occupy the same place in the current rendered pose.
            return (defender.skin.transform.InverseTransformPoint(joint.TransformPoint(rim[edge])) -
                defender.skin.transform.InverseTransformPoint(point)).sqrMagnitude<.000001f;
        }
        internal void ResetStroke() => previousPhase = -1f;

        // Sample after the Animator has written the bones. All narrow-phase work is in
        // the defender's mesh coordinates so tilting/scaling the MR board is harmless.
        internal bool Touch(MeleeSurface defender, bool bash, int state, float open, float close, out Vector3 contact)
        {
            contact = default;
            var pose = animator.GetCurrentAnimatorStateInfo(0);
            if (animator.IsInTransition(0)) pose = animator.GetNextAnimatorStateInfo(0);
            if (pose.fullPathHash != state) { ResetStroke(); return false; }
            float phase = pose.normalizedTime;
            var rim = bash ? shieldRim : bladeRim;
            var intoBody = defender.skin.transform.worldToLocalMatrix * (bash ? shield : weapon).localToWorldMatrix;
            for (int i = 0; i < rim.Length; i++) current[i] = intoBody.MultiplyPoint3x4(rim[i]);
            bool sweep = previousPhase >= 0f && phase > previousPhase;
            bool active = phase >= open && (sweep ? previousPhase < close : phase <= close);
            bool hit = false;
            if (active)
            {
                float first = sweep ? Mathf.InverseLerp(previousPhase, phase, open) : 1f;
                float last = sweep ? Mathf.InverseLerp(previousPhase, phase, close) : 1f;
                for (int i = 0; i < rim.Length; i++)
                {
                    var start = previous[i];
                    previous[i] = Vector3.Lerp(start, current[i], first);
                    current[i] = Vector3.Lerp(start, current[i], last);
                }
                hit = defender.Intersects(previous, current, rim.Length, out contact);
                float progress=Mathf.InverseLerp(open,close,phase);
                if (!hit && progress>.20f && rim.Length>=3)
                {
                    float weight=Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(.20f,.76f,progress));
                    hit=GuideContact(defender,bash?shield:weapon,rim,weight,out contact);
                    intoBody=defender.skin.transform.worldToLocalMatrix*(bash?shield:weapon).localToWorldMatrix;
                }
            }
            // Keep the actual end pose, including on a frame straddling a window boundary.
            for (int i = 0; i < rim.Length; i++) previous[i] = intoBody.MultiplyPoint3x4(rim[i]);
            previousPhase = phase;
            return hit;
        }

        bool Intersects(Vector3[] from, Vector3[] to, int count, out Vector3 contact)
        {
            contact = default;
            if (count < 3) return false;
            // Use the same bind poses and weights as the visible mesh. Both actors
            // stay in the same coordinate frame even on a scaled, rotating tabletop.
            var intoSkin = skin.transform.worldToLocalMatrix;
            for (int i=0;i<skinning.Length;i++)
                skinning[i]=intoSkin*bones[i].localToWorldMatrix*bindPoses[i];
            for (int i=0;i<vertices.Length;i++)
            {
                var w=weights[i]; var v=bindVertices[i];
                var p=skinning[w.boneIndex0].MultiplyPoint3x4(v)*w.weight0;
                if (w.weight1>0) p+=skinning[w.boneIndex1].MultiplyPoint3x4(v)*w.weight1;
                if (w.weight2>0) p+=skinning[w.boneIndex2].MultiplyPoint3x4(v)*w.weight2;
                if (w.weight3>0) p+=skinning[w.boneIndex3].MultiplyPoint3x4(v)*w.weight3;
                vertices[i]=p;
            }
            var bounds = new Bounds(to[0], Vector3.zero);
            for (int i = 0; i < count; i++) { bounds.Encapsulate(from[i]); bounds.Encapsulate(to[i]); }
            var lo = bounds.min; var hi = bounds.max;
            for (int t = 0; t < bodyTriangles.Length; t += 3)
            {
                var a = vertices[bodyTriangles[t]]; var b = vertices[bodyTriangles[t+1]]; var c = vertices[bodyTriangles[t+2]];
                if ((a.x<lo.x && b.x<lo.x && c.x<lo.x) || (a.x>hi.x && b.x>hi.x && c.x>hi.x) ||
                    (a.y<lo.y && b.y<lo.y && c.y<lo.y) || (a.y>hi.y && b.y>hi.y && c.y>hi.y) ||
                    (a.z<lo.z && b.z<lo.z && c.z<lo.z) || (a.z>hi.z && b.z>hi.z && c.z>hi.z)) continue;
                for (int i = 0; i < count; i++)
                {
                    int j = (i+1)%count;
                    if (Overlap(a,b,c,from[i],from[j],to[j],out var p) ||
                        Overlap(a,b,c,from[i],to[j],to[i],out p) ||
                        (i>0 && i<count-1 && Overlap(a,b,c,to[0],to[i],to[j],out p)))
                    {
                        contact = skin.transform.TransformPoint(p);
                        return true;
                    }
                }
            }
            return false;
        }

        static bool Overlap(Vector3 a,Vector3 b,Vector3 c,Vector3 u,Vector3 v,Vector3 w,out Vector3 p)
        {
            return Pierce(u,v,a,b,c,out p) || Pierce(v,w,a,b,c,out p) || Pierce(w,u,a,b,c,out p) ||
                Pierce(a,b,u,v,w,out p) || Pierce(b,c,u,v,w,out p) || Pierce(c,a,u,v,w,out p);
        }

        static bool Pierce(Vector3 start,Vector3 end,Vector3 a,Vector3 b,Vector3 c,out Vector3 p)
        {
            p = default;
            var direction = end-start; var ab=b-a; var ac=c-a;
            var h=Vector3.Cross(direction,ac); float det=Vector3.Dot(ab,h);
            if (Mathf.Abs(det)<1e-10f) return false;
            var s=start-a; float u=Vector3.Dot(s,h)/det;
            if (u<0f || u>1f) return false;
            var q=Vector3.Cross(s,ab); float v=Vector3.Dot(direction,q)/det;
            if (v<0f || u+v>1f) return false;
            float t=Vector3.Dot(ac,q)/det;
            if (t<0f || t>1f) return false;
            p=start+direction*t;
            return true;
        }
    }
}
