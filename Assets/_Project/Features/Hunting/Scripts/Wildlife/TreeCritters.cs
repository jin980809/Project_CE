using System.Collections.Generic;
using UnityEngine;

namespace ProjectCE.Features.Hunting
{
    // Squirrels that climb the bare trees and run between them, and birds that sit on their branches.
    // The trees come from CritterTree components (see CritterTree.cs; on the island they are made from markers in the model).
    // The bodies are built here from a few low-poly blobs.
    public sealed class TreeCritters : System.IDisposable
    {
        const int Squirrels = 6, Birds = 10;
        const float SquirrelScale = 1.4f, BirdScale = 1.3f;
        // Squirrels: climbing and running speeds, calm and fleeing, and how close the player may come.
        const float ClimbSpeed = .55f, FleeClimbSpeed = 1.8f, RunSpeed = 1.4f, FleeRunSpeed = 3.2f, SquirrelAlarm = 3.5f;
        const float TreeReach = 12, StuckSeconds = 1;
        // Branches: the branch radius as a share of the trunk radius where it starts and how much it thins by the seat,
        // how often a resting squirrel goes out on one, and how far out it stops when a bird will not give up the seat.
        const float BranchShare = .62f, BranchThin = .403f, SeatLift = .55f, BranchChance = .45f, ShortStop = .45f;
        // A bird sitting on the branch flies off once a squirrel is this far out along it.
        const float BirdLeaves = .35f;
        // Birds: flight speed, how high the flight arcs, how close the player may come, and how far a fleeing bird goes.
        const float FlySpeed = 5.5f, FlyLift = 1.6f, BirdAlarm = 4.5f, FleeDistance = 8, WanderReach = 15;
        // Arrows that land this close startle them; they then keep away from that point for ScareSeconds.
        const float SquirrelScareRadius = 5, BirdScareRadius = 7, ScareSeconds = 2.5f;
        // A shot body falls as one piece and is frozen once it lies still.
        const float RestSpeed = .08f, RestSeconds = .5f, MaxFallSeconds = 6;
        // The shot body is a box about the size of the trunk (width, height, length at scale 1), so it tips over and stops
        // instead of rolling like a ball. Spin damping and the starting spin keep the fall short.
        static readonly Vector3 SquirrelBox = new Vector3(.055f, .055f, .13f), BirdBox = new Vector3(.055f, .05f, .10f);
        const float DeadSpinDrag = 2.5f, DeadSpin = 3;
        // Carried: the hand holds a squirrel by the tip of its tail and a bird by its feet (model space at scale 1),
        // the body hangs below, and it swings toward hanging straight at this rate.
        static readonly Vector3 SquirrelTailTip = new Vector3(0, .15f, -.075f), BirdFeet = new Vector3(0, .005f, 0);
        const float HangRate = 10;

        internal enum State { Cling, Climb, Run, Limb, Sit, Perch, Fly, Dead }

        internal sealed class Tree
        {
            public Vector3 root;
            public float height, baseRadius, topRadius;
            public float Radius(float up) => Mathf.Lerp(baseRadius, topRadius, Mathf.Clamp01(up / height));
            public Vector3 Axis(float up) => root + Vector3.up * up;
            public readonly List<Branch> branches = new List<Branch>();
        }

        // A branch from the trunk axis out to the bird seat on it. Squirrels walk on top of it; along runs from
        // the trunk axis (0) to the seat (1), and starts at out, where the branch leaves the bark.
        internal sealed class Branch
        {
            public Vector3 start, way, top;
            public float length, radius, height, angle, exit;
            public Perch perch;
            public float Radius(float along) => radius * (1 - BranchThin * along);
            public Vector3 On(float along) => start + way * (length * along) + top * Radius(along);
        }

        internal sealed class Perch
        {
            public Vector3 seat;
            public Critter taken;
        }

        internal sealed class Critter
        {
            internal bool bird;
            internal Transform root, tail, wingL, wingR, head;
            internal State state;
            internal Tree tree, goal;
            internal Perch perch, target;
            internal float up, aim, angle, timer, clock, stuck, scare, flight, flightTime, dead;
            internal bool fleeing, downward;
            internal Vector3 scareFrom, from, mid, to;
            internal Rigidbody body;
            internal Branch limb;
            internal float along, reach, ease;
            internal bool outbound;
            // Held in the hand or hanging on the belt.
            internal bool carried;
            public bool Dead => state == State.Dead;
            public Transform Root => root;
        }

        readonly IslandField island;
        readonly Material paint;
        readonly PhysicsMaterial fur;
        readonly List<Tree> trees = new List<Tree>();
        readonly List<Perch> perches = new List<Perch>();
        readonly List<Critter> critters = new List<Critter>();
        readonly List<Mesh> meshes = new List<Mesh>();
        readonly Transform group;

