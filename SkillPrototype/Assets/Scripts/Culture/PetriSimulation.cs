using System.Collections.Generic;
using UnityEngine;

namespace BladeLab
{
    internal sealed class PetriSimulation
    {
        internal sealed class Cell
        {
            public Vector2 Position, Velocity, Heading = Vector2.right;
            public float Radius;
            public bool Alive = true;
            public readonly PetriKind Kind;
            public readonly PetriPart DropOverride;

            public Cell(PetriSeed seed)
            {
                Position = seed.Position;
                Radius = seed.Radius;
                Kind = seed.Kind;
                DropOverride = seed.DropOverride;
            }
        }

        internal sealed class Pickup
        {
            public Vector2 Position;
            public PetriElement Element;
            public PetriPart Part;
            // Negative while available, then counts down the absorption animation.
            public float Absorb = -1f;
        }

        internal readonly Cell[] Cells;
        internal readonly List<Pickup> Pickups = new List<Pickup>();
        internal readonly int[] Elements = new int[3];
        internal readonly bool[] Discovered = new bool[6], Unlocked = new bool[6];
        internal readonly PetriPart[] Equipped = new PetriPart[4];
        internal readonly Vector2[] PartPositions = new Vector2[4];
        internal const float OrganelleRadius = .26f;
        internal bool HasParts { get; private set; }
        internal float FilterPulse { get; private set; }
        private readonly PetriDishLayout rules;
        private float elapsed;
        private Vector2? destination;

        internal PetriSimulation(PetriDishLayout layout)
        {
            rules = layout;
            Cells = new Cell[1 + layout.Others.Count];
            Cells[0] = new Cell(layout.Player);
            for (int i = 1; i < Cells.Length; i++) Cells[i] = new Cell(layout.Others[i - 1]);
            foreach (var element in layout.Elements)
                Pickups.Add(new Pickup { Position = element.Position, Element = element.Kind });
        }

        internal void SetDestination(Vector2 point) => destination = point;

        internal static int Slot(PetriPart part) => part == PetriPart.Filter ? 1 :
            part == PetriPart.Reservoir ? 2 : part == PetriPart.Digestive ? 3 : 0;

        internal static PetriElement Cost(PetriPart part) => part == PetriPart.Filter ? PetriElement.Bead :
            part == PetriPart.Reservoir || part == PetriPart.Digestive ? PetriElement.Branch : PetriElement.Crystal;

        internal bool CanEquip(PetriPart part) => Discovered[(int)part] &&
            (Unlocked[(int)part] || Elements[(int)Cost(part)] > 0);

        internal void TogglePart(PetriPart part)
        {
            int slot = Slot(part);
            if (Equipped[slot] == part) { Equipped[slot] = PetriPart.None; return; }
            if (slot >= 2 || !CanEquip(part)) return;
            Equip(part);
        }

        internal bool CanPlace(PetriPart part, Vector2 position)
        {
            int slot = Slot(part);
            float limit = 1f - OrganelleRadius;
            if (slot < 2 || !CanEquip(part) || position.sqrMagnitude > limit * limit) return false;
            int other = slot == 2 ? 3 : 2;
            return Equipped[other] == PetriPart.None ||
                Vector2.Distance(PartPositions[other], position) >= 2 * OrganelleRadius;
        }

        internal void Place(PetriPart part, Vector2 position)
        {
            if (!CanPlace(part, position)) return;
            PartPositions[Slot(part)] = position;
            Equip(part);
        }

        private void Equip(PetriPart part)
        {
            if (!Unlocked[(int)part])
            {
                Elements[(int)Cost(part)]--;
                Unlocked[(int)part] = true;
            }
            Equipped[Slot(part)] = part;
        }

        internal void Step(float dt)
        {
            var player = Cells[0];
            if (!player.Alive) return;
            elapsed += dt;
            FilterPulse = Mathf.Max(0, FilterPulse - dt);
            MovePlayer(player, dt);

            for (int i = 1; i < Cells.Length; i++)
            {
                var cell = Cells[i];
                if (!cell.Alive) continue;
                cell.Heading = ChooseDirection(i);
                float speed = rules.Species(cell.Kind)?.Speed ?? .55f;
                cell.Velocity = Vector2.MoveTowards(cell.Velocity,
                    cell.Heading * rules.TopSpeed * speed, rules.Acceleration * speed * dt);
            }
            for (int i = 1; i < Cells.Length; i++)
            {
                var cell = Cells[i];
                if (!cell.Alive) continue;
                cell.Position += cell.Velocity * dt;
                Contain(cell);
            }
            for (int i = 0; i < Cells.Length; i++)
            for (int j = i + 1; j < Cells.Length; j++)
            {
                var a = Cells[i];
                var b = Cells[j];
                float reach = a.Radius + b.Radius;
                if (!a.Alive || !b.Alive || (a.Position - b.Position).sqrMagnitude > reach * reach) continue;
                var large = a.Radius >= b.Radius ? a : b;
                var small = large == a ? b : a;
                if (large.Radius < small.Radius * rules.EatRatio) continue;
                small.Alive = false;
                var drop = small.DropOverride != PetriPart.None ? small.DropOverride : rules.Species(small.Kind)?.Drop ?? PetriPart.None;
                if (drop != PetriPart.None)
                {
                    Vector2 direction = small.Position - large.Position;
                    if (direction.sqrMagnitude < .001f) direction = Vector2.up;
                    Pickups.Add(new Pickup { Position = Vector2.ClampMagnitude(
                        small.Position + direction.normalized * .45f, PetriDishLayout.DishRadius - .25f), Part = drop });
                }
                float growth = rules.Growth * (large == player && Equipped[3] == PetriPart.Digestive ? rules.DigestiveGrowth : 1f);
                large.Radius = Mathf.Min(PetriDishLayout.DishRadius, Mathf.Sqrt(
                    large.Radius * large.Radius + growth * small.Radius * small.Radius));
                Contain(large);
            }
            if (player.Alive) CollectPickups(player, dt);
        }

