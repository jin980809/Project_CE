using UnityEngine;

namespace ProjectCE.Features.Hunting
{
    // The third-person camera: a low quarter view that the mouse turns (Alt + mouse only looks around) and the wheel zooms,
    // and an over-the-shoulder view while aiming. IslandField only needs Heading (which way W walks), View and Reach
    // from it, so another camera can take its place: keep those three and call nothing else here.
    public sealed class FollowCamera
    {
        // Low perspective quarter view. Holding the middle mouse button orbits.
        const float ViewYaw = 32, ViewPitch = 24, ViewFov = 50, ViewHeight = 1.25f;
        const float OrbitSpeed = 3;
        // Alt 둘러보기를 끝냈을 때 시점이 몸 방향으로 돌아오는 속도(도/초).
        const float FreeLookReturn = 540;
        // Holding the right mouse button aims the bow from just over the right shoulder.
        const float AimFov = 45, AimDistance = 2.2f, AimSpeed = 1.6f, AimStartPitch = 11;
        static readonly Vector3 AimShoulder = new Vector3(.68f, 1.6f, 0);
        // While picking up, the camera moves in behind the right shoulder, so the body hides part of the hand work.
        // Offset is right, up (standing) and forward from the survivor; CloseDrop lowers it while kneeling.
        static readonly Vector3 CloseShoulder = new Vector3(.40f, 1.50f, 0);
        const float CloseDrop = .50f, CloseDistance = 1.20f, ClosePitch = 22, CloseFov = 48;
        // How long the move takes when the camera is already behind the survivor, and when it has to swing half a turn.
        const float CloseSeconds = .6f, CloseSwingSeconds = 1.3f;
        // The close view is on hold: picking up keeps the normal view. Set to true to bring it back.
        const bool CloseView = false;

        readonly Transform player;
        readonly HuntWorld world;
        float yaw = ViewYaw, heading = ViewYaw, pitch = ViewPitch, distance = 6, reach = 6, aimPitch = AimStartPitch, close;
        Vector3 focus;
        bool freeLook;

        public Camera View { get; }
        // The heading the camera looks along.
        public float Yaw => yaw;
        // 몸과 이동(W)이 향하는 방향. 평소에는 Yaw와 같고, Alt로 둘러보는 동안만 따로 남는다.
        public float Heading => heading;
        // How far the camera is from the point it orbits. Aiming rays start this far in front of it.
        public float Reach => reach;

        public FollowCamera(Camera view, Transform player, HuntWorld world)
        {
            View = view;
            this.player = player;
            this.world = world;
            view.orthographic = false;
            view.fieldOfView = ViewFov;
        }

        public void StartAim() => aimPitch = AimStartPitch;

        // Mouse look: turns the aim while aiming, otherwise turns the view (and the survivor, unless Alt is held) and zooms with the wheel.
        public void Turn(bool aiming)
        {
            var look = HuntInput.Look;
            float x = look.x, y = look.y;
            if (aiming)
            {
                // 조준은 둘러보기 없이 몸이 시점을 따라간다.
                freeLook = false;
                yaw += x * AimSpeed;
                heading = yaw;
                aimPitch = Mathf.Clamp(aimPitch - y * AimSpeed, -35, 50);
                return;
            }
            distance = Mathf.Clamp(distance - HuntInput.Scroll * .6f, 3.5f, 12);
            // 마우스를 움직이면 바로 시점이 돈다. 평소에는 몸·이동 방향(heading)도 같이 돌고,
            // Alt를 누르고 있는 동안은 시점만 돌아 주변을 둘러본다. Alt를 떼면 시점이 몸 방향으로 돌아온다.
            yaw += x * OrbitSpeed;
            pitch = Mathf.Clamp(pitch - y * OrbitSpeed, 10, 55);
            if (HuntInput.FreeLookHeld)
            {
                freeLook = true;
                return;
            }
            if (freeLook)
            {
                // 돌아오는 동안 움직인 마우스는 몸 방향에도 더해, 손을 떼자마자 돌려도 어색하지 않게 한다.
                heading += x * OrbitSpeed;
                yaw = Mathf.MoveTowardsAngle(yaw, heading, FreeLookReturn * Time.deltaTime);
                if (Mathf.Abs(Mathf.DeltaAngle(yaw, heading)) > .5f) return;
                freeLook = false;
            }
            heading = yaw;
        }

        // Eases toward the close view while picking up (only when CloseView is on). facing is where the survivor turns to pick up.
        public void Close(bool picking, Vector3 facing, float dt)
        {
            float swing = Mathf.Abs(Mathf.DeltaAngle(yaw, Quaternion.LookRotation(facing).eulerAngles.y)) / 180;
            close = Mathf.MoveTowards(close, CloseView && picking ? 1 : 0, dt / Mathf.Lerp(CloseSeconds, CloseSwingSeconds, swing));
        }

        // aim is how far the bow is raised (0 to 1), kneel how far down on one knee (also lowers the aiming shoulder), facing as for Close.
        public void Follow(float factor, float aimRaised, float kneel, Vector3 facing)
        {
            float aim = Mathf.SmoothStep(0, 1, aimRaised);
            focus = Vector3.Lerp(focus, player.position + Vector3.up * ViewHeight, factor);
            // 무릎 꿇고(위급) 조준할 때는 어깨 시점도 그만큼 낮춘다.
            var shoulder = player.position + Quaternion.Euler(0, yaw, 0) * AimShoulder + Vector3.down * (CloseDrop * kneel);
            float lookPitch = Mathf.Lerp(pitch, aimPitch, aim), lookYaw = yaw;
            var from = Vector3.Lerp(focus, shoulder, aim);
            float clear = Mathf.Lerp(distance, AimDistance, aim), fov = Mathf.Lerp(ViewFov, AimFov, aim);
            if (close > 0)
            {
                // Only the view moves. yaw and pitch stay as the player left them, so it returns to the same place.
                float near = Mathf.SmoothStep(0, 1, close);
                var turn = Quaternion.LookRotation(facing);
                var over = player.position + turn * CloseShoulder + Vector3.down * (CloseDrop * kneel);
                from = Vector3.Lerp(from, over, near);
                lookPitch = Mathf.Lerp(lookPitch, ClosePitch, near);
                lookYaw = Mathf.LerpAngle(lookYaw, turn.eulerAngles.y, near);
                clear = Mathf.Lerp(clear, CloseDistance, near);
                fov = Mathf.Lerp(fov, CloseFov, near);
            }
            var rotation = Quaternion.Euler(lookPitch, lookYaw, 0);
            var back = new Ray(from, rotation * Vector3.back);
            // Pull in at once when a tree, rock or slope is in the way, then ease back out.
            if (world.Obstacle(back, out var block, clear)) clear = Mathf.Max(.6f, block.distance - .25f);
            if (world.Ground(back, out block, clear)) clear = Mathf.Max(.6f, block.distance - .25f);
            reach = clear < reach ? clear : Mathf.Lerp(reach, clear, factor);
            View.fieldOfView = fov;
            View.transform.SetPositionAndRotation(back.GetPoint(reach), rotation);
        }
    }
}