        // The trees are every CritterTree in the scene (on the island, made from the model's markers by CritterTree.FromMarkers).
        public TreeCritters(IslandField island, Transform parent, Material paint, PhysicsMaterial fur)
        {
            this.island = island;
            this.paint = paint;
            this.fur = fur;
            group = new GameObject("Tree critters").transform;
            group.SetParent(parent, false);
            var found = Object.FindObjectsByType<CritterTree>(FindObjectsSortMode.None);
            // By name, so the animals start in the same places every time.
            System.Array.Sort(found, (a, b) => string.CompareOrdinal(a.name, b.name));
            foreach (var t in found)
            {
                if (!t.isActiveAndEnabled || t.Height <= 0) continue;
                var tree = new Tree { root = t.transform.position, height = t.Height, baseRadius = t.BaseRadius, topRadius = t.TopRadius };
                trees.Add(tree);
                for (int k = 0; k < t.Perches.Length; k++)
                {
                    if (!t.Perches[k]) continue;
                    var perch = new Perch { seat = t.Perches[k].position };
                    perches.Add(perch);
                    var from = t.BranchStart(k);
                    if (from) AddBranch(tree, from.position, perch);
                }
            }
            if (trees.Count == 0)
            {
                Debug.LogWarning("TreeCritters: no CritterTree in the scene (on the island: no BareTrunk markers in the model), so there are no squirrels or birds.");
                return;
            }
            var squirrel = SquirrelMesh(out var tailMesh);
            for (int i = 0; i < Squirrels; i++) AddSquirrel(squirrel, tailMesh, trees[(i * 7) % trees.Count], i);
            for (int i = 0; i < Birds && i < perches.Count; i++) AddBird(i, perches[(i * 11) % perches.Count]);
        }

        void AddBranch(Tree tree, Vector3 start, Perch perch)
        {
            float height = start.y - tree.root.y, radius = tree.Radius(height) * BranchShare;
            var axis = perch.seat - Vector3.up * (radius * SeatLift) - start;
            float length = axis.magnitude;
            if (length < .05f) return;
            var way = axis / length;
            float flat = new Vector2(way.x, way.z).magnitude;
            if (flat < .05f) return;
            var b = new Branch { start = start, way = way, top = (Vector3.up - way * way.y).normalized, length = length,
                radius = radius, height = height, angle = Mathf.Atan2(way.z, way.x), perch = perch };
            // Where the branch comes out of the bark, a little past it so the squirrel steps clear of the trunk.
            b.exit = Mathf.Min(.5f, (tree.Radius(height) + .02f) / (flat * length));
            tree.branches.Add(b);
        }

        // ---- Bodies

        // Low-poly blobs and cones with flat shading and vertex colours, for the island paint shader.
        internal sealed class Sculpt
        {
            readonly List<Vector3> v = new List<Vector3>();
            readonly List<Color> c = new List<Color>();

            public void Tri(Vector3 a, Vector3 b, Vector3 d, Color color, Vector3 inside)
            {
                // Wound so the face normal points away from inside.
                if (Vector3.Dot(Vector3.Cross(b - a, d - a), (a + b + d) / 3 - inside) < 0) { var s = b; b = d; d = s; }
                v.Add(a); v.Add(b); v.Add(d);
                c.Add(color); c.Add(color); c.Add(color);
            }

            public void Blob(Vector3 center, Vector3 radii, Color color, int around = 6, int rings = 4)
            {
                Vector3 P(int ring, int step)
                {
                    float lat = Mathf.PI * ring / rings - Mathf.PI / 2, lon = 2 * Mathf.PI * step / around;
                    return center + Vector3.Scale(new Vector3(Mathf.Cos(lat) * Mathf.Cos(lon), Mathf.Sin(lat), Mathf.Cos(lat) * Mathf.Sin(lon)), radii);
                }
                for (int r = 0; r < rings; r++)
                    for (int s = 0; s < around; s++)
                    {
                        var a = P(r, s); var b = P(r, s + 1); var d = P(r + 1, s); var e = P(r + 1, s + 1);
                        if (r > 0) Tri(a, b, e, color, center);
                        if (r < rings - 1) Tri(a, e, d, color, center);
                    }
            }

            public void Cone(Vector3 from, Vector3 to, float radius, Color color, int sides = 4)
            {
                var axis = (to - from).normalized;
                var side = Vector3.Cross(axis, Mathf.Abs(axis.y) < .9f ? Vector3.up : Vector3.right).normalized;
                var other = Vector3.Cross(axis, side);
                var middle = from + (to - from) * .3f;
                for (int s = 0; s < sides; s++)
                {
                    float a = 2 * Mathf.PI * s / sides, b = 2 * Mathf.PI * (s + 1) / sides;
                    var p = from + (side * Mathf.Cos(a) + other * Mathf.Sin(a)) * radius;
                    var q = from + (side * Mathf.Cos(b) + other * Mathf.Sin(b)) * radius;
                    Tri(p, q, to, color, middle);
                    Tri(p, q, from, color, middle + axis * radius);
                }
            }

