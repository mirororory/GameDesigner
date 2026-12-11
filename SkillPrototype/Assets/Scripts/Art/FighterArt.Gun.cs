using UnityEngine;
using UnityEngine.Rendering;

namespace BladeLab
{
    public sealed partial class FighterArt
    {
        private static readonly Color PistolLight = new Color(1f, .79f, .41f);
        private static readonly Color MachineLight = new Color(.39f, .93f, 1f);
        private static readonly int GunGlowTint = Shader.PropertyToID("_Color");
        private Transform swordVisual;
        private GunRig pistolVisual;
        private GunRig machineVisual;
        private bool gunEquipped;
        private GunPoseSample gunPose;

        private sealed class GunRig
        {
            public Transform Root, Muzzle, Magazine, RemovedMagazine;
            public Vector3 MagazineSocket, Support;
            public MeshRenderer Flash;
            public MaterialPropertyBlock FlashProperties;
            public Vector3 FlashSize;
            public Color Light;
        }

        private GunRig DrawnGun => gunPose.Kind == GunKind.Pistol ? pistolVisual : machineVisual;
        public Vector3 GunMuzzlePosition => DrawnGun.Muzzle.position;
        public Vector3 GunBarrelAxis => DrawnGun.Muzzle.forward;
        public float GunSupportGripError { get; private set; }
        internal Vector3 GunGripToMuzzle(GunKind kind) =>
            (kind == GunKind.Pistol ? pistolVisual : machineVisual).Muzzle.localPosition;
        public static float GunKickPeakSeconds(GunKind kind) => kind == GunKind.Pistol ? .028f : .018f;
        public static float GunKickReturnSeconds(GunKind kind) => kind == GunKind.Pistol ? .150f : .095f;

        // Live and preview obtain the same aiming anchor before solving the trajectory tangent.
        public static Vector3 SampleGunMuzzleLocal(GunPoseSample pose)
        {
            float aim = Mathf.Clamp01(pose.AimWeight);
            float kick = VisualGunKick(pose);
            if (pose.Kind == GunKind.Pistol)
                return new Vector3(Mathf.Lerp(.245f, .155f, aim), Mathf.Lerp(1.10f, 1.23f, aim) + kick * .061f,
                    Mathf.Lerp(.950f, .980f, aim) - kick * .078f);
            return new Vector3(Mathf.Lerp(.170f, .105f, aim), Mathf.Lerp(1.09f, 1.205f, aim) + kick * .027f,
                Mathf.Lerp(1.13f, 1.15f, aim) - kick * .13f);
        }

        public void SetGun(bool equipped, GunPoseSample sample)
        {
            if (gunEquipped != equipped)
                ResetGunFootwork();
            gunEquipped = equipped;
            gunPose = sample;
            ShowWeapon(swordVisual, !equipped);
            ShowWeapon(pistolVisual?.Root, equipped && sample.Kind == GunKind.Pistol);
            ShowWeapon(machineVisual?.Root, equipped && sample.Kind != GunKind.Pistol);
        }

        private static void ShowWeapon(Transform visual, bool visible)
        {
            if (visual != null && visual.gameObject.activeSelf != visible)
                visual.gameObject.SetActive(visible);
        }

