using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
#if UNITY_EDITOR_WIN
using Microsoft.Win32;
#endif

namespace BladeLab.Editor
{
    internal static class WorkbenchLocalImport
    {
        internal static PracticeSettingsData ReadPlayer(string authored)
        {
#if UNITY_EDITOR_WIN
            // The standalone player and Unity Editor use separate PlayerPrefs stores on Windows.
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\GameDesigner\Blade Lab", false);
            if (key == null) return null;
            var names = key.GetValueNames();
            string Read(string pref)
            {
                var found = Array.Find(names, name => name == pref || name.StartsWith(pref + "_h", StringComparison.Ordinal));
                if (found == null) return null;
                object raw = key.GetValue(found);
                return raw is byte[] bytes ? Encoding.UTF8.GetString(bytes).TrimEnd('\0') : raw as string;
            }
            return PracticeGame.ReadLocalTuning(WorkbenchDraft.Seed, authored, Read);
#else
            return null;
#endif
        }

        internal static string Differences(PracticeSettingsData before, PracticeSettingsData after)
        {
            var groups = new List<string>();
            foreach (SwordMove m in Enum.GetValues(typeof(SwordMove)))
                if (!before.Get(m).Equals(after.Get(m))) groups.Add(SwordMoves.Label(m));
            if (!before.Motion.Equals(after.Motion)) groups.Add("移动、跳跃与翻滚");
            if (before.DashRange != after.DashRange) groups.Add("瞬移距离");
            if (!before.Pistol.Equals(after.Pistol)) groups.Add("手枪");
            if (!before.MachineGun.Equals(after.MachineGun)) groups.Add("机枪");
            return groups.Count == 0 ? "数值与当前草稿相同。" : "以下配置与当前草稿不同：\n" + string.Join("、", groups)
                + "\n\n导入后可以在同一帧对照项目与草稿，再决定是否保存。";
        }
    }
}