            public Mesh Build(string name)
            {
                var mesh = new Mesh { name = name };
                mesh.SetVertices(v);
                mesh.SetColors(c);
                var index = new int[v.Count];
                for (int i = 0; i < index.Length; i++) index[i] = i;
                mesh.SetTriangles(index, 0);
                mesh.RecalculateNormals();
                mesh.RecalculateBounds();
                return mesh;
            }
        }

        // Forward is +z and up is +y. A squirrel's pivot is under its belly, so on a trunk "up" points away from the bark.
        Mesh SquirrelMesh(out Mesh tailMesh)
        {
            var coat = new Color(.56f, .32f, .17f);
            var belly = new Color(.86f, .73f, .56f);
            var dark = new Color(.12f, .09f, .08f);
            var s = new Sculpt();
            s.Blob(new Vector3(0, .034f, 0), new Vector3(.030f, .030f, .060f), coat);
            s.Blob(new Vector3(0, .026f, .012f), new Vector3(.022f, .020f, .040f), belly);
            s.Blob(new Vector3(0, .046f, .064f), new Vector3(.024f, .023f, .030f), coat);
            s.Blob(new Vector3(0, .040f, .090f), new Vector3(.010f, .009f, .010f), dark, 4, 3);
            for (int side = -1; side <= 1; side += 2)
            {
                s.Cone(new Vector3(side * .011f, .064f, .066f), new Vector3(side * .015f, .086f, .060f), .007f, coat);
                s.Blob(new Vector3(side * .024f, .011f, .036f), new Vector3(.009f, .011f, .015f), coat, 4, 3);
                s.Blob(new Vector3(side * .026f, .013f, -.034f), new Vector3(.012f, .014f, .022f), coat, 4, 3);
                s.Blob(new Vector3(side * .012f, .052f, .088f), new Vector3(.004f, .004f, .004f), dark, 4, 2);
            }
            var bodyMesh = Keep(s.Build("Squirrel"));
            var t = new Sculpt();
            var bush = new Color(.62f, .37f, .20f);
            t.Blob(new Vector3(0, .018f, -.028f), new Vector3(.020f, .020f, .030f), bush);
            t.Blob(new Vector3(0, .055f, -.050f), new Vector3(.027f, .030f, .030f), bush);
            t.Blob(new Vector3(0, .095f, -.040f), new Vector3(.030f, .032f, .028f), bush);
            t.Blob(new Vector3(0, .120f, -.018f), new Vector3(.022f, .020f, .022f), new Color(.70f, .45f, .26f));
            tailMesh = Keep(t.Build("Squirrel tail"));
            return bodyMesh;
        }

        // Forward is +z, the pivot is between the feet. The wings are separate so they can fold and flap.
        void BirdMeshes(int kind, out Mesh body, out Mesh wing)
        {
            Color back, breast, beakColor = new Color(.92f, .58f, .16f);
            switch (kind % 3)
            {
                case 0: back = new Color(.33f, .41f, .53f); breast = new Color(.86f, .52f, .28f); break;
                case 1: back = new Color(.45f, .34f, .23f); breast = new Color(.78f, .68f, .52f); break;
                default: back = new Color(.14f, .14f, .16f); breast = new Color(.22f, .22f, .25f); beakColor = new Color(.95f, .78f, .20f); break;
            }
            var s = new Sculpt();
            s.Blob(new Vector3(0, .046f, -.004f), new Vector3(.030f, .029f, .050f), back);
            s.Blob(new Vector3(0, .040f, .022f), new Vector3(.025f, .025f, .028f), breast);
            s.Blob(new Vector3(0, .076f, .036f), new Vector3(.021f, .021f, .022f), back);
            s.Cone(new Vector3(0, .074f, .054f), new Vector3(0, .071f, .080f), .007f, beakColor, 4);
            var tip = new Vector3(0, .046f, -.100f);
            s.Tri(new Vector3(-.013f, .050f, -.040f), new Vector3(.013f, .050f, -.040f), tip, back, new Vector3(0, 0, -.06f));
            s.Tri(new Vector3(-.013f, .050f, -.040f), new Vector3(.013f, .050f, -.040f), tip + Vector3.up * .002f, back, new Vector3(0, .1f, -.06f));
            for (int side = -1; side <= 1; side += 2)
            {
                s.Cone(new Vector3(side * .010f, .022f, .000f), new Vector3(side * .010f, .000f, .006f), .003f, new Color(.2f, .16f, .12f), 3);
                s.Blob(new Vector3(side * .012f, .082f, .052f), new Vector3(.0035f, .0035f, .0035f), new Color(.05f, .05f, .05f), 4, 2);
            }
            body = Keep(s.Build("Bird"));
            var w = new Sculpt();
            // A flat wing reaching out along +x from the shoulder; the left wing is mirrored by its transform.
            w.Tri(new Vector3(0, 0, .022f), new Vector3(.075f, 0, -.022f), new Vector3(0, 0, -.045f), back, new Vector3(.02f, -.1f, 0));
            w.Tri(new Vector3(0, 0, .022f), new Vector3(.075f, 0, -.022f), new Vector3(0, 0, -.045f), back, new Vector3(.02f, .1f, 0));
            wing = Keep(w.Build("Wing"));
        }

