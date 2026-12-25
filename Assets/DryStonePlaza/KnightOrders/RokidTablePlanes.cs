using System.Collections.Generic;
using Unity.Collections;
using UnityEngine;
using UnityEngine.XR.ARSubsystems;

namespace Battleheart
{
    // Read the loader-owned Rokid plane provider without adding an AR camera.
    internal sealed class RokidTablePlanes
    {
        internal const float MaxDrop=.10f;
        const float BaseY=-.45f; // bottom vertices of the FlatJungle "Cut earth" mesh
        sealed class Surface
        {
            internal BoundedPlane plane;
            internal Vector2[] outline;
        }
        readonly Dictionary<TrackableId,Surface> planes=new Dictionary<TrackableId,Surface>();
        readonly List<XRPlaneSubsystem> sources=new List<XRPlaneSubsystem>();
        XRPlaneSubsystem source;
        double nextPoll;
        int logged=-1;
        bool ownsStart;
        readonly List<Vector3> vertices=new List<Vector3>();
        readonly List<Vector2> uv=new List<Vector2>();
        readonly List<Color32> colors=new List<Color32>();
        readonly List<int> triangles=new List<int>();
        GameObject preview;
        Material ink;
        Mesh mesh;
        double nextDraw;
        internal bool Showing => preview && preview.activeSelf;
        internal bool Ready { get; private set; }
        internal float Gap { get; private set; } = float.PositiveInfinity;

        internal void Poll(double now,bool force=false)
        {
            if (Application.isEditor || (!force && now<nextPoll)) return;
            nextPoll=now+.20;
            try
            {
                if (source==null || !source.running)
                {
                    planes.Clear();
                    source=null;
                    SubsystemManager.GetSubsystems(sources);
                    foreach (var candidate in sources)
                        if (candidate is UnityEngine.XR.OpenXR.Features.RokidPlaneSubsystem)
                        {
                            source=candidate;
                            break;
                        }
                    if (source==null)
                    {
                        if (logged!=-2) Debug.LogWarning("ROKID_PLANES waiting for provider");
                        logged=-2;
                        nextPoll=now+1;
                        return;
                    }
                    ownsStart=!source.running;
                    // In Rokid 3.0.3 the mode setter starts native tracking.
                    source.requestedPlaneDetectionMode=PlaneDetectionMode.Horizontal;
                    if (ownsStart) source.Start();
                    Debug.Log($"ROKID_PLANES started={source.running}");
                }
                using (var changes=source.GetChanges(Allocator.Temp))
                {
                    foreach (var plane in changes.added) ReadPlane(plane);
                    foreach (var plane in changes.updated) ReadPlane(plane);
                    foreach (var id in changes.removed) planes.Remove(id);
                }
                if (planes.Count!=logged)
                {
                    logged=planes.Count;
                    Debug.Log($"ROKID_PLANES horizontal={logged}");
                }
            }
            catch (System.Exception ex)
            {
                Stop();
                nextPoll=now+5;
                Debug.LogWarning("ROKID_PLANES suspended: "+ex.Message);
            }
        }

        internal void Stop()
        {
            Hide();
            planes.Clear();
            if (ownsStart && source!=null && source.running)
            {
                try { source.Stop(); }
                catch (System.Exception ex) { Debug.LogWarning("ROKID_PLANES stop: "+ex.Message); }
            }
            source=null;
            ownsStart=false;
            logged=-1;
            nextPoll=0;
        }

        static bool Tracked(BoundedPlane plane) =>
            plane.trackingState==TrackingState.Tracking && plane.alignment==PlaneAlignment.HorizontalUp &&
            plane.subsumedById==TrackableId.invalidId;

        void ReadPlane(BoundedPlane plane)
        {
            // Rokid 3.0.3 reports a zero bounding rectangle even for valid
            // polygons. Fetch the local boundary when its trackable changes.
            NativeArray<Vector2> boundary=default;
            try
            {
                if (Tracked(plane) && source.subsystemDescriptor.supportsBoundaryVertices)
                    source.GetBoundary(plane.trackableId,Allocator.TempJob,ref boundary);
                Observe(plane,boundary);
            }
            catch (System.Exception ex)
            {
                Observe(plane);
                Debug.LogWarning("ROKID_PLANES boundary unavailable: "+ex.Message);
            }
            finally { if (boundary.IsCreated) boundary.Dispose(); }
        }

