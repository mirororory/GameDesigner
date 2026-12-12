using UnityEngine;

namespace BladeLab
{
    internal sealed class CharacterCamera
    {
        internal Vector2 Angles = new Vector2(0,18);
        bool initialized, originalOrtho;
        float vertical, originalFov, distance;
        Quaternion original;
        internal void Orbit(Vector2 delta)
        {
            Angles.x = Mathf.Repeat(Angles.x+delta.x,360);
            Angles.y = Mathf.Clamp(Angles.y-delta.y,-20,70);
        }
        internal Vector3 Rotate(Vector3 local) => Quaternion.Euler(0,Angles.x,0)*local;
        internal bool Update(Camera camera, bool explore, Transform actor, PracticeEnvironment world, CharacterTuning settings, float dt, float focusHeight=1.05f)
        {
            if (!explore)
            {
                if (initialized)
                {
                    camera.orthographic=originalOrtho;
                    camera.fieldOfView=originalFov;
                    camera.transform.rotation=original;
                    initialized=false;
                }
                return false;
            }
            Vector3 target=actor.position+Vector3.up*focusHeight;
            if (!initialized)
            {
                originalOrtho=camera.orthographic;
                originalFov=camera.fieldOfView;
                original=camera.transform.rotation;
                vertical=target.y;
                distance=settings.CameraDistance;
                initialized=true;
            }
            camera.orthographic=false;
            camera.fieldOfView=52;
            float desired=Mathf.Clamp(vertical,target.y-settings.DeadZone,target.y+.08f);
            vertical=Mathf.MoveTowards(vertical,desired,dt*12);
            target.y=vertical;
            var rotation=Quaternion.Euler(Angles.y,Angles.x,0);
            var back=rotation*Vector3.back;
            float wanted=settings.CameraDistance;
            if (world && world.Probe(target,back,wanted,out var wall,.24f)) wanted=Mathf.Max(.28f,wall.distance-.08f);
            distance=Mathf.Min(wanted, distance+dt*6);
            camera.transform.SetPositionAndRotation(target+back*distance,rotation);
            return true;
        }
    }
}
