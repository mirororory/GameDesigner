using UnityEngine;

namespace BladeLab
{
    public sealed partial class FighterArt
    {
        private WeaponActionSet equipment;
        private BowStringRig bowString;
        private GameObject equippedModel, equippedSource;
        internal void SetEquipment(WeaponActionSet value)
        {
            if (equipment == value && equippedSource == (value ? value.Model : null) && (!equippedSource || equippedModel)) return;
            equippedSource = value ? value.Model : null;
            if (equippedModel) ArenaArtParts.DestroyOwned(equippedModel);
            equipment = value;
            bowString=null;
            if (equipment && equipment.Model)
            {
                equippedModel = Instantiate(equipment.Model, rightArm.Hand);
                equippedModel.name = "Equipped weapon";
                bowString=equippedModel.GetComponent<BowStringRig>();
                foreach (var collider in equippedModel.GetComponentsInChildren<Collider>()) collider.enabled = false;
            }
        }
        private void SyncEquipment()
        {
            if (equippedModel)
            {
                var socket = SocketTransform(VisualSocket.RightHand);
                if (equippedModel.transform.parent != socket) equippedModel.transform.SetParent(socket, false);
                equippedModel.SetActive(!gunEquipped);
                var calibration = equipment.Markers;
                equippedModel.transform.localPosition = CurrentAdjustment.GripOffset + Quaternion.Euler(CurrentAdjustment.GripEuler) * equipment.LocalPosition;
                equippedModel.transform.localRotation = Quaternion.Euler(CurrentAdjustment.GripEuler) * Quaternion.Euler(equipment.LocalEuler);
                equippedModel.transform.localScale = equipment.LocalScale;
                if (calibration != null && calibration.Enabled)
                    equippedModel.transform.localPosition -= equippedModel.transform.localRotation * Vector3.Scale(calibration.PrimaryGrip, equipment.LocalScale);
                UseTrajectoryWeapon(equippedModel.transform, calibration);
            }
            if (swordVisual)
            {
                swordVisual.localPosition = CurrentAdjustment.GripOffset;
                swordVisual.localRotation = Quaternion.Euler(CurrentAdjustment.GripEuler);
                swordVisual.gameObject.SetActive(!gunEquipped && !equippedModel);
                if (!equippedModel)
                {
                    var calibration = trajectoryScore?.WeaponMarkers;
                    if (calibration != null && calibration.Enabled)
                        swordVisual.localPosition -= swordVisual.localRotation * calibration.PrimaryGrip;
                    UseTrajectoryWeapon(swordVisual, calibration);
                }
            }
        }
    }
}
