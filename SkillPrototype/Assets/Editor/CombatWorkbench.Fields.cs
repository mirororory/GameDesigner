using System;
using UnityEditor;
using UnityEngine;

namespace BladeLab.Editor
{
    public sealed partial class CombatWorkbench
    {
        private int posePhase, weapon;
        private bool extraHandling;
        private bool shapeDetails;
        private void Fields(string prefix, params string[] pairs)
        {
            var so = new SerializedObject(baseline ? referenceView : draft);
            float old = EditorGUIUtility.labelWidth;
            EditorGUIUtility.labelWidth = page == 0 ? Mathf.Clamp(position.width * .095f, 70f, 118f) : 165f;
            for (int i = 0; i < pairs.Length; i += 2)
            {
                var property = so.FindProperty("Data." + prefix + pairs[i]);
                WorkbenchChrome.PropertyField(property, new GUIContent(pairs[i + 1]), false);
            }
            EditorGUIUtility.labelWidth = old;
            if (so.ApplyModifiedProperties())
            {
                if (Sword && page == 0) draft.Data.Set((SwordMove)action, draft.Data.Get((SwordMove)action));
                draft.Data.Motion = draft.Data.Motion.Clamped();
                status = "草稿已修改";
            }
        }

        private static void Section(string title)
        {
            EditorGUILayout.Space(5);
            EditorGUILayout.LabelField(title, EditorStyles.boldLabel);
        }

        private void DrawActionInspector()
        {
            if (Gun) { GunFields(Id); return; }
            if (Id == "Roll") { DrawRoll(); return; }
            if (!Sword) { MovementFields(Id); return; }
            string p = Id + ".";
            Fields(p, "Windup", action == 4 ? "腾空至落地 (s)" : "前摇 (s)", "Recovery", "后摇 (s)",
                "Damage", "伤害", action == 3 ? "WaveRange" : "Radius", "射程 / 范围 (m)");
            if (action == 0) Fields(p, "Angle", "扇形角度 (°)");
            if (action <= 2)
            {
                shapeDetails = EditorGUILayout.Foldout(shapeDetails, "判定区间与朝向", true, WorkbenchChrome.Foldout);
                if (shapeDetails)
                {
                    Fields(p, "ActiveSeconds", "判定持续 (s)", "HitForward", "前后偏移 (m)", "HitSide", "左右偏移 (m)", "HitYaw", "朝向偏移 (°)", "VerticalReach","高差容限 (m)");
                    if (action > 0) Fields(p, "BladeHalfWidth", "半宽 (0 自动)");
                }
            }
            if (action == 3) Fields(p, "WaveSpeed", "剑气速度 (m/s)");
            Section("蓄力与位移");
            Fields(p, "ChargeSeconds", "蓄满用时 (s)", "FullChargeMultiplier", "满蓄伤害倍率");
            if (action == 4)
            {
                Fields(p, "SpinStaminaPerSecond", "每秒消耗耐力", "SpinRevolutionSeconds", "每圈用时 (s)");
                return;
            }
            Fields(p, "LightStepDistance", "轻击位移 (m)", "UseDefaultFullChargeStep", "联动满蓄位移");
            if (!Shown.Get((SwordMove)action).UseDefaultFullChargeStep) Fields(p, "FullChargeStepDistance", "满蓄位移 (m)");
            else EditorGUILayout.LabelField("满蓄位移", SwordMoves.DefaultFullChargeStep((SwordMove)action, Shown.Get((SwordMove)action)).ToString("+0.00;-0.00;0") + " m");
            Section("后摇内的操作");
            Fields(p, "AllowMoveCancel", "移动可取消");
            if (Shown.Get((SwordMove)action).AllowMoveCancel)
                Fields(p, "CancelDelay", "开始偏移 (s)", "CancelEnd", "结束偏移 (s)");
            Fields(p, "AllowAttackChain", "可接下一剑招");
            if (Shown.Get((SwordMove)action).AllowAttackChain)
                Fields(p, "ChainFrom", "接招开始 (s)", "ChainUntil", "接招结束 (s)");
            Fields(p, "HasArmor", "可抵抗打断");
            if (Shown.Get((SwordMove)action).HasArmor)
                Fields(p, "ArmorFrom", "霸体开始 (s)", "ArmorUntil", "霸体结束 (s)");
            Section("姿势与步法");
            Fields(p, "PoseOffset", "挥刀时差 (s)", "WindupMobility", "起手移动倍率",
                "StrikeMobility", "挥刀移动倍率", "RecoveryMobility", "收招移动倍率");
            if (action != 3)
            {
                Fields(p, "CustomSoundTime", "单招挥刀声时机");
                if (Shown.Get((SwordMove)action).CustomSoundTime) Fields(p, "SoundOffset", "距刀锋接触 (s)");
            }
            posePhase = WorkbenchChrome.Segments(posePhase, new[] { "起手", "接触", "随挥" }, WorkbenchChrome.Toggle);
            string key = p + new[] { "DrawPose.", "ContactPose.", "FollowPose." }[posePhase];
            Fields(key, "BladeYaw", "刀身转角 (°)", "BladePitch", "刀身俯仰 (°)", "TorsoYaw", "转腰 (°)",
                "HandHeight", "手部升降 (m)", "HandReach", "手臂伸出 (m)", "LeftFootForward", "左脚前移 (m)",
                "RightFootForward", "右脚前移 (m)");
        }

