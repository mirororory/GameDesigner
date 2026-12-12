using UnityEngine;

namespace BladeLab
{
    public sealed partial class FighterArt
    {
        internal SpellCastRuntime Magic;
        Transform defaultStaff, crystal;
        internal Vector3 SpellTip
        {
            get
            {
                if(wand!=null && Magic?.Staff!=null)return wand.Tip;
                if(equippedModel)
                    return equippedModel.transform.TransformPoint(equipment.Markers?.Tip ?? Vector3.forward);
                return crystal ? crystal.position : rightArm.Hand.position;
            }
        }
        internal void PresentStaff()
        {
            bool show=Magic!=null && !gunEquipped;
            if(defaultStaff) defaultStaff.gameObject.SetActive(show && !equippedModel && Magic.Staff==null);
            if(!show) return;
            if(swordVisual) swordVisual.gameObject.SetActive(false);
            if(equippedModel || Magic.Staff!=null) return;
            if(!defaultStaff)
            {
                defaultStaff=ArenaArtParts.Pivot(SocketTransform(VisualSocket.RightHand),"星环法杖",Vector3.zero);
                var wood=parts.Surface("Rosewood",new Color(.22f,.085f,.055f));
                var metal=parts.Surface("Sun gold",new Color(1,.64f,.2f),.7f);
                var gem=parts.Surface("Amber",new Color(1,.22f,.025f));
                gem.EnableKeyword("_EMISSION");gem.SetColor("_EmissionColor",new Color(1.8f,.44f,.025f));
                parts.Cylinder(defaultStaff,"Staff",Vector3.forward*.1f,new Vector3(.052f,1.52f,.052f),wood).transform.localRotation=Quaternion.Euler(90,0,0);
                foreach(float z in new[]{-.64f,-.14f,.14f,.68f,.78f})
                    parts.Round(defaultStaff,"Collar",Vector3.forward*z,new Vector3(.085f,.085f,.069f),metal);
                for(int i=0;i<12;i++)
                {
                    var rot=Quaternion.Euler(0,i*30,0);
                    parts.Block(defaultStaff,"Crown",Vector3.forward*.98f+rot*Vector3.forward*.17f,new Vector3(.098f,.032f,.035f),metal).transform.localRotation=rot;
                }
                crystal=parts.Block(defaultStaff,"Gem",Vector3.forward*.98f,new Vector3(.13f,.13f,.13f),gem).transform;
                crystal.localRotation=Quaternion.Euler(45,45,0);
            }
            var socket=SocketTransform(VisualSocket.RightHand);
            if(defaultStaff.parent!=socket)defaultStaff.SetParent(socket,false);
        }
        void MagicPose(ref Vector3 wrist,ref Quaternion rotation,ref Vector3 left)
        {
            if(Magic==null || Magic.Staff!=null || gunEquipped || downed>0 || stunned || !Magic.Busy) return;
            var s=Magic.Stats.Spell;var seq=s.Sequence;
            float phase=seq.Phase.Evaluate(Mathf.Repeat(Magic.Held/Mathf.Max(.01f,seq.Period),1))*Mathf.PI*2*(seq.Reverse?-1:1);
            var orbit=Quaternion.Euler(seq.Tilt)*new Vector3(Mathf.Cos(phase)*seq.Radius.x,Mathf.Sin(phase)*seq.Radius.y,0);
            float weight=Magic.Stage switch
            {
                SpellStage.举杖=>Mathf.SmoothStep(0,1,Magic.Time/seq.Raise),
                SpellStage.收招=>Mathf.SmoothStep(1,0,Magic.Time/seq.Recover),
                _=>1
            };
            float t=Magic.Stage==SpellStage.收招?1:Magic.Stage==SpellStage.释放?Mathf.Clamp01(Magic.Time/seq.Launch):0;
            float push=t*t*(2-t);
            body.localRotation*=Quaternion.Euler(Mathf.Lerp(-9,Magic.Stats.Recipe.Lift?-16:19,push)*weight,
                Mathf.Lerp(16+orbit.x*28,-22,push)*weight,-orbit.y*32*weight);
            var hand=Vector3.Lerp(seq.Center+orbit*.53f,Magic.Stats.Recipe.Lift?new Vector3(.23f,1.88f,.14f):new Vector3(.17f,1.21f,.88f),push);
            var aim=Vector3.Slerp((Vector3.up+Vector3.forward*.38f+orbit*2.1f).normalized,
                Quaternion.Euler(seq.ReleaseEuler)*(Magic.Stats.Recipe.Lift?Vector3.up:Vector3.forward),push);
            wrist=Vector3.Lerp(wrist,hand,weight);
            rotation=Quaternion.Slerp(rotation,Quaternion.LookRotation(aim,Vector3.Cross(aim,Vector3.right)),weight);
            left=Vector3.Lerp(left,new Vector3(-.42f,1.1f+.18f*push,.46f-.3f*push),weight);
        }
    }
}
