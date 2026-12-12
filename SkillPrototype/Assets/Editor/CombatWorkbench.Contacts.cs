using UnityEditor;
using UnityEngine;

namespace BladeLab.Editor
{
    public sealed partial class CombatWorkbench
    {
        static readonly string[] LimbLabels={"左脚","右脚","左手","右手","骨盆","左膝","右膝","左肘","右肘","背部","胸腹","头部"};
        static readonly string[] SpaceLabels={"角色","世界","关卡物体"};
        string contactId;
        bool contactOpen;
        int contactDrag, contactUndo, contactStart, contactEnd, contactEdge;
        float contactX;
        LimbContactTrack ActiveContact => contactOpen && !baseline ? Visuals?.Contacts?.Find(t=>t.Id==contactId) : null;

        LevelElement[] ContactSurfaces()
        {
            var source=WorkbenchTrials.SelectedLevel;
            var layout=baseline ? source : WorkbenchDocumentStore.ExistingDraft(source) ?? source;
            return layout ? layout.Data?.Elements : null;
        }

        void DrawContactInspector()
        {
            contactOpen=EditorGUILayout.Foldout(contactOpen,lifeAction?"全身接触与锁定":"四肢接触与锁定",true,EditorStyles.foldoutHeader);
            if (!contactOpen) return;
            if (baseline) { EditorGUILayout.HelpBox("回到草稿后可以编辑接触。",MessageType.Info); return; }
            for (int row=0;row<(lifeAction?3:1);row++)
            using (new EditorGUILayout.HorizontalScope())
                for (int i=row*4;i<row*4+4;i++)
                    if (GUILayout.Button("+ "+LimbLabels[i],WorkbenchChrome.Small))
                    {
                        EditVisuals("添加接触");
                        int first=ActionVisuals.Frame(seconds);
                        var t=new LimbContactTrack{First=first,End=first+24,Limb=(Limb)i};
                        viewport?.InitializeContact(t);
                        (EnsureVisuals().Contacts ??= new System.Collections.Generic.List<LimbContactTrack>()).Add(t);
                        contactId=t.Id;
                        FitTimeline();
                    }
            var item=ActiveContact;
            if (item==null)
            {
                EditorGUILayout.HelpBox("点击上方按钮添加接触，或从时间轴选中一段。",MessageType.Info);
                return;
            }
            var d=item.Draft();
            EditorGUI.BeginChangeCheck();
            int space=EditorGUILayout.Popup("坐标空间",(int)item.Space,SpaceLabels);
            if (space!=(int)item.Space) viewport?.ConvertContact(d,(ContactSpace)space,ContactSurfaces());
            if (d.Space==ContactSpace.Support) d.SupportId=EditorGUILayout.TextField("关卡物体 ID",d.SupportId??"");
            d.Point=EditorGUILayout.Vector3Field("接触位置",d.Point);
            d.Euler=EditorGUILayout.Vector3Field("手掌或脚掌旋转",d.Euler);
            d.Normal=EditorGUILayout.Vector3Field("表面法线",d.Normal);
            d.Pole=EditorGUILayout.Vector3Field("肘 / 膝弯曲提示",d.Pole);
            float strength=EditorGUILayout.Slider("接触权重",d.OverrideWeight?d.Strength:1,0,1);
            d.OverrideWeight=true; d.Strength=strength;
            d.Priority=EditorGUILayout.IntField("接触优先级",d.Priority);
            d.AllowBody=EditorGUILayout.Toggle("允许身体配合",d.AllowBody);
            d.First=Mathf.Max(0,EditorGUILayout.IntField("起始帧",d.First));
            d.End=Mathf.Max(d.First+1,EditorGUILayout.IntField("结束帧（不含）",d.End));
            d.FadeIn=Mathf.Clamp(EditorGUILayout.IntField("进入帧数",d.FadeIn),0,d.End-d.First);
            d.FadeOut=Mathf.Clamp(EditorGUILayout.IntField("退出帧数",d.FadeOut),0,d.End-d.First);
            if (EditorGUI.EndChangeCheck())
            {
                EditVisuals("修改接触");
                d.Id=item.Id;
                Visuals.Contacts[Visuals.Contacts.IndexOf(item)]=d;
                item=d;
            }
            using (new EditorGUILayout.HorizontalScope())
            {
                bool copy=GUILayout.Button("复制",WorkbenchChrome.Small);
                bool mirror=GUILayout.Button("镜像",WorkbenchChrome.Small);
                if (copy || mirror)
                {
                    EditVisuals("复制接触");
                    var next=item.Copy(mirror);
                    if (!mirror) { next.First=item.End; next.End=item.End+item.End-item.First; }
                    Visuals.Contacts.Add(next); contactId=next.Id; FitTimeline();
                }
                if (GUILayout.Button("删除",WorkbenchChrome.Small))
                {
                    EditVisuals("移除接触"); Visuals.Contacts.Remove(item); contactId=null;
                }
            }
            EditorGUILayout.LabelField("拖动彩色接触点，按住 Shift 吸附关卡表面。同一部位优先级相同才由后添加者优先。",EditorStyles.wordWrappedMiniLabel);
            if (viewport!=null) EditorGUILayout.LabelField(viewport.ContactReport??"",EditorStyles.wordWrappedMiniLabel);
        }

