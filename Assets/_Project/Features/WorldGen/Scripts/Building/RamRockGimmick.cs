using System;
using ProjectCE.Core;
using UnityEngine;

namespace ProjectCE.Features.WorldGen
{
    /// <summary>
    /// 멧돼지 서식지 박치기 바위 기믹(GDD 4-1). 통은 바위에서 옆으로 뻗은 마른 가지 끝 새 둥지에 있다.
    /// 바위 앞에 서서 돌진을 부르고 마지막에 비키면 멧돼지가 바위를 들이받는다(사냥 쪽 FieldBoar가 Core <see cref="RamTargets"/>로 알림).
    /// 박을 때마다 바위가 더 크게 흔들리고, 2번째까지는 안 떨어지다가 3번째 50%, 4번째 65%, 5번째 80%, 6번째 95%, 7번째부터 100%로 둥지째 떨어진다.
    /// 통은 멀쩡하고, 둥지가 떨어지는 자리 밑에 있던 사람은 맞아서 다친다(Core <see cref="WorldHazards"/>).
    /// 들이받은 횟수와 떨어졌는지는 방장이 정해 모두에게 맞춘다(Core <see cref="GimmickStates"/>). 활·돌로는 떨어뜨릴 수 없다(둥지에 충돌체가 없음).
    /// </summary>
    public sealed class RamRockGimmick : MonoBehaviour, RamTargets.ITarget
    {
        private const string HitsKey = GimmickKeys.RamRockHits, DroppedKey = GimmickKeys.RamRockDropped;

        // 박은 횟수(1번째부터)마다 둥지가 떨어질 확률(GDD 4-1). 마지막 값 뒤로는 계속 그 값.
        private static readonly float[] DropChance = { 0f, 0f, .5f, .65f, .8f, .95f, 1f };
        // 흔들림: 처음 기울기(°)와 박을 때마다 더하는 기울기, 흔들리는 시간(초)·빠르기.
        private const float ShakeBase = .6f, ShakePerHit = .45f, ShakeSeconds = 1.1f, ShakeSpeed = 26f;
        // 떨어진 둥지가 땅에 부딪히는 둘레(m)와 피해. GDD에 수치가 없어 멧돼지 들이받기(25)보다 조금 약하게 둔다.
        private const float ImpactRadius = 1.6f, ImpactDamage = 20f;
        // 통은 떨어진 둥지 바로 옆에 놓는다(둥지 모델 속에 묻히지 않게).
        private const float CanBeside = .7f;
        private const float Gravity = 9.81f;

        private Transform _nest;
        private Vector3 _nestHomeLocal;
        private Quaternion _nestHomeRotation;
        private GameObject _can;
        // 둥지에 앉은 흰 앵무새(12-17). 둥지가 떨어지면 날아가고, 아침 되감기로 둥지가 다시 걸리면 새로 앉힌다.
        private NestBird _bird;
        private Transform _perch;
        private Func<float, float, float> _groundAt;
        private float _radius = 3f;
        private Quaternion _restRotation;

        // 흔들리는 중: 시작 시각, 세기(°), 축. 아니면 시작 시각 -1.
        private float _shakeAt = -1f, _shakeAngle;
        private Vector3 _shakeAxis;
        private Vector3 _canHomePosition;
        private Quaternion _canHomeRotation;
        private bool _canHomeKnown;

        // 둥지가 떨어지는 중: 속도(m/초), 떨어질 땅 높이.
        private bool _falling;
        private float _fallSpeed, _landY;

        public Vector3 Center => transform.position;
        public float Radius => _radius;

        /// <summary>radius: 들이받히는 바위 밑동 반지름(m). groundAt(x, z): 땅 높이.</summary>
        public void Setup(float radius, Func<float, float, float> groundAt)
        {
            _radius = radius;
            _groundAt = groundAt;
            _restRotation = transform.rotation;
            foreach (var t in GetComponentsInChildren<Transform>(true))
                if (t.name == "Nest")
                {
                    _nest = t;
                    break;
                }
            if (_nest == null) Debug.LogWarning("[RamRock] 프리팹에 Nest가 없습니다. 둥지가 떨어지는 모습 없이 통만 떨어집니다.", this);
            else
            {
                _nestHomeLocal = _nest.localPosition;
                _nestHomeRotation = _nest.localRotation;
                // 둥지 모델(CE_TwigNest)의 Bird_Perch에 새 발을 맞춘다. 없으면 둥지 위에 앉힌다.
                foreach (var t in _nest.GetComponentsInChildren<Transform>(true))
                    if (t.name == "Bird_Perch")
                    {
                        _perch = t;
                        break;
                    }
                if (_perch == null) _perch = _nest;
                if (GimmickStates.Get(DroppedKey) == 0) _bird = NestBird.Perch(_perch, transform.position);
            }
        }

        /// <summary>둥지에 든 연료통 모델(섬 생성이 놓은 것).</summary>
        public GameObject Can
        {
            set
            {
                _can = value;
                if (_can == null) return;
                _canHomePosition = _can.transform.position;
                _canHomeRotation = _can.transform.rotation;
                _canHomeKnown = true;
            }
        }

        private void OnEnable()
        {
            RamTargets.Add(this);
            GimmickStates.Changed += OnChanged;
        }

        private void OnDisable()
        {
            RamTargets.Remove(this);
            GimmickStates.Changed -= OnChanged;
        }