        private void BuildGuns()
        {
            Material frame = parts.Surface("Gun graphite", new Color32(33, 48, 58, 255), .30f);
            Material trim = parts.Surface("Gun dark steel", new Color32(64, 94, 108, 255), .34f);
            Material ivory = parts.Surface("Pistol enamel", new Color32(195, 222, 222, 255), .29f);
            Material teal = parts.Surface("Machine-gun enamel", new Color32(56, 125, 126, 255), .29f);
            Material brass = parts.Surface("Pistol indicator", new Color32(251, 185, 79, 255), .35f);
            Material aqua = parts.Surface("Machine-gun indicator", new Color32(109, 240, 238, 255), .34f);
            Mesh flashMesh = BuildMuzzleFlash();
            Material flare = parts.RibbonMaterial();

            pistolVisual = new GunRig { Light = PistolLight };
            Transform pistol = pistolVisual.Root = ArenaArtParts.Pivot(rightArm.Hand, "Pistol", Vector3.zero);
            parts.Block(pistol, "Slanted grip", new Vector3(0f, -.028f, -.034f), new Vector3(.146f, .239f, .140f), frame)
                .transform.localRotation = Quaternion.Euler(-16f, 0f, 0f);
            parts.Block(pistol, "Slide frame", new Vector3(0f, .119f, .12f), new Vector3(.176f, .124f, .505f), frame);
            parts.Block(pistol, "Enamel slide", new Vector3(0f, .191f, .14f), new Vector3(.190f, .134f, .432f), ivory);
            parts.Block(pistol, "Sight", new Vector3(0f, .259f, -.008f), new Vector3(.086f, .046f, .101f), trim);
            parts.Block(pistol, "Amber top rail", new Vector3(0f, .256f, .192f), new Vector3(.054f, .016f, .192f), brass);
            parts.Block(pistol, "Front guard", new Vector3(0f, .029f, .142f), new Vector3(.116f, .074f, .200f), trim);
            Barrel(pistol, "Compact emitter", new Vector3(0f, .169f, .377f), new Vector3(.148f, .156f, .148f), trim);
            Barrel(pistol, "Emitter face", new Vector3(0f, .169f, .461f), new Vector3(.121f, .047f, .121f), brass);
            Barrel(pistol, "Emitter opening", new Vector3(0f, .169f, .478f), new Vector3(.078f, .028f, .078f), frame);
            pistolVisual.MagazineSocket = new Vector3(0f, -.128f, -.042f);
            pistolVisual.Support = new Vector3(-.11f, -.02f, .146f);
            pistolVisual.Magazine = BuildPistolMagazine(pistol, pistolVisual.MagazineSocket, frame, brass);
            pistolVisual.RemovedMagazine = BuildPistolMagazine(pistol, pistolVisual.MagazineSocket, frame, brass);
            pistolVisual.Muzzle = ArenaArtParts.Pivot(pistol, "Pistol muzzle", new Vector3(0f, .169f, .502f));
            BuildGunFlash(pistolVisual, flashMesh, flare, new Vector3(.80f, .80f, .92f));

            machineVisual = new GunRig { Light = MachineLight };
            Transform machine = machineVisual.Root = ArenaArtParts.Pivot(rightArm.Hand, "Machine gun", Vector3.zero);
            parts.Block(machine, "Reinforced receiver", new Vector3(0f, .135f, .114f), new Vector3(.289f, .221f, .613f), frame);
            parts.Block(machine, "Enamel housing", new Vector3(0f, .221f, .162f), new Vector3(.312f, .160f, .53f), teal);
            parts.Block(machine, "Rear strut", new Vector3(0f, .143f, -.287f), new Vector3(.203f, .144f, .286f), trim);
            parts.Block(machine, "Rear pad", new Vector3(0f, .093f, -.432f), new Vector3(.233f, .212f, .090f), frame);
            parts.Block(machine, "Grip", new Vector3(0f, -.021f, -.036f), new Vector3(.157f, .184f, .158f), frame)
                .transform.localRotation = Quaternion.Euler(-15f, 0f, 0f);
            parts.Block(machine, "Forward hand stop", new Vector3(0f, .002f, .347f), new Vector3(.208f, .090f, .193f), trim);
            parts.Block(machine, "Coolant rail", new Vector3(0f, .282f, .243f), new Vector3(.080f, .036f, .354f), aqua);
            parts.Block(machine, "Receiver hood", new Vector3(0f, .315f, -.066f), new Vector3(.109f, .070f, .195f), trim);
            parts.Block(machine, "Barrel shroud", new Vector3(0f, .159f, .505f), new Vector3(.245f, .188f, .378f), teal);
            for (int vent = 0; vent < 3; vent++)
            {
                parts.Block(machine, "Heat fin", new Vector3(0f, .222f, .413f + .080f * vent),
                    new Vector3(.257f, .067f, .034f), frame);
            }
            Barrel(machine, "Forward emitter", new Vector3(0f, .151f, .730f), new Vector3(.151f, .230f, .151f), trim);
            Barrel(machine, "Safety collar", new Vector3(0f, .151f, .830f), new Vector3(.195f, .084f, .195f), aqua);
            Barrel(machine, "Emitter opening", new Vector3(0f, .151f, .872f), new Vector3(.113f, .034f, .113f), frame);
            machineVisual.MagazineSocket = new Vector3(-.144f, -.034f, .130f);
            machineVisual.Support = new Vector3(0f, -.034f, .375f);
            machineVisual.Magazine = BuildDrum(machine, machineVisual.MagazineSocket, frame, teal, aqua);
            machineVisual.RemovedMagazine = BuildDrum(machine, machineVisual.MagazineSocket, frame, teal, aqua);
            machineVisual.Muzzle = ArenaArtParts.Pivot(machine, "Machine gun muzzle", new Vector3(0f, .151f, .898f));
            BuildGunFlash(machineVisual, flashMesh, flare, new Vector3(1.12f, 1.02f, 1.22f));
            SetGun(false, default);
        }