        Mesh Keep(Mesh mesh)
        {
            meshes.Add(mesh);
            return mesh;
        }

        Transform Part(string name, Mesh mesh, Transform parent, Vector3 at)
        {
            var part = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer)).transform;
            part.SetParent(parent, false);
            part.localPosition = at;
            part.GetComponent<MeshFilter>().sharedMesh = mesh;
            part.GetComponent<MeshRenderer>().sharedMaterial = paint;
            return part;
        }

        void AddSquirrel(Mesh body, Mesh tailMesh, Tree tree, int i)
        {
            var root = Part("Squirrel " + (i + 1), body, group, Vector3.zero);
            root.localScale = Vector3.one * SquirrelScale;
            var c = new Critter { root = root, tail = Part("Tail", tailMesh, root, new Vector3(0, .036f, -.052f)), tree = tree,
                state = State.Cling, up = Random.Range(.4f, tree.height - .3f), angle = Random.Range(0, 2 * Mathf.PI),
                timer = Random.Range(.5f, 3f), clock = Random.value * 10 };
            critters.Add(c);
            PoseOnTrunk(c, 0);
        }

        void AddBird(int i, Perch perch)
        {
            if (perch.taken != null) return;
            BirdMeshes(i, out var body, out var wing);
            var root = Part("Bird " + (i + 1), body, group, perch.seat);
            root.localScale = Vector3.one * BirdScale;
            root.rotation = Quaternion.Euler(0, Random.Range(0f, 360f), 0);
            var c = new Critter { bird = true, root = root, perch = perch, state = State.Perch,
                timer = Random.Range(6f, 18f), clock = Random.value * 10 };
            c.wingR = Part("Wing R", wing, root, new Vector3(.026f, .056f, .004f));
            c.wingL = Part("Wing L", wing, root, new Vector3(-.026f, .056f, .004f));
            c.wingL.localScale = new Vector3(-1, 1, 1);
            perch.taken = c;
            critters.Add(c);
            Wings(c, 0);
        }

        // ---- Each frame

        public void Tick(float dt, Vector3 player)
        {
            foreach (var c in critters)
            {
                c.clock += dt;
                c.scare -= dt;
                if (c.state == State.Dead) Lie(c, dt);
                else if (c.bird) Bird(c, dt, player);
                else Squirrel(c, dt, player);
            }
        }

        static float Flat(Vector3 a, Vector3 b)
        {
            a.y = b.y = 0;
            return (a - b).magnitude;
        }

        Vector3 Threat(Critter c, Vector3 player) => c.scare > 0 ? c.scareFrom : player;

        // ---- Squirrels

        void PoseOnTrunk(Critter c, float dt)
        {
            var tree = c.tree;
            var outward = new Vector3(Mathf.Cos(c.angle), 0, Mathf.Sin(c.angle));
            c.root.position = tree.Axis(c.up) + outward * tree.Radius(c.up);
            Turn(c, Quaternion.LookRotation(c.downward ? Vector3.down : Vector3.up, outward), dt);
            Wag(c, c.state == State.Climb ? 1 : .3f);
        }

        // Turns at once, except for a moment after stepping between trunk and branch, when it eases round.
        static void Turn(Critter c, Quaternion to, float dt)
        {
            if (c.ease <= 0) { c.root.rotation = to; return; }
            c.ease -= dt;
            c.root.rotation = Quaternion.Slerp(c.root.rotation, to, 1 - Mathf.Exp(-25 * dt));
        }

        // On top of the branch, facing out along it or back towards the trunk.
        void PoseOnLimb(Critter c, float dt, float wag)
        {
            var b = c.limb;
            c.root.position = b.On(c.along);
            Turn(c, Quaternion.LookRotation(c.outbound ? b.way : -b.way, b.top), dt);
            Wag(c, wag);
        }

        void Wag(Critter c, float amount)
        {
            c.tail.localRotation = Quaternion.Euler(-10 + 12 * amount * Mathf.Sin(c.clock * 9), 18 * amount * Mathf.Sin(c.clock * 5.3f), 0);
        }

        void Squirrel(Critter c, float dt, Vector3 player)
        {
            var threat = Threat(c, player);
            bool alarm = c.scare > 0 || Flat(c.root.position, threat) < SquirrelAlarm;
            if (alarm && !c.fleeing)
            {
                c.fleeing = true;
                if (c.state == State.Run)
                {
                    // Make for the nearest tree that is not towards the threat.
                    c.goal = NearestTree(c.root.position, c.root.position - threat) ?? c.goal;
                }
                else if (c.state == State.Limb || c.state == State.Sit)
                {
                    // Out on a branch it runs to the far end of it and keeps still there.
                    if (!c.outbound) c.reach = 1;
                    c.outbound = true;
                    c.state = State.Limb;
                }
                else
                {
                    c.limb = null;
                    c.state = State.Climb;
                    c.aim = c.tree.height - .25f;
                }
            }
            else if (!alarm && c.fleeing && c.state != State.Run) c.fleeing = false;

            switch (c.state)
            {
                case State.Cling:
                    PoseOnTrunk(c, dt);
                    c.timer -= dt;
                    if (c.timer > 0) break;
                    float roll = Random.value;
                    if (roll < .25f && trees.Count > 1)
                    {
                        // Down to the ground and over to another tree.
                        c.goal = NearestTree(c.root.position, Random.onUnitSphere, c.tree);
                        c.aim = 0;
                    }
                    else if (roll < .25f + BranchChance && PickBranch(c) is Branch branch)
                    {
                        // Up or down to the branch, then out along it.
                        c.limb = branch;
                        c.aim = branch.height;
                    }
                    else c.aim = Random.Range(.35f, c.tree.height - .25f);
                    c.state = State.Climb;
                    break;

                case State.Climb:
                {
                    float speed = c.fleeing ? FleeClimbSpeed : ClimbSpeed;
                    c.downward = c.aim < c.up;
                    c.up = Mathf.MoveTowards(c.up, c.aim, speed * dt);
                    // Fleeing, it slips round to the far side of the trunk; otherwise it spirals a little.
                    if (c.fleeing)
                    {
                        var away = c.root.position - threat; away.y = 0;
                        if (away.sqrMagnitude > .0001f)
                            c.angle = Mathf.MoveTowardsAngle(c.angle * Mathf.Rad2Deg, Mathf.Atan2(away.z, away.x) * Mathf.Rad2Deg, 220 * dt) * Mathf.Deg2Rad;
                    }
                    else if (c.limb != null)
                        c.angle = Mathf.MoveTowardsAngle(c.angle * Mathf.Rad2Deg, c.limb.angle * Mathf.Rad2Deg, 160 * dt) * Mathf.Deg2Rad;
                    else c.angle += Mathf.Sin(c.clock * .7f) * .6f * dt;
                    PoseOnTrunk(c, dt);
                    if (Mathf.Abs(c.up - c.aim) > .001f) break;
                    if (c.limb != null)
                    {
                        // Round to the side the branch grows from before stepping onto it.
                        if (Mathf.Abs(Mathf.DeltaAngle(c.angle * Mathf.Rad2Deg, c.limb.angle * Mathf.Rad2Deg)) > 1) break;
                        c.state = State.Limb;
                        c.along = c.limb.exit;
                        c.reach = 1;
                        c.outbound = true;
                        c.downward = false;
                        c.ease = .25f;
                        PoseOnLimb(c, dt, 1);
                        break;
                    }
                    if (c.aim <= 0 && c.goal != null && !c.fleeing) StartRun(c);
                    else
                    {
                        c.state = State.Cling;
                        c.downward = false;
                        c.timer = c.fleeing ? Random.Range(3f, 5f) : Random.Range(1f, 3.5f);
                    }
                    break;
                }

                case State.Run:
                    Run(c, dt);
                    break;

                case State.Limb:
                    Limb(c, dt);
                    break;

                case State.Sit:
                    PoseOnLimb(c, dt, c.fleeing ? .1f : .3f);
                    c.timer -= dt;
                    if (c.timer > 0 || c.fleeing) break;
                    // Back along the branch to the trunk.
                    if (c.limb.perch.taken == c) c.limb.perch.taken = null;
                    c.outbound = false;
                    c.reach = c.limb.exit;
                    c.ease = .25f;
                    c.state = State.Limb;
                    break;
            }
        }

        // A branch of this tree to go out on, one at a time. A seat a bird is on is fine: the bird will move.
        Branch PickBranch(Critter c)
        {
            var free = new List<Branch>();
            foreach (var b in c.tree.branches)
            {
                bool taken = false;
                foreach (var o in critters) if (o != c && o.limb == b && o.state != State.Dead) taken = true;
                if (!taken) free.Add(b);
            }
            return free.Count > 0 ? free[Random.Range(0, free.Count)] : null;
        }

        void Limb(Critter c, float dt)
        {
            var b = c.limb;
            if (c.outbound && c.along > BirdLeaves && b.perch.taken != c && c.reach > ShortStop)
            {
                var other = b.perch.taken;
                // A bird on the seat flies off when the squirrel comes close; one that cannot, or one on its way here, keeps it.
                if (other != null && other.bird && other.state == State.Perch) TakeOff(other, c.root.position, false);
                if (b.perch.taken == null) b.perch.taken = c;
                else c.reach = ShortStop;
            }
            float speed = (c.fleeing ? FleeClimbSpeed : ClimbSpeed * 1.3f) / b.length;
            c.along = Mathf.MoveTowards(c.along, c.reach, speed * dt);
            PoseOnLimb(c, dt, 1);
            if (Mathf.Abs(c.along - c.reach) > .0001f) return;
            if (c.outbound)
            {
                c.state = State.Sit;
                c.timer = c.fleeing ? Random.Range(3f, 5f) : Random.Range(2f, 6f);
                return;
            }
            // Back at the trunk: on up or down it.
            c.angle = b.angle;
            c.up = b.height;
            c.limb = null;
            c.ease = .25f;
            c.state = State.Climb;
            c.aim = Random.Range(.35f, c.tree.height - .25f);
            PoseOnTrunk(c, dt);
        }

        void StartRun(Critter c)
        {
            var outward = new Vector3(Mathf.Cos(c.angle), 0, Mathf.Sin(c.angle));
            var at = c.tree.root + outward * (c.tree.baseRadius + .08f);
            if (island.GroundPoint(at, out var ground)) at = ground;
            c.root.position = at;
            c.state = State.Run;
            c.stuck = 0;
        }

        void Run(Critter c, float dt)
        {
            var goal = c.goal ?? c.tree;
            var to = goal.root - c.root.position; to.y = 0;
            float left = to.magnitude;
            if (left < goal.baseRadius + .12f)
            {
                // At the foot of the tree: start up the side it arrived on.
                c.tree = goal;
                c.goal = null;
                c.angle = Mathf.Atan2(-to.z, -to.x);
                c.up = .12f;
                c.aim = c.fleeing ? goal.height - .25f : Random.Range(.6f, goal.height - .25f);
                c.downward = false;
                c.state = State.Climb;
                PoseOnTrunk(c, 0);
                return;
            }
            var way = to / left;
            float step = (c.fleeing ? FleeRunSpeed : RunSpeed) * dt;
            if (island.RatStep(c.root.position, way, Mathf.Min(step, left), out var next, out var normal))
            {
                c.stuck = 0;
                // Quick hops: the body bobs with each bound.
                c.root.position = next + Vector3.up * (.02f * Mathf.Abs(Mathf.Sin(c.clock * 14)));
                c.root.rotation = Quaternion.LookRotation(Vector3.ProjectOnPlane(way, normal), normal);
                Wag(c, .6f);
                return;
            }
            c.stuck += dt;
            if (c.stuck < StuckSeconds) return;
            // Blocked by a rock: make for another tree, or failing that hop past the obstacle.
            c.stuck = 0;
            var other = NearestTree(c.root.position, -way, goal);
            if (other != null && other != goal) c.goal = other;
            else if (island.Unwedge(c.root.position + way * .5f, out var free, out _)) c.root.position = free;
        }

        // The nearest tree within reach, preferring ones along wish. skip is left out.
        Tree NearestTree(Vector3 from, Vector3 wish, Tree skip = null)
        {
            wish.y = 0;
            Tree best = null;
            float bestScore = float.MaxValue;
            foreach (var t in trees)
            {
                if (t == skip) continue;
                var gap = t.root - from; gap.y = 0;
                float d = gap.magnitude;
                if (d > TreeReach) continue;
                float along = wish.sqrMagnitude > .0001f && d > .01f ? Vector3.Dot(gap / d, wish.normalized) : 0;
                float score = d * (1.6f - along);
                if (score >= bestScore) continue;
                bestScore = score;
                best = t;
            }
            return best;
        }

        // ---- Birds

        void Wings(Critter c, float flap)
        {
            // Folded along the body while perched; flapping in flight.
            float folded = 1 - Mathf.Clamp01(flap);
            float beat = flap > 0 ? Mathf.Sin(c.clock * 2 * Mathf.PI * 9) * 55 : 0;
            var turn = Quaternion.Euler(0, -25 * folded, -78 * folded + beat);
            c.wingR.localRotation = turn;
            c.wingL.localRotation = turn;
        }

        void Bird(Critter c, float dt, Vector3 player)
        {
            var threat = Threat(c, player);
            if (c.state == State.Perch)
            {
                // Small turns of the whole bird now and then.
                if (Mathf.Repeat(c.clock, 2.3f) < dt) c.root.rotation *= Quaternion.Euler(0, Random.Range(-40f, 40f), 0);
                c.root.position = c.perch.seat + Vector3.up * (.002f * Mathf.Sin(c.clock * 3));
                Wings(c, 0);
                c.timer -= dt;
                bool alarm = c.scare > 0 || Flat(c.root.position, threat) < BirdAlarm;
                if (alarm) TakeOff(c, threat, true);
                else if (c.timer <= 0) TakeOff(c, c.root.position, false);
                return;
            }
            // In flight along an arc to the next perch.
            c.flight = Mathf.Min(1, c.flight + dt / c.flightTime);
            float t = c.flight;
            var before = c.root.position;
            c.root.position = (1 - t) * (1 - t) * c.from + 2 * (1 - t) * t * c.mid + t * t * c.to;
            var way = c.root.position - before; way.y *= .3f;
            if (way.sqrMagnitude > 1e-8f) c.root.rotation = Quaternion.LookRotation(way);
            Wings(c, t < .92f ? 1 : 0);
            if (t < 1) return;
            c.state = State.Perch;
            c.perch = c.target;
            c.target = null;
            c.root.rotation = Quaternion.Euler(0, c.root.eulerAngles.y, 0);
            c.timer = Random.Range(8f, 20f);
        }

        void TakeOff(Critter c, Vector3 threat, bool flee)
        {
            Perch best = null;
            float bestScore = float.MinValue;
            foreach (var p in perches)
            {
                if (p.taken != null) continue;
                float fromThreat = Flat(p.seat, threat), away = Flat(p.seat, c.root.position);
                if (flee ? fromThreat < FleeDistance : away > WanderReach || away < 2) continue;
                float score = (flee ? -away : 0) + Random.value * 6;
                if (score <= bestScore) continue;
                bestScore = score;
                best = p;
            }
            if (best == null)
            {
                c.timer = Random.Range(3f, 6f);
                return;
            }
            c.perch.taken = null;
            c.perch = null;
            best.taken = c;
            c.target = best;
            c.from = c.root.position;
            c.to = best.seat;
            c.mid = (c.from + c.to) * .5f + Vector3.up * (FlyLift + .1f * Vector3.Distance(c.from, c.to));
            c.flight = 0;
            c.flightTime = Mathf.Max(.6f, Vector3.Distance(c.from, c.to) * 1.25f / FlySpeed);
            c.state = State.Fly;
        }

        // ---- Arrows

        static Vector3 Middle(Critter c) => c.root.TransformPoint(0, c.bird ? .048f : .034f, c.bird ? .008f : .005f);
        static float Size(Critter c) => (c.bird ? .042f : .045f) * c.root.lossyScale.z;

        // The nearest living animal along the ray within nearest. Shortens nearest when one is hit.
        internal bool Hit(Ray ray, ref float nearest, out Critter struck)
        {
            struck = null;
            foreach (var c in critters)
            {
                if (c.state == State.Dead) continue;
                var toCenter = Middle(c) - ray.origin;
                float along = Vector3.Dot(toCenter, ray.direction), radius = Size(c);
                float gap = radius * radius - (toCenter.sqrMagnitude - along * along);
                if (gap < 0) continue;
                float enter = Mathf.Max(0, along - Mathf.Sqrt(gap));
                if (enter > nearest || along + Mathf.Sqrt(gap) < 0) continue;
                nearest = enter;
                struck = c;
            }
            return struck != null;
        }

        // From here on the body falls as one rigid piece, pushed along the arrow.
        internal void Kill(Critter c, Vector3 blow)
        {
            if (c.state == State.Dead) return;
            var velocity = c.state == State.Fly ? (c.to - c.from).normalized * FlySpeed * .6f : Vector3.zero;
            if (c.perch != null) c.perch.taken = null;
            if (c.target != null) c.target.taken = null;
            if (c.limb != null && c.limb.perch.taken == c) c.limb.perch.taken = null;
            c.perch = c.target = null;
            c.limb = null;
            c.state = State.Dead;
            c.dead = 0;
            c.timer = 0;
            if (c.bird) Wings(c, 1);
            var box = c.root.gameObject.AddComponent<BoxCollider>();
            box.center = c.root.InverseTransformPoint(Middle(c));
            box.size = c.bird ? BirdBox : SquirrelBox;
            box.sharedMaterial = fur;
            c.body = c.root.gameObject.AddComponent<Rigidbody>();
            c.body.mass = .3f;
            c.body.linearDamping = .2f;
            c.body.angularDamping = DeadSpinDrag;
            c.body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            c.body.interpolation = RigidbodyInterpolation.Interpolate;
            c.body.linearVelocity = velocity + blow.normalized * 1.6f + Vector3.up * .5f;
            c.body.angularVelocity = Random.onUnitSphere * DeadSpin;
        }

        // ---- Carrying

        // Where the hand takes hold: the tip of a squirrel's tail, a bird's feet.
        internal static Vector3 Grip(Critter c) => c.root.TransformPoint(c.bird ? BirdFeet : SquirrelTailTip);

        // Taken in the hand: from now on it is posed by HoldAt and touches nothing.
        internal void Hold(Critter c)
        {
            c.carried = true;
            c.body.isKinematic = true;
            c.body.interpolation = RigidbodyInterpolation.None;
            c.body.detectCollisions = false;
        }

        // Hangs from point, head down, belly turned toward facing (flattened), swinging toward that pose.
        internal void HoldAt(Critter c, Vector3 point, Vector3 facing, float dt)
        {
            var grip = c.bird ? BirdFeet : SquirrelTailTip;
            var hang = (c.root.InverseTransformPoint(Middle(c)) - grip).normalized;
            facing.y = 0;
            if (facing.sqrMagnitude < 1e-4f) facing = Vector3.forward;
            // The line from grip to middle points straight down; the belly side turns toward facing.
            var target = Quaternion.LookRotation(Vector3.down, facing.normalized) * Quaternion.Inverse(Quaternion.LookRotation(hang, Vector3.back));
            c.root.rotation = Quaternion.Slerp(c.root.rotation, target, 1 - Mathf.Exp(-HangRate * dt));
            c.root.position = point - c.root.rotation * Vector3.Scale(grip, c.root.lossyScale);
        }

        // Let go: it falls with this velocity and comes to rest on the ground again.
        internal void Release(Critter c, Vector3 velocity)
        {
            c.carried = false;
            c.body.isKinematic = false;
            c.body.detectCollisions = true;
            c.body.interpolation = RigidbodyInterpolation.Interpolate;
            c.body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            c.body.linearVelocity = velocity;
            c.dead = c.timer = 0;
        }

        void Lie(Critter c, float dt)
        {
            if (c.body == null || c.body.isKinematic) return;
            c.dead += dt;
            bool still = c.body.linearVelocity.sqrMagnitude < RestSpeed * RestSpeed && c.body.angularVelocity.sqrMagnitude < 1;
            c.timer = still ? c.timer + dt : 0;
            if (c.timer < RestSeconds && c.dead < MaxFallSeconds) return;
            c.body.interpolation = RigidbodyInterpolation.None;
            c.body.collisionDetectionMode = CollisionDetectionMode.Discrete;
            c.body.isKinematic = true;
        }

        // ---- Butchering

        internal static Vector3 Center(Critter c) => Middle(c);

        internal bool Has(Critter c) => critters.Contains(c);

        // The nearest shot animal that has come to rest on the ground, within range across and height up or down.
        internal Critter NearestDead(Vector3 from, float range, float height)
        {
            Critter best = null;
            var pick = new ProjectCE.Core.InteractPick();
            foreach (var c in critters)
            {
                if (c.state != State.Dead || c.carried || c.body == null || !c.body.isKinematic) continue;
                var gap = Middle(c) - from;
                if (Mathf.Abs(gap.y) > height) continue;
                // E 대상은 캐릭터 정면에 있는 것만(12-11, Core InteractFacing).
                if (!ProjectCE.Core.InteractFacing.Faces(from, Middle(c))) continue;
                gap.y = 0;
                if (gap.sqrMagnitude < range * range && pick.Take(Middle(c), gap.sqrMagnitude)) best = c;
            }
            return best;
        }

        // 땅에 떨어진 죽은 다람쥐·새 가운데 where인 자리에 있는 것(흙에 덮인 몸을 없앨 때).
        internal void CollectDead(List<object> into, System.Predicate<Vector3> where)
        {
            foreach (var c in critters)
                if (c.state == State.Dead && !c.carried && c.body != null && where(Middle(c))) into.Add(c);
        }

        // Takes the body away; arrows stuck in it are its children and go with it.
        internal void Remove(Critter c)
        {
            critters.Remove(c);
            if (c.root) Object.Destroy(c.root.gameObject);
        }

        // An arrow landed here: animals close by keep away from it for a while.
        public void Startle(Vector3 point)
        {
            foreach (var c in critters)
            {
                if (c.state == State.Dead) continue;
                if (Vector3.Distance(c.root.position, point) > (c.bird ? BirdScareRadius : SquirrelScareRadius)) continue;
                c.scare = ScareSeconds;
                c.scareFrom = point;
            }
        }

        public void Dispose()
        {
            foreach (var mesh in meshes) if (mesh) Object.Destroy(mesh);
            meshes.Clear();
        }
    }
}