        private void CollectPickups(Cell player, float dt)
        {
            foreach (var pickup in Pickups)
            {
                if (pickup.Absorb == 0) continue;
                if (pickup.Absorb >= 0)
                {
                    pickup.Absorb = Mathf.Max(0, pickup.Absorb - dt);
                    pickup.Position = Vector2.MoveTowards(pickup.Position, player.Position, 9f * dt);
                    continue;
                }
                float reach = player.Radius + .16f;
                if (pickup.Part == PetriPart.None && Equipped[1] == PetriPart.Filter) reach += rules.FilterReach;
                if ((pickup.Position - player.Position).sqrMagnitude > reach * reach) continue;
                if (pickup.Part == PetriPart.None)
                {
                    Elements[(int)pickup.Element]++;
                    FilterPulse = .25f;
                }
                else
                {
                    Discovered[(int)pickup.Part] = true;
                    HasParts = true;
                }
                pickup.Absorb = .23f;
            }
        }

        private void MovePlayer(Cell player, float dt)
        {
            if (!destination.HasValue) return;
            Vector2 target = Vector2.ClampMagnitude(destination.Value, PetriDishLayout.DishRadius - player.Radius);
            Vector2 offset = target - player.Position;
            float distance = offset.magnitude;
            float angle = distance > .001f ? Vector2.SignedAngle(player.Heading, offset) : 0f;
            float turnSpeed = rules.TurnSpeed * (Equipped[0] == PetriPart.Cilia ? rules.CiliaTurn : 1f);
            float maxTurn = turnSpeed * dt;
            bool aligned = Mathf.Abs(angle) <= maxTurn;
            if (distance > .001f)
                player.Heading = aligned ? offset / distance :
                    (Vector2)(Quaternion.Euler(0f, 0f, Mathf.Clamp(angle, -maxTurn, maxTurn)) * player.Heading);

            bool flagellum = Equipped[0] == PetriPart.Flagellum;
            float topSpeed = rules.TopSpeed * (flagellum ? rules.FlagellumSpeed : 1f);
            float acceleration = rules.Acceleration * (flagellum ? rules.FlagellumAcceleration : 1f);
            float brake = topSpeed * topSpeed / (2 * rules.CoastDistance);
            float targetSpeed = Mathf.Min(topSpeed, Mathf.Sqrt(2 * brake * distance));
            if (!aligned)
            {
                float remainingAngle = Mathf.Abs(angle) - maxTurn;
                float slowdown = rules.TurnSlowdown * (Equipped[2] == PetriPart.Reservoir ? rules.ReservoirSlowdown : 1f);
                targetSpeed *= 1f - slowdown * (remainingAngle / 180f);
                // As the cell nears the target, slow enough to turn toward it instead of orbiting it.
                targetSpeed = Mathf.Min(targetSpeed, distance * turnSpeed * Mathf.Deg2Rad * .5f);
            }
            float speed = player.Velocity.magnitude;
            speed = Mathf.MoveTowards(speed, targetSpeed, dt * (speed < targetSpeed ? acceleration : brake));
            if (aligned && distance <= Mathf.Max(.001f, speed * dt))
            {
                player.Position = target;
                player.Velocity = Vector2.zero;
                destination = null;
                return;
            }
            player.Velocity = player.Heading * speed;
            player.Position += player.Velocity * dt;
            Contain(player);
        }

        private static void Contain(Cell cell)
        {
            float limit = PetriDishLayout.DishRadius - cell.Radius;
            if (cell.Position.sqrMagnitude <= limit * limit) return;
            var normal = cell.Position.normalized;
            cell.Position = normal * limit;
            cell.Velocity -= normal * Mathf.Max(0, Vector2.Dot(cell.Velocity, normal));
        }

        private Vector2 ChooseDirection(int index)
        {
            var cell = Cells[index];
            var species = rules.Species(cell.Kind);
            var behavior = species?.Behavior ?? (PetriBehavior.Flee | PetriBehavior.Hunt);
            float dangerDistance = (behavior & PetriBehavior.Flee) != 0 ? Mathf.Pow(species?.FleeRange ?? 4f, 2) : 0;
            float preyDistance = (behavior & PetriBehavior.Hunt) != 0 ? Mathf.Pow(species?.HuntRange ?? 5f, 2) : 0;
            Vector2 away = Vector2.zero, chase = Vector2.zero;
            foreach (var other in Cells)
            {
                if (other == cell || !other.Alive) continue;
                var delta = other.Position - cell.Position;
                float distance = delta.sqrMagnitude;
                if (other.Radius >= cell.Radius * rules.EatRatio && distance < dangerDistance)
                { away = -delta; dangerDistance = distance; }
                if (cell.Radius >= other.Radius * rules.EatRatio && distance < preyDistance)
                { chase = delta; preyDistance = distance; }
            }
            float turn = index * 2.4f + elapsed * (.45f + (int)cell.Kind * .08f);
            var direction = away != Vector2.zero ? away.normalized :
                chase != Vector2.zero ? chase.normalized : new Vector2(Mathf.Cos(turn), Mathf.Sin(turn));
            if (cell.Position.magnitude > PetriDishLayout.DishRadius - cell.Radius - 1f)
                direction -= 1.2f * cell.Position.normalized;
            return direction.normalized;
        }
    }
}
