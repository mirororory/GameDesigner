using System;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace BladeLab.Editor
{
    public sealed partial class CombatWorkbench
    {
        Action<float> spellTrackDrag;
        float spellTrackX,spellScale;
        int spellTrackGroup;
        static bool HasSpellMedia(ActionVisuals visuals)=>visuals!=null &&
            (visuals.Clips.Any(c=>c.Sound) || visuals.Objects.Any(o=>o.Target==VisualTarget.Effect));

        void CopySpellMedia(SpellDefinition spell,bool toSpell,float at)
        {
            var source=toSpell?Visuals:spell.Score.Layers;
            if(!HasSpellMedia(source))return;
            const string label="插入音效和特效片段";
            if(toSpell)Undo.RecordObject(spell,label);
            else EditVisuals(label);
            var dest=toSpell?spell.Score.Layers:EnsureVisuals();
            int offset=ActionVisuals.Frame(at);
            foreach(var clip in source.Clips)
                if(clip.Sound)dest.Clips.Add(new VisualClip{First=offset+clip.First,Sound=clip.Sound});
            foreach(var obj in source.Objects)
            {
                if(obj.Target!=VisualTarget.Effect)continue;
                var copy=JsonUtility.FromJson<VisualAttachment>(JsonUtility.ToJson(obj));
                copy.Id=Guid.NewGuid().ToString("N");
                if(copy.Windows.Count==0)copy.Windows.Add(new FrameSpan{End=Mathf.Max(1,ActionVisuals.Frame(copy.EffectDuration))});
                foreach(var span in copy.Windows){span.First+=offset;span.End+=offset;}
                dest.Objects.Add(copy);
            }
            if(toSpell)WorkbenchDocumentStore.Notify();
            Repaint();
        }

        void SpellDrop(SpellDefinition s,float time)
        {
            var e=Event.current;
            if(e.type is not (EventType.DragUpdated or EventType.DragPerform))return;
            var item=DragAndDrop.objectReferences.FirstOrDefault();
            if(item is not (SpellModuleDefinition or AudioClip or AnimationClip or GameObject) || !EditorUtility.IsPersistent(item))return;
            DragAndDrop.visualMode=DragAndDropVisualMode.Link;
            if(e.type==EventType.DragPerform)
            {
                DragAndDrop.AcceptDrag();
                int frame=ActionVisuals.Frame(time);
                float raise=magicPreview?.Stats?.Raise??s.Sequence.Raise;
                MagicChange(s,"装配法术资源",()=>
                {
                    switch(item)
                    {
                        case SpellModuleDefinition part:
                            s.Modules.Set(part);
                            spellModuleTab=Array.IndexOf(s.Modules.Modules,part);
                            break;
                        case AudioClip audio:
                            s.Score.Layers.Clips.Add(new VisualClip{First=frame,Sound=audio});break;
                        case GameObject prefab:
                            s.Score.Layers.Objects.Add(new VisualAttachment
                            {
                                Name=prefab.name,Target=VisualTarget.Effect,Model=prefab,Socket=VisualSocket.Muzzle,
                                Windows={new FrameSpan{First=frame,End=frame+30}}
                            });break;
                        case AnimationClip clip:
                            if(time<raise)s.Sequence.RaiseClip=clip;
                            else if(time<raise+magicHold)s.Sequence.LoopClip=clip;
                            else if(time<raise+magicHold+s.Sequence.Launch)s.Sequence.LaunchClip=clip;
                            else s.Sequence.RecoverClip=clip;
                            break;
                    }
                });
            }
            e.Use();
        }

        void DrawSpellTracks(SpellDefinition s)
        {
            var e=Event.current;
            var score=s.Score;
            var stats=magicPreview?.Stats??new SpellStats(s);
            var r=stats.Recipe;
            var seq=s.Sequence;
            float hold=r.Input==SpellInputMode.瞬发?0:magicHold;
            float release=r.Input==SpellInputMode.持续引导?0:seq.Launch;
            float launch=stats.Raise+hold+release;
            float spawn=(r.Input==SpellInputMode.持续引导?stats.Raise+stats.Interval:launch)+score.Delay;
            float end=launch+stats.Recover;
            var route=SpellRouting.Route(stats,Vector3.zero,Vector3.up*1.5f,new Vector3(spellX,0,magicDistance),
                Vector2.zero,hold,p=>new Vector3(p.x,0,p.z));
            float life=score.Travel.Start+route.Duration+r.Stay;
            float duration=Mathf.Max(MagicDuration(s),spawn+life+.2f,score.Layers.ContentEnd()+.15f);
            const int h=18;
            int rows=8+score.Layers.Objects.Count+score.Layers.Clips.Count;
            var sheet=GUILayoutUtility.GetRect(10,rows*h,GUILayout.ExpandWidth(true));
            var id=GUIUtility.GetControlID("SpellTracks".GetHashCode(),FocusType.Passive);
            var scale=Mathf.Max(1,sheet.width-68)/duration;
            float x=sheet.x+62;
            if(GUIUtility.hotControl==id && spellTrackDrag!=null)
            {
                if(e.type==EventType.MouseDrag)
                {
                    spellTrackDrag(Mathf.Round((e.mousePosition.x-spellTrackX)/spellScale*60f)/60f);e.Use();Repaint();
                }
                if(e.rawType==EventType.MouseUp)
                {
                    GUIUtility.hotControl=0;spellTrackDrag=null;Undo.CollapseUndoOperations(spellTrackGroup);e.Use();
                }
            }
            void Grab(Action<float> action)
            {
                Undo.IncrementCurrentGroup();spellTrackGroup=Undo.GetCurrentGroup();
                spellTrackX=e.mousePosition.x;spellScale=scale;spellTrackDrag=action;
                magicPlay=false;GUIUtility.hotControl=id;e.Use();
            }
            Rect Row(int i)=>new(sheet.x,sheet.y+i*h,sheet.width,h);
            void Name(int i,string text)
            {
                EditorGUI.DrawRect(Row(i),i%2==0?new Color(.11f,.13f,.15f):new Color(.15f,.17f,.19f));
                GUI.Label(new Rect(sheet.x,Row(i).y,61,h),new GUIContent(text,text),EditorStyles.miniLabel);
            }
            Rect Block(int i,float at,float length,Color tint,string label="")
            {
                var box=new Rect(x+at*scale,Row(i).y+2,Mathf.Max(3,Mathf.Min(length,duration-at)*scale),h-4);
                if(at>=duration)return Rect.zero;
                EditorGUI.DrawRect(box,tint);
                if(box.width>26)GUI.Label(box,new GUIContent(label,$"{at:0.00} – {at+length:0.00} s"),EditorStyles.whiteMiniLabel);
                return box;
            }
            void Clip(int i,string name,float start,float len,Color tint,Action<float,float> set,Action reset=null,Action copy=null,bool trim=true)
            {
                Name(i,name);
                var box=Block(i,start,len,tint,$" {len:0.##} s");
                if(i==5 && e.type==EventType.Repaint)spellMotionForCheck=GUIUtility.GUIToScreenPoint(box.center)-guiOrigin;
                if(trim && box.width>6)EditorGUI.DrawRect(new Rect(box.xMax-3,box.y,2,box.height),Color.white);
                bool edge=trim && e.mousePosition.x>=box.xMax-6;
                EditorGUIUtility.AddCursorRect(box,edge?MouseCursor.ResizeHorizontal:MouseCursor.Pan);
                if(e.type!=EventType.MouseDown || !box.Contains(e.mousePosition))return;
                if(e.button==1 && (reset!=null || copy!=null))
                {
                    var menu=new GenericMenu();
                    if(copy!=null)menu.AddItem(new GUIContent("复制片段"),false,()=>MagicChange(s,"复制片段",copy));
                    if(reset!=null)menu.AddItem(new GUIContent(copy==null?"恢复跟随":"删除片段"),false,()=>MagicChange(s,"调整片段",reset));
                    menu.ShowAsContext();e.Use();return;
                }
                if(e.button==0)Grab(delta=>MagicChange(s,"调整"+name,()=>set(edge?start:start+delta,edge?Mathf.Max(1f/60,len+delta):-1)));
            }
            void Track(int i,string name,SpellTrack t,float origin,float limit,Color tint)
            {
                float span=t.Length>0?t.Length:Mathf.Max(.05f,limit-t.Start);
                Clip(i,name,t.Start+origin,span,tint,(at,len)=>
                {
                    t.Start=Mathf.Max(0,at-origin);
                    if(len>0)t.Length=len;
                },()=>t.Start=t.Length=0);
            }
            var blue=new Color(.2f,.4f,.67f);var teal=new Color(.11f,.49f,.48f);
            var orange=new Color(.76f,.38f,.15f);var purple=new Color(.43f,.34f,.65f);
            Name(0,"秒");
            float step=Mathf.Max(.25f,Mathf.Ceil(160/scale)*.25f);
            for(float t=0;t<duration;t+=step)GUI.Label(new Rect(x+t*scale,Row(0).y,42,h),t.ToString("0.##"),EditorStyles.miniLabel);
            Name(1,"动作");
            void Phase(string title,float at,float length,Color color,Action<float> resize)
            {
                var box=Block(1,at,length,color,title);
                var edge=new Rect(box.xMax-4,box.y,6,box.height);
                EditorGUIUtility.AddCursorRect(edge,MouseCursor.ResizeHorizontal);
                if(e.type!=EventType.MouseDown || e.button!=0 || !edge.Contains(e.mousePosition))return;
                Grab(delta=>resize(Mathf.Max(.01f,length+delta)));
            }
            float raiseFactor=seq.Raise/stats.Raise,recoverFactor=seq.Recover/stats.Recover;
            Phase("举杖",0,stats.Raise,blue,v=>MagicChange(s,"举杖时长",()=>seq.Raise=Mathf.Max(.01f,v*raiseFactor)));
            if(hold>0)Phase("引导",stats.Raise,hold,teal,v=>{magicHold=v;DisposeMagicPreview();});
            if(release>0)Phase("释放",launch-release,release,orange,v=>MagicChange(s,"释放时长",()=>seq.Launch=v));
            Phase("收招",launch,stats.Recover,Color.gray,v=>MagicChange(s,"收招时长",()=>seq.Recover=Mathf.Max(.01f,v*recoverFactor)));
            for(int n=1;n<=stats.Limit && n*stats.Interval<=hold;n++)
                EditorGUI.DrawRect(new Rect(x+scale*(stats.Raise+n*stats.Interval),Row(1).y+2,1,5),MagicGold);
            Track(2,"法杖",score.Staff,0,end,blue);
            Track(3,"阵图",score.Disc,0,end,purple);
            float baseSpawn=spawn-score.Delay;
            Clip(4,"生成",spawn,.12f,orange,(at,_)=>score.Delay=Mathf.Max(0,at-baseSpawn),()=>score.Delay=0,trim:false);
            Track(5,"运动",score.Travel,spawn,score.Travel.Start+route.Duration,teal);
            Track(6,"命中",score.Contact,spawn,life,orange);
            Track(7,"表现",score.Effect,spawn,life,purple);
            int row=8;
            foreach(var layer in score.Layers.Objects)
            {
                var window=layer.Windows.FirstOrDefault();
                int first=window?.First??0,last=window?.End??Mathf.RoundToInt(end*60);
                Clip(row++,layer.Name,first/60f,(last-first)/60f,purple,(at,len)=>
                {
                    if(window==null){window=new FrameSpan();layer.Windows.Add(window);}
                    window.First=ActionVisuals.Frame(at);window.End=window.First+(len>0?Mathf.Max(1,ActionVisuals.Frame(len)):last-first);
                },()=>score.Layers.Objects.Remove(layer),()=>
                {
                    var clone=JsonUtility.FromJson<VisualAttachment>(JsonUtility.ToJson(layer));clone.Id=Guid.NewGuid().ToString("N");
                    clone.Windows.Clear();clone.Windows.Add(new FrameSpan{First=last,End=last+last-first});score.Layers.Objects.Add(clone);
                });
            }
            foreach(var clip in score.Layers.Clips)
            {
                Clip(row++,clip.Sound?clip.Sound.name:"声音",clip.First/60f,clip.Length,blue,
                    (at,_)=>clip.First=ActionVisuals.Frame(at),()=>score.Layers.Clips.Remove(clip),
                    ()=>score.Layers.Clips.Add(new VisualClip{First=clip.First+ActionVisuals.Frame(clip.Length),Sound=clip.Sound}),false);
            }
            EditorGUI.DrawRect(new Rect(x+magicCursor*scale,sheet.y,1,sheet.height),MagicGold);
            if(sheet.Contains(e.mousePosition))
            {
                float at=Mathf.Max(0,(e.mousePosition.x-x)/scale);
                SpellDrop(s,at);
                if(e.type==EventType.MouseDown && e.button==0)
                {
                    magicCursor=at;Grab(d=>magicCursor=Mathf.Clamp(at+d,0,duration));Repaint();
                }
            }
            using(new EditorGUILayout.HorizontalScope())
            {
                using(new EditorGUI.DisabledScope(spellSubject!=SpellActorKind.玩家 || magicPreview==null || magicPreview.Tip==Vector3.zero))
                    if(MagicButton("记录杖尖关键帧"))
                    {
                        var path=score.Gesture;
                        float span=score.Staff.Length>0?score.Staff.Length:Mathf.Max(.01f,end-score.Staff.Start);
                        var pos=Quaternion.Inverse(Quaternion.LookRotation(magicPreview.target))*magicPreview.Tip;
                        var key=new BladeTrajectoryPoint{Position=pos,Time=Mathf.Clamp01((magicCursor-score.Staff.Start)/span),
                            EdgeEuler=Quaternion.FromToRotation(Vector3.forward,pos-new Vector3(.32f,1.18f,.22f)).eulerAngles};
                        MagicChange(s,"记录动作",()=>
                        {
                            path.Points=path.Points.Where(k=>Mathf.Abs(k.Time-key.Time)>.001f).Append(key).OrderBy(k=>k.Time).ToArray();
                            path.End=path.Start+span;path.Enabled=path.Points.Length>1;
                        });
                    }
                GUILayout.Label($"{score.Gesture.Points.Length} 个点",EditorStyles.miniLabel);
                if(MagicButton("复用动作素材"))
                {
                    var menu=new GenericMenu();
                    if(HasSpellMedia(Visuals))menu.AddItem(new GUIContent("从当前动作插入音效与特效"),false,()=>CopySpellMedia(s,true,magicCursor));
                    else menu.AddDisabledItem(new GUIContent("当前动作没有音效或特效片段"));
                    if(HasSpellMedia(score.Layers))menu.AddItem(new GUIContent("插入当前动作时间轴"),false,()=>CopySpellMedia(s,false,seconds));
                    else menu.AddDisabledItem(new GUIContent("法术还没有音效或特效片段"));
                    menu.ShowAsContext();
                }
            }
        }
    }
}
