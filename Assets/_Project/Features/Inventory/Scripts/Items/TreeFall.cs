using System.Collections.Generic;
using ProjectCE.Core;
using UnityEngine;

namespace ProjectCE.Features.Inventory
{
    /// <summary>
    /// 다 벤 나무가 쓰러지는 연출과 쓰러진 통나무(12-15). <see cref="ResourceNode"/>가 만든다.
    /// 나무 모델을 그루터기 높이에서 잘라 윗부분을 밑동 축으로 넘어뜨리고, 땅에 닿으면 한두 번 튕긴 뒤 눕는다.
    /// 누운 통나무는 다시 찍을 수 있다. 첫 번째에는 잎이 모두 떨어지고, 그다음부터 찍을 때마다 줄기가 끝부터 한 토막씩 줄어든다(12-15 사용자).
    /// 가지가 있는 나무(참나무·판다누스)는 두 번째에 가지가 모두 떨어지고, 세 번째부터 줄기를 자른다(12-17 사용자).
    /// 메시는 나무가 서 있던 자세 그대로(채집물 root 기준) 두고, 이 오브젝트를 밑동 축으로 돌려 눕힌다.
    /// 누운 줄기에는 줄기 가운데 선을 따라 캡슐 충돌체를 이어 붙인다(12-16 사용자: 통나무를 그냥 뚫고 지나가는 것이 어색함).
    /// 가지가 있는 나무는 땅에서 올라온 줄기에만 붙인다(12-17 사용자). 가지는 지나간다.
    /// 잎은 지나가고, 넘어가는 동안에는 꺼 두었다가(사람을 떠밀거나 가두지 않게) 땅에 누우면 켠다. 토막 날 때마다 남은 길이에 맞춘다.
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
        // 잎을 쳐 낸 줄기. 처음 찍을 때 만든다.
        private TreeStumpBuilder.Part _trunk;
        // 가지까지 쳐 낸 줄기. 두 번째 찍을 때 만든다.
        private TreeStumpBuilder.Part _stemsOnly;
        private Mesh _trimmed;
        // 줄기에 붙은 가지가 따로 있는 나무인지, 그 가지를 이미 쳐 냈는지.
        private bool _oak, _branched, _branchesCut;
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
        // 휘어진 줄기가 누우면서 줄기 축으로 구르는 각도(°)와, 구르지 않는 거의 곧은 줄기의 휜 정도(m).
        private float _restRoll;
        private const float StraightBend = .15f;
        private int _bounces;
        // 줄기 맨 끝은 잎에 가려 있던 뚫린 관이라, 잎을 친 뒤에는 이만큼만 남겨 단면을 막는다(줄기 길이 비율).
        private const float TrunkTrim = .97f;
        // 줄기 꼭대기 높이와, 그 자리(밑동 0 ~ 잎 끝 1). 잎은 줄기보다 높이 솟아 있어 따로 잰다.
        private float _trunkTop, _trunkEnd = 1f;
        // 남은 줄기 끝의 자리(밑동 0 ~ 잎 끝 1). 토막 낼 때마다 줄어든다.
        private float _left = 1f;
        // 띠마다 줄기 반지름(root 기준, 가운데 선에서 껍질까지 평균)과 띠 사이마다 하나씩 놓는 캡슐 충돌체.
        private float[] _radii;
        // 충돌체가 따라가는 줄기들(키 큰 순서). 가지가 없는 나무는 _spine 하나이고, 가지가 있으면 가지를 뺀 줄기마다 따로 잰다.
        private readonly List<Stem> _stems = new List<Stem>();

