using ProjectCE.Core;
using UnityEngine;

namespace ProjectCE.Features.WorldGen
{
    /// <summary>
    /// 기믹 구조물(큰 나무·박치기 바위·늑대 굴)의 카메라 연출(12-16, Core <see cref="GimmickCutscene"/>).
    /// 도입: 내 생존자가 처음 IntroRadius 안에 들어오면 구조물 → 연료통 순서로 보여 준다(이 월드에서 PC마다 한 번, Space로 건너뜀).
    /// 해결: 기믹이 풀린 순간 각 기믹(GreatTreeFuelDrop·RamRockGimmick)이 <see cref="PlaySolved"/>로 장면을 넘기거나,
    /// <see cref="WatchSolved"/>로 정한 기믹 상태(늑대 굴 우두머리)가 바뀌면 통을 보여 준다. 해결 장면은 구조물 둘레 SolvedRange 안에 있는 사람만 본다.
    /// </summary>
    public sealed class GimmickShowcase : MonoBehaviour
    {
        // 해결 장면을 보는 거리(m). 멀리서 다른 일을 하던 사람까지 화면을 뺏지 않는다.
        private const float SolvedRange = 120f;
        // 도입 컷 시간(초).
        // 구조물을 넓게 보여 주는 컷과, 구조물에서 연료통으로 시선을 좁혀 들어가는 컷(12-16: 점점 집중시키듯).
        private const float StructureSeconds = 2.6f, PushSeconds = 3.4f;

        private string _key, _structureCaption, _canCaption;
        private float _introRadius;
        private GameObject _can;
        private Vector3? _viewFrom;
        private float _canDistance = 5f, _canHeight = 2.2f;
        private bool _introDone;
        private float _height = 10f, _width = 6f;

        // 해결을 상태로 보는 경우(늑대 굴): 기믹 상태 키와 글.
        private string _solvedKey, _solvedCaption;

        /// <summary>
        /// key: 도입을 봤는지 적는 이름. introRadius(m) 안에 처음 들어오면 도입을 보여 준다.
        /// viewFrom: 구조물을 볼 쪽(수평, 늑대 굴 입구 쪽 등). null이면 내 생존자 쪽에서.
        /// </summary>
        public void Setup(string key, float introRadius, string structureCaption, string canCaption, Vector3? viewFrom = null)
        {
            _key = key;
            _introRadius = introRadius;
            _structureCaption = structureCaption;
            _canCaption = canCaption;
            _viewFrom = viewFrom;
            var bounds = new Bounds(transform.position, Vector3.zero);
            foreach (var r in GetComponentsInChildren<Renderer>()) bounds.Encapsulate(r.bounds);
            _height = Mathf.Max(2f, bounds.max.y - transform.position.y);
            _width = Mathf.Max(2f, Mathf.Max(bounds.size.x, bounds.size.z));
        }

        /// <summary>연료통을 볼 때 카메라 거리·높이(m). 굴 안처럼 좁은 곳은 입구 밖에서 들여다보게 늘린다.</summary>
        public void SetCanView(float distance, float height)
        {
            _canDistance = distance;
            _canHeight = height;
        }

        // 도입 컷을 직접 짜는 기믹(늑대 굴: 굴 → 우두머리 → 굴 안 연료통). null이면 기본(구조물 → 연료통).
        private System.Func<GimmickShowcase, GimmickCutscene.Shot[]> _introShots;

        /// <summary>도입 컷을 직접 짠다. 연출을 시작할 때 부른다.</summary>
        public void SetIntro(System.Func<GimmickShowcase, GimmickCutscene.Shot[]> shots) => _introShots = shots;

        /// <summary>연료통 모델(없으면 null).</summary>
        public GameObject CanProp => _can;

        /// <summary>도입 연출에 쓰는 글(구조물, 연료통).</summary>
        public string StructureCaption => _structureCaption;
        public string CanCaption => _canCaption;

        /// <summary>구조물 전체를 넓게 보여 주며 조금씩 다가가는 컷.</summary>
        public GimmickCutscene.Shot StructureShot(float seconds)
        {
            System.Func<Vector3> middle = () => transform.position + Vector3.up * (_height * .45f);
            float wide = Mathf.Max(_height, _width) * 1.1f + 6f;
            return new GimmickCutscene.Shot
            {
                Focus = middle,
                Distance = wide,
                DistanceEnd = wide * .85f,
                Height = _height * .25f + 2f,
                Seconds = seconds,
                Orbit = 0f,
                From = _viewFrom,
                Caption = _structureCaption,
            };
        }

