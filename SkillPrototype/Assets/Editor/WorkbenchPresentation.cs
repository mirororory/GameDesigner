using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;

namespace BladeLab.Editor
{
    internal static class WorkbenchPresentation
    {
        internal static string CueLabel(CombatCue cue) => CueNames[(int)cue];
        private static readonly CombatCue[] Cues = (CombatCue[])Enum.GetValues(typeof(CombatCue));
        private static readonly string[] CueNames =
        {
            "横斩挥刃", "竖劈挥刃", "刺击挥刃", "剑气发出", "旋风挥刃", "旋风砸地",
            "木桩轻击", "木桩重击", "软体轻击", "软体重击", "玩家受轻击", "玩家受重击", "枪弹击中木桩",
            "手枪开火", "机枪开火", "手枪卸弹", "手枪装弹", "手枪就绪", "机枪卸弹", "机枪装弹", "机枪就绪",
            "史莱姆起跳", "史莱姆落地", "史莱姆预警", "史莱姆冲撞", "史莱姆吐球", "黏液飞溅", "史莱姆击败"
        };
        private static readonly Type AudioUtil = typeof(AudioImporter).Assembly.GetType("UnityEditor.AudioUtil");
        private static readonly MethodInfo PlayClip = AudioUtil?.GetMethod("PlayPreviewClip",
            BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic, null,
            new[] { typeof(AudioClip), typeof(int), typeof(bool) }, null);
        private static readonly MethodInfo StopClips = AudioUtil?.GetMethod("StopAllPreviewClips",
            BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
        private static AudioClip renderedPreview;
        private const int PreviewRate = 48000;
        private const int MaxCueFrames = PreviewRate * 5;
        private static bool previewPlaying;
        private static string audioStatus;
        private static int cueIndex, selectedVariant, enemyIndex;
        internal static SlimeKind SelectedEnemyKind
        {
            get => enemyIndex == 0 ? SlimeKind.Hopper : SlimeKind.Spitter;
            set => enemyIndex = value == SlimeKind.Hopper ? 0 : 1;
        }
        private static bool showMix;

        public static void Draw(CombatPresentation draft, int page)
        {
            var editor = new SerializedObject(draft);
            editor.Update();
            switch (page)
            {
                case 0: DrawFeedback(editor); break;
                case 1: DrawAudio(editor, draft); break;
                case 2: DrawEffects(editor); break;
                case 3: DrawEnemies(editor, draft); break;
            }
            editor.ApplyModifiedProperties();
        }

        private static void DrawFeedback(SerializedObject editor)
        {
            var feedback = editor.FindProperty(nameof(CombatPresentation.Feedback));
            EditorGUILayout.HelpBox("木桩和史莱姆仅在真实命中时触发受击反馈。伤害或推力达到重击条件时使用重击配置。", MessageType.Info);
            Field(feedback, "HeavyDamage", "重击伤害阈值");
            Field(feedback, "HeavyPush", "重击推力阈值（米）");
            EditorGUILayout.Space(7f);
            DrawImpact(feedback.FindPropertyRelative("Light"), "轻击");
            DrawImpact(feedback.FindPropertyRelative("Heavy"), "重击");
            EditorGUILayout.Space(7f);
            EditorGUILayout.LabelField("练习场与玩家受击", EditorStyles.boldLabel);
            Field(feedback, "InterruptStun", "主动打断眩晕（秒）");
            Field(feedback, "ContactFlash", "命中范围提示（秒）");
            Field(feedback, "DummyRefill", "木桩生命补满（秒）");
            Field(feedback, "PlayerReaction", "玩家受击动作（秒）");
            Field(feedback, "PlayerStun", "玩家受击硬直（秒）");
            Field(feedback, "PlayerImmunity", "玩家受击无敌（秒）");
            Field(feedback, "PlayerRespawn", "玩家倒地恢复（秒）");
        }

        private static void DrawImpact(SerializedProperty impact, string title)
        {
            impact.isExpanded = EditorGUILayout.Foldout(impact.isExpanded, title, true);
            if (!impact.isExpanded) return;
            using (new EditorGUI.IndentLevelScope())
            {
                DrawToggleValue(impact, "Knockback", "击退 / 木桩摆动", "PushScale", "推力倍率");
                DrawToggleValue(impact, "Stun", "硬直", "StunScale", "硬直倍率");
                DrawToggleValue(impact, "Flash", "命中闪白", "FlashStrength", "闪白强度");
                DrawToggleValue(impact, "HitStop", "顿帧", "HitStopSeconds", "暂停（秒）");
                if (DrawToggleValue(impact, "Shake", "镜头震动", "ShakeSize", "震幅（米）"))
                    Field(impact, "ShakeSeconds", "振动（秒）");
            }
        }

        private static bool DrawToggleValue(SerializedProperty parent, string toggle, string caption, string value, string label)
        {
            if (!Field(parent, toggle, caption).boolValue) return false;
            using (new EditorGUI.IndentLevelScope()) Field(parent, value, label);
            return true;
        }

        private static void DrawAudio(SerializedObject editor, CombatPresentation draft)
        {
            SerializedProperty mix = editor.FindProperty(nameof(CombatPresentation.Audio));
            showMix = EditorGUILayout.Foldout(showMix, "总线与时间", true);
            if (showMix)
            {
                using (new EditorGUI.IndentLevelScope())
                {
                    Field(mix, "Master", "战斗音量");
                    DrawBus(mix, "Sword", "剑技总线");
                    DrawBus(mix, "Gun", "枪械总线");
                    DrawBus(mix, "Impact", "受击总线");
                    DrawBus(mix, "Enemy", "敌人总线");
                    Field(mix, "BladeLead", "横斩 / 竖劈提前（秒）");
                    Field(mix, "ThrustLead", "刺击提前（秒）");
                    SerializedProperty phases = mix.FindPropertyRelative("ReloadPhases");
                    Vector3 values = phases.vector3Value;
                    values.x = EditorGUILayout.Slider("卸弹进度", values.x, .001f, 1f);
                    values.y = EditorGUILayout.Slider("装弹进度", values.y, values.x, 1f);
                    values.z = EditorGUILayout.Slider("就绪进度", values.z, values.y, 1f);
                    phases.vector3Value = values;
                }
            }
            int selection = EditorGUILayout.Popup("音效事件", cueIndex, CueNames);
            if (selection != cueIndex)
            {
                cueIndex = selection;
                selectedVariant = 0;
                audioStatus = null;
                StopAudioPreview();
            }
            CombatCue cue = Cues[cueIndex];
            SerializedProperty cues = editor.FindProperty("cues");
            if (cues.arraySize <= cueIndex) return;
            var properties = cues.GetArrayElementAtIndex(cueIndex);
            Field(properties, "Enabled", "在战斗中播放");
            Field(properties, "Group", "总线");
            Field(properties, "Gain", "增益");
            Field(properties, "BasePitch", "基础音高");
            Field(properties, "PitchVariation", "随机音高浮动");
            Field(properties, "MinimumInterval", "同事件最短间隔（秒）");
            Field(properties, "Priority", "声音优先级");
            Field(properties, "VoiceLimit", "每层可同时播放数量");
            Field(properties, "AvoidRepeat", "避免连续重复主片段");
            bool builtIn = Field(properties, "UseBuiltInClips", "使用项目内置录音").boolValue;
            if (!builtIn) Field(properties, "Clips", "主片段候选", true);
            SerializedProperty layers = Field(properties, "Layers", "叠加层（每层抽取一段）", true);
            AudioClip[] variants = draft.AudioFor(cue).Variants(cue).Where(clip => clip != null).ToArray();
            if (variants.Length != 0)
            {
                selectedVariant = Mathf.Clamp(selectedVariant, 0, variants.Length - 1);
                selectedVariant = EditorGUILayout.Popup("试听主片段", selectedVariant, variants.Select(clip => clip.name).ToArray());
            }
            using (new EditorGUILayout.HorizontalScope())
            {
                using (new EditorGUI.DisabledScope(variants.Length == 0 && layers.arraySize == 0))
                {
                    if (GUILayout.Button("试听事件"))
                    {
                        editor.ApplyModifiedProperties();
                        AuditionEvent(draft, cue, selectedVariant);
                    }
                }
                if (GUILayout.Button("停止试听")) StopAudioPreview();
            }
            if (!string.IsNullOrEmpty(audioStatus)) EditorGUILayout.HelpBox(audioStatus, MessageType.Info);
        }

        private static void DrawBus(SerializedProperty mix, string name, string title)
        {
            var group = mix.FindPropertyRelative(name);
            Field(group, "Gain", title + "增益");
            Field(group, "Output", title + "输出");
        }

        private static void DrawEffects(SerializedObject editor)
        {
            SerializedProperty effects = editor.FindProperty(nameof(CombatPresentation.Effects));
            DrawToggleValue(effects, "BladeTrail", "挥刃轨迹 · 随刀尖", "BladeTrailSize", "轨迹宽度倍率");
            if (DrawToggleValue(effects, "Muzzle", "枪口闪光 · 随枪管", "MuzzleSize", "闪光尺寸倍率"))
                using (new EditorGUI.IndentLevelScope())
                {
                    Field(effects, "MuzzleOffset", "枪口局部偏移（米）");
                    Field(effects, "MuzzleEuler", "枪口局部旋转（度）");
                }
            DrawToggleValue(effects, "Tracer", "枪弹曳光 · 沿弹道", "TracerSize", "曳光尺寸倍率");
            DrawToggleValue(effects, "WaveFlight", "剑气前缘 · 沿释放方向", "WaveWidth", "前缘尺寸倍率");
            using (new EditorGUI.IndentLevelScope())
            {
                Field(effects, "WaveStartOffset", "剑气起点局部偏移（米）");
                Field(effects, "WaveEndOffset", "剑气终点局部偏移（米）");
                Field(effects, "WaveEuler", "剑气外观局部旋转（度）");
            }
            DrawEffect(effects, "WaveTail", "剑气余迹 · 固定战场");
            DrawEffect(effects, "WaveImpact", "剑气命中特效");
            Field(effects, "WaveAnchor", "剑气命中附着位置");
            DrawEffect(effects, "GunImpact", "枪弹火花 · 固定接触点");
            DrawEffect(effects, "WoodChips", "木屑 · 木桩附近");
            DrawEffect(effects, "GooSplash", "黏液飞溅 · 地面");
            DrawToggleValue(effects, "SlamRing", "砸地圆环 · 地面", "SlamRingSize", "圆环尺寸倍率");
            Field(effects, "EnemyWarning", "显示敌人攻击预警");
        }

        private static void DrawEffect(SerializedProperty effects, string name, string title)
        {
            SerializedProperty effect = effects.FindPropertyRelative(name);
            if (DrawToggleValue(effect, "Enabled", title, "Duration", "持续（秒）"))
                using (new EditorGUI.IndentLevelScope()) Field(effect, "Size", "尺寸倍率");
        }

        private static void DrawEnemies(SerializedObject editor, CombatPresentation draft)
        {
            enemyIndex = GUILayout.Toolbar(enemyIndex, new[] { "冲撞史莱姆", "吐球史莱姆" }, WorkbenchChrome.Tab);
            bool hopper = enemyIndex == 0;
            var tuning = editor.FindProperty(hopper ? nameof(CombatPresentation.Hopper) : nameof(CombatPresentation.Spitter));
            EditorGUILayout.Space(5f);
            EditorGUILayout.LabelField("基础属性", EditorStyles.miniBoldLabel);
            Field(tuning, "Health", "生命值");
            Field(tuning, "BodyRadius", "判定半径（米）");
            EditorGUILayout.Space(5f);
            EditorGUILayout.LabelField("感知与接近", EditorStyles.miniBoldLabel);
            Field(tuning, "DetectionRange", "发现距离（米）");
            Field(tuning, "AttackRange", "停止接近 / 攻击触发（米）");
            Field(tuning, "InitialWait", "入场等待（秒）");
            EditorGUILayout.Space(5f);
            EditorGUILayout.LabelField("跳跃", EditorStyles.miniBoldLabel);
            Field(tuning, "HopDistance", "每次接近距离（米）");
            Field(tuning, "HopDuration", "每次接近耗时（秒）");
            Field(tuning, "HopHeight", "跳跃高度（米）");
            EditorGUILayout.Space(5f);
            EditorGUILayout.LabelField("攻击", EditorStyles.miniBoldLabel);
            Field(tuning, "Telegraph", "攻击预警（秒）");
            Field(tuning, "Recovery", "攻击后恢复 / 冷却（秒）");
            Field(tuning, "Reach", hopper ? "冲撞最长距离（米）" : "吐球最大射程（米）");
            Field(tuning, "Speed", hopper ? "冲撞速度（米/秒）" : "黏液弹速度（米/秒）");
            if (!hopper) Field(tuning, "ProjectileRadius", "黏液弹半径（米）");
            Field(tuning, "Damage", "命中伤害");
            EditorGUILayout.Space(5f);
            EditorGUILayout.LabelField("重生", EditorStyles.miniBoldLabel);
            Field(tuning, "Respawn", "击败后重生（秒）");

            SlimeTuning values = draft.SlimeFor(hopper ? SlimeKind.Hopper : SlimeKind.Spitter);
            if (values.AttackRange > values.DetectionRange)
                EditorGUILayout.HelpBox("发现距离小于攻击触发距离。敌人发现玩家后会直接进入预警。", MessageType.Info);
            if (values.Reach < values.AttackRange)
                EditorGUILayout.HelpBox("最大攻击距离小于触发距离。外缘开始的攻击可能打空。", MessageType.Info);
            if (!EditorApplication.isPlaying) return;
            var game = UnityEngine.Object.FindObjectOfType<PracticeScene>()?.Game;
            if (game == null || !game.MonstersEnabled || game.Encounter == null) return;
            SlimeAgent slime = null;
            for (int i = 0; i < game.Encounter.Count; i++)
            {
                if (game.Encounter[i].Kind != SelectedEnemyKind) continue;
                slime = game.Encounter[i];
                break;
            }
            if (slime == null) return;
            EditorGUILayout.LabelField("当前试玩状态", EditorStyles.boldLabel);
            EditorGUILayout.LabelField(PhaseLabel(slime.Phase), $"{slime.Health}/{slime.MaxHealth} HP   {slime.PhaseProgress:P0}");
            EditorGUILayout.LabelField("当前锁定路径", $"{slime.AttackLength:F2} 米");
        }

        private static string PhaseLabel(SlimePhase phase) => phase switch
        {
            SlimePhase.Idle => "等待",
            SlimePhase.Approach => "接近",
            SlimePhase.Telegraph => "预警",
            SlimePhase.Lunge => "冲撞",
            SlimePhase.Recover => "恢复",
            SlimePhase.Dead => "已击败",
            _ => "受击硬直"
        };

        private static SerializedProperty Field(SerializedProperty parent, string name, string label, bool children = false)
        {
            SerializedProperty property = parent.FindPropertyRelative(name);
            EditorGUILayout.PropertyField(property, new GUIContent(label), children);
            return property;
        }

        public static void Audition(CombatPresentation draft, CombatCue cue)
        {
            if (draft != null && draft.AudioFor(cue).Enabled) AuditionEvent(draft, cue, -1);
        }

        public static void AuditionTimeline(CombatPresentation draft, IReadOnlyList<(float Time, CombatCue Cue)> cues,
            float duration, float position, float speed)
        {
            StopAudioPreview();
            if (draft == null || PlayClip == null || cues.Count == 0) return;

            int period = Mathf.Max(1, Mathf.RoundToInt(duration / speed * PreviewRate));
            var output = new float[period * 2];
            bool hasAudio = false;
            foreach (var entry in cues)
            {
                CombatAudioCue settings = draft.AudioFor(entry.Cue);
                if (!settings.Enabled) continue;
                int start = Mathf.RoundToInt(entry.Time / speed * PreviewRate) % period;
                AudioClip main = PickClip(settings.Variants(entry.Cue), -1);
                hasAudio |= MixCue(output, start, main, settings, CueGain(draft, settings), true) > 0;
            }
            if (!hasAudio) return;

            // A tail crossing the timeline end is mixed into the start of the same loop.
            renderedPreview = BuildPreview("Workbench timeline preview", output);
            int frame = Mathf.Clamp(Mathf.RoundToInt(position / speed * PreviewRate), 0, period - 1);
            PlayPreview(renderedPreview, frame, true);
        }

        public static void StopAudioPreview()
        {
            if (previewPlaying) StopClips?.Invoke(null, null);
            previewPlaying = false;
            if (renderedPreview != null) UnityEngine.Object.DestroyImmediate(renderedPreview);
            renderedPreview = null;
        }

        private static void AuditionEvent(CombatPresentation draft, CombatCue cue, int variant)
        {
            StopAudioPreview();
            audioStatus = null;
            if (draft == null || PlayClip == null)
            {
                audioStatus = "Unity 当前未提供编辑器试听。";
                return;
            }

            CombatAudioCue settings = draft.AudioFor(cue);
            AudioClip main = PickClip(settings.Variants(cue), variant);
            var output = new float[MaxCueFrames * 2];
            int written = MixCue(output, 0, main, settings, CueGain(draft, settings), false);
            if (written > 0)
            {
                Array.Resize(ref output, written * 2);
                renderedPreview = BuildPreview("Workbench cue preview", output);
            }
            AudioClip sample = renderedPreview != null ? renderedPreview : main;
            if (sample == null)
            {
                audioStatus = "此事件没有可试听的音频片段。";
                return;
            }
            audioStatus = renderedPreview != null
                ? "正在试听事件。工程混音器效果在试玩中生效。"
                : "片段不可读取，正在试听原始主录音。";
            PlayPreview(sample, 0, false);
        }

        private static float CueGain(CombatPresentation draft, CombatAudioCue cue) =>
            cue.Gain * draft.Audio.Master * draft.Audio.Bus(cue.Group).Gain;

        private static AudioClip PickClip(AudioClip[] candidates, int selection)
        {
            AudioClip[] valid = candidates.Where(clip => clip != null).ToArray();
            return valid.Length == 0 ? null
                : valid[selection < 0 ? UnityEngine.Random.Range(0, valid.Length) : Mathf.Min(selection, valid.Length - 1)];
        }

        internal static void PlayPreview(AudioClip sample, int start, bool loop)
        {
            TryPlayPreview(sample, start, loop);
        }

        internal static bool TryPlayPreview(AudioClip sample, int start, bool loop)
        {
            if (!sample || PlayClip == null) return false;
            PlayClip.Invoke(null, new object[] { sample, start, loop });
            previewPlaying = true;
            return true;
        }

        private static AudioClip BuildPreview(string name, float[] data)
        {
            float peak = 1f;
            foreach (float value in data) peak = Mathf.Max(peak, Mathf.Abs(value));
            if (peak > 1f)
                for (int i = 0; i < data.Length; i++) data[i] /= peak;
            var preview = AudioClip.Create(name, data.Length / 2, 2, PreviewRate, false);
            preview.hideFlags = HideFlags.HideAndDontSave;
            preview.SetData(data, 0);
            return preview;
        }

        private static int MixCue(float[] output, int start, AudioClip main, CombatAudioCue cue, float gain, bool loop)
        {
            int period = output.Length / 2;
            float variation = loop ? UnityEngine.Random.Range(-cue.PitchVariation, cue.PitchVariation) : 0f;
            float pitch = Mathf.Clamp(cue.BasePitch + variation, .1f, 3f);
            int written = Mix(main, gain);
            foreach (CombatSoundLayer layer in cue.Layers)
            {
                if (layer != null) written = Mathf.Max(written, Mix(PickClip(layer.Clips, -1), gain * layer.Gain));
            }
            return written;

            int Mix(AudioClip clip, float level)
            {
                if (clip == null || clip.samples == 0 || clip.loadType != AudioClipLoadType.DecompressOnLoad) return 0;
                float step = clip.frequency * pitch / PreviewRate;
                int frames = Mathf.Min(MaxCueFrames, Mathf.CeilToInt(clip.samples / step));
                int inputFrames = Mathf.Min(clip.samples, Mathf.CeilToInt(frames * step) + 1);
                var input = new float[inputFrames * clip.channels];
                if (!clip.GetData(input, 0)) return 0;
                for (int i = 0; i < frames; i++)
                {
                    int frame = loop ? (start + i) % period : start + i;
                    float at = i * step;
                    int from = Mathf.Min((int)at, inputFrames - 1);
                    int to = Mathf.Min(from + 1, inputFrames - 1);
                    for (int channel = 0; channel < 2; channel++)
                    {
                        int sourceChannel = Mathf.Min(channel, clip.channels - 1);
                        float value = Mathf.Lerp(input[from * clip.channels + sourceChannel],
                            input[to * clip.channels + sourceChannel], at - from);
                        output[frame * 2 + channel] += value * level;
                    }
                }
                return frames;
            }
        }
    }
}
