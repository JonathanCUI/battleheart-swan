using System.Collections.Generic;
using Unity.Collections;
using UnityEngine;
using UnityEngine.XR.ARSubsystems;

namespace Battleheart
{
    // Read the loader-owned Rokid plane provider. The game already renders
    // through OpenXR and needs neither an AR camera nor visible plane meshes.
    internal sealed class RokidTablePlanes
    {
        internal const float MaxDrop=.10f;
        const float BaseY=-.45f; // bottom vertices of the FlatJungle "Cut earth" mesh
        readonly Dictionary<TrackableId,BoundedPlane> planes=new Dictionary<TrackableId,BoundedPlane>();
        readonly List<XRPlaneSubsystem> sources=new List<XRPlaneSubsystem>();
        XRPlaneSubsystem source;
        double nextPoll;
        int logged=-1;
        bool ownsStart;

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
                    foreach (var plane in changes.added) Observe(plane);
                    foreach (var plane in changes.updated) Observe(plane);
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

        internal void Observe(BoundedPlane plane)
        {
            if (plane.trackingState!=TrackingState.Tracking || plane.alignment!=PlaneAlignment.HorizontalUp ||
                plane.subsumedById!=TrackableId.invalidId)
            {
                planes.Remove(plane.trackableId);
                return;
            }
            planes[plane.trackableId]=plane;
        }

        internal static Vector3 Bottom(Transform board) => board.TransformPoint(Vector3.up*BaseY);

        // The XR plane pose is relative to the same tracking origin as the
        // headset. Its 2D center and boundary are expressed in plane-local XZ.
        internal bool Snap(Transform board,Transform space)
        {
            Poll(Time.unscaledTimeAsDouble,true);
            var bottom=Bottom(board);
            float best=float.PositiveInfinity;
            foreach (var plane in planes.Values)
            {
                var pose=plane.pose;
                if (space)
                {
                    pose.position=space.TransformPoint(pose.position);
                    pose.rotation=space.rotation*pose.rotation;
                }
                var normal=pose.up;
                if (!(normal.y>=.985f)) continue;
                float drop=Vector3.Dot(bottom-pose.position,normal)/normal.y;
                if (!(drop>=-.00001f && drop<=MaxDrop+.00001f && drop<best)) continue;
                var local=Quaternion.Inverse(pose.rotation)*(bottom-Vector3.up*drop-pose.position);
                var point=new Vector2(local.x,local.z);
                var delta=point-plane.center;
                if (!(Mathf.Abs(delta.x)<=plane.extents.x && Mathf.Abs(delta.y)<=plane.extents.y &&
                    plane.size.x>0 && plane.size.y>0)) continue;
                if (!InsideBoundary(plane.trackableId,point)) continue;
                best=drop;
            }
            if (!float.IsFinite(best))
            {
                Debug.Log($"ROKID_SNAP skipped horizontal={planes.Count} bottom={bottom.y:F3}");
                return false;
            }
            board.position-=Vector3.up*best;
            Physics.SyncTransforms();
            Debug.Log($"ROKID_SNAP dropMm={best*1000:F1} y={Bottom(board).y:F3}");
            return true;
        }

        bool InsideBoundary(TrackableId id,Vector2 point)
        {
            if (source==null || !source.subsystemDescriptor.supportsBoundaryVertices) return true;
            NativeArray<Vector2> polygon=default;
            try
            {
                source.GetBoundary(id,Allocator.TempJob,ref polygon);
                return !polygon.IsCreated || polygon.Length<3 || Contains(polygon,point);
            }
            catch (System.Exception ex)
            {
                Debug.LogWarning("ROKID_PLANES boundary unavailable: "+ex.Message);
                return false;
            }
            finally { if (polygon.IsCreated) polygon.Dispose(); }
        }

        internal static bool Contains(NativeArray<Vector2> polygon,Vector2 p)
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
