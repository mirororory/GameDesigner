using System;
using System.Linq;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace BladeLab.Editor
{
    [InitializeOnLoad]
    internal static class SpellModuleCatalog
    {
        internal static readonly Type[] Slots={typeof(SpellCasting),typeof(SpellEmission),typeof(SpellMotion),typeof(SpellHit),typeof(SpellVisual)};
        internal static readonly string[] Titles={"施法","生成","运动","判定","表现"};
        internal static readonly Type[] Types=TypeCache.GetTypesDerivedFrom<SpellModuleDefinition>()
            .Where(t=>!t.IsAbstract && Slots.Any(s=>s.IsAssignableFrom(t))).OrderBy(t=>t.FullName).ToArray();
        static SpellModuleCatalog()
        {
            var method=typeof(SpellModuleCatalog).GetMethod(nameof(Register),System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Static);
            foreach(var t in Types)method.MakeGenericMethod(t).Invoke(null,null);
        }
        static void Register<T>() where T:SpellModuleDefinition
        {
            int slot=Array.FindIndex(Slots,t=>t.IsAssignableFrom(typeof(T)));
            WorkbenchAssetRegistry.Register<T>("spell."+Slots[slot].Name,"法术 · "+Titles[slot],
                (asset,ctx)=>CombatWorkbench.AttachSpellModule(asset),
                (asset,drop)=>drop.Destination is WorkbenchAssetDestination.Action or WorkbenchAssetDestination.Viewport or WorkbenchAssetDestination.Timeline);
        }

        internal static string Validate(SpellDefinition s)
        {
            if(s.Score==null || s.Modules==null)return "法术缺少轨道或模块容器";
            foreach(var module in s.Modules.Modules)
                if(module && (WorkbenchDocumentStore.ExistingDraft(module)??module).Check() is string error)return error;
            var score=s.Score;
            foreach(var track in new[]{score.Travel,score.Contact,score.Staff,score.Disc,score.Effect})
                if(track==null || !float.IsFinite(track.Length+track.Start) || track.Start<0 || track.Length<0)return "时间轨无效";
            if(score.Gesture.Enabled && score.Gesture.Points.Length<2)return "杖尖轨迹至少需要两个关键点";
            if(s.Loadout && GemCompatibilityResolver.Validate(s.Loadout)!=null)return "请检查法杖配装";
            return null;
        }

        [MenuItem("Blade Lab/魔法制作/检查旧资产与迁移差异")]
        public static void Report()
        {
            int count=0;
            var changes=new List<string>();
            foreach(var guid in AssetDatabase.FindAssets("t:ScriptableObject",new[]{"Assets/Settings/Magic","Assets/Settings/Staff"}))
            {
                var a=AssetDatabase.LoadAssetAtPath<ScriptableObject>(AssetDatabase.GUIDToAssetPath(guid));
                if(!a)continue;
                count++;
                var error=MagicDocuments.Validate(a);
                if(error!=null)changes.Add(a.name+" · "+error);
                if(a is SpellDefinition s && s.Modules.Modules.Any(m=>!m))changes.Add(a.name+" · 使用兼容默认模块");
                if(a is GemDefinition g && (g.Effects.Length>0 || g.Penalties.Length>0))changes.Add(a.name+" · 旧增益待转换");
            }
            Debug.Log($"魔法资产检查 · {count} 项，待检查 {changes.Count} 项。生命晶、回流石改为回蓝，转换石改为节能。\n"+string.Join("\n",changes));
        }
    }

    public sealed partial class CombatWorkbench
    {
        internal static void AttachSpellModule(SpellModuleDefinition module)
        {
            var w=GetWorkbench();
            if(!w.magicSpell){w.OpenMagic(module);return;}
            var draft=WorkbenchDocumentStore.Edit(w.magicSpell);
            MagicChange(draft,"装配"+module.Label,()=>draft.Modules.Set(module));
            w.OpenMagic(w.magicSpell);
        }
    }
}
