using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.XR.Hands;

namespace Battleheart
{
    // Each hand is a single translucent mesh. The wrist, palm and phalanges
    // are rebuilt from the latest tracking sample without per-joint objects.
    internal sealed class RokidHandVisual
    {
        const int Count=26;
        readonly Transform eye;
        readonly Material material;
        readonly HandMesh[] models=new HandMesh[2];
        readonly Vector3[] points=new Vector3[Count];
        readonly List<XRHandSubsystem> sources=new List<XRHandSubsystem>();
        XRHandSubsystem source;
        double nextScan;
        internal int VisibleMask { get; private set; }

        internal RokidHandVisual(Camera view)
        {
            eye=view.transform;
            material=new Material(Resources.Load<Shader>("PlayerSpellGuide")) { renderQueue=3015 };
            material.SetFloat("_Part",1f);
            models[0]=new HandMesh("Rokid left hand",material);
            models[1]=new HandMesh("Rokid right hand",material);
        }

        internal void Draw(int pinchingMask)
        {
            if (source==null || !source.running)
            {
                double now=Time.unscaledTimeAsDouble;
                if (now>=nextScan)
                {
                    nextScan=now+.35;
                    SubsystemManager.GetSubsystems(sources);
                    foreach (var s in sources) if (s.running) { source=s; break; }
                }
                if (source==null || !source.running) { Hide(); return; }
            }
            for (int side=0;side<2;side++)
            {
                var flag=side==0 ? XRHandSubsystem.UpdateSuccessFlags.LeftHandJoints :
                    XRHandSubsystem.UpdateSuccessFlags.RightHandJoints;
                var hand=side==0 ? source.leftHand : source.rightHand;
                bool valid=hand.isTracked && (source.updateSuccessFlags&flag)!=0;
                var space=eye.parent;
                for (int i=0;valid && i<Count;i++)
                {
                    // Some providers track only the 21 wrist/finger landmarks.
                    if (i==1 || (i>=6 && (i-6)%5==0)) continue;
                    valid=hand.GetJoint(XRHandJointIDUtility.FromIndex(i)).TryGetPose(out var pose);
                    points[i]=space ? space.TransformPoint(pose.position) : pose.position;
                }
                DrawJoints(side,valid ? points : null,(pinchingMask & (1<<side))!=0);
            }
        }

        // Positions use XRHandJointID.ToIndex() order, in world space.
        internal void DrawJoints(int side,Vector3[] world,bool pinching)
        {
            var model=models[side];
            bool show=world!=null && world.Length>=Count && model.Update(world,pinching);
            if (show) VisibleMask|=1<<side;
            else VisibleMask&=~(1<<side);
            model.Show(show);
        }

        internal void Hide()
        {
            VisibleMask=0;
            foreach (var model in models) model.Show(false);
        }

        internal void Dispose()
        {
            Hide();
            foreach (var model in models) model.Dispose();
            if (material) Object.Destroy(material);
        }

        sealed class HandMesh
        {
            const int Sides=8, PalmRings=5, FingerRings=9;
            const int Size=(PalmRings+5*FingerRings)*Sides;
            readonly Vector3[] vertices=new Vector3[Size];
            readonly Color32[] colors=new Color32[Size];
            readonly Vector2[] circle=new Vector2[Sides];
            readonly GameObject root;
            readonly Mesh mesh;
            int cursor;

            internal HandMesh(string name,Material mat)
            {
                root=new GameObject(name,typeof(MeshFilter),typeof(MeshRenderer));
                root.SetActive(false);
                root.layer=LayerMask.NameToLayer("Ignore Raycast");
                var renderer=root.GetComponent<MeshRenderer>();
                renderer.sharedMaterial=mat;
                renderer.shadowCastingMode=ShadowCastingMode.Off;
                renderer.receiveShadows=false;
                renderer.allowOcclusionWhenDynamic=false;
                mesh=new Mesh { name=name };
                mesh.MarkDynamic();
                root.GetComponent<MeshFilter>().sharedMesh=mesh;
                for (int i=0;i<Sides;i++)
                {
                    float a=i*(2*Mathf.PI/Sides);
                    circle[i]=new Vector2(Mathf.Cos(a),Mathf.Sin(a));
                }
                var uv=new Vector2[Size];
                for (int i=0;i<Size;i++) uv[i]=new Vector2(.5f,.5f);
                var indices=new int[(Size-6*Sides)*6];
                int n=0,offset=0;
                for (int part=0;part<6;part++)
                {
                    int rings=part==0 ? PalmRings : FingerRings;
                    for (int r=0;r<rings-1;r++)
                    for (int i=0;i<Sides;i++)
                    {
                        int a=offset+r*Sides+i,b=offset+r*Sides+(i+1)%Sides;
                        indices[n++]=a; indices[n++]=b; indices[n++]=a+Sides;
                        indices[n++]=b; indices[n++]=b+Sides; indices[n++]=a+Sides;
                    }
                    offset+=rings*Sides;
                }
                mesh.vertices=vertices;
                mesh.uv=uv;
                mesh.triangles=indices;
            }