        private void Barrel(Transform parent, string name, Vector3 position, Vector3 size, Material surface)
        {
            parts.Cylinder(parent, name, position, size, surface).transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
        }

        private Transform BuildPistolMagazine(Transform parent, Vector3 socket, Material frame, Material amber)
        {
            Transform magazine = ArenaArtParts.Pivot(parent, "Pistol energy pack", socket);
            parts.Block(magazine, "Energy pack block", new Vector3(0f, -.041f, 0f), new Vector3(.141f, .160f, .115f), frame);
            parts.Block(magazine, "Amber pack tab", new Vector3(0f, -.109f, .006f), new Vector3(.154f, .038f, .121f), amber);
            return magazine;
        }

        private Transform BuildDrum(Transform parent, Vector3 socket, Material frame, Material teal, Material aqua)
        {
            Transform drum = ArenaArtParts.Pivot(parent, "Machine gun drum", socket);
            parts.Cylinder(drum, "Drum housing", new Vector3(-.048f, 0f, 0f), new Vector3(.352f, .194f, .352f), frame)
                .transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
            parts.Cylinder(drum, "Drum face", new Vector3(-.152f, 0f, 0f), new Vector3(.288f, .042f, .288f), teal)
                .transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
            parts.Cylinder(drum, "Drum status lamp", new Vector3(-.174f, 0f, 0f), new Vector3(.116f, .027f, .116f), aqua)
                .transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
            return drum;
        }

        private MotionFrame GunBodyFrame(GaitSample gait)
        {
            MotionFrame frame = gait.Frame;
            bool heavy = gunPose.Kind == GunKind.MachineGun;
            float kick = VisualGunKick(gunPose, heavy ? .015f : .010f);
            float heat = Mathf.Clamp01(gunPose.Heat);
            float aim = Mathf.Clamp01(gunPose.AimWeight);
            float reload = ReloadLean();
            float highArc = gunPose.HasAimSample ? Ease((gunPose.Axis.y - .65f) / .35f) : 0f;
            var alignment = new SwordPose(0f, 0f, 0f, 0f,
                frame.Sword.Torso * .53f + Mathf.Lerp(heavy ? 16f : 25f, heavy ? 12f : 14f, aim) - reload * 19f + kick * 4f);
            return new MotionFrame(alignment,
                frame.Hips + new Vector3(0f, -reload * .043f - highArc * .062f, -kick * (heavy ? .047f : .020f) - heat * .017f),
                frame.Lean + new Vector2(-kick * (heavy ? 9f : 5f) + reload * 5f + highArc * 12f, reload * -7f),
                frame.Head + new Vector3(kick * 3f + reload * 11f - aim * 4f, -alignment.Torso * .67f, reload * 5f),
                frame.LeftFoot, frame.RightFoot, frame.FootYaw, frame.Offhand, 0f);
        }

        private float ReloadLean()
        {
            float age = gunPose.Reload01;
            return gunPose.Reloading ? Ease(age / .19f) * (1f - Ease((age - .76f) / .24f)) : 0f;
        }

