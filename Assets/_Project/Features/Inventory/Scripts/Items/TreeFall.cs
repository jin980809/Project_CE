using System.Collections.Generic;
using UnityEngine;

namespace ProjectCE.Features.Inventory
{
    /// <summary>
    /// 다 벤 나무가 쓰러지는 연출과 쓰러진 통나무(12-15). <see cref="ResourceNode"/>가 만든다.
    /// 나무 모델을 그루터기 높이에서 잘라 윗부분을 밑동 축으로 넘어뜨리고, 땅에 닿으면 한두 번 튕긴 뒤 눕는다.
    /// 누운 통나무는 다시 찍을 수 있고, 찍을 때마다 끝(우듬지)부터 한 토막씩 줄어든다.
    /// 메시는 나무가 서 있던 자세 그대로(채집물 root 기준) 두고, 이 오브젝트를 밑동 축으로 돌려 눕힌다.
    /// 충돌체는 붙이지 않는다: 누운 줄기에 걸려 못 지나가거나 떠밀리지 않게(맞아도 아무 일 없음, 12-15 사용자).
    /// </summary>
    internal sealed class TreeFall : MonoBehaviour
    {
        // 처음 기울어진 각도(°)와 속도(°/초). 0이면 넘어가기 시작하지 않는다.
        private const float StartAngle = 2f, StartSpeed = 8f;
        // 땅에 닿을 때 되튀는 비율과, 이보다 느리게 닿으면 멈춘다(°/초).
        private const float Bounce = .25f, RestSpeed = 6f;
        // 누운 줄기가 땅에서 뜨는 높이(m). 줄기 굵기만큼 떠 있어야 땅에 박혀 보이지 않는다.
        private const float Clearance = .2f;
        // 밑동·꼭대기를 잴 때 쓰는 두께(높이 비율·m).
        private const float BaseBand = .15f, TipBand = .15f;

        private Transform _root;
        private TreeStumpBuilder.Part _whole;
        private Mesh _trimmed;
        private Material _chips;
        // root 기준: 위쪽 방향, 잘린 곳·꼭대기 높이, 밑동 축(잘린 단면 가운데), 꼭대기 쪽 줄기 끝(잎 뭉치 가운데).
        private Vector3 _up, _pivot, _tip;
        // root 기준 줄기 가운데 선: 밑동(0)부터 꼭대기(Spine)까지 같은 높이 간격. 휜 야자수도 보이는 줄기를 따라간다.
        // 예전에는 밑동~잎 뭉치를 곧은 선으로 이어서, 휜 줄기에서는 그 선이 줄기에서 몇 m 떨어져 통나무를 가리키지 못했다.
        private Vector3[] _spine;
        private const int Spine = 12;
        private float _base, _top;
        // 월드: 넘어가는 회전축. 이 축으로 +각도만큼 돌리면 꼭대기가 쓰러지는 쪽으로 간다.
        private Vector3 _axis;
        private float _angle, _speed, _restAngle;
        private int _bounces;
        // 남은 길이(1 = 통째, 토막 낼 때마다 줄어든다).
        private float _left = 1f;

        /// <summary>땅에 누웠다. 이때부터 통나무를 찍을 수 있다.</summary>
        public bool Landed { get; private set; }

        /// <summary>밑동에서 통나무 끝까지 수평 거리보다 넉넉한 값(m). 채집물 격자 검색 반경에 쓴다.</summary>
        public float Reach { get; private set; }

        /// <summary>
        /// sources(서 있는 나무의 LOD0 렌더러)를 cutWorldY에서 잘라 윗부분을 yaw(°, 월드) 쪽으로 쓰러뜨린다.
        /// animate가 false면 바로 누운 자세로 둔다(저장 불러오기·늦게 들어온 사람). 모양을 못 만들면 null.
        /// </summary>
        public static TreeFall Create(Transform root, IList<Renderer> sources, float cutWorldY, float yaw, bool animate, Material chips)
        {
            var whole = TreeStumpBuilder.Cut(root, sources, cutWorldY, true);
            if (whole.Mesh == null) return null;
            whole.Mesh.name = root.name + "_Fallen";
            var go = new GameObject("FallenTree");
            go.layer = root.gameObject.layer;
            go.transform.SetParent(root, false);
            var fall = go.AddComponent<TreeFall>();
            fall.Setup(root, whole, yaw, chips);
            if (!animate) fall.Lay();
            return fall;
        }

