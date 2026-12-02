using System.Collections.Generic;
using ProjectCE.Core;
using UnityEngine;

namespace ProjectCE.Features.Hunting
{
    // Rabbits tied to the survivor's belt by their hind feet. They stay physics ragdolls, so they swing while walking.
    public sealed class Belt
    {
        public const int Capacity = 4;
        // Hung rabbits collide only with each other and with the survivor's legs.
        public const int Layer = WorldLayers.Carried;
        // Places around the waist, relative to the hips: two at the back first, then one on each side.
        static readonly Vector3[] Places =
        {
            new Vector3(.12f, .05f, -.20f), new Vector3(-.12f, .05f, -.20f),
            new Vector3(.24f, .05f, .02f), new Vector3(-.24f, .05f, .02f),
        };
        const float CordLength = .07f, ReelSpeed = 2.4f, LegRadius = .15f, LegHeight = 1.0f;
        // How tightly the ears end up in the hand, and how fast they are pulled in.
        const float GripLength = .012f, GripSpeed = 1.2f;
        // Physics steps do not line up with frames, so each step aims at where the belt should be by then.
        // FollowRate only softens sudden changes of direction.
        const float FollowRate = 140, MaxLead = .05f;

        sealed class Slot
        {
            public Ragdoll rabbit;
            public Rigidbody hook;
            public LineRenderer cord;
            public Vector3 point, velocity;
            public float length;
            public bool reeled;
        }

        readonly Transform player, hips;
        // Turns the hips bone into the direction the pelvis faces.
        readonly Quaternion facing;
        readonly Rigidbody legs;
        readonly Slot[] slots = new Slot[Capacity];
        readonly List<Slot> order = new List<Slot>();
        Vector3 standing, walking;
        // The hand that holds a rabbit by its ears.
        readonly Rigidbody hand;
        Vector3 handPoint, handVelocity;
        Ragdoll held;
        float grip;
        float sampled;

        public int Count => order.Count;
        public bool Full => Count >= Capacity;

        public Belt(Transform player, Material paint)
        {
            this.player = player;
            foreach (var t in player.GetComponentsInChildren<Transform>()) if (t.name == "Hips") hips = t;
            if (!hips) throw new System.InvalidOperationException("Missing survivor bone: Hips");
            facing = Quaternion.Inverse(hips.rotation) * player.rotation;
            for (int i = 0; i < 32; i++) Physics.IgnoreLayerCollision(Layer, i, i != Layer);

            legs = Body("Belt legs", player.position);
            standing = player.position;
            var capsule = legs.gameObject.AddComponent<CapsuleCollider>();
            capsule.radius = LegRadius;
            capsule.height = LegHeight;
            capsule.center = Vector3.up * (LegHeight * .5f);
            // Slippery, so rabbits slide around the legs in a quick turn instead of being dragged through them.
            capsule.sharedMaterial = new PhysicsMaterial("Legs")
                { dynamicFriction = 0, staticFriction = 0, frictionCombine = PhysicsMaterialCombine.Minimum };

            hand = Body("Belt hand", player.position);

            for (int i = 0; i < Capacity; i++)
            {
                var slot = slots[i] = new Slot { point = Place(i) };
                slot.hook = Body("Belt hook", slot.point);
                slot.cord = slot.hook.gameObject.AddComponent<LineRenderer>();
                slot.cord.sharedMaterial = paint;
                slot.cord.startColor = slot.cord.endColor = new Color(.62f, .50f, .32f);
                slot.cord.startWidth = slot.cord.endWidth = .014f;
                slot.cord.positionCount = 3;
                slot.cord.enabled = false;
            }
        }

        // Moved by physics only, so these must not be children of the player.
        static Rigidbody Body(string name, Vector3 position)
        {
            var body = new GameObject(name) { layer = Layer }.AddComponent<Rigidbody>();
            body.isKinematic = true;
            body.transform.position = body.position = position;
            return body;
        }

        Vector3 Place(int i) => hips.position + hips.rotation * facing * Places[i];

        // A point on the belt relative to the hips, like Places. Rats hang here by their tails without physics.
        public Vector3 Waist(Vector3 offset) => hips.position + hips.rotation * facing * offset;
        // The direction the pelvis faces.
        public Quaternion Facing => hips.rotation * facing;

        // Takes a rabbit by its ears. It then hangs from the hand until LetGo, or until its feet are tied to the belt.
        public void Grip(Ragdoll rabbit)
        {
            held = rabbit;
            hand.position = hand.transform.position = handPoint;
            grip = rabbit.HoldEars(hand);
        }

        public void LetGo()
        {
            held?.ReleaseEars();
            held = null;
        }

        public void Hang(Ragdoll rabbit)
        {
            foreach (var slot in slots)
            {
                if (slot.rabbit != null) continue;
                slot.rabbit = rabbit;
                slot.reeled = false;
                slot.hook.position = slot.hook.transform.position = slot.point;
                // The cord starts as long as the distance to the rabbit and is reeled in, which lifts it by its hind feet.
                slot.length = rabbit.Hang(slot.hook);
                order.Add(slot);
                return;
            }
        }

        // Unties the rabbit that was hung last.
        public void Release(Vector3 velocity)
        {
            if (order.Count == 0) return;
            var slot = order[order.Count - 1];
            order.RemoveAt(order.Count - 1);
            slot.rabbit.Unhang(velocity);
            slot.rabbit = null;
            slot.cord.enabled = false;
        }

        // Call in every physics step.
        public void Step(float dt)
        {
            float follow = 1 - Mathf.Exp(-FollowRate * dt);
            float lead = Mathf.Clamp(Time.fixedTime - sampled, 0, MaxLead);
            legs.MovePosition(Vector3.Lerp(legs.position, standing + walking * lead, follow));
            foreach (var slot in slots) slot.hook.MovePosition(Vector3.Lerp(slot.hook.position, slot.point + slot.velocity * lead, follow));
            hand.MovePosition(Vector3.Lerp(hand.position, handPoint + handVelocity * lead, follow));
            if (held != null)
            {
                grip = Mathf.MoveTowards(grip, GripLength, GripSpeed * dt);
                held.SetGrip(grip);
            }
            foreach (var slot in order)
            {
                if (slot.reeled) continue;
                slot.length = Mathf.MoveTowards(slot.length, CordLength, ReelSpeed * dt);
                slot.rabbit.SetCord(slot.length);
                if (slot.length > CordLength) continue;
                // Until now it still collided with the ground it was lying on.
                slot.reeled = true;
                if (held == slot.rabbit) LetGo();
                slot.rabbit.CollideOnBelt(Layer);
            }
        }

        static void Sample(ref Vector3 point, ref Vector3 velocity, Vector3 now, float dt)
        {
            velocity = dt > 0 ? (now - point) / dt : Vector3.zero;
            point = now;
        }

        // Call after the survivor has been posed.
        public void Follow(Vector3 fist)
        {
            float dt = Time.deltaTime;
            sampled = Time.time;
            Sample(ref standing, ref walking, player.position, dt);
            Sample(ref handPoint, ref handVelocity, fist, dt);
            for (int i = 0; i < Capacity; i++) Sample(ref slots[i].point, ref slots[i].velocity, Place(i), dt);
            foreach (var slot in order)
            {
                slot.cord.enabled = slot.reeled;
                if (!slot.reeled) continue;
                // One cord from the belt around both feet.
                slot.cord.SetPosition(0, slot.rabbit.LeftAnkle);
                slot.cord.SetPosition(1, slot.point);
                slot.cord.SetPosition(2, slot.rabbit.RightAnkle);
            }
        }
    }
}