        // 줄기 하나: 밑동(Base)~꼭대기(Top)를 같은 높이 간격으로 나눈 가운데 선과 반지름(root 기준).
        private sealed class Stem
        {
            public Vector3[] Line;
            public float[] Radii;
            public float Base, Top;
        }
        private CapsuleCollider[] _logColliders;
        // 껍질 평균보다 조금 가늘게 잡아 옆을 스칠 때 허공에 걸리지 않게 한다. 너무 가는 줄기도 이보다는 굵게(m).
        private const float LogRadiusScale = .9f, MinLogRadius = .08f;
        // 땅에 닿기 이만큼(°) 전부터 누울 자리의 사람을 밀어낸다. 몸과 줄기 사이에 남길 틈(m), 찾을 때 더 넓게 볼 거리(m), 미는 빠르기(m/초).
        private const float PushAngle = 30f, PushGap = .05f, PushMargin = .8f, MinPushSpeed = 2f, MaxPushSpeed = 8f;
        // 누운 자세의 밑동 축(월드)과 회전. 밀어낼 자리를 미리 안다.
        private Vector3 _restPivot;
        private Quaternion _restTurn = Quaternion.identity;
        private static readonly Collider[] _pushHits = new Collider[16];
        private static readonly List<CharacterController> _pushed = new List<CharacterController>();

        /// <summary>땅에 누웠다. 이때부터 통나무를 찍을 수 있다.</summary>
        public bool Landed { get; private set; }

        /// <summary>밑동에서 통나무 끝까지 수평 거리보다 넉넉한 값(m). 채집물 격자 검색 반경에 쓴다.</summary>
        public float Reach { get; private set; }

        /// <summary>쓰러지기 전에 꼭대기(잎)가 있던 자리(월드).</summary>
        public Vector3 Crown { get; private set; }

        /// <summary>
        /// sources(서 있는 나무의 LOD0 렌더러)를 cutWorldY에서 잘라 윗부분을 yaw(°, 월드) 쪽으로 쓰러뜨린다.
        /// 찍어서 파인 모양을 넘기면(intact = 파이기 전 렌더러) 벤 자국이 통나무 밑동에 그대로 남는다.
        /// animate가 false면 바로 누운 자세로 둔다(저장 불러오기·늦게 들어온 사람). 모양을 못 만들면 null.
        /// </summary>
        public static TreeFall Create(Transform root, IList<Renderer> sources, float cutWorldY, float yaw, bool animate, Material chips, IList<Renderer> intact = null)
        {
            var whole = TreeStumpBuilder.Cut(root, sources, cutWorldY, true, TreeStumpBuilder.Wood(sources), intact);
            if (whole.Mesh == null) return null;
            whole.Mesh.name = root.name + "_Fallen";
            whole.Materials = TreeStumpBuilder.Still(whole.Materials);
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
            _oak = root.name.IndexOf("oak", System.StringComparison.OrdinalIgnoreCase) >= 0;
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
            _left = _trunkEnd;
            var stems = TreeStumpBuilder.Stems(whole, _up, out _branched);
            // 가지까지 평균 내면 충돌체가 반지름 1m 넘게 부풀고 줄기에서도 벗어난다.
            if (_branched)
                foreach (var points in stems)
                    if (Measure(points) is Stem stem) _stems.Add(stem);
            if (_stems.Count == 0)
            {
                _branched = false;
                _stems.Add(new Stem { Line = _spine, Radii = _radii, Base = _base, Top = _top });
            }
            BuildColliders();

            var away = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;
            _axis = Vector3.Cross(Vector3.up, away).normalized;
            var pivot = root.TransformPoint(_pivot);
            var tip = root.TransformPoint(_tip);
            Crown = tip;
            Reach = Vector2.Distance(new Vector2(pivot.x, pivot.z), new Vector2(root.position.x, root.position.z))
                + Vector3.Distance(pivot, tip) + 1f;
            FindRest(pivot);
            _restPivot = pivot;
            _restTurn = Turn(pivot, _restAngle, _restRoll);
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
            SetSolid(true);
        }

