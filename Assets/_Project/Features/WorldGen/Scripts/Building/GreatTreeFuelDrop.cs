using System;
using ProjectCE.Core;
using UnityEngine;

namespace ProjectCE.Features.WorldGen
{
    /// <summary>
    /// 큰 나무 기믹(GDD 4-1): 윗가지에 걸린 연료통이 나무가 쓰러질 때 같이 넘어가 꼭대기 쪽 땅에 떨어진다.
    /// 나무 베기(120회, 여럿이면 합산, 마지막 일격 반대쪽으로 쓰러짐)는 채집 쪽이 맡고(Core <see cref="ChoppableLandmarks"/>),
    /// 이 컴포넌트는 쓰러진 쪽만 받아 통을 옮긴다. 쓰러진 쪽은 모든 PC가 같게 받으므로 각 PC가 같은 자리에 놓는다.
    /// 통은 쓰러지는 나무의 잎 뭉치에 가리지 않게 꼭대기 끝에서 조금 더 나간 자리에 놓는다.
    /// </summary>
    public sealed class GreatTreeFuelDrop : MonoBehaviour
    {
        // 나무가 넘어가는 모습(채집 쪽 TreeFall과 같은 값): 처음 기운 각도(°)·속도(°/초), 밑동 축으로 넘어가는 막대.
        private const float StartAngle = 2f, StartSpeed = 8f, Gravity = 9.81f;
        // 이 각도(°)까지 나무와 같이 넘어간 뒤 가지에서 빠져 땅으로 떨어진다.
        private const float LetGoAngle = 80f;
        // 꼭대기 끝에서 더 나가 떨어지는 거리(m)와 빠진 뒤 땅까지 걸리는 시간(초).
        private const float PastTip = 2f, DropSeconds = .45f;
        // 그루터기가 잘리는 높이(m, 채집 쪽 NotchHeight)쯤을 넘어가는 축으로 본다.
        private const float PivotHeight = .8f;

        private Func<float, float, float> _groundAt;
        private float _treeHeight;
        private GameObject _can;

        // 넘어가는 중: 쓰러지는 쪽, 지금 각도·속도(°), 통의 처음 자리·회전, 떨어질 땅 위 점.
        private Vector3 _toward, _pivot, _homePosition, _landing;
        private Quaternion _homeRotation;
        private float _angle, _speed, _dropTime = -1f, _yaw;
        private Vector3 _letGo;
        private bool _riding;

        /// <summary>groundAt(x, z): 그 자리 땅 높이.</summary>
        public void Setup(Func<float, float, float> groundAt)
        {
            _groundAt = groundAt;
            // 밑동에서 잰 나무 키(잎 끝까지).
            float top = transform.position.y;
            foreach (var r in GetComponentsInChildren<Renderer>()) top = Mathf.Max(top, r.bounds.max.y);
            _treeHeight = Mathf.Max(1f, top - transform.position.y);
        }

        /// <summary>윗가지에 걸린 연료통 모델(섬 생성이 놓은 것).</summary>
        public GameObject Can
        {
            set => _can = value;
        }

        private void OnEnable() => ChoppableLandmarks.Felled += OnFelled;

        private void OnDisable() => ChoppableLandmarks.Felled -= OnFelled;

        private void OnFelled(GameObject tree, float yaw, bool animate)
        {
            // 아침 되감기로 나무가 다시 서고 통이 돌아오면 또 떨어질 수 있게, 한 번 떨어뜨렸는지는 따로 적지 않고 통이 제자리인지만 본다.
            if (tree != gameObject || _riding || _can == null) return;
            if (!FuelCanRelease.IsAtHome(_can)) return;
            _yaw = yaw;
            _toward = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;
            var tip = transform.position + _toward * (_treeHeight + PastTip);
            _landing = new Vector3(tip.x, _groundAt != null ? _groundAt(tip.x, tip.z) : transform.position.y, tip.z);
            if (!animate)
            {
                Land();
                return;
            }
            _pivot = transform.position + Vector3.up * PivotHeight;
            _homePosition = _can.transform.position;
            _homeRotation = _can.transform.rotation;
            _angle = StartAngle;
            _speed = StartSpeed;
            _riding = true;
            ShowFall();
        }

