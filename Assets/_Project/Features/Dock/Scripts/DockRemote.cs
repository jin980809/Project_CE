using ProjectCE.Core;
using ProjectCE.Features.Hunting;
using UnityEngine;

namespace ProjectCE.Features.Dock
{
    /// <summary>
    /// 선착장에서 보이는 다른 사람. 받은 자리로 부드럽게 따라가고, 움직인 거리로 걷기·달리기를 고른다(섬의 NetworkSurvivor와 같은 방식).
    /// 몸은 부딪히지 않는다. 좁은 부두에서 서로 길을 막지 않게.
    /// </summary>
    public sealed class DockRemote : MonoBehaviour
    {
        private const float WalkSpeed = 2.6f, RunSpeed = 5.6f, SwimSpeed = 2.2f;
        private const float Follow = 12f, SnapDistance = 5f;

        private DockAvatar _avatar;
        private FieldLadder _ladder;
        private DockPose _pose;
        private bool _placed;
        private float _speed, _rise, _blend, _runBlend;

        public static DockRemote Create(Transform parent, DockPerson person)
        {
            var go = new GameObject("DockRemote " + person.Id);
            go.transform.SetParent(parent, false);
            var remote = go.AddComponent<DockRemote>();
            remote._avatar = DockAvatar.Create(go, person.Look);
            // 자리를 받기 전에는 보이지 않는다.
            go.SetActive(false);
            return remote;
        }

        public void Wear(CharacterLook look) => _avatar.Wear(look);

        /// <summary>이 사람이 그 사다리를 타고 있는지.</summary>
        internal bool On(FieldLadder ladder) => _ladder != null && _ladder == ladder;

        public void Set(DockPose pose)
        {
            _pose = pose;
            if (_placed) return;
            _placed = true;
            transform.SetPositionAndRotation(pose.Position, Quaternion.Euler(0f, pose.Yaw, 0f));
            gameObject.SetActive(true);
        }

        private void OnEnable() => DockFloater.People.Add(transform);

        private void OnDisable() => DockFloater.People.Remove(transform);

        private void Update()
        {
            float dt = Mathf.Min(Time.deltaTime, .05f);
            if (!_placed || dt <= 0f) return;
            var before = transform.position;
            bool jumped = (_pose.Position - before).sqrMagnitude > SnapDistance * SnapDistance;
            float t = jumped ? 1f : 1f - Mathf.Exp(-Follow * dt);
            transform.SetPositionAndRotation(Vector3.Lerp(before, _pose.Position, t),
                Quaternion.Slerp(transform.rotation, Quaternion.Euler(0f, _pose.Yaw, 0f), t));
            var motion = _avatar.Motion;
            if (motion == null) return;

            // 멀리 옮겨진 것은 걸음으로 치지 않는다.
            var travel = jumped ? Vector3.zero : transform.position - before;
            _rise = Mathf.Lerp(_rise, travel.y / dt, 1f - Mathf.Exp(-6f * dt));
            travel.y = 0f;
            _speed = Mathf.Lerp(_speed, travel.magnitude / dt, 1f - Mathf.Exp(-10f * dt));

            var activity = DockAvatar.Unpack(_pose.Motion, out bool airborne);
            bool swimming = activity == SurvivorMotion.Activity.Swim, climbing = SurvivorMotion.OnLadder(activity);
            bool walking = _speed > .3f && !swimming && !climbing && activity != SurvivorMotion.Activity.SitBench;
            _blend = Mathf.MoveTowards(_blend, walking ? 1f : 0f, dt * 8f);
            _runBlend = Mathf.MoveTowards(_runBlend, walking ? Mathf.InverseLerp(WalkSpeed + .4f, RunSpeed - .6f, _speed) : 0f, dt * 6f);

            float drive = swimming ? Mathf.Clamp01(_speed / SwimSpeed) : 0f;
            motion.Want = activity;
            motion.ActivityRate = swimming ? Mathf.Lerp(.6f, 1f, drive) : 1f;
            motion.SwimDrive = drive;
            motion.SwimVertical = !swimming ? 0f : _rise < 0f ? -Mathf.InverseLerp(.4f, 1.2f, -_rise) : Mathf.InverseLerp(.8f, 1.4f, _rise);
            // 사다리는 모든 PC의 같은 자리에 있어서 받은 위치에서 찾는다.
            if (!climbing) _ladder = null;
            else if (_ladder == null) _ladder = FieldLadder.HeldAt(transform.position);
            if (_ladder != null) motion.SetLadder(_ladder, transform.position, dt);
            motion.Tick(dt, transform.InverseTransformDirection(travel), _blend, _runBlend, airborne);
            _avatar.Hold((_pose.Flags & DockPractice.HeldLadder) != 0 && !climbing && !swimming);
        }
    }
}
