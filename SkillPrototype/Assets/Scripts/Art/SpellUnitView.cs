using UnityEngine;

namespace BladeLab
{
    // All procedural geometry is sampled from simulation time, including when the editor seeks backwards.
    internal sealed class SpellUnitView
    {
        readonly Transform root,model;
        readonly SpellRecipe recipe;
        readonly Transform[] sections;
        readonly WorkbenchEffectInstance particles;
        readonly LineRenderer trail;
        readonly Material surface,jet;
        readonly SpellGrowthMesh growth;
        readonly float area;
        Vector3 endSize;
        Transform impact;

        internal SpellUnitView(Transform parent,SpellStats stats,ArenaArtParts parts,Material material,Material core,System.Func<Transform> orb)
        {
            recipe=stats.Recipe;var s=recipe.Spell;area=stats.Area;
            root=ArenaArtParts.Pivot(parent,"法术实体",Vector3.zero);
            surface=recipe.Material?recipe.Material:material;
            model=ArenaArtParts.Pivot(root,"形体",Vector3.zero);
            if(s.ProjectilePrefab)
            {
                var obj=Object.Instantiate(s.ProjectilePrefab,model,false);
                foreach(var collider in obj.GetComponentsInChildren<Collider>())collider.enabled=false;
            }
            else switch(recipe.Form)
            {
                case SpellForm.光球:
                    var ball=orb();ball.SetParent(model,false);
                    if(recipe.Material)foreach(var renderer in ball.GetComponentsInChildren<Renderer>())renderer.sharedMaterial=surface;
                    break;
                case SpellForm.几何体:parts.Block(model,"晶块",Vector3.zero,Vector3.one,surface);break;
                case SpellForm.喷流:
                    if(!recipe.Material)jet=new Material(Resources.Load<Shader>("SpellJet")){color=s.Flame};
                    parts.Cylinder(model,"焰柱",Vector3.up*.5f,Vector3.one,jet?jet:surface);
                    sections=new Transform[recipe.Sparks];
                    for(int i=0;i<sections.Length;i++)
                        sections[i]=parts.Round(model,"上升焰丝",Vector3.zero,Vector3.one,i%3==0?core:surface).transform;
                    break;
                default:
                    growth=new SpellGrowthMesh(model,surface,recipe.Branches);
                    break;
            }
            if(recipe.Particle)particles=new WorkbenchEffectInstance(root,"伴随粒子",recipe.Particle,BuiltinWorkbenchEffect.None);
            if(recipe.Trail>0)
            {
                trail=ArenaArtParts.Child(root,"轨迹").AddComponent<LineRenderer>();
                trail.sharedMaterial=material;trail.positionCount=16;trail.useWorldSpace=true;
                trail.startWidth=recipe.Thickness*.6f;trail.endWidth=0;
            }
        }

        internal void Hold(Vector3 point,float size,float time,bool visible)
        {
            root.gameObject.SetActive(visible);
            if(!visible)return;
            model.position=point;model.localScale=Vector3.one*size;model.rotation=Quaternion.Euler(0,time*180,0);
            if(trail)trail.enabled=false;
        }
        internal void Update(SpellRoute route,Vector3 point,float progress,float elapsed,float size,bool visible)
        {
            root.gameObject.SetActive(visible);
            if(!visible)return;
            if(particles!=null)
            {
                particles.Root.transform.position=point;
                particles.Sample(new WorkbenchEffectSample(elapsed,route.Duration+recipe.Stay,elapsed,1,false,true,0,elapsed));
            }
            if(trail)
            {
                trail.enabled=true;
                for(int i=0;i<16;i++)trail.SetPosition(i,route.At(progress-i/15f*recipe.Trail/route.Duration));
            }
            if(recipe.Form==SpellForm.喷流)
            {
                if(jet)jet.SetFloat("_Age",elapsed);
                model.position=route.From;model.rotation=Quaternion.identity;
                model.localScale=new Vector3(2*area,Mathf.Max(.001f,point.y-route.From.y),2*area);
                if(sections!=null)for(int i=0;i<sections.Length;i++)
                {
                    float u=Mathf.Repeat(elapsed*(.9f+i%4*.15f)+i*.38197f,1);
                    float angle=i*2.39996f+elapsed*.7f;
                    float radius=.5f*Mathf.Sqrt(Mathf.Repeat(i*.618f+.2f,1));
                    sections[i].localPosition=new Vector3(radius*Mathf.Cos(angle),u,radius*Mathf.Sin(angle));
                    sections[i].localScale=new Vector3(.017f,.15f,.017f)*Mathf.Sin(u*Mathf.PI);
                }
            }
            else if(recipe.Form is SpellForm.尖锥 or SpellForm.生长路径)
            {
                model.position=route.From;model.rotation=Quaternion.identity;model.localScale=Vector3.one;
                if(growth!=null)growth.Grow(route,progress,point);
                else
                {
                    if((point-route.From).sqrMagnitude>1e-8f)model.rotation=Quaternion.FromToRotation(Vector3.up,point-route.From);
                    model.localScale=Vector3.one*progress;
                }
            }
            else
            {
                model.position=point;model.localScale=Vector3.one*size;
                model.rotation=Quaternion.Euler(0,elapsed*360,0);
            }
            endSize=model.localScale;
        }
        internal void Impact(Vector3 point)
        {
            if(recipe.Spell.ImpactPrefab)
            {
                impact=Object.Instantiate(recipe.Spell.ImpactPrefab,point,Quaternion.identity,root).transform;
                foreach(var col in impact.GetComponentsInChildren<Collider>())col.enabled=false;
            }
            if(trail)trail.enabled=false;
        }
        internal void Dissolve(float t,float radius)
        {
            model.localScale=recipe.Form==SpellForm.光球?Vector3.one*(radius*(1-t)):endSize*Mathf.Clamp01(1-t);
        }
        internal void Dispose()
        {
            growth?.Dispose();
            if(jet)ArenaArtParts.DestroyOwned(jet);
            if(root)ArenaArtParts.DestroyOwned(root.gameObject);
        }
    }
}