        private void Update()
        {
            if (!_riding) return;
            // 그사이 다른 PC 소식으로 통이 이미 옮겨졌으면 그 자리를 따른다.
            if (_can == null || !FuelCanRelease.IsAtHome(_can))
            {
                _riding = false;
                return;
            }
            float dt = GimmickCutscene.DeltaTime;
            if (_dropTime < 0f)
            {
                // 밑동 축으로 넘어가는 막대: 각가속도 = 3g/(2L)·sin(각).
                float accel = 3f * Gravity / (2f * _treeHeight) * Mathf.Sin(_angle * Mathf.Deg2Rad) * Mathf.Rad2Deg;
                _speed += accel * dt;
                _angle = Mathf.Min(LetGoAngle, _angle + _speed * dt);
                var turn = Quaternion.FromToRotation(Vector3.up, Vector3.up * Mathf.Cos(_angle * Mathf.Deg2Rad) + _toward * Mathf.Sin(_angle * Mathf.Deg2Rad));
                _can.transform.SetPositionAndRotation(_pivot + turn * (_homePosition - _pivot), turn * _homeRotation);
                if (_angle >= LetGoAngle)
                {
                    _letGo = _can.transform.position;
                    _dropTime = 0f;
                }
                return;
            }
            // 가지에서 빠져 꼭대기 쪽 땅으로 떨어진다(수평은 고르게, 높이는 점점 빨리).
            _dropTime += dt;
            float t = Mathf.Clamp01(_dropTime / DropSeconds);
            var at = Vector3.Lerp(_letGo, _landing, t);
            at.y = Mathf.Lerp(_letGo.y, _landing.y, t * t);
            _can.transform.position = at;
            if (t >= 1f) Land();
        }

        // 해결 연출(12-16): 쓰러지는 나무를 옆에서 보고(통이 꼭대기에 실려 넘어감), 통이 떨어진 자리를 본다.
        private void ShowFall()
        {
            var show = GetComponent<GimmickShowcase>();
            if (show == null) return;
            // 쓰러지는 쪽과 직각, 내 생존자가 있는 쪽에서.
            var side = Vector3.Cross(Vector3.up, _toward);
            var viewer = GimmickCutscene.PlayerPosition ?? transform.position - _toward;
            if (Vector3.Dot(side, viewer - transform.position) < 0f) side = -side;
            var basePoint = transform.position;
            var can = _can;
            var fall = new GimmickCutscene.Shot
            {
                // 밑동과 통(꼭대기) 사이 가운데를 따라가 나무 전체가 화면에 들어오게.
                Focus = () => Vector3.Lerp(basePoint, can != null ? can.transform.position : basePoint + Vector3.up * _treeHeight, .5f),
                Distance = _treeHeight * 1.15f,
                Height = _treeHeight * .3f,
                Seconds = FallSeconds() + DropSeconds + .4f,
                Orbit = 6f,
                From = side,
                Caption = "큰 나무가 쓰러져요",
            };
            show.PlaySolved(fall, show.CanShot("연료통이 떨어졌어요", 2.2f));
        }

        // StartAngle에서 LetGoAngle까지 넘어가는 시간(초). Update와 같은 식을 짧게 돌려 잰다.
        private float FallSeconds()
        {
            float angle = StartAngle, speed = StartSpeed, t = 0f;
            const float step = .02f;
            while (angle < LetGoAngle && t < 10f)
            {
                speed += 3f * Gravity / (2f * _treeHeight) * Mathf.Sin(angle * Mathf.Deg2Rad) * Mathf.Rad2Deg * step;
                angle += speed * step;
                t += step;
            }
            return t;
        }

        private void Land()
        {
            _riding = false;
            FuelCanRelease.RestAt(_can, _landing, _yaw + 90f);
        }
    }
}