        internal void Observe(BoundedPlane plane,NativeArray<Vector2> boundary=default)
        {
            if (!Tracked(plane))
            {
                planes.Remove(plane.trackableId);
                return;
            }
            bool added=!planes.TryGetValue(plane.trackableId,out var surface);
            if (added) planes.Add(plane.trackableId,surface=new Surface());
            bool hadOutline=surface.outline!=null;
            surface.plane=plane;
            if (HasArea(boundary))
            {
                if (surface.outline==null || surface.outline.Length!=boundary.Length)
                    surface.outline=new Vector2[boundary.Length];
                boundary.CopyTo(surface.outline);
            }
            else surface.outline=null;
            if (added || hadOutline!=(surface.outline!=null))
                Debug.Log($"ROKID_PLANE size={plane.size:F2} vertices={surface.outline?.Length??0} center={plane.pose.position:F2} up={plane.pose.up:F2}");
        }

        static bool HasArea(NativeArray<Vector2> boundary)
        {
            if (!boundary.IsCreated || boundary.Length<3) return false;
            float area=0;
            for (int i=0,j=boundary.Length-1;i<boundary.Length;j=i++)
                area+=boundary[j].x*boundary[i].y-boundary[i].x*boundary[j].y;
            return float.IsFinite(area) && Mathf.Abs(area)>1e-6f;
        }

        internal static Vector3 Bottom(Transform board) => board.TransformPoint(Vector3.up*BaseY);

        internal void Hide()
        {
            if (Showing) preview.SetActive(false);
            nextDraw=0;
            Ready=false;
            Gap=float.PositiveInfinity;
        }

        internal void Dispose()
        {
            Stop();
            if (preview) Object.Destroy(preview);
            if (mesh) Object.Destroy(mesh);
            if (ink) Object.Destroy(ink);
        }

        internal void Preview(Transform board,Transform space,bool held,double now)
        {
            if (!held || planes.Count==0) { Hide(); return; }
            if (now<nextDraw) return;
            nextDraw=now+.08;
            vertices.Clear();
            uv.Clear();
            colors.Clear();
            triangles.Clear();
            Ready=float.IsFinite(Inspect(board,space,true));
            if (vertices.Count==0) { Hide(); return; }
            if (!preview)
            {
                preview=new GameObject("Rokid detected surfaces",typeof(MeshFilter),typeof(MeshRenderer));
                preview.layer=LayerMask.NameToLayer("Ignore Raycast");
                mesh=new Mesh { name="Tracked plane outlines" };
                mesh.MarkDynamic();
                preview.GetComponent<MeshFilter>().sharedMesh=mesh;
                var renderer=preview.GetComponent<MeshRenderer>();
                renderer.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
                renderer.receiveShadows=false;
                ink=new Material(Resources.Load<Shader>("PlayerSpellGuide")) { renderQueue=3001 };
                ink.SetFloat("_Part",1f);
                renderer.sharedMaterial=ink;
            }
            mesh.Clear();
            mesh.SetVertices(vertices);
            mesh.SetColors(colors);
            mesh.SetUVs(0,uv);
            mesh.SetTriangles(triangles,0);
            preview.SetActive(true);
        }

        internal bool Snap(Transform board,Transform space)
        {
            Hide();
            Poll(Time.unscaledTimeAsDouble,true);
            float best=Inspect(board,space,false);
            if (!float.IsFinite(best))
            {
                Debug.Log($"ROKID_SNAP skipped horizontal={planes.Count} bottom={Bottom(board).y:F3}");
                return false;
            }
            board.position-=Vector3.up*best;
            Physics.SyncTransforms();
            Debug.Log($"ROKID_SNAP dropMm={best*1000:F1} y={Bottom(board).y:F3}");
            return true;
        }

