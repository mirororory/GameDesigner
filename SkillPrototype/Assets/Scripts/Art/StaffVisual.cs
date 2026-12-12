using UnityEngine;

namespace BladeLab
{
    // The same metre-based local frame is used by the socket editor, hands and projectile origin.
    internal sealed class StaffVisual : System.IDisposable
    {
        public readonly Transform Root;
        public readonly StaffDefinition Staff;
        public readonly Transform[] Sockets;
        readonly Renderer[][] jewels;
        readonly Renderer[] shaft;
        readonly Transform cracks;
        readonly ArenaArtParts parts=new();
        readonly MaterialPropertyBlock properties=new();
        public Vector3 Tip=>Root.TransformPoint(Vector3.forward*Staff.Length);
        public StaffVisual(Transform parent, StaffDefinition s, StaffLoadout build)
        {
            Staff=s;
            Root=ArenaArtParts.Pivot(parent,s.Label,Vector3.zero);
            var trim=parts.Surface("镶边",s.Trim,.72f);
            var wood=parts.Surface("杖身",s.Wood,s.Surface==StaffMaterial.金属?.65f:.12f);
            float length=s.Length,w=s.Width,r=s.Crown;
            Vector3 At(float x)=>Vector3.forward*(x*length);
            if(s.Model && s.Model.Model)
            {
                var model=Object.Instantiate(s.Model.Model,Root).transform;
                var markers=s.Model.Markers;
                Vector3 tip=markers?.Tip??Vector3.forward, grip=markers?.PrimaryGrip??Vector3.zero;
                var axis=Vector3.Scale(tip-grip,s.Model.LocalScale);
                var spin=Quaternion.Euler(s.Model.LocalEuler);
                model.localRotation=Quaternion.FromToRotation(spin*axis,Vector3.forward)*spin;
                model.localScale=s.Model.LocalScale*((1-s.Grip)*length/Mathf.Max(.001f,axis.magnitude));
                model.localPosition=At(s.Grip)-model.localRotation*Vector3.Scale(grip,model.localScale)+s.Model.LocalPosition;
            }
            else
            {
                parts.Cylinder(Root,"杖身",At(.48f),new Vector3(w,length*.96f,w),wood).transform.localRotation=Quaternion.Euler(90,0,0);
                foreach(float z in new[]{.02f,s.Grip-.047f,s.Grip+.047f,.86f,.91f})
                    parts.Round(Root,"束环",At(z),new Vector3(w*1.55f,w*1.55f,w*.8f),trim);
                int count=2+(int)s.Kind;
                for(int i=0;i<count;i++)
                {
                    var turn=Quaternion.AngleAxis(360f/count*i,Vector3.forward);
                    for(int j=-1;j<=1;j+=2)
                    {
                        var petal=parts.Block(Root,"杖冠",At(1)+turn*new Vector3(r*.47f,0,r*.48f*j),new Vector3(w*.5f,w*.55f,r*1.24f),trim);
                        petal.transform.localRotation=turn*Quaternion.Euler(0,-j*32,0);
                    }
                }
                parts.Round(Root,"杖芯",At(1),Vector3.one*r*.64f,trim);
            }
            shaft=Root.GetComponentsInChildren<Renderer>();
            cracks=ArenaArtParts.Pivot(Root,"裂纹",At(.64f));
            var dark=parts.Surface("焦痕",new Color(.06f,.017f,.005f));
            for(int i=0;i<4;i++)
                parts.Cylinder(cracks,"裂隙",Vector3.forward*(i*w*.65f),new Vector3(w*1.1f,.006f,w*1.1f),dark)
                    .transform.localRotation=Quaternion.Euler(78+i%2*24,0,0);
            cracks.gameObject.SetActive(false);
            Sockets=new Transform[s.Sockets.Length];
            jewels=new Renderer[Sockets.Length][];
            for(int i=0;i<Sockets.Length;i++)
            {
                var socket=s.Sockets[i];
                var gem=build?build.At(i):null;
                var pivot=Sockets[i]=ArenaArtParts.Pivot(Root,socket.Label,At(socket.Along)+socket.Offset);
                pivot.localRotation=Quaternion.Euler(socket.Euler);
                parts.Round(pivot,"托",Vector3.zero,new Vector3(1,.63f,1)*socket.Size,trim);
                if(!gem)continue;
                Transform stone;
                if(gem.Model)stone=Object.Instantiate(gem.Model,pivot).transform;
                else
                {
                    var material=parts.Surface("晶体",gem.Color,.3f);
                    material.EnableKeyword("_EMISSION");
                    stone=(gem.Cut==GemCut.圆形?parts.Round(pivot,"宝珠",Vector3.zero,Vector3.one,material):
                        gem.Cut==GemCut.菱形?parts.Block(pivot,"方钻",Vector3.zero,Vector3.one*.8f,material):
                        parts.Cylinder(pivot,"棱晶",Vector3.zero,new Vector3(.68f,1.3f,.68f),material)).transform;
                    if(gem.Cut==GemCut.菱形)stone.localRotation=Quaternion.Euler(45,45,0);
                }
                stone.localPosition=Vector3.up*socket.Size*.37f;
                stone.localScale*=gem.Size;
                jewels[i]=stone.GetComponentsInChildren<Renderer>();
            }
            foreach(var col in Root.GetComponentsInChildren<Collider>())col.enabled=false;
        }
        public void Update(StaffRuntimeState state,float glow)
        {
            cracks.gameObject.SetActive(state.Condition<.3f);
            float light=Mathf.Lerp(.28f,1,Mathf.Clamp01(state.Condition*2));
            foreach(var renderer in shaft)
            {
                if(!renderer || !renderer.sharedMaterial || !renderer.sharedMaterial.HasProperty("_Color"))continue;
                properties.Clear();properties.SetColor("_Color",renderer.sharedMaterial.color*light);
                renderer.SetPropertyBlock(properties);
            }
            for(int i=0;i<jewels.Length;i++)
            {
                if(jewels[i]==null)continue;
                var fit=state.Fits[i];
                var color=fit.Rank<=1?Color.red:state.Build.At(i).Color;
                float fill=state.Capacity[i]>0?state.Energy[i]/state.Capacity[i]:.4f;
                properties.Clear();
                properties.SetColor("_Color",color*light);
                properties.SetColor("_EmissionColor",state.Broken?Color.black:color*(glow+fill*2)*light);
                foreach(var gem in jewels[i])if(gem)gem.SetPropertyBlock(properties);
            }
        }
        public void Dispose()
        {
            if(Root)ArenaArtParts.DestroyOwned(Root.gameObject);
            parts.Release();
        }
    }
}