        private void DrawRoll()
        {
            const string p = "Motion.Roll.";
            Fields(p, "Distance", "翻滚距离 (m)", "Duration", "总时长 (s)", "InvulnerableFrom", "无敌开始 (s)",
                "InvulnerableUntil", "无敌结束 (s)", "StaminaCost", "耐力消耗");
            bool custom = Shown.Motion.Roll.CustomRecovery;
            if (EditorGUILayout.Toggle("自定义起身与接招", custom) != custom && !baseline)
            {
                Undo.RecordObject(draft, "修改翻滚衔接");
                var r = draft.Data.Motion.Roll;
                if (!custom) { r.StandAt = r.StandTime; r.ChainAt = r.Duration; }
                r.CustomRecovery = !custom; draft.Data.Motion.Roll = r;
            }
            if (Shown.Motion.Roll.CustomRecovery) Fields(p, "StandAt", "起身时刻 (s)", "ChainAt", "可接剑招 (s)");
        }

        private void DrawMovementInspector()
        {
            MovementFields("Walk"); MovementFields("Run"); MovementFields("Jump");
            MovementFields("DoubleJump"); MovementFields("ChargeJump"); MovementFields("Dash");
            Section("翻滚");
            DrawRoll();
        }

        private void MovementFields(string id)
        {
            const string m = "Motion.";
            switch (id)
            {
                case "Walk": Section("行走"); Fields(m, "WalkSpeed", "速度 (m/s)", "WalkAcceleration", "加速度 (m/s²)",
                    "WalkBraking", "制动 (m/s²)", "GroundFriction", "地面摩擦", "SideSpeed", "侧移倍率", "BackSpeed", "后退倍率"); break;
                case "Run": Section("疾跑"); Fields(m, "SprintSpeed", "速度 (m/s)", "SprintAcceleration", "加速度 (m/s²)", "SprintBraking", "制动 (m/s²)"); break;
                case "Jump": Section("起跳"); Fields(m, "JumpApex", "跳跃高度 (m)", "RiseGravity", "上升重力", "FallGravity", "下落重力", "AirControl", "空中控制"); break;
                case "DoubleJump": Section("二段跳"); Fields(m, "DoubleJumpApex", "再次腾空高度 (m)", "DoubleJumpWindow", "二跳窗口 (s)"); break;
                case "ChargeJump": Section("蓄力跳"); Fields(m, "JumpChargeSeconds", "蓄满用时 (s)", "ChargedJumpApex", "满蓄高度 (m)"); break;
                case "Dash": Section("瞬移"); Fields("", "DashRange", "最大距离 (m)"); break;
            }
        }

        private void DrawWeapons()
        {
            weapon = WorkbenchChrome.Segments(weapon, new[] { "手枪", "机枪", "剑气", "黏液球" }, WorkbenchChrome.Tab);
            if (weapon < 2) GunFields(weapon == 0 ? "Pistol" : "MachineGun");
            if (weapon == 2) Fields("Wave.", "WaveRange", "飞行距离 (m)", "WaveSpeed", "飞行速度 (m/s)", "Damage", "命中伤害");
            if (weapon == 3) WorkbenchPresentation.Draw(presentation, 3);
        }

        private void GunFields(string id)
        {
            string p = id + ".";
            Section("开火与换弹");
            Fields(p, "FireInterval", "射击间隔 (s)", "ReloadSeconds", "装填用时 (s)", "MagazineSize", "弹匣容量",
                "BulletsPerShot", "每次弹数", "BulletSpeed", "弹速 (m/s)", "Range", "距离 (m)", "ArcHeight", "弧高 (m)", "Damage", "单弹伤害");
            var kind = id == "Pistol" ? GunKind.Pistol : GunKind.MachineGun;
            var gun = draft.Data.GetGun(kind);
            var projectile = gun.ProjectileCollision;
            if (CombatShapeAuthoring.DrawProjectile(ref projectile, .055f, "弹丸"))
            {
                Undo.RecordObject(draft, "编辑弹丸碰撞体");
                gun.ProjectileCollision = projectile;
                draft.Data.SetGun(kind, gun);
                EditorUtility.SetDirty(draft);
            }
            Section("瞄准与连射");
            Fields(p, "SpreadDegrees", "散布 (°)", "HipBurstStability", "腰射稳定", "AimBurstStability", "瞄射稳定",
                "HipRecoilYaw", "腰射后坐 (°)", "AimRecoilYaw", "瞄射后坐 (°)", "RecoilDistance", "后坐位移 (m)");
            extraHandling = EditorGUILayout.Foldout(extraHandling, "跟枪、摇摆与恢复", true, WorkbenchChrome.Foldout);
            if (extraHandling) Fields(p, "AimHalfLife", "跟枪半衰期 (s)", "AimTurnSpeed", "转向速度 (°/s)", "IdleSway", "站立摇摆",
                "WalkSway", "走动摇摆", "RunSway", "跑动摇摆", "AimSwayScale", "瞄射摇摆倍率",
                "HeatPerShot", "单发热量", "HeatHalfLife", "回稳半衰期 (s)", "PushThreshold", "后移触发阈值");

        }
    }
}