        // Preview and release use the same coordinates, outline and height test.
        // Only the closest eligible surface is highlighted in green.
        float Inspect(Transform board,Transform space,bool draw)
        {
            var bottom=Bottom(board);
            Gap=float.PositiveInfinity;
            float best=float.PositiveInfinity;
            int first=-1,last=-1;
            foreach (var surface in planes.Values)
            {
                var plane=surface.plane;
                var outline=surface.outline;
                var pose=plane.pose;
                if (space)
                {
                    pose.position=space.TransformPoint(pose.position);
                    pose.rotation=space.rotation*pose.rotation;
                }
                var normal=pose.up;
                bool rectangle=plane.size.x>0 && plane.size.y>0 && float.IsFinite(plane.size.sqrMagnitude) &&
                               float.IsFinite(plane.center.sqrMagnitude);
                if (!(normal.y>=.985f && float.IsFinite(pose.position.sqrMagnitude)) ||
                    (outline==null && !rectangle))
                {
                    if (!draw) Debug.Log($"ROKID_SURFACE unusable up={normal:F2} size={plane.size:F2} vertices={outline?.Length??0}");
                    continue;
                }
                float drop=Vector3.Dot(bottom-pose.position,normal)/normal.y;
                var local=Quaternion.Inverse(pose.rotation)*(bottom-Vector3.up*drop-pose.position);
                var point=new Vector2(local.x,local.z);
                var delta=point-plane.center;
                bool inside=outline!=null ? Contains(outline,point) :
                    Mathf.Abs(delta.x)<=plane.extents.x && Mathf.Abs(delta.y)<=plane.extents.y;
                if (!draw) Debug.Log($"ROKID_SURFACE vertices={outline?.Length??0} gapMm={drop*1000:F0} inside={inside} local={point:F2}");
                int start=vertices.Count;
                if (draw) DrawSurface(pose,plane,outline);
                if (!inside) continue;
                if (Mathf.Abs(drop)<Mathf.Abs(Gap)) Gap=drop;
                if (drop>=-.00001f && drop<=MaxDrop+.00001f && drop<best)
                {
                    best=drop;
                    first=start;
                    last=vertices.Count;
                }
            }
            if (draw && first>=0)
                for (int i=first;i<last;i++) colors[i]=new Color32(42,255,140,colors[i].a);
            return best;
        }

        // The provider supplies convex plane boundaries. Use the oriented
        // rectangle for planes where it reports size but no boundary vertices.
        void DrawSurface(Pose pose,BoundedPlane plane,Vector2[] outline)
        {
            int count=outline?.Length??4;
            if (vertices.Count+count*5>65000) return;
            int start=vertices.Count;
            for (int i=0;i<count;i++)
            {
                var p=outline!=null ? outline[i] : plane.center+new Vector2(
                    (i==0 || i==3 ? -1 : 1)*plane.extents.x,(i<2 ? -1 : 1)*plane.extents.y);
                Vertex(pose.position+pose.rotation*new Vector3(p.x,.0015f,p.y),72);
                if (i>=2) Triangle(start,start+i-1,start+i);
            }
            for (int i=0;i<count;i++)
            {
                var a=vertices[start+i];
                var b=vertices[start+(i+1)%count];
                var half=Vector3.Cross(pose.up,b-a).normalized*.0025f;
                int v=vertices.Count;
                Vertex(a-half,220); Vertex(a+half,220);
                Vertex(b-half,220); Vertex(b+half,220);
                Triangle(v,v+1,v+2); Triangle(v+1,v+3,v+2);
            }
        }

        void Vertex(Vector3 point,byte alpha)
        {
            vertices.Add(point);
            colors.Add(new Color32(35,181,255,alpha));
            uv.Add(new Vector2(.5f,.5f));
        }

        void Triangle(int a,int b,int c)
        {
            triangles.Add(a); triangles.Add(b); triangles.Add(c);
        }

        internal static bool Contains(Vector2[] polygon,Vector2 p)
        {
            bool inside=false;
            for (int i=0,j=polygon.Length-1;i<polygon.Length;j=i++)
            {
                var a=polygon[j];
                var b=polygon[i];
                if ((a.y>p.y)!=(b.y>p.y) && p.x<(b.x-a.x)*(p.y-a.y)/(b.y-a.y)+a.x)
                    inside=!inside;
            }
            return inside;
        }
    }
}
