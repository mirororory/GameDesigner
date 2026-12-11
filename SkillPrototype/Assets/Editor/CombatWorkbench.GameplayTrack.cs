using System;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace BladeLab.Editor
{
    public sealed partial class CombatWorkbench
    {
        [SerializeField] private string gameplaySelection;
        private bool gameplayFold;
        private int gameplayHandle;
        private float gameplayFixedEnd;
        private float gameplayGrab;
        private SkillDefinition GameplaySkill
        {
            get
            {
                var source=WorkbenchTrials.Selected<SkillDefinition>("Skill");
                var skill=source ? WorkbenchDocumentStore.Edit(source) : null;
                return skill && skill.EntryMove == (SwordMove)action &&
                    (!skill.EntryAction || skill.EntryAction == resourceAction) ? skill : null;
            }
        }
        private ActionGameplayEvent[] GameplayItems
        {
            get
            {
                if(!Sword || baseline) return Array.Empty<ActionGameplayEvent>();
                var authored=draft.Data.Get((SwordMove)action).Score?.GameplayEvents??Array.Empty<ActionGameplayEvent>();
                var skill=GameplaySkill;
                return skill && skill.EntryEvents?.Length>0 ? authored.Concat(skill.EntryEvents).ToArray() : authored;
            }
        }
        private UnityEngine.Object EventOwner(ActionGameplayEvent item)
        {
            var skill=GameplaySkill;
            return skill && Array.IndexOf(skill.EntryEvents??Array.Empty<ActionGameplayEvent>(),item)>=0 ? (UnityEngine.Object)skill : draft;
        }
        private float MarkerStart(ActionGameplayEvent item) => item.Start(draft.Data.Get((SwordMove)action).Windup);
        private void DrawGameplayTrackEditor()
        {
            if (!Sword || baseline) return;
            gameplayFold = EditorGUILayout.Foldout(gameplayFold, "玩法事件与命名窗口", true, WorkbenchChrome.Foldout);
            if (!gameplayFold) return;
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("在此帧加事件", WorkbenchChrome.Standard)) AddGameplayItem(false);
                if (GUILayout.Button("在此帧开窗口", WorkbenchChrome.Standard)) AddGameplayItem(true);
            }
            var items = GameplayItems;
            if (items.Length == 0) return;
            int index = Mathf.Max(0, Array.FindIndex(items, i => i != null && i.Id == gameplaySelection));
            index = WorkbenchChrome.Popup(index, items.Select(i => i?.EventId ?? "缺失事件").ToArray());
            var item = items[index];
            if (item == null) return;
            if (gameplaySelection != item.Id)
            {
                RecordNavigation();
                gameplaySelection = item.Id;
            }
            EditorGUILayout.LabelField(EventOwner(item)==draft ? "来源：动作时间轴" : "来源：技能规则",EditorStyles.miniLabel);
            EditorGUILayout.SelectableLabel(item.Id, EditorStyles.miniLabel, GUILayout.Height(16));
            EditorGUI.BeginChangeCheck();
            bool enabled = EditorGUILayout.Toggle("启用",item.Enabled);
            string label = EditorGUILayout.DelayedTextField("事件名称",item.EventId, WorkbenchChrome.Field);
            bool relative=EditorGUILayout.Toggle("相对出刀帧",item.FollowWindup);
            int start = Mathf.Max(0,EditorGUILayout.DelayedIntField("起始帧",ActionVisuals.Frame(item.Time), WorkbenchChrome.Number));
            int frames = Mathf.Max(0,EditorGUILayout.DelayedIntField("持续帧（0 为标记）",ActionVisuals.Frame(item.Duration), WorkbenchChrome.Number));
            if (EditorGUI.EndChangeCheck())
            {
                Undo.RecordObject(EventOwner(item),"修改玩法窗口");
                item.FollowWindup=relative;
                item.Enabled = enabled; item.EventId = label.Trim(); item.Time = start/60f; item.Duration = frames/60f;
            }
            var skillOwner=GameplaySkill;
            if(skillOwner && skillOwner.Flow && GUILayout.Button("查看引用此窗口的技能规则", WorkbenchChrome.Standard)) ShowWindowRule(skillOwner,item);
            if (GUILayout.Button("删除选中事件", WorkbenchChrome.Standard))
            {
                var owner=EventOwner(item);
                Undo.RecordObject(owner,"删除玩法事件");
                if(owner is SkillDefinition skill) skill.EntryEvents=skill.EntryEvents.Where(i=>i!=item).ToArray();
                else EditableScore().GameplayEvents=EditableScore().GameplayEvents.Where(i=>i!=item).ToArray();
                gameplaySelection = null;
            }
        }
        private void ShowWindowRule(SkillDefinition skill,ActionGameplayEvent item)
        {
            bool Match(string key)=>key==item.Id || key==item.EventId;
            var rule=(skill.Rules??Array.Empty<SkillRule>()).FirstOrDefault(r=>r!=null && (Match(r.EventId) || r.Condition!=null && Match(r.Condition.Key) ||
                (r.Conditions??Array.Empty<SkillCondition>()).Any(c=>c!=null && Match(c.Key))));
            var flow=WorkbenchDocumentStore.Edit(skill.Flow);
            var node=flow.Nodes.FirstOrDefault(n=>n!=null && (Match(n.Key) || rule!=null && n.Key==rule.Id));
            if(node!=null) EditorApplication.delayCall+=()=>{if(this) FocusGraphNode(skill.Flow,node.Id);};
            else status=rule!=null ? "技能规则："+rule.Id : "这张技能图没有引用该窗口。";
        }

        private ActionGameplayEvent FindGraphWindow(WorkbenchGraph graph)
        {
            var node = graph && graph.Kind == WorkbenchGraphKind.SkillFlow ? graph.FindNode(graphNode) : null;
            var skill = node != null ? GameplaySkill : null;
            if (!skill || skill.Flow != graphSource || string.IsNullOrEmpty(node.Key)) return null;
            var keys = new System.Collections.Generic.HashSet<string> { node.Key };
            foreach (var rule in skill.Rules ?? Array.Empty<SkillRule>())
            {
                if (rule == null || rule.Id != node.Key) continue;
                keys.Add(rule.EventId);
                if (rule.Condition != null && rule.Condition.Kind == SkillConditionKind.InWindow)
                    keys.Add(rule.Condition.Key);
                foreach (var condition in rule.Conditions ?? Array.Empty<SkillCondition>())
                    if (condition != null && condition.Kind == SkillConditionKind.InWindow) keys.Add(condition.Key);
            }
            keys.Remove(null);
            keys.Remove("");
            return GameplayItems.FirstOrDefault(item => item != null && (keys.Contains(item.Id) || keys.Contains(item.EventId)));
        }

        private void SelectGameplayWindow(ActionGameplayEvent window)
        {
            selectedObjectId = null;
            selectedItems.Clear();
            hasSelected = false;
            gameplaySelection = window.Id;
            gameplayFold = true;
            seconds = MarkerStart(window);
        }
        private void AddGameplayItem(bool window)
        {
            Undo.RecordObject(draft,"添加玩法事件");
            var item = new ActionGameplayEvent { Id = Guid.NewGuid().ToString("N"), Enabled = true, Time = Mathf.Round(Mathf.Max(0,seconds)*60)/60f,
                Duration = window ? .1f : 0f, EventId = window ? "派生窗口" : "玩法事件" };
            var score = EditableScore();
            score.GameplayEvents = (score.GameplayEvents ?? Array.Empty<ActionGameplayEvent>()).Append(item).ToArray();
            gameplaySelection = item.Id;
        }
        private void DrawGameplayLane(float length, float left)
        {
            if (!Sword || baseline) return;
            Rect line = GUILayoutUtility.GetRect(80,20,GUILayout.ExpandWidth(true));
            if (GUI.Button(new Rect(line.x,line.y,left-3,line.height),"玩法事件  ＋",WorkbenchChrome.Small))
            { gameplayFold = true; AddGameplayItem(false); }
            var track = new Rect(line.x+left,line.y,Mathf.Max(1,line.width-left-8),line.height);
            EditorGUI.DrawRect(track,new Color(.13f,.15f,.17f));
            var ev = Event.current;
            GUI.BeginGroup(track);
            float unit = track.width/length;
            foreach (var item in GameplayItems)
            {
                if (item == null) continue;
                int control = GUIUtility.GetControlID(FocusType.Passive);
                float start=MarkerStart(item);
                float x = (start-viewStart)*unit;
                Rect marker = new Rect(x,2,Mathf.Max(9,item.Duration*unit),16);
                if (ev.type == EventType.Repaint)
                {
                    EditorGUI.DrawRect(marker,!item.Enabled ? Color.gray : item.Id==gameplaySelection ? new Color(.72f,.51f,.2f) : new Color(.25f,.43f,.54f));
                    GUI.Label(new Rect(x+2,0,Mathf.Max(marker.width,56),18),item.EventId,EditorStyles.miniLabel);
                }
                if (ev.type==EventType.MouseDown && ev.button==0 && marker.Contains(ev.mousePosition))
                {
                    RecordNavigation();
                    selectedObjectId = null;
                    hasSelected = false;
                    selectedItems.Clear();
                    if (ev.clickCount == 2)
                    {
                        gameplaySelection = item.Id;
                        gameplayFold = true;
                        seconds = start;
                        OpenTimelineSelection();
                        ev.Use();
                        GUI.EndGroup();
                        GUIUtility.ExitGUI();
                        return;
                    }
                    GUIUtility.hotControl=control; gameplaySelection=item.Id; gameplayFold=true;
                    gameplayHandle = item.Duration>0 && ev.mousePosition.x>marker.xMax-4 ? 1 :
                        item.Duration>0 && ev.mousePosition.x<marker.x+4 ? -1 : 0;
                    gameplayFixedEnd=start+item.Duration;
                    gameplayGrab = ev.mousePosition.x/unit+viewStart-(gameplayHandle==1 ? gameplayFixedEnd : start);
                    Undo.RegisterCompleteObjectUndo(EventOwner(item),"拖动玩法事件"); StopPlayback(); seconds=start; ev.Use();
                }
                if (GUIUtility.hotControl!=control) continue;
                if (ev.type==EventType.MouseDrag)
                {
                    float t=Mathf.Max(0,ev.mousePosition.x/unit+viewStart-gameplayGrab);
                    if (!ev.shift) t=Mathf.Round(t*60)/60f;
                    if(gameplayHandle==1) item.Duration=Mathf.Max(1f/60,t-start);
                    else
                    {
                        if(gameplayHandle<0) t=Mathf.Min(t,gameplayFixedEnd-1f/60);
                        item.Time=Mathf.Max(0,t-(item.FollowWindup?draft.Data.Get((SwordMove)action).Windup:0));
                        if(gameplayHandle<0) item.Duration=gameplayFixedEnd-MarkerStart(item);
                    }
                    seconds=MarkerStart(item)+(gameplayHandle==1?item.Duration:0);
                    ev.Use(); Repaint();
                }
                if(ev.type==EventType.MouseUp){ GUIUtility.hotControl=0; ev.Use(); }
            }
            GUI.EndGroup();
        }
    }
}