        private void Setup(Transform root, TreeStumpBuilder.Part whole, float yaw, Material chips)
        {
            _root = root;
            _whole = whole;
            _chips = chips;
            TreeStumpBuilder.Show(gameObject, whole);
            _up = root.InverseTransformDirection(Vector3.up).normalized;

            var vertices = whole.Mesh.vertices;
            _base = float.PositiveInfinity;
            _top = float.NegativeInfinity;
            foreach (var v in vertices)
            {
                float h = Vector3.Dot(v, _up);
                _base = Mathf.Min(_base, h);
                _top = Mathf.Max(_top, h);
            }
            float tipFrom = _top - (_top - _base) * TipBand;
            Vector3 pivotSum = Vector3.zero, tipSum = Vector3.zero;
            int pivotCount = 0, tipCount = 0;
            foreach (var v in vertices)
            {
                float h = Vector3.Dot(v, _up);
                if (h <= _base + BaseBand) { pivotSum += v; pivotCount++; }
                if (h >= tipFrom) { tipSum += v; tipCount++; }
            }
            _pivot = pivotCount > 0 ? pivotSum / pivotCount : _up * _base;
            _tip = tipCount > 0 ? tipSum / tipCount : _up * _top;
            _spine = BuildSpine(whole, vertices);

            var away = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;
            _axis = Vector3.Cross(Vector3.up, away).normalized;
            var pivot = root.TransformPoint(_pivot);
            var tip = root.TransformPoint(_tip);
            Reach = Vector2.Distance(new Vector2(pivot.x, pivot.z), new Vector2(root.position.x, root.position.z))
                + Vector3.Distance(pivot, tip) + 1f;
            _restAngle = RestAngle(pivot, tip);
            _angle = StartAngle;
            _speed = StartSpeed;
            Pose(_angle);
        }

        // 바로 누운 자세로.
        private void Lay()
        {
            _angle = _restAngle;
            _speed = 0f;
            Landed = true;
            Pose(_angle);
        }

        private void Update()
        {
            if (Landed || _root == null) return;
            float dt = Mathf.Min(Time.deltaTime, .05f);
            // 밑동을 축으로 넘어가는 막대: 각가속도 = 3g/(2L)·sin(각). 키 큰 나무일수록 천천히 넘어가기 시작한다.
            float length = Mathf.Max(1f, Vector3.Distance(_root.TransformPoint(_pivot), _root.TransformPoint(_tip)));
            _speed += 1.5f * Physics.gravity.magnitude / length * Mathf.Sin(_angle * Mathf.Deg2Rad) * Mathf.Rad2Deg * dt;
            _angle += _speed * dt;
            if (_angle >= _restAngle)
            {
                _angle = _restAngle;
                if (_bounces == 0) Thud();
                _bounces++;
                _speed = -_speed * Bounce;
                if (_bounces >= 3 || Mathf.Abs(_speed) < RestSpeed)
                {
                    _speed = 0f;
                    Landed = true;
                }
            }
            Pose(_angle);
        }

        // 밑동 축(_pivot)을 제자리에 두고 _axis로 angle°만큼 돌린 자세.
        private void Pose(float angle)
        {
            var turn = Quaternion.AngleAxis(angle, _axis);
            var pivot = _root.TransformPoint(_pivot);
            transform.SetPositionAndRotation(pivot + turn * (_root.position - pivot), turn * _root.rotation);
        }

        // 줄기 위 몇 군데가 땅(+Clearance)에 닿는 각도. 비탈이면 덜 또는 더 넘어간다. 땅을 못 찾으면 거의 수평.
        private float RestAngle(Vector3 pivot, Vector3 tip)
        {
            for (float angle = 20f; angle <= 110f; angle += 1f)
            {
                var turn = Quaternion.AngleAxis(angle, _axis);
                for (int s = 2; s <= Spine; s += 2)
                {
                    var p = pivot + turn * (_root.TransformPoint(_spine[s]) - pivot);
                    if (GroundBelow(p, out float ground) && p.y - ground < Clearance) return angle;
                }
            }
            return 88f;
        }