        private static float VisualGunKick(GunPoseSample pose, float delay = 0f)
        {
            float end = GunKickReturnSeconds(pose.Kind);
            float peak = GunKickPeakSeconds(pose.Kind);
            // Flash decays exponentially. Inverting the envelope keeps the authored peaks on the timeline markers.
            float age = -Mathf.Log(Mathf.Clamp(pose.Recoil01, .000001f, 1f), 2f) * GunHandlingState.FlashHalfLife;
            float time = Mathf.Max(0f, age - delay);
            float pulse = time <= peak ? Ease(time / peak) : 1f - Ease((time - peak) / (end - peak));
            return Mathf.Clamp01(pose.Kick * .34f + pulse * .66f);
        }

        private void PoseGun(GaitSample gait, Vector3 shove, float stagger, bool present)
        {
            bool heavy = gunPose.Kind != GunKind.Pistol;
            GunRig gun = DrawnGun;
            float reload = ReloadLean();
            float age = Mathf.Clamp01(gunPose.Reload01);
            Vector3 muzzle = gunPose.HasAimSample
                ? transform.InverseTransformPoint(gunPose.MuzzlePosition)
                : SampleGunMuzzleLocal(gunPose);
            Vector3 axis = gunPose.HasAimSample
                ? transform.InverseTransformDirection(gunPose.Axis)
                : Vector3.forward;
            Quaternion centered = Quaternion.LookRotation(axis, Mathf.Abs(axis.y) > .99f ? Vector3.right : Vector3.up);
            if (groundRolling)
            {
                float tuck = Ease(groundRollPhase / .18f) * (1f - Ease((groundRollPhase - .71f) / .29f));
                muzzle = Vector3.Lerp(muzzle, new Vector3(.68f, .78f, .17f), tuck);
                centered = Quaternion.Slerp(centered, Quaternion.Euler(-4f, 83f, -18f), tuck);
                reload *= 1f - tuck;
            }
            if (airFlip.Active)
            {
                muzzle = airFlip.InversePoint(muzzle);
                centered = Quaternion.Inverse(airFlip.Rotation) * centered;
            }
            Quaternion reloadTurn = Quaternion.Euler(-(heavy ? 27f : 38f), -(heavy ? 29f : 37f), heavy ? 32f : 42f);
            Quaternion aim = Quaternion.Slerp(centered, reloadTurn, reload);
            Vector3 wrist = muzzle - aim * gun.Muzzle.localPosition
                + new Vector3(-.078f, .045f, -.15f) * reload + shove * .69f + Vector3.up * (.11f * stagger);
            wrist = Vector3.Lerp(wrist, new Vector3(.26f, .28f, .35f), downed);
            aim = Quaternion.Slerp(aim, Quaternion.Euler(-31f, 22f, 39f), downed);
            Vector3 support = heavy ? wrist + aim * gun.Support : OffhandRest - Vector3.forward * gait.Stride * .19f;
            if (present) PoseMagazine(gun, age, reload);
            if (gunPose.Reloading)
            {
                Vector3 pack = wrist + aim * (gun.Magazine.localPosition + new Vector3(-.068f, -.04f, -.02f));
                Vector3 belt = new Vector3(-.30f, .66f, .10f);
                Vector3 emptyGrip = wrist + aim * (gun.MagazineSocket + new Vector3(-.109f, -.09f, 0f));
                Vector3 reach = Vector3.Lerp(emptyGrip, belt, Ease((age - .27f) / .18f));
                reach = Vector3.Lerp(reach, pack, Ease((age - .43f) / .18f));
                support = Vector3.Lerp(support, reach, reload * (1f - Ease((age - .77f) / .16f)));
            }
            if (!heavy) support += shove * .31f;
            support = Vector3.Lerp(support, new Vector3(-.47f, .13f, .14f), downed);
            float armKick = VisualGunKick(gunPose, heavy ? .022f : .008f) * (1f - reload);
            Vector3 elbow = new Vector3(0f, heavy ? -.036f : .061f, heavy ? -.119f : -.07f) * armKick;
            var adjust = CurrentAdjustment;
            rightArm.Pose(body.localPosition, body.localRotation, wrist + adjust.RightHand, aim * Quaternion.Euler(adjust.RightWristEuler),
                elbow + adjust.RightElbow, adjust.RightShoulder, adjust.RightUpperEuler, adjust.RightLowerEuler);
            leftArm.Pose(body.localPosition, body.localRotation, support + adjust.LeftHand,
                Quaternion.Slerp(Quaternion.identity, aim, heavy ? .65f : reload) * Quaternion.Euler(adjust.LeftHandEuler), (heavy ? elbow * .52f : Vector3.zero) + adjust.LeftElbow, adjust.LeftShoulder, adjust.LeftUpperEuler, adjust.LeftLowerEuler);
            if (!present) return;
            GunSupportGripError = heavy
                ? Vector3.Distance(leftArm.Hand.position, gun.Root.TransformPoint(gun.Support)) : 0f;

            float flash = downed > 0f ? 0f : Ease((gunPose.Recoil01 - .69f) / .31f);
            gun.Flash.enabled = VisualEffects.Muzzle && !ReplacesEffect(BuiltinWorkbenchEffect.Muzzle) && flash > .001f;
            if (gun.Flash.enabled)
            {
                CombatEffectsSettings effects = VisualEffects;
                gun.Flash.transform.SetLocalPositionAndRotation(effects.MuzzleOffset, Quaternion.Euler(effects.MuzzleEuler));
                gun.Flash.transform.localScale = gun.FlashSize * effects.MuzzleSize;
                Color light = gun.Light;
                light.a = flash;
                gun.FlashProperties.SetColor(GunGlowTint, light);
                gun.Flash.SetPropertyBlock(gun.FlashProperties);
            }
        }

