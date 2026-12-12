using System;
using System.Linq;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace BladeLab.Editor
{
    // Serialized asset references always point at the source. Remap copies in two passes,
    // so a shared effect or a cyclic status reference remains one object in a frozen trial.
    [Serializable] internal sealed class MagicDocuments
    {
        [Serializable] public class Entry { public string Path,Guid,Json; }
        public List<Entry> Items=new();
        internal static bool Supported(ScriptableObject a)=>a is MagicAsset or SkillStatusDefinition or SkillDefinition or WeaponActionSet or WorkbenchGraph;
        static void Visit(ScriptableObject obj, Func<ScriptableObject,ScriptableObject> map)
        {
            using var so=new SerializedObject(obj);
            var prop=so.GetIterator();
            while(prop.Next(true))
            {
                if(prop.propertyType!=SerializedPropertyType.ObjectReference ||
                    !(prop.objectReferenceValue is ScriptableObject a) || !Supported(a))continue;
                var copy=map(a);
                if(copy && copy!=a)prop.objectReferenceValue=copy;
            }
            if(so.hasModifiedProperties)so.ApplyModifiedPropertiesWithoutUndo();
        }
        public static MagicDocuments Capture(params ScriptableObject[] roots)
        {
            var docs=new MagicDocuments();
            var seen=new HashSet<ScriptableObject>();
            ScriptableObject Store(ScriptableObject source)
            {
                if(!source || !seen.Add(source))return source;
                var draft=WorkbenchDocumentStore.ExistingDraft(source)??source;
                docs.Items.Add(new Entry{Path=AssetDatabase.GetAssetPath(source),Guid=AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(source)),Json=EditorJsonUtility.ToJson(draft)});
                Visit(draft,Store);
                return source;
            }
            foreach(var root in roots)Store(root);
            return docs;
        }
        public Dictionary<ScriptableObject,ScriptableObject> Restore(List<ScriptableObject> owned)
        {
            var copies=new Dictionary<ScriptableObject,ScriptableObject>();
            foreach(var entry in Items)
            {
                var source=AssetDatabase.LoadAssetAtPath<ScriptableObject>(string.IsNullOrEmpty(entry.Guid)?entry.Path:AssetDatabase.GUIDToAssetPath(entry.Guid));
                if(!source)continue;
                var copy=ScriptableObject.CreateInstance(source.GetType());
                EditorJsonUtility.FromJsonOverwrite(entry.Json,copy);
                copy.hideFlags=HideFlags.HideAndDontSave;
                copies[source]=copy;owned.Add(copy);
            }
            foreach(var copy in copies.Values)Visit(copy,a=>copies.TryGetValue(a,out var mapped)?mapped:a);
            return copies;
        }
        public static string Validate(ScriptableObject asset)
        {
            if(asset is SpellModuleDefinition module)return module.Check();
            if(asset is StaffDefinition staff)return GemCompatibilityResolver.Validate(staff);
            if(asset is StaffLoadout loadout)return GemCompatibilityResolver.Validate(loadout);
            if(asset is RuneDefinition rune && (!MagicLayout.Simple(rune.Outline) || rune.Kind==RuneClass.专属 && !rune.Faction))
                return "请检查符文轮廓和专属阵营";
            if(asset is MagicCircleDefinition circle)return MagicLayout.Check(circle,MagicOrder.自由,Array.Empty<RunePlacement>());
            if(asset is MagicCircleBuild b)return MagicLayout.Check(b.Circle,b.Order,b.Groups);
            if(asset is MagicReactionDefinition r && (!r.Source || !r.Requires || !r.Effect))return "反应缺少来源阵营、已有状态或效果";
            if(asset is MagicEffectDefinition e)
            {
                foreach(var rule in e.Rules)
                {
                    if(rule==null || (rule.Stat==MagicStat.施加状态 || rule.Stat==MagicStat.消耗状态) && !rule.Status)return "请选择效果所需的状态";
                    bool permanent=rule.Stat<=MagicStat.引导移速百分比 || rule.Stat is MagicStat.低血增伤百分比 or MagicStat.暴击率
                        or MagicStat.暴击伤害百分比 or MagicStat.状态延长百分比 or MagicStat.按种类增伤百分比 or MagicStat.唯一符文增伤百分比;
                    if(permanent!=(rule.When==MagicEvent.常驻))return permanent?"属性修正请设为常驻":"动作效果需要选择触发事件";
                }
            }
            if(asset is SpellDefinition s && (s.Sequence==null || s.Cost<=0 || s.Interval<=0 || s.Limit<1 || s.Sequence.Period<=0 ||
                s.Damage==null || s.Damage.length==0 || s.Blast==null || s.Blast.length==0))return "请检查法力、施法周期、伤害与半径曲线";
            if(asset is SpellDefinition spell)return SpellModuleCatalog.Validate(spell);
            if(asset is SkillStatusDefinition status && string.IsNullOrWhiteSpace(status.Key))return "状态需要唯一的稳定键";
            return null;
        }
        internal static bool ValidateDrafts(out string error)
        {
            error=null;
            var dirty=WorkbenchDocumentStore.DirtySources();
            if(!dirty.Any(a=>a is MagicAsset or SkillStatusDefinition))return true;
            var builds=WorkbenchAssetCatalog.FindActive("t:MagicCircleBuild")
                .Select(id=>AssetDatabase.LoadAssetAtPath<MagicCircleBuild>(AssetDatabase.GUIDToAssetPath(id)));
            foreach(var source in dirty.Where(a=>a is MagicAsset or SkillStatusDefinition).Concat(builds).Distinct())
            {
                if(!source)continue;
                var docs=Capture(source);
                if(!dirty.Any(a=>docs.Items.Any(i=>i.Path==AssetDatabase.GetAssetPath(a))))continue;
                var owned=new List<ScriptableObject>();
                try
                {
                    var obj=docs.Restore(owned)[source];
                    string message=Validate(obj);
                    if(message!=null){error=source.name+" · "+message;return false;}
                }
                finally{foreach(var obj in owned)UnityEngine.Object.DestroyImmediate(obj);}
            }
            return true;
        }
    }

    internal static partial class WorkbenchTrials
    {
        internal static string StartMagic(SkillDefinition skill, string settings,CombatPresentation presentation,
            float mana,float hold,int seed,bool infinite,bool slimes,float distance,MagicFactionDefinition faction,float maxMana=0,SpellActorKind actor=SpellActorKind.玩家,float x=0)
        {
            SelectDocument("Skill",skill);SelectDocument("MagicDefense",faction);
            var request=CreateRequest(WorkbenchDocumentStore.Edit(skill).EntryMove.ToString(),settings,presentation,new Vector2(x,distance),0,default);
            request.SpellActor=actor;request.SpellMaxMana=maxMana;request.SpellHold=hold;request.SpellMana=mana;request.InfiniteMana=infinite;request.Seed=seed;
            request.Scenario=slimes?WorkbenchScenario.Slimes:WorkbenchScenario.Selected;
            Launch(request);
            return problem;
        }
    }
}
