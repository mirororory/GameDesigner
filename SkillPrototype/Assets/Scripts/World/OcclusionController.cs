using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace BladeLab
{
    // One instance per playable camera. Only the camera's forward colour passes see the cutaway.
    internal sealed class OcclusionController
    {
        sealed class Room
        {
            public OcclusionTarget Id;
            public Vector3 Centre, Half;
            public Quaternion Rotation;
            public float Ceiling = float.PositiveInfinity;

            public bool Contains(Vector3 feet, float margin)
            {
                var p = Quaternion.Inverse(Rotation) * (feet - Centre);
                return p.y >= -.04f && feet.y < Ceiling - .04f &&
                    Mathf.Abs(p.x) <= Half.x + margin && Mathf.Abs(p.z) <= Half.z + margin;
            }
        }

        sealed class Part
        {
            public Renderer Renderer;
            public Material Previous;
            public OcclusionTarget Target;
            public Bounds Bounds;
            public Vector4 Cut;
            public float Hold;
        }

        readonly HashSet<SlimeAgent> concealed = new HashSet<SlimeAgent>();
        readonly List<Renderer> actorParts = new List<Renderer>();
        readonly List<Renderer> suppressed = new List<Renderer>();
        readonly List<Room> rooms = new List<Room>();
        readonly List<Part> parts = new List<Part>();
        readonly Dictionary<Collider, Part> byCollider = new Dictionary<Collider, Part>();
        readonly MaterialPropertyBlock props = new MaterialPropertyBlock();
        readonly Camera camera;
        readonly FighterArt fighter;
        readonly PracticeEnvironment environment;
        readonly VisibilitySettings settings;
        readonly Material surface, silhouette;
        readonly CommandBuffer start = new CommandBuffer { name = "建筑剖切" };
        readonly CommandBuffer end = new CommandBuffer { name = "结束建筑剖切" };
        readonly CommandBuffer body = new CommandBuffer { name = "主角遮挡轮廓" };
        readonly RaycastHit[] ground = new RaycastHit[32];
        static readonly int CutId = Shader.PropertyToID("_SurfaceCut");
        static readonly int Active = Shader.PropertyToID("_SightOn");
        Room room;
        Vector3 a, b, step, direction, lastFeet, frameOffset;
        float radius, feetY, zoom;
        bool ready;
        internal bool Concealed(SlimeAgent actor) => concealed.Contains(actor);
        internal int CurrentFloor => room?.Id.Floor ?? 0;

        internal OcclusionController(Camera cam, FighterArt art, PracticeEnvironment env, PracticeLevel level)
        {
            camera = cam;
            fighter = art;
            settings = level.Visibility;
            environment = env;
            if (environment) environment.Visibility = this;
            surface = new Material(Resources.Load<Shader>("LevelVisibility"));
            silhouette = new Material(Resources.Load<Shader>("PlayerSilhouette"));
            var course = level.Course;
            if (course != null)
            {
                for (int i = 0; i < course.Floors; i++)
                    rooms.Add(new Room {
                        Id = new OcclusionTarget { Building = OcclusionTarget.Tower, Room = "大厅", Floor = i+1 },
                        Centre = TrainingCourse.Center(0) + Vector3.up * (course.TowerHeight*i),
                        Rotation = Quaternion.identity, Ceiling = (i+1)*course.TowerHeight,
                        Half = new Vector3(course.TowerWidth*.5f, 0, course.TowerDepth*.5f)
                    });
                if (level.TryGetComponent(out CourseMarkings markings))
                    foreach (var sign in markings.Signs) Register(sign.renderer, sign.target, false);
            }
            foreach (var root in level.gameObject.scene.GetRootGameObjects())
                foreach (var item in root.GetComponentsInChildren<LevelSurface>())
                {
                    var target = item.Visibility;
                    var t = item.transform;
                    // Previously published courses did not serialize part roles.
                    if (course != null && target.Role == SurfaceRole.Auto && t.parent)
                    {
                        int zone = System.Array.IndexOf(TrainingCourse.Names, t.parent.name);
                        if (zone >= 0) target = OcclusionTarget.CoursePart(zone, item.name, t.position.y, course);
                    }
                    var renderer = item.GetComponent<MeshRenderer>();
                    Register(renderer, target, true);
                    if (string.IsNullOrEmpty(target.Building) || course != null && target.Building == OcclusionTarget.Tower ||
                        target.Role != SurfaceRole.Floor) continue;
                    rooms.Add(new Room {
                        Id = target, Rotation = Quaternion.Euler(0,t.eulerAngles.y,0),
                        Half = t.lossyScale * .5f, Centre = t.position + Vector3.up * (t.lossyScale.y*.5f)
                    });
                }
            // A tagged floor defines a room footprint. The roof surface is walkable from above.
            foreach (var r in rooms)
                foreach (var part in parts)
                    if (part.Target.Role == SurfaceRole.Roof && part.Target.Building == r.Id.Building &&
                        (string.IsNullOrEmpty(part.Target.Room) || part.Target.Room == r.Id.Room) &&
                        part.Bounds.max.y > r.Centre.y)
                        r.Ceiling = Mathf.Min(r.Ceiling, part.Bounds.max.y);
            end.SetGlobalFloat(Active, 0);
            Camera.onPreCull += BeforeCull;
            Camera.onPostRender += AfterRender;
            camera.AddCommandBuffer(CameraEvent.BeforeForwardOpaque, start);
            camera.AddCommandBuffer(CameraEvent.AfterForwardAlpha, body);
            camera.AddCommandBuffer(CameraEvent.AfterEverything, end);
        }

        void Register(Renderer renderer, OcclusionTarget target, bool replace)
        {
            if (target.Mode == OcclusionMode.Always) return;
            var p = new Part { Renderer = renderer, Target = target, Bounds = renderer.bounds };
            if (replace)
            {
                p.Previous = renderer.sharedMaterial;
                renderer.sharedMaterial = surface;
            }
            if (renderer.TryGetComponent(out Collider collider)) byCollider[collider] = p;
            p.Cut.z = target.Mode == OcclusionMode.FollowFloor ? 1 : 0;
            p.Cut.w = target.Role == SurfaceRole.Stair ? .31f : .06f;
            parts.Add(p);
            Apply(p);
        }

        void Apply(Part p)
        {
            p.Renderer.GetPropertyBlock(props);
            props.SetVector(CutId, p.Cut);
            p.Renderer.SetPropertyBlock(props);
        }

        internal void Suspend()
        {
            ready = false;
            concealed.Clear();
            start.Clear();
            body.Clear();
            room = null;
            frameOffset = Vector3.zero;
            zoom = 0;
        }

        internal void Dispose()
        {
            Camera.onPreCull -= BeforeCull;
            Camera.onPostRender -= AfterRender;
            AfterRender(camera);
            if (environment && environment.Visibility == this) environment.Visibility = null;
            if (camera)
            {
                camera.RemoveCommandBuffer(CameraEvent.BeforeForwardOpaque, start);
                camera.RemoveCommandBuffer(CameraEvent.AfterForwardAlpha, body);
                camera.RemoveCommandBuffer(CameraEvent.AfterEverything, end);
            }
            start.Release();
            body.Release();
            end.Release();
            foreach (var p in parts)
                if (p.Renderer && p.Renderer.sharedMaterial == surface)
                    p.Renderer.sharedMaterial = p.Previous;
            Object.Destroy(surface);
            Object.Destroy(silhouette);
        }

        internal void Update(PracticeGame game, float dt)
        {
            Vector3 feet = fighter.transform.position;
            bool snap = !ready || (lastFeet - feet).sqrMagnitude > 36;
            lastFeet = feet;
            ready = true;
            direction = camera.transform.forward;
            if (snap || !game.IsAirborne) Locate(feet, snap, game.SupportSurface);
            FrameRoom(dt, snap);
            feetY = feet.y;
            var collision = game.PlayerCollisionBody;
            float height = collision.Enabled ? collision.Height : 1.7f;
            radius = (collision.Enabled ? collision.Radius : .28f) + settings.Margin + .1f;
            Vector3 forward = fighter.transform.forward;
            if (game.Stance == PlayerStance.Prone)
            {
                a = feet + Vector3.up * .27f - forward * .65f;
                b = feet + Vector3.up * .4f + forward * .7f;
            }
            else
            {
                a = feet + Vector3.up * .14f;
                b = feet + Vector3.up * height;
                if (game.Stance == PlayerStance.Crouching) b += forward * .4f;
            }
            Vector3 velocity = Vector3.ProjectOnPlane(game.WorldVelocity, Vector3.up);
            step = feet + (game.IsAirborne ? velocity * Mathf.Min(game.TimeToLand, .95f) :
                (velocity.sqrMagnitude > .01f ? velocity.normalized : forward) * .65f);
            float rise = game.IsAirborne ? .08f : .32f;
            int n = Physics.RaycastNonAlloc(step + Vector3.up*rise, Vector3.down, ground, rise + 20f,
                environment ? environment.GroundLayers : ~0, QueryTriggerInteraction.Ignore);
            float nearest = float.PositiveInfinity;
            for (int i = 0; i < n; i++)
                if (ground[i].normal.y > .7f && ground[i].distance < nearest)
                {
                    nearest = ground[i].distance;
                    step.y = ground[i].point.y;
                }

            start.Clear();
            start.SetGlobalFloat(Active, 1);
            start.SetGlobalVector("_SightA", new Vector4(a.x,a.y,a.z,radius));
            start.SetGlobalVector("_SightB", new Vector4(b.x,b.y,b.z,feetY));
            start.SetGlobalVector("_SightStep", new Vector4(step.x,step.y,step.z,radius));
            start.SetGlobalVector("_SightDirection", direction);
            foreach (var part in parts) UpdatePart(part, dt, snap, !game.IsAirborne);
            ClassifyActors(game);
            DrawSilhouette();
        }

        // A removed upper storey must not leave floating actors or health bars.
        // Same-room actors remain ordinary, depth-tested models, never silhouette subjects.
        void ClassifyActors(PracticeGame game)
        {
            concealed.Clear();
            if (!game.MonstersEnabled) return;
            var encounter = game.Encounter;
            for (int i = 0; i < encounter.Count; i++)
            {
                var actor = encounter[i];
                if (!actor.VisualRoot.gameObject.activeInHierarchy) continue;
                Vector3 pos = actor.Position;
                if (room != null)
                {
                    foreach (var r in rooms)
                    {
                        if (r.Id.Building != room.Id.Building || r.Id.Floor < room.Id.Floor) continue;
                        if (pos.y >= r.Ceiling - .04f && r.Contains(new Vector3(pos.x,r.Centre.y,pos.z),0) ||
                            r.Id.Floor > room.Id.Floor && r.Contains(pos,0))
                        {
                            concealed.Add(actor);
                            break;
                        }
                    }
                    if (concealed.Contains(actor) || room.Contains(pos,0)) continue;
                }
                // Do not provide an extra view of an actor through the player's local cutout.
                var centre = Vector3.Lerp(pos,actor.HealthAnchor,.44f);
                if (Physics.Raycast(centre,-direction,out var hit, camera.farClipPlane, ~0, QueryTriggerInteraction.Ignore)
                    && HiddenAt(hit.collider, hit.point)) concealed.Add(actor);
            }
        }

        void BeforeCull(Camera cam)
        {
            if (cam != camera) return;
            foreach (var actor in concealed)
            {
                actor.VisualRoot.GetComponentsInChildren(true, actorParts);
                foreach (var renderer in actorParts)
                {
                    if (renderer.forceRenderingOff) continue;
                    renderer.forceRenderingOff = true;
                    suppressed.Add(renderer);
                }
            }
        }

        void AfterRender(Camera cam)
        {
            if (cam != camera) return;
            foreach (var renderer in suppressed) if (renderer) renderer.forceRenderingOff = false;
            suppressed.Clear();
        }

        void Locate(Vector3 feet, bool snap, Collider support)
        {
            // Trust a known supporting floor before using the room bounds on a stair or at spawn.
            if (support && byCollider.TryGetValue(support, out var part) &&
                part.Target.Role == SurfaceRole.Floor && !string.IsNullOrEmpty(part.Target.Building))
                foreach (var r in rooms)
                    if (r.Id.Building == part.Target.Building && r.Id.Floor == part.Target.Floor &&
                        r.Id.Room == part.Target.Room && r.Contains(feet,0))
                    {
                        room = r;
                        return;
                    }
            Room next = !snap && room != null && room.Contains(feet,.12f) ? room : null;
            foreach (var r in rooms)
                if ((next == null || r.Centre.y > next.Centre.y) && r.Contains(feet,0))
                    next = r;
            room = next;
        }

        void FrameRoom(float dt, bool snap)
        {
            var t = camera.transform;
            Vector3 offset = Vector3.zero;
            float extra = 0;
            if (room != null)
            {
                Vector3 centre = room.Centre + Vector3.up * .7f - t.right * .8f;
                offset = Vector3.ProjectOnPlane(centre - t.position, direction);
                Vector3 x = room.Rotation * Vector3.right * room.Half.x;
                Vector3 z = room.Rotation * Vector3.forward * room.Half.z;
                float Span(Vector3 axis) => Mathf.Abs(Vector3.Dot(x,axis)) + Mathf.Abs(Vector3.Dot(z,axis));
                float size = Mathf.Max((Span(t.right)+.95f)/(.72f*camera.aspect), (Span(t.up)+1.1f)/.89f);
                extra = Mathf.Max(0, size - camera.orthographicSize);
            }
            float blend = snap ? 1 : 1 - Mathf.Exp(-4*dt/settings.CameraTime);
            frameOffset = Vector3.Lerp(frameOffset,offset,blend);
            zoom = Mathf.Lerp(zoom,extra,blend);
            t.position += frameOffset;
            camera.orthographicSize += zoom;
        }

        void UpdatePart(Part p, float dt, bool snap, bool grounded)
        {
            var id = p.Target;
            float cut = float.PositiveInfinity;
            if (room != null && id.Building == room.Id.Building)
            {
                bool sameRoom = string.IsNullOrEmpty(id.Room) || id.Room == room.Id.Room;
                if (id.Floor > room.Id.Floor || (sameRoom && id.Role == SurfaceRole.Roof && id.Floor == room.Id.Floor))
                    cut = -10000;
                else if (id.Role == SurfaceRole.Prop && id.Mode == OcclusionMode.Auto &&
                    p.Bounds.max.y > room.Ceiling && p.Bounds.min.y < room.Ceiling)
                    cut = room.Ceiling;
                else if (sameRoom && id.Floor == room.Id.Floor &&
                    (id.Mode == OcclusionMode.CutWall || id.Mode == OcclusionMode.Auto && id.Role == SurfaceRole.Wall &&
                    Vector3.Dot(p.Bounds.center-room.Centre,Vector3.ProjectOnPlane(direction,Vector3.up)) < -.05f))
                    cut = room.Centre.y + (id.BaseHeight > 0 ? id.BaseHeight : .2f);
            }
            if (id.Mode == OcclusionMode.Whole && p.Bounds.max.y > feetY+.06f)
            {
                Bounds padded = p.Bounds;
                padded.Expand(radius*2);
                if (padded.IntersectRay(new Ray(a,-direction)) || padded.IntersectRay(new Ray(b,-direction)) ||
                    padded.IntersectRay(new Ray((a+b)*.5f,-direction))) cut = -10000;
            }
            // Never delay the reveal of the platform being stepped onto.
            if (grounded && (id.Role == SurfaceRole.Floor || id.Role == SurfaceRole.Roof || id.Role == SurfaceRole.Stair)
                && p.Bounds.max.y <= feetY + .31f)
            {
                cut = float.PositiveInfinity;
                snap = true;
            }
            bool hide = !float.IsPositiveInfinity(cut);
            if (hide) p.Hold = settings.Delay;
            else p.Hold = snap ? 0 : Mathf.Max(0, p.Hold-dt);
            Vector4 old = p.Cut;
            if (hide) p.Cut.y = cut;
            float goal = hide || p.Hold > 0 ? 1 : 0;
            p.Cut.x = snap ? goal : Mathf.MoveTowards(old.x,goal,dt/(hide ? settings.Fade : settings.Restore));
            if (old != p.Cut && p.Renderer) Apply(p);
        }

        internal bool HiddenAt(Collider collider, Vector3 point)
        {
            if (!ready || !byCollider.TryGetValue(collider, out var part)) return false;
            var c = part.Cut;
            if (c.x >= .5f && point.y > c.y) return true;
            if (c.z > .5f) return false;
            bool Inside(Vector3 origin)
            {
                Vector3 delta = point-origin;
                float z = Vector3.Dot(delta,direction);
                return z < -.015f && (delta-direction*z).sqrMagnitude < radius*radius;
            }
            if (point.y > Mathf.Max(feetY+c.w,step.y+.32f) && Inside(step)) return true;
            if (point.y <= feetY+c.w) return false;
            Vector3 axis = Vector3.ProjectOnPlane(b-a,direction);
            return Inside(Vector3.Lerp(a,b,Vector3.Dot(point-a,axis)/Mathf.Max(.00001f,axis.sqrMagnitude)));
        }

        void DrawSilhouette()
        {
            body.Clear();
            var renderers = fighter.WorkbenchBodyRenderers;
            if (renderers == null || !fighter.BodyVisible) return;
            for (int pass = 0; pass < 3; pass++)
                foreach (var r in renderers)
                {
                    if (!r || !r.enabled || r.forceRenderingOff || !r.gameObject.activeInHierarchy) continue;
                    Mesh mesh = r is SkinnedMeshRenderer skin ? skin.sharedMesh :
                        r is MeshRenderer && r.TryGetComponent(out MeshFilter filter) ? filter.sharedMesh : null;
                    if (!mesh) continue;
                    for (int i = 0; i < mesh.subMeshCount; i++) body.DrawRenderer(r,silhouette,i,pass);
                }
        }
    }
}