        private void PoseMagazine(GunRig gun, float age, float reload)
        {
            bool remove = gunPose.Reloading && age >= .20f && age < .54f;
            bool replace = gunPose.Reloading && age >= .43f && age < .77f;
            ShowWeapon(gun.RemovedMagazine, remove);
            ShowWeapon(gun.Magazine, !gunPose.Reloading || age < .20f || age >= .43f);
            if (remove)
            {
                float fall = Mathf.InverseLerp(.20f, .54f, age);
                gun.RemovedMagazine.localPosition = gun.MagazineSocket + new Vector3(-.19f * fall, -.43f * fall * fall, -.054f * fall);
                gun.RemovedMagazine.localRotation = Quaternion.Euler(fall * 134f, -fall * 42f, fall * 98f);
            }
            float insert = replace ? 1f - Ease(Mathf.InverseLerp(.43f, .77f, age)) : 0f;
            gun.Magazine.localPosition = gun.MagazineSocket + new Vector3(-.19f, -.24f, -.05f) * insert;
            gun.Magazine.localRotation = Quaternion.Euler(-20f * insert, 28f * insert, reload * insert * 27f);
        }

        private void BuildGunFlash(GunRig gun, Mesh mesh, Material flare, Vector3 size)
        {
            gun.FlashSize = size;
            gun.Flash = parts.Part(gun.Muzzle, "Muzzle pulse", mesh, Vector3.zero, size, flare);
            gun.FlashProperties = new MaterialPropertyBlock();
            gun.Flash.shadowCastingMode = ShadowCastingMode.Off;
            gun.Flash.receiveShadows = false;
            gun.Flash.enabled = false;
        }

        private Mesh BuildMuzzleFlash()
        {
            var points = new Vector3[10];
            var colors = new Color[10];
            var triangles = new int[24];
            for (int face = 0; face < 2; face++)
            {
                int offset = face * 5;
                Vector3 axis = face == 0 ? Vector3.right : Vector3.up;
                points[offset] = Vector3.forward * .088f;
                points[offset + 1] = axis * .18f + Vector3.forward * .06f;
                points[offset + 2] = Vector3.forward * .40f;
                points[offset + 3] = -axis * .18f + Vector3.forward * .06f;
                points[offset + 4] = Vector3.back * .08f;
                colors[offset] = Color.white;
                for (int i = 0; i < 4; i++)
                {
                    colors[offset + i + 1] = new Color(1f, .97f, .73f, .08f);
                    int triangle = (face * 4 + i) * 3;
                    triangles[triangle] = offset;
                    triangles[triangle + 1] = offset + i + 1;
                    triangles[triangle + 2] = offset + (i + 1) % 4 + 1;
                }
            }
            Mesh flash = parts.MakeMesh("Short muzzle pulse");
            flash.SetVertices(points);
            flash.SetColors(colors);
            flash.SetIndices(triangles, MeshTopology.Triangles, 0);
            return flash;
        }
    }
}
