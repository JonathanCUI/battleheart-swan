using UnityEngine;

namespace Battleheart
{
    // Stored in the tabletop frame so a recenter carries both the anchor and the resting angle.
    // Both axes have a wider start threshold and a narrower stop threshold to avoid chatter.
    internal struct TablePanelFacing
    {
        struct Axis
        {
            internal float angle;
            float held, velocity;
            bool following;

            internal void Tick(float target,float threshold,float speed,float dt)
            {
                float delta=Mathf.DeltaAngle(angle,target);
                if(Mathf.Abs(delta)<(following ? threshold*.36f : threshold))
                {
                    following=false;
                    held=velocity=0f;
                    return;
                }
                held+=dt;
                if(held<.12f) return;
                following=true;
                velocity=Mathf.MoveTowards(velocity,Mathf.Clamp(delta*3.2f,-speed,speed),dt*speed*4);
                angle+=velocity*dt;
            }
        }
        Axis yaw, pitch;
        bool started;

        internal Quaternion Update(Transform board, Vector3 anchor, Vector3 eye, float dt, bool hold=false)
        {
            var direction=Quaternion.Inverse(board.rotation)*(anchor-eye);
            float horizontal=Mathf.Sqrt(direction.x*direction.x+direction.z*direction.z);
            float bearing=horizontal<.04f ? yaw.angle : Mathf.Atan2(direction.x,direction.z)*Mathf.Rad2Deg;
            float tilt=Mathf.Clamp(Mathf.Atan2(-direction.y,horizontal)*Mathf.Rad2Deg,-22f,38f);
            if(!started)
            {
                yaw.angle=bearing;
                pitch.angle=tilt;
                started=true;
            }
            else if (!hold)
            {
                dt=Mathf.Clamp(dt,0f,.05f);
                yaw.Tick(bearing,7f,24f,dt);
                pitch.Tick(tilt,5f,14f,dt);
            }
            return board.rotation*Quaternion.Euler(pitch.angle,yaw.angle,0);
        }
    }
}
