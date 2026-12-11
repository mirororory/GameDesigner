using UnityEngine;

namespace BladeLab.Editor
{
    public sealed class WorkbenchTrainingPreset : ScriptableObject
    {
        [SerializeField] private WorkbenchTrialRequest arrangement;

        internal WorkbenchTrialRequest Read() => arrangement;

        internal void Capture(WorkbenchTrialRequest request)
        {
            arrangement = new WorkbenchTrialRequest
            {
                Action = request.Action, Scenario = request.Scenario, Boundary = request.Boundary, Slimes = request.Slimes,
                Seed = request.Seed, Distance = request.Distance, Direction = request.Direction, Charge = request.Charge,
                InitialStamina = request.InitialStamina, ObstacleDistance = request.ObstacleDistance, Gait = request.Gait,
                GunMode = request.GunMode, GunSide = request.GunSide, GunAmmo = request.GunAmmo, GunAim = request.GunAim
            };
        }
    }
}