        private void Update()
        {
            if (Landed || _root == null) return;
            // 기믹 카메라 연출로 시간이 멈춰 있어도 쓰러지는 모습은 보여 준다(Core GimmickCutscene, 12-16).
            float dt = Mathf.Min(GimmickCutscene.DeltaTime, .05f);
            // 밑동을 축으로 넘어가는 막대: 각가속도 = 3g/(2L)·sin(각). 키 큰 나무일수록 천천히 넘어가기 시작한다.
            float length = Mathf.Max(1f, Vector3.Distance(_root.TransformPoint(_pivot), _root.TransformPoint(_tip)));
            _speed += 1.5f * Physics.gravity.magnitude / length * Mathf.Sin(_angle * Mathf.Deg2Rad) * Mathf.Rad2Deg * dt;
            _angle += _speed * dt;
            if (_bounces == 0 && _restAngle - _angle < PushAngle) PushAway(dt);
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
                    SetSolid(true);
                }
            }
            Pose(_angle);
        }

        // 밑동 축(_pivot)을 제자리에 두고 _axis로 angle°만큼 돌린 자세.
        private void Pose(float angle)
        {
            var pivot = _root.TransformPoint(_pivot);
            var turn = Turn(pivot, angle, _restRoll * Mathf.SmoothStep(0f, 1f, angle / Mathf.Max(1f, _restAngle)));
            transform.SetPositionAndRotation(pivot + turn * (_root.position - pivot), turn * _root.rotation);
        }

        // 넘어간 뒤 줄기 축(밑동~줄기 끝)으로 roll°만큼 더 구른 회전.
        private Quaternion Turn(Vector3 pivot, float angle, float roll)
        {
            var turn = Quaternion.AngleAxis(angle, _axis);
            if (Mathf.Approximately(roll, 0f)) return turn;
            return Quaternion.AngleAxis(roll, turn * (TrunkPoint(1f) - pivot)) * turn;
        }

        // 서 있던 자세에서 줄기 위의 점(월드). 밑동 0 ~ 줄기 끝 1. 잎은 줄기보다 멀리 뻗어 있어 세지 않는다:
        // 잎 끝이 땅에 닿았다고 멈추면 잎을 친 뒤 통나무가 떠 있다.
        private Vector3 TrunkPoint(float along)
        {
            float f = Mathf.Clamp01(along) * _trunkEnd * Spine;
            int i = Mathf.Min(Mathf.FloorToInt(f), Spine - 1);
            return _root.TransformPoint(Vector3.Lerp(_spine[i], _spine[i + 1], f - i));
        }

        // 줄기 위 몇 군데가 땅(+Clearance)에 닿는 각도를 찾는다. 비탈이면 덜 또는 더 넘어간다. 땅을 못 찾으면 거의 수평.
        // 휘어진 줄기는 굽은 쪽이 옆으로 가게 굴려서, 활처럼 가운데가 떠 있지 않게 한다(12-15 사용자).
        private void FindRest(Vector3 pivot)
        {
            const int Points = 8;
            var points = new Vector3[Points + 1];
            for (int s = 0; s <= Points; s++) points[s] = TrunkPoint((float)s / Points) - pivot;
            var chord = points[Points];
            var bend = Vector3.zero;
            foreach (var p in points)
            {
                var off = Vector3.ProjectOnPlane(p, chord);
                if (off.sqrMagnitude > bend.sqrMagnitude) bend = off;
            }
            _restAngle = 88f;
            _restRoll = RollFlat(chord, bend, _restAngle);
            for (float angle = 20f; angle <= 140f; angle += 1f)
            {
                float roll = RollFlat(chord, bend, angle);
                var turn = Turn(pivot, angle, roll);
                for (int s = 2; s <= Points; s++)
                {
                    var p = pivot + turn * points[s];
                    if (!GroundBelow(_root, p + Vector3.up * 20f, out float ground) || p.y - ground >= Clearance) continue;
                    _restAngle = angle;
                    _restRoll = roll;
                    return;
                }
            }
        }

        // angle°만큼 넘어간 줄기에서 굽은 쪽(bend)이 수평이 되게 줄기 축으로 굴릴 각도(°). 왼쪽·오른쪽 중 가까운 쪽으로 구른다.
        private float RollFlat(Vector3 chord, Vector3 bend, float angle)
        {
            if (bend.magnitude < StraightBend) return 0f;
            var turn = Quaternion.AngleAxis(angle, _axis);
            var along = turn * chord;
            var side = Vector3.Cross(Vector3.up, along);
            // 줄기가 거의 서 있으면 수평인 쪽이 정해지지 않는다.
            if (side.sqrMagnitude < 1e-3f * chord.sqrMagnitude) return 0f;
            var bent = turn * bend;
            if (Vector3.Dot(bent, side) < 0f) side = -side;
            return Vector3.SignedAngle(bent, side, along);
        }

        // p 아래 땅 높이. 나무·바위(Obstacle)는 땅으로 보지 않는다: 옆의 기운 야자수 줄기에 걸리면 통나무가 공중에 떠서 멈췄다(12-15 사용자).
        // 자신(self, 그루터기 포함)과 사람·짐승(캐릭터 컨트롤러·물리 몸체)도 건너뛴다. 섬 지형(Ground)이 없는 시험 씬에서만 다른 바닥을 쓴다.
        internal static bool GroundBelow(Transform self, Vector3 p, out float ground)
        {
            if (Physics.Raycast(p, Vector3.down, out var land, 60f, 1 << WorldLayers.Ground, QueryTriggerInteraction.Ignore))
            {
                ground = land.point.y;
                return true;
            }
            ground = float.NegativeInfinity;
            int floors = Physics.DefaultRaycastLayers & ~((1 << WorldLayers.Obstacle) | (1 << WorldLayers.Carried));
            foreach (var hit in Physics.RaycastAll(p, Vector3.down, 60f, floors, QueryTriggerInteraction.Ignore))
            {
                if (hit.transform.IsChildOf(self) || hit.collider is CharacterController || hit.collider.attachedRigidbody != null) continue;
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
                if (!TreeStumpBuilder.IsTrunk(whole.Materials[sub])) continue;
                foreach (int i in whole.Mesh.GetTriangles(sub)) used[i] = true;
                any = true;
            }
            var sums = new Vector3[Spine + 1];
            var counts = new int[Spine + 1];
            float span = Mathf.Max(1e-3f, _top - _base);
            _trunkTop = _base;
            for (int i = 0; i < vertices.Length; i++)
            {
                if (any && !used[i]) continue;
                float h = Vector3.Dot(vertices[i], _up);
                _trunkTop = Mathf.Max(_trunkTop, h);
                int band = Mathf.Clamp(Mathf.RoundToInt((h - _base) / span * Spine), 0, Spine);
                sums[band] += vertices[i];
                counts[band]++;
            }
            _trunkEnd = Mathf.Clamp01((_trunkTop - _base) / span);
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
            _radii = BuildRadii(vertices, used, any, spine, span);
            return spine;
        }

        // 띠마다 줄기 정점이 가운데 선에서 떨어진 평균 거리(서 있던 자세에서 수평으로 잼). 정점이 없는 띠는 가까운 띠 값을 쓴다.
        private float[] BuildRadii(Vector3[] vertices, bool[] used, bool any, Vector3[] spine, float span)
        {
            var sums = new float[Spine + 1];
            var counts = new int[Spine + 1];
            for (int i = 0; i < vertices.Length; i++)
            {
                if (any && !used[i]) continue;
                float h = Vector3.Dot(vertices[i], _up);
                if (h > _trunkTop) continue;
                int band = Mathf.Clamp(Mathf.RoundToInt((h - _base) / span * Spine), 0, Spine);
                sums[band] += Vector3.ProjectOnPlane(vertices[i] - spine[band], _up).magnitude;
                counts[band]++;
            }
            var radii = new float[Spine + 1];
            float last = -1f;
            for (int b = 0; b <= Spine; b++)
                radii[b] = counts[b] > 0 ? last = sums[b] / counts[b] : last;
            // 앞쪽에 빈 띠가 있으면 처음 찬 띠 값으로 채운다.
            float first = System.Array.Find(radii, r => r > 0f);
            for (int b = 0; b <= Spine; b++)
                if (radii[b] <= 0f) radii[b] = first > 0f ? first : MinLogRadius;
            return radii;
        }

        // 줄기 하나의 정점들에서 가운데 선과 반지름을 잰다. 너무 짧으면 null.
        private Stem Measure(List<Vector3> points)
        {
            float bottom = float.PositiveInfinity, top = float.NegativeInfinity;
            foreach (var p in points)
            {
                float h = Vector3.Dot(p, _up);
                bottom = Mathf.Min(bottom, h);
                top = Mathf.Max(top, h);
            }
            float span = top - bottom;
            if (span < .5f) return null;
            var sums = new Vector3[Spine + 1];
            var counts = new int[Spine + 1];
            int Band(Vector3 p) => Mathf.Clamp(Mathf.RoundToInt((Vector3.Dot(p, _up) - bottom) / span * Spine), 0, Spine);
            foreach (var p in points)
            {
                int band = Band(p);
                sums[band] += p;
                counts[band]++;
            }
            var spine = new Vector3[Spine + 1];
            var radii = new float[Spine + 1];
            for (int b = 0; b <= Spine; b++)
                if (counts[b] > 0) spine[b] = sums[b] / counts[b];
            foreach (var p in points)
            {
                int band = Band(p);
                radii[band] += Vector3.ProjectOnPlane(p - spine[band], _up).magnitude / counts[band];
            }
            // 빈 띠는 앞뒤의 찬 띠 사이로 잇는다.
            for (int b = 1; b < Spine; b++)
            {
                if (counts[b] > 0) continue;
                int next = b + 1;
                while (counts[next] == 0) next++;
                float t = 1f / (next - b + 1);
                spine[b] = Vector3.Lerp(spine[b - 1], spine[next], t);
                radii[b] = Mathf.Lerp(radii[b - 1], radii[next], t);
            }
            return new Stem { Line = spine, Radii = radii, Base = bottom, Top = top };
        }

        // 줄기마다, 띠 사이마다 캡슐 하나. 넘어가는 동안에는 꺼 둔다.
        private void BuildColliders()
        {
            _logColliders = new CapsuleCollider[Spine * _stems.Count];
            for (int i = 0; i < _logColliders.Length; i++)
            {
                var holder = new GameObject("LogCollider") { layer = gameObject.layer };
                holder.transform.SetParent(transform, false);
                var capsule = holder.AddComponent<CapsuleCollider>();
                capsule.direction = 1;
                capsule.enabled = false;
                _logColliders[i] = capsule;
            }
            FitColliders();
        }

        // 남은 줄기(밑동 ~ _left)를 따라 캡슐을 놓는다. 잘려 나간 띠의 캡슐은 끈다.
        private void FitColliders()
        {
            if (_logColliders == null) return;
            for (int s = 0; s < _stems.Count; s++) FitColliders(_stems[s], s * Spine);
        }

        private void FitColliders(Stem stem, int first)
        {
            float end = OnStem(stem, _left) * Spine;
            for (int i = 0; i < Spine; i++)
            {
                var capsule = _logColliders[first + i];
                float to = Mathf.Min(i + 1f, end) - i;
                var a = stem.Line[i];
                var b = Vector3.Lerp(stem.Line[i], stem.Line[i + 1], Mathf.Max(0f, to));
                var segment = b - a;
                float length = segment.magnitude;
                if (to <= .05f || length < 1e-3f)
                {
                    capsule.gameObject.SetActive(false);
                    continue;
                }
                float radius = Mathf.Max(MinLogRadius, (stem.Radii[i] + stem.Radii[i + 1]) * .5f * LogRadiusScale);
                capsule.transform.localPosition = (a + b) * .5f;
                capsule.transform.localRotation = Quaternion.FromToRotation(Vector3.up, segment / length);
                capsule.radius = radius;
                // 이웃 캡슐과 둥근 끝이 겹쳐 이음매에 틈이 없게 한다.
                capsule.height = length + radius * 2f;
                capsule.enabled = Landed;
                capsule.gameObject.SetActive(true);
            }
        }

        // 누운 자리에 서 있는 사람을 줄기에 맞기 직전에 옆으로 밀어낸다(12-16 사용자).
        // 그대로 두면 땅에 닿아 충돌체가 켜지는 순간 몸이 줄기 밖으로 튕겨 나가 순간이동한 것처럼 보였다.
        // 사람 몸(CharacterController)은 PC마다 자기 사람 하나뿐이라, 각 PC가 자기 사람만 민다.
        private void PushAway(float dt)
        {
            if (_logColliders == null || dt <= 0f) return;
            // 땅에 닿을 때까지 남은 시간(초). 그 안에 다 비키게 빠르기를 정한다.
            float timeLeft = Mathf.Max(dt, (_restAngle - _angle) / Mathf.Max(_speed, 1f));
            float scale = transform.lossyScale.x;
            _pushed.Clear();
            foreach (var capsule in _logColliders)
            {
                if (!capsule.gameObject.activeSelf) continue;
                RestSegment(capsule, out var a, out var b);
                float radius = capsule.radius * scale;
                int count = Physics.OverlapCapsuleNonAlloc(a, b, radius + PushMargin, _pushHits, Physics.AllLayers, QueryTriggerInteraction.Ignore);
                for (int i = 0; i < count; i++)
                    if (_pushHits[i] is CharacterController body && body.enabled && !_pushed.Contains(body)) _pushed.Add(body);
            }
            foreach (var body in _pushed)
            {
                var center = body.transform.TransformPoint(body.center);
                float bodyRadius = body.radius * Mathf.Max(body.transform.lossyScale.x, body.transform.lossyScale.z);
                float feet = center.y - body.height * .5f * body.transform.lossyScale.y;
                // 가장 많이 겹치는 줄기 구간에서 수평으로 비킬 방향과 거리.
                float need = 0f;
                var away = Vector3.zero;
                foreach (var capsule in _logColliders)
                {
                    if (!capsule.gameObject.activeSelf) continue;
                    RestSegment(capsule, out var a, out var b);
                    float radius = capsule.radius * scale;
                    var ab = b - a;
                    float t = ab.sqrMagnitude > 1e-6f ? Mathf.Clamp01(Vector3.Dot(center - a, ab) / ab.sqrMagnitude) : 0f;
                    var closest = a + ab * t;
                    // 줄기 위쪽보다 높은 곳(바위 위 등)에 서 있으면 맞지 않는다.
                    if (feet > closest.y + radius) continue;
                    var off = Vector3.ProjectOnPlane(center - closest, Vector3.up);
                    float distance = off.magnitude;
                    float overlap = radius + bodyRadius + PushGap - distance;
                    if (overlap <= need) continue;
                    need = overlap;
                    // 줄기 한가운데 서 있으면 줄기에 수직인 쪽 중 넘어오는 방향의 옆으로 비킨다.
                    away = distance > 1e-3f ? off / distance : Vector3.Cross(Vector3.up, ab).normalized;
                }
                if (need <= 0f || away.sqrMagnitude < .5f) continue;
                float speed = Mathf.Clamp(need / timeLeft, MinPushSpeed, MaxPushSpeed);
                body.Move(away * Mathf.Min(need, speed * dt));
            }
        }

        // 누운 자세에서 이 캡슐의 양 끝 가운데(월드). 둥근 끝은 뺀다.
        private void RestSegment(CapsuleCollider capsule, out Vector3 a, out Vector3 b)
        {
            var local = capsule.transform;
            float half = Mathf.Max(0f, capsule.height * .5f - capsule.radius);
            var axis = local.localRotation * Vector3.up * half;
            a = RestPoint(local.localPosition - axis);
            b = RestPoint(local.localPosition + axis);
        }

        // 이 오브젝트 기준 점(= 서 있던 나무 root 기준)이 누운 자세에서 있을 자리(월드).
        private Vector3 RestPoint(Vector3 local) => _restPivot + _restTurn * (_root.TransformPoint(local) - _restPivot);

        // 가장 큰 줄기의 끝 자리(밑동 0 ~ 잎 끝 1).
        private float StemEnd => Mathf.Clamp01((_stems[0].Top - _base) / Mathf.Max(1e-3f, _top - _base));

        private void SetSolid(bool solid)
        {
            if (_logColliders == null) return;
            foreach (var capsule in _logColliders) capsule.enabled = solid;
        }

        // 나무 전체(밑동 0 ~ 잎 끝 1)로 잰 자리를 그 줄기만의 비율(0~1)로 바꾼다.
        private float OnStem(Stem stem, float along) =>
            Mathf.Clamp01((_base + along * (_top - _base) - stem.Base) / Mathf.Max(1e-3f, stem.Top - stem.Base));

        // 밑동(0)에서 꼭대기(1)까지 줄기 위의 점(월드). 가지를 쳐 낸 뒤에는 남아 있는 큰 줄기 위의 점.
        private Vector3 PointAt(float along)
        {
            var line = _branchesCut ? _stems[0].Line : _spine;
            float f = (_branchesCut ? OnStem(_stems[0], along) : Mathf.Clamp01(along)) * Spine;
            int i = Mathf.Min(Mathf.FloorToInt(f), Spine - 1);
            return transform.TransformPoint(Vector3.Lerp(line[i], line[i + 1], f - i));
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

        /// <summary>
        /// 남은 횟수가 left일 때 방금 떨어진 것의 자리(월드). 첫 번째(left = total - 1)는 잎이 있던 줄기 끝, 그다음은 잘린 토막의 가운데.
        /// 가지가 있는 나무의 두 번째는 가지가 붙어 있던 줄기 윗부분.
        /// </summary>
        public Vector3 PiecePoint(int left, int total)
        {
            if (_branched && left < total - 1)
                return PointAt((left == total - 2 ? .7f : (left + .5f) / Mathf.Max(1, total - 2)) * StemEnd);
            int cuts = Mathf.Max(1, total - 1);
            return PointAt(Mathf.Min(1f, (left + .5f) / cuts) * _trunkEnd);
        }

        /// <summary>
        /// total번 중 left번 남은 모양으로 맞춘다. 첫 번째에 잎이 모두 떨어지고(줄기는 그대로), 나머지 total - 1번에 줄기가 끝부터
        /// 같은 길이로 줄어든다. 가지가 있는 나무는 두 번째에 가지가 모두 떨어지고 나머지 total - 2번에 줄기가 줄어든다(나오는 목재 수는 같음). 0이면 사라진다. 저장 불러오기·다른 PC에서 한꺼번에 줄어든 것도 이것 하나로 맞춘다.
        /// </summary>
        public void SetPieces(int left, int total)
        {
            if (left <= 0)
            {
                Destroy(gameObject);
                return;
            }
            float keep = 1f;
            var part = _whole;
            if (left < total)
            {
                if (_trunk.Mesh == null)
                {
                    _trunk = TreeStumpBuilder.TrunkOnly(_whole, _up);
                    if (_oak && _trunk.Mesh != null) TreeStumpBuilder.PruneOakTwigs(_trunk.Mesh);
                }
                // 줄기 재질을 못 알아보는 나무는 예전처럼 통째로 토막 낸다.
                var log = _trunk.Mesh != null ? _trunk : _whole;
                bool cutBranches = _branched && _trunk.Mesh != null && left < total - 1;
                if (cutBranches)
                {
                    if (_stemsOnly.Mesh == null) _stemsOnly = TreeStumpBuilder.WithoutBranches(_trunk, _up);
                    log = _stemsOnly;
                }
                _branchesCut = cutBranches;
                keep = Mathf.Clamp01((float)left / Mathf.Max(1, total - (cutBranches ? 2 : 1)));
                float end = cutBranches ? _stems[0].Top : _trunkTop;
                // 참나무 첫 타격은 잎과 잔가지만 쳐 낸다. 끝을 자르면 가는 가지마다 잘린 단면이 드러난다.
                part = _oak && left == total - 1 && _trunk.Mesh != null
                    ? _trunk
                    : TreeStumpBuilder.Trim(log, _up, Mathf.Lerp(_base, end, keep * TrunkTrim), CutMaterials.Wood(log.Materials));
            }
            if (part.Mesh == null) return;
            if (_trimmed != null) Destroy(_trimmed);
            _trimmed = part.Mesh != _whole.Mesh && part.Mesh != _trunk.Mesh ? part.Mesh : null;
            TreeStumpBuilder.Show(gameObject, part);
            _left = keep * (_branchesCut ? StemEnd : _trunkEnd);
            FitColliders();
        }

        private void OnDestroy()
        {
            if (_trimmed != null) Destroy(_trimmed);
            if (_trunk.Mesh != null) Destroy(_trunk.Mesh);
            if (_stemsOnly.Mesh != null) Destroy(_stemsOnly.Mesh);
            if (_whole.Mesh != null) Destroy(_whole.Mesh);
        }
    }
}