        /// <summary>이 기믹의 연료통 모델(섬 생성이 놓은 것).</summary>
        public GameObject Can
        {
            set => _can = value;
        }

        /// <summary>구조물 키(밑동에서 잰, m).</summary>
        public float Height => _height;

        /// <summary>기믹 상태 key가 0이 아닌 값으로 바뀌면(방장이 정한 순간) 통을 보여 준다.</summary>
        public void WatchSolved(string key, string caption)
        {
            _solvedKey = key;
            _solvedCaption = caption;
        }

        private void OnEnable() => GimmickStates.Changed += OnStateChanged;

        private void OnDisable() => GimmickStates.Changed -= OnStateChanged;

        private void OnStateChanged(string key, int value, bool live)
        {
            if (!live || value == 0 || _solvedKey == null || key != _solvedKey) return;
            PlaySolved(CanShot(_solvedCaption, 3.2f));
        }

        /// <summary>내 생존자가 구조물 둘레 range(m) 안에 있는지.</summary>
        public bool Near(float range)
        {
            var p = GimmickCutscene.PlayerPosition;
            if (p == null) return false;
            var d = p.Value - transform.position;
            d.y = 0f;
            return d.sqrMagnitude <= range * range;
        }

        /// <summary>해결 장면. 구조물 가까이 있는 사람만 본다(건너뛸 수 없음).</summary>
        public void PlaySolved(params GimmickCutscene.Shot[] shots)
        {
            if (!Near(SolvedRange)) return;
            GimmickCutscene.Play(false, shots);
        }

        /// <summary>연료통을 비추는 컷(통이 없으면 구조물).</summary>
        public GimmickCutscene.Shot CanShot(string caption, float seconds)
        {
            var can = _can;
            return new GimmickCutscene.Shot
            {
                Focus = () => can != null ? can.transform.position + Vector3.up * .4f : transform.position + Vector3.up * (_height * .5f),
                Distance = _canDistance,
                Height = _canHeight,
                Seconds = seconds,
                Orbit = 8f,
                From = _viewFrom,
                Caption = caption,
            };
        }

        private void Update()
        {
            if (_introDone || _key == null || GimmickCutscene.Playing) return;
            if (!Near(_introRadius)) return;
            _introDone = true;
            // 이미 봤거나 통을 누가 옮겼으면(기믹이 끝남) 보여 주지 않는다.
            if (GimmickCutscene.SeenIntro(_key)) return;
            GimmickCutscene.MarkIntro(_key);
            if (_can != null && !FuelCanRelease.IsAtHome(_can)) return;
            GimmickCutscene.RaiseIntro(_key);
            if (_introShots != null)
            {
                GimmickCutscene.Play(true, _introShots(this));
                return;
            }
            // 1) 구조물 전체를 넓게(조금씩 다가감). 2) 같은 자리에서 이어 연료통 쪽으로 시선을 옮기며 가까이 다가간다.
            // 두 컷 모두 돌지 않아(Orbit 0) 1의 끝 자리가 2의 처음 자리와 같아 끊기지 않는다.
            System.Func<Vector3> middle = () => transform.position + Vector3.up * (_height * .45f);
            float wide = Mathf.Max(_height, _width) * 1.1f + 6f, closer = wide * .85f, high = _height * .25f + 2f;
            var structure = new GimmickCutscene.Shot
            {
                Focus = middle,
                Distance = wide,
                DistanceEnd = closer,
                Height = high,
                Seconds = StructureSeconds,
                Orbit = 0f,
                From = _viewFrom,
                Caption = _structureCaption,
            };
            if (_can == null)
            {
                GimmickCutscene.Play(true, structure);
                return;
            }
            var can = _can;
            var push = new GimmickCutscene.Shot
            {
                Focus = middle,
                FocusEnd = () => can != null ? can.transform.position + Vector3.up * .4f : middle(),
                Distance = closer,
                DistanceEnd = _canDistance,
                Height = high,
                HeightEnd = _canHeight,
                Seconds = PushSeconds,
                Orbit = 0f,
                From = _viewFrom,
                Caption = _canCaption,
            };
            GimmickCutscene.Play(true, structure, push);
        }
    }
}