        // 방장(멧돼지가 도는 PC)에서만 온다.
        public void Rammed(Vector3 from, Vector3 heading)
        {
            if (!GimmickStates.Authority) return;
            int hits = GimmickStates.Get(HitsKey) + 1;
            GimmickStates.Set(HitsKey, hits);
            if (GimmickStates.Get(DroppedKey) != 0) return;
            float chance = DropChance[Mathf.Min(hits, DropChance.Length) - 1];
            if (chance > 0f && UnityEngine.Random.value < chance) GimmickStates.Set(DroppedKey, 1);
        }

        private void OnChanged(string key, int value, bool live)
        {
            if (key == HitsKey && live && value > 0) Shake(value);
            else if (key == DroppedKey)
            {
                if (value != 0) Drop(live);
                else PutBack();
            }
        }

        private void Shake(int hits)
        {
            _shakeAt = Time.unscaledTime;
            _shakeAngle = ShakeBase + ShakePerHit * (hits - 1);
            // 들이받은 쪽은 보내지 않으므로 PC마다 같게 횟수로 축을 돌린다.
            _shakeAxis = Quaternion.Euler(0f, hits * 67f, 0f) * Vector3.right;
        }

        private void Update()
        {
            if (_shakeAt >= 0f) Shaking();
            if (_falling) Falling();
        }

        private void Shaking()
        {
            float t = Time.unscaledTime - _shakeAt;
            Quaternion tilt;
            if (t >= ShakeSeconds)
            {
                _shakeAt = -1f;
                tilt = Quaternion.identity;
            }
            else tilt = Quaternion.AngleAxis(Mathf.Sin(t * ShakeSpeed) * _shakeAngle * (1f - t / ShakeSeconds), _shakeAxis);
            transform.rotation = tilt * _restRotation;
            // 아직 걸려 있는 통도 바위와 같이 흔든다(통은 바위 자식이 아님).
            if (_can != null && _canHomeKnown && !_falling && GimmickStates.Get(DroppedKey) == 0 && FuelCanRelease.IsAtHome(_can))
                _can.transform.SetPositionAndRotation(transform.position + tilt * (_canHomePosition - transform.position), tilt * _canHomeRotation);
        }

        private void Drop(bool live)
        {
            if (_nest == null && _can == null) return;
            // 바위가 흔들려도 떨어진 둥지는 따라 움직이지 않게 바위에서 떼어 낸다.
            if (_nest != null) _nest.SetParent(transform.parent, true);
            // 새는 둥지가 떨어질 때 놀라 날아가고, 이미 떨어진 채로 불러온 섬에는 없다.
            if (_bird != null)
            {
                if (live) _bird.FlyOff(transform.position);
                else Destroy(_bird.gameObject);
                _bird = null;
            }
            var from = _nest != null ? _nest.position : _can.transform.position;
            _landY = _groundAt != null ? _groundAt(from.x, from.z) : transform.position.y;
            if (live)
            {
                _falling = true;
                _fallSpeed = 0f;
                ShowDrop();
                return;
            }
            if (_nest != null) _nest.position = new Vector3(from.x, _landY, from.z);
            Land(false);
        }

        // 해결 연출(12-16): 흔들리던 바위에서 둥지가 떨어지는 것을 보고, 떨어진 통을 본다.
        private void ShowDrop()
        {
            var show = GetComponent<GimmickShowcase>();
            if (show == null) return;
            var nest = _nest;
            var can = _can;
            var drop = new GimmickCutscene.Shot
            {
                Focus = () => nest != null ? nest.position : can != null ? can.transform.position : transform.position,
                Distance = 9f,
                Height = 2.5f,
                Seconds = 2.4f,
                Orbit = 6f,
                Caption = "둥지가 떨어졌어요",
            };
            show.PlaySolved(drop, show.CanShot("연료통을 주워 가세요", 2f));
        }

        private void Falling()
        {
            _fallSpeed += Gravity * GimmickCutscene.DeltaTime;
            float step = _fallSpeed * GimmickCutscene.DeltaTime;
            bool carry = _can != null && FuelCanRelease.IsAtHome(_can);
            if (_nest != null)
            {
                var p = _nest.position;
                p.y = Mathf.Max(_landY, p.y - step);
                _nest.position = p;
            }
            if (carry)
            {
                var p = _can.transform.position;
                p.y = Mathf.Max(_landY, p.y - step);
                _can.transform.position = p;
            }
            float y = _nest != null ? _nest.position.y : carry ? _can.transform.position.y : _landY;
            if (y <= _landY + .001f) Land(true);
        }

        private void Land(bool live)
        {
            _falling = false;
            var at = _nest != null ? _nest.position : _can != null ? _can.transform.position : transform.position;
            at.y = _landY;
            if (live) WorldHazards.RaiseImpact(at, ImpactRadius, ImpactDamage);
            if (_can == null) return;
            // 바위에서 먼 쪽으로 조금 비켜 놓는다.
            var away = at - transform.position;
            away.y = 0f;
            away = away.sqrMagnitude > 1e-4f ? away.normalized : Vector3.forward;
            var spot = at + away * CanBeside;
            spot.y = _groundAt != null ? _groundAt(spot.x, spot.z) : at.y;
            FuelCanRelease.RestAt(_can, spot, transform.eulerAngles.y + 90f);
        }

        // 아침 되감기로 둥지가 다시 걸린다. 통은 탈출 쪽 저장본이 처음 자리로 돌린다.
        private void PutBack()
        {
            _falling = false;
            if (_nest == null) return;
            _nest.SetParent(transform, false);
            _nest.localPosition = _nestHomeLocal;
            _nest.localRotation = _nestHomeRotation;
            if (_bird == null) _bird = NestBird.Perch(_perch, transform.position);
        }
    }
}
