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
        private int gameplayHandle, gameplayUndo = -1;
        private float gameplayStart, gameplayDuration, gameplayGrab, gameplayOffset;
        private ActionGameplayEvent gameplayDrag;
        private UnityEngine.Object gameplayOwner;
        private Rect gameplayTrackForCheck;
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
            EditorGUI.BeginChangeCheck();
            index = WorkbenchChrome.Popup(index, items.Select(i => i?.EventId ?? "缺失事件").ToArray());
            bool picked = EditorGUI.EndChangeCheck();
            var item = items[index];
            if (item == null) return;
            if (picked && gameplaySelection != item.Id)
            {
                RecordNavigation();
                SelectGameplayWindow(item);
                RevealTimelineTime(seconds);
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
            hurtLaneFocused = false;
            targetedTimelineRow = null;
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
            SelectGameplayWindow(item);
        }
        private void DrawGameplayLane(float length, float left)
        {
            if (!Sword || baseline) return;
            Rect line = GUILayoutUtility.GetRect(80,20,GUILayout.ExpandWidth(true));
            WorkbenchChrome.Paint(line, WorkbenchChrome.BarColor);
            if (GUI.Button(new Rect(line.x + 7f, line.y, left - 34f, line.height), "01  玩法事件", WorkbenchChrome.Hint))
                FocusTrack(GameplayLane);
            if (GUI.Button(new Rect(line.x + left - 26f, line.y, 22f, line.height),
                new GUIContent("＋", "在当前帧添加玩法事件"), WorkbenchChrome.Small))
            { gameplayFold = true; AddGameplayItem(false); }
            var track = new Rect(line.x+left,line.y,Mathf.Max(1,line.width-left-10),line.height);
            if (Event.current.type == EventType.Repaint) gameplayTrackForCheck = track;
            WorkbenchChrome.Paint(track, WorkbenchChrome.Recess);
            Event input = Event.current;
            bool inside = track.Contains(input.mousePosition);
            int control = GUIUtility.GetControlID(FocusType.Passive, track);
            float pixelsPerSecond = track.width / length;
            var items = GameplayItems;
            GUI.BeginGroup(track);
            try
            {
                foreach (var item in items)
                {
                    if (item == null) continue;
                    bool range = item.Duration > 0f;
                    float start = (MarkerStart(item) - viewStart) * pixelsPerSecond;
                    float min = range ? start : start - 4.5f;
                    float max = min + Mathf.Max(9f, item.Duration * pixelsPerSecond);
                    if (max <= 0f || min >= track.width) continue;
                    var marker = Rect.MinMaxRect(Mathf.Max(0f, min), 2f, Mathf.Min(track.width, max), 18f);
                    bool startVisible = min >= 0f, endVisible = max <= track.width;
                    if (range)
                    {
                        DrawTimelineRange(marker, TrackColors[0], item.Enabled, item.Id == gameplaySelection, item.EventId, item.EventId,
                            startVisible, endVisible);
                        AddTrackRangeCursors(marker, startVisible, endVisible);
                    }
                    else
                    {
                        DrawTimelinePoint(marker, TrackColors[0], item.Enabled, item.Id == gameplaySelection, item.EventId, false);
                        EditorGUIUtility.AddCursorRect(marker, MouseCursor.MoveArrow);
                    }
                    if (!inside || input.type != EventType.MouseDown || input.button != 0 || !marker.Contains(input.mousePosition))
                        continue;

                    RecordNavigation();
                    SelectGameplayWindow(item);
                    StopPlayback();
                    if (input.clickCount == 2)
                    {
                        OpenTimelineSelection();
                        input.Use();
                        GUIUtility.ExitGUI();
                    }
                    gameplayDrag = item;
                    gameplayOwner = EventOwner(item);
                    gameplayHandle = range ? TrackRangeSide(marker, input.mousePosition.x, startVisible, endVisible) : 0;
                    gameplayStart = MarkerStart(item);
                    gameplayDuration = item.Duration;
                    gameplayOffset = item.FollowWindup ? draft.Data.Get((SwordMove)action).Windup : 0f;
                    gameplayGrab = input.mousePosition.x;
                    gameplayUndo = -1;
                    if (gameplayHandle > 0) seconds = gameplayStart + gameplayDuration;
                    GUIUtility.hotControl = control;
                    input.Use();
                }

                bool release = input.type == EventType.MouseUp || input.type == EventType.Ignore && !floatInputSuppressed;
                if (gameplayDrag != null && (GUIUtility.hotControl == control || release && GUIUtility.hotControl == 0))
                {
                    if (input.type == EventType.MouseDrag)
                    {
                        DragGameplayWindow(input, items, pixelsPerSecond);
                        input.Use();
                        Repaint();
                    }
                    bool cancel = input.type == EventType.KeyDown && input.keyCode == KeyCode.Escape;
                    if (cancel || release)
                    {
                        if (gameplayUndo >= 0)
                        {
                            if (cancel) Undo.RevertAllDownToGroup(gameplayUndo);
                            else Undo.CollapseUndoOperations(gameplayUndo);
                        }
                        if (cancel)
                        {
                            seconds = gameplayStart;
                            SetTrackSnapStatus(null);
                        }
                        gameplayDrag = null;
                        gameplayOwner = null;
                        gameplayUndo = -1;
                        GUIUtility.hotControl = 0;
                        input.Use();
                    }
                }
            }
            finally { GUI.EndGroup(); }
        }

        private void DragGameplayWindow(Event input, ActionGameplayEvent[] items, float pixelsPerSecond)
        {
            float end = gameplayStart + gameplayDuration;
            float minimum = gameplayHandle > 0 ? gameplayStart + TrackFrame : Mathf.Max(0f, gameplayOffset);
            float maximum = gameplayHandle < 0 ? Mathf.Max(minimum, end - TrackFrame) : float.MaxValue;
            float anchor = gameplayHandle > 0 ? end : gameplayStart;
            float desired = anchor + (input.mousePosition.x - gameplayGrab) / pixelsPerSecond;
            if (TimelineDragSnaps(input))
            {
                var snap = new TrackRangeSnap(Mathf.Round(desired * 60f) / 60f,
                    gameplayHandle == 0 ? gameplayDuration : 0f, minimum, maximum, pixelsPerSecond);
                foreach (var mark in marks)
                    if (mark.Enabled) snap.Consider(mark.Time, mark.Label);
                foreach (var sibling in items)
                {
                    if (sibling == null || sibling == gameplayDrag || !sibling.Enabled) continue;
                    float start = MarkerStart(sibling);
                    snap.Consider(start, sibling.EventId);
                    if (sibling.Duration > 0f) snap.Consider(start + sibling.Duration, sibling.EventId + "结束");
                }
                SetTrackSnapStatus(snap.Label);
                desired = snap.Position;
            }
            else
            {
                desired = Mathf.Clamp(desired, minimum, maximum);
                SetTrackSnapStatus(null);
            }

            float time = gameplayHandle > 0 ? gameplayDrag.Time : Mathf.Max(0f, desired - gameplayOffset);
            float duration = gameplayHandle == 0 ? gameplayDuration : gameplayHandle > 0 ? desired - gameplayStart : end - desired;
            if (!Mathf.Approximately(time, gameplayDrag.Time) || !Mathf.Approximately(duration, gameplayDrag.Duration))
            {
                if (gameplayUndo < 0) gameplayUndo = BeginTrackGestureUndo(gameplayOwner, "拖动玩法事件");
                gameplayDrag.Time = time;
                gameplayDrag.Duration = duration;
            }
            seconds = gameplayHandle > 0 ? desired : MarkerStart(gameplayDrag);
        }
    }
}