        float DrawContactLanes(float length,float left)
        {
            if (!contactOpen || Visuals?.Contacts==null || Visuals.Contacts.Count==0) return 0;
            int id=GUIUtility.GetControlID(FocusType.Passive);
            int rows=lifeAction?12:4;
            Rect area=GUILayoutUtility.GetRect(80,rows*19,GUILayout.ExpandWidth(true));
            var e=Event.current;
            float pixels=Mathf.Max(1,area.width-left-10)/(length*60);
            Rect body=new Rect(area.x+left,area.y,Mathf.Max(1,area.width-left-10),area.height);
            for(int i=0;i<rows;i++)
                GUI.Label(new Rect(area.x+10,area.y+i*19,left-10,18),LimbLabels[i]+"接触",WorkbenchChrome.Hint);
            GUI.BeginClip(body);
            foreach(var t in Visuals.Contacts)
            {
                var rect=new Rect((t.First-viewStart*60)*pixels,19*(int)t.Limb+1,Mathf.Max(3,(t.End-t.First)*pixels),16);
                EditorGUI.DrawRect(rect,t.Id==contactId ? new Color(.08f,.54f,.54f) : new Color(.22f,.35f,.45f));
                if (rect.width>48) GUI.Label(rect,$"  {t.First} – {t.End}",EditorStyles.whiteMiniLabel);
                if (baseline) continue;
                if (e.type==EventType.MouseDown && e.button==0 && rect.Contains(e.mousePosition) &&
                    new Rect(Vector2.zero,body.size).Contains(e.mousePosition))
                {
                    StopPlayback();
                    contactId=t.Id; contactDrag=GUIUtility.hotControl=id;
                    contactStart=t.First; contactEnd=t.End; contactX=e.mousePosition.x;
                    contactEdge=contactX-rect.x<5 ? -1 : rect.xMax-contactX<5 ? 1 : 0;
                    seconds=Mathf.Clamp((contactX/pixels+viewStart*60)/60,t.First/60f,(t.End-1)/60f);
                    Undo.IncrementCurrentGroup(); contactUndo=Undo.GetCurrentGroup();
                    Undo.RegisterCompleteObjectUndo(presentation,"调整四肢接触区间");
                    e.Use();
                }
                if (t.Id!=contactId || GUIUtility.hotControl!=id || contactDrag!=id) continue;
                if (e.type==EventType.MouseDrag)
                {
                    int n=Mathf.RoundToInt((e.mousePosition.x-contactX)/pixels);
                    t.First=contactEdge==1 ? contactStart : Mathf.Clamp(contactStart+n,0,contactEdge==-1 ? contactEnd-1 : int.MaxValue);
                    t.End=contactEdge==0 ? t.First+contactEnd-contactStart : contactEdge==-1 ? contactEnd : Mathf.Max(t.First+1,contactEnd+n);
                    seconds=(contactEdge==1?t.End-1:t.First)/60f;
                    EditorUtility.SetDirty(presentation); Repaint(); e.Use();
                }
                if (e.rawType==EventType.MouseUp)
                {
                    contactDrag=GUIUtility.hotControl=0;
                    Undo.CollapseUndoOperations(contactUndo); e.Use();
                }
            }
            EditorGUI.DrawRect(new Rect((seconds-viewStart)*60*pixels,0,1,body.height),Color.white);
            GUI.EndClip();
            return rows*19;
        }
    }
}