        // p 아래(위에서 내려 쏴) 가장 높은 땅·바위 높이. 이 나무 자신(그루터기 포함)과
        // 사람·짐승(캐릭터 컨트롤러·물리 몸체)은 건너뛴다: 그 위에 걸쳐 멈추면 공중에 뜬 통나무가 된다.
        private bool GroundBelow(Vector3 p, out float ground)
        {
            ground = float.NegativeInfinity;
            var hits = Physics.RaycastAll(p + Vector3.up * 20f, Vector3.down, 60f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            foreach (var hit in hits)
            {
                if (hit.transform.IsChildOf(_root) || hit.collider is CharacterController || hit.collider.attachedRigidbody != null) continue;
                ground = Mathf.Max(ground, hit.point.y);
            }
            return ground > float.NegativeInfinity;
        }

        // 땅에 처음 닿을 때 줄기를 따라 나뭇조각·흙이 튄다.
        private void Thud()
        {
            for (int i = 1; i <= 3; i++)
                StrikeChips.Burst(PointAt(i / 3f), Vector3.up, _chips, 4, .07f);
        }

        // 줄기(나무껍질 재질) 정점을 높이 띠로 나눠 띠마다 가운데를 잡는다. 정점이 없는 띠는 앞뒤 띠 사이로 채운다.
        private Vector3[] BuildSpine(TreeStumpBuilder.Part whole, Vector3[] vertices)
        {
            var used = new bool[vertices.Length];
            bool any = false;
            for (int sub = 0; sub < whole.Mesh.subMeshCount && sub < whole.Materials.Length; sub++)
            {
                var material = whole.Materials[sub];
                string name = material != null ? material.name.ToLowerInvariant() : "";
                if (!name.Contains("trunk") && !name.Contains("bark")) continue;
                foreach (int i in whole.Mesh.GetTriangles(sub)) used[i] = true;
                any = true;
            }
            var sums = new Vector3[Spine + 1];
            var counts = new int[Spine + 1];
            float span = Mathf.Max(1e-3f, _top - _base);
            for (int i = 0; i < vertices.Length; i++)
            {
                if (any && !used[i]) continue;
                int band = Mathf.Clamp(Mathf.RoundToInt((Vector3.Dot(vertices[i], _up) - _base) / span * Spine), 0, Spine);
                sums[band] += vertices[i];
                counts[band]++;
            }
            var spine = new Vector3[Spine + 1];
            spine[0] = _pivot;
            for (int b = 1; b <= Spine; b++) spine[b] = counts[b] > 0 ? sums[b] / counts[b] : Vector3.positiveInfinity;
            if (float.IsInfinity(spine[Spine].x)) spine[Spine] = _tip;
            // 빈 띠는 앞뒤의 찬 띠 사이로 잇는다.
            for (int b = 1; b < Spine; b++)
            {
                if (!float.IsInfinity(spine[b].x)) continue;
                int next = b + 1;
                while (float.IsInfinity(spine[next].x)) next++;
                spine[b] = Vector3.Lerp(spine[b - 1], spine[next], 1f / (next - b + 1));
            }
            return spine;
        }

        // 밑동(0)에서 꼭대기(1)까지 줄기 위의 점(월드).
        private Vector3 PointAt(float along)
        {
            float f = Mathf.Clamp01(along) * Spine;
            int i = Mathf.Min(Mathf.FloorToInt(f), Spine - 1);
            return transform.TransformPoint(Vector3.Lerp(_spine[i], _spine[i + 1], f - i));
        }

        /// <summary>통나무 줄기(밑동~남은 끝) 위에서 from에 가장 가까운 점.</summary>
        public Vector3 Nearest(Vector3 from)
        {
            const int Steps = 24;
            var best = PointAt(0f);
            float bestDistance = float.PositiveInfinity;
            var a = best;
            for (int s = 1; s <= Steps; s++)
            {
                var b = PointAt(_left * s / Steps);
                var ab = b - a;
                float t = ab.sqrMagnitude > 1e-6f ? Mathf.Clamp01(Vector3.Dot(from - a, ab) / ab.sqrMagnitude) : 0f;
                var p = a + ab * t;
                float d = (p - from).sqrMagnitude;
                if (d < bestDistance)
                {
                    bestDistance = d;
                    best = p;
                }
                a = b;
            }
            return best;
        }

        /// <summary>남은 토막 수가 left일 때 방금 잘려 나간 토막(끝에서 left번째)의 가운데(월드).</summary>
        public Vector3 PiecePoint(int left, int total)
        {
            total = Mathf.Max(1, total);
            return PointAt((left + .5f) / total);
        }

        /// <summary>total 토막 중 left 토막만 남긴다(끝부터 줄어듦). 0이면 사라진다.</summary>
        public void SetPieces(int left, int total)
        {
            if (left <= 0)
            {
                Destroy(gameObject);
                return;
            }
            float keep = Mathf.Clamp01((float)left / Mathf.Max(1, total));
            var part = keep >= .999f ? _whole : TreeStumpBuilder.Trim(_whole, _up, Mathf.Lerp(_base, _top, keep));
            if (part.Mesh == null) return;
            if (_trimmed != null) Destroy(_trimmed);
            _trimmed = part.Mesh != _whole.Mesh ? part.Mesh : null;
            TreeStumpBuilder.Show(gameObject, part);
            _left = keep;
        }

        private void OnDestroy()
        {
            if (_trimmed != null) Destroy(_trimmed);
            if (_whole.Mesh != null) Destroy(_whole.Mesh);
        }
    }
}