            void Ring(Vector3 center,Vector3 across,Vector3 normal,byte opacity,bool gold=false)
            {
                for (int i=0;i<Sides;i++)
                {
                    var p=circle[i];
                    vertices[cursor]=center+across*p.x+normal*p.y;
                    byte light=(byte)(190+60*p.y);
                    colors[cursor++]=gold ? new Color32(255,light,45,opacity) :
                        new Color32(42,light,255,opacity);
                }
            }

            internal bool Update(Vector3[] p,bool pinching)
            {
                // MCP joints span the knuckle arch. Scale the shell to the hand.
                var width=p[7]-p[22];
                float span=width.magnitude;
                if (!(span>.025f && span<.13f) || !float.IsFinite(p[0].sqrMagnitude)) return false;
                var knuckles=(p[7]+p[12]+p[17]+p[22])*.25f;
                var axis=knuckles-p[0];
                var normal=Vector3.Cross(axis,width).normalized;
                if (!(axis.magnitude>.035f && axis.magnitude<.18f && normal.sqrMagnitude>.9f)) return false;
                var thick=normal*span;
                cursor=0;
                Ring(p[0],width*.37f,thick*.16f,9);
                Ring(p[0]+axis*.28f,width*.49f,thick*.24f,39);
                Ring(p[0]+axis*.70f,width*.61f,thick*.25f,42);
                Ring(knuckles,width*.62f,thick*.16f,49);
                Ring(knuckles+axis*.06f,width*.49f,Vector3.zero,28);
                for (int finger=0;finger<5;finger++)
                {
                    // Thumb starts at its metacarpal, the other four at the MCP.
                    int start=2+finger*5;
                    var right=width.normalized;
                    bool gold=pinching && finger<2;
                    float radius=span*(finger==0 ? .175f : finger==4 ? .113f : .143f);
                    Vector3 last=Vector3.zero;
                    for (int j=0;j<3;j++)
                    {
                        var a=p[start+j];
                        var delta=p[start+j+1]-a;
                        float length=delta.magnitude;
                        if (!(length>.002f && length<.10f && (a-p[0]).sqrMagnitude<.09f)) return false;
                        var forward=delta/length;
                        var tangent=j==0 ? forward : (last+forward).normalized;
                        var up=Vector3.Cross(tangent,right);
                        if (up.sqrMagnitude<.001f) up=Vector3.Cross(tangent,normal);
                        up.Normalize();
                        right=Vector3.Cross(up,tangent).normalized;
                        float r=radius*(1f-j*.115f);
                        Ring(a,right*r,up*r,68,gold);
                        Ring(a+delta*.5f,right*(r*.84f),up*(r*.84f),43,gold);
                        last=forward;
                    }
                    var tip=p[start+3];
                    var top=Vector3.Cross(last,right).normalized;
                    Ring(tip-last*(radius*.35f),right*(radius*.71f),top*(radius*.71f),82,gold);
                    Ring(tip,right*(radius*.56f),top*(radius*.56f),125,gold);
                    Ring(tip+last*(radius*.36f),Vector3.zero,Vector3.zero,169,gold);
                }
                mesh.vertices=vertices;
                mesh.colors32=colors;
                mesh.RecalculateBounds();
                return true;
            }

            internal void Show(bool value)
            {
                if (root && root.activeSelf!=value) root.SetActive(value);
            }

            internal void Dispose()
            {
                if (root) Object.Destroy(root);
                if (mesh) Object.Destroy(mesh);
            }
        }
    }
}
