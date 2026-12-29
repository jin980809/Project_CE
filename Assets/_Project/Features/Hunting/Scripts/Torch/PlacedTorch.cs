using System.Collections.Generic;
using ProjectCE.Core;
using ProjectCE.Features.Inventory;
using UnityEngine;

namespace ProjectCE.Features.Hunting
{
    /// <summary>
    /// 땅에 세우거나 벽에 걸어 둔 횃불(12-14 사용자 요청). 자루 끝이 땅에 박힌 채 손에 든 것과 같은 불(FireSource)로 탄다.
    /// - 남은 시간을 이어서 타고, 다 타면 사라진다. 우클릭을 길게 눌러 뽑으면 남은 시간이 손에 든 횃불로 이어진다(IslandField.Torch).
    /// - 벽에 건 것은 회전이 바깥으로 기울어 있을 뿐 나머지는 같다. 그래서 저장·멀티 메시지에 따로 적지 않는다.
    /// - 꽂힌 나무·바위·구조물이 없어지면 남은 시간 그대로 아이템으로 떨어진다(12-28 사용자). PC마다 하나씩 생기지 않게 방장만 떨어뜨린다.
    /// - 꽂힌 땅을 파면 파인 바닥에 다시 꽂힌다. 이것은 각 PC가 스스로 판단한다.
    /// - 충돌체는 없다: 가늘어서 걸리면 답답하고, 뽑기는 거리와 몸이 보는 쪽으로 정한다.
    /// - 로컬 멀티는 LocalTorchSync가 All을 훑어 새것·뽑은 것을 알린다. 타는 시간은 각 PC가 센다.
    /// </summary>
    public sealed class PlacedTorch : MonoBehaviour
    {
        // 손잡이(원점)가 오는 높이(m). 모델의 자루 끝이 원점에서 .16m 아래라, 이 높이면 끝이 6cm쯤 땅에 묻힌다.
        const float GripHeight = .1f;
        // 손으로 꽂은 것처럼 조금 기울인다(도).
        const float Lean = 6f;
        // 받치는 면을 살피는 간격, 없어졌다고 보기까지, 불러오는 중이라 아직 한 번도 못 찾았을 때 기다리는 시간(초).
        // 한 번 못 찾으면 SupportRetry마다 다시 본다(바위가 깨져 모양이 바뀌는 순간을 잘못 보지 않으면서, 허공에 오래 떠 있지 않게).
        const float SupportEvery = .5f, SupportRetry = .15f, SupportGone = .3f, SupportWait = 10f;

        /// <summary>멀티 참가자인지(IslandField가 넣는다). 참가자는 아이템으로 떨어뜨리지 않고 방장이 치워 주기를 기다린다.</summary>
        internal static System.Func<bool> Following;

        float nextSupport, unsupported;
        // onEarth: 마지막으로 꽂혀 있던 것이 땅이었는지.
        bool supported, onEarth;
        // 꽂힌 나무·바위. 움직이거나 모양이 변하지 않으므로 남아 있는지만 보면 된다(매번 모델을 재지 않으려고).
        Collider holder;

        static readonly List<PlacedTorch> all = new List<PlacedTorch>();
        public static IReadOnlyList<PlacedTorch> All => all;
        static Material paint;

        // 비바람을 막는 지붕·벽을 보기 시작하는 높이(m). 벽에 건 것은 이미 높이 있어 그 자리에서 본다.
        internal const float RoofFrom = 1.6f, WallFrom = 1.3f;
        const float HungRoofFrom = .3f, HungOut = .25f;

        readonly FireWeather weather = new FireWeather();
        FireSource fire;
        TorchVisual visual;

        /// <summary>로컬 멀티 번호. 0이면 아직 알리지 않은 새 횃불.</summary>
        public long NetId { get; set; }

        /// <summary>불이 붙어 있는지. 쉼터 밖에서 폭풍우를 맞는 동안은 꺼져 있고, 그치면 다시 붙는다.</summary>
        public bool Lit => fire.Burning;

        /// <summary>남은 시간(초).</summary>
        public float Left => fire.Fuel;

        /// <summary>다 타서 사라졌다(뽑은 것이 아님). 없어진 뒤에도 읽는다.</summary>
        public bool BurnedOut { get; private set; }

        /// <summary>테두리를 두를 자루(불꽃에는 두르지 않음).</summary>
        public GameObject Body => visual.Stick.gameObject;

        /// <summary>벽에 걸었는지(땅에 세운 것은 똑바로 서 있다).</summary>
        public bool OnWall => IsWall(transform.rotation);

        /// <summary>벽 바깥쪽(수평).</summary>
        public Vector3 Out => Outward(transform.rotation);

        internal static bool IsWall(Quaternion rotation) => (rotation * Vector3.up).y < .985f;

        static Vector3 Outward(Quaternion rotation)
        {
            var up = rotation * Vector3.up;
            up.y = 0;
            return up.normalized;
        }

        /// <summary>그 자리에 꽂을 바닥·벽이 있는지. 움직이는 것은 치지 않는다(SurfaceProbe).</summary>
        internal static bool TrySupport(Vector3 position, Quaternion rotation, out SurfaceProbe.Hit support)
        {
            var away = IsWall(rotation) ? Outward(rotation) : Vector3.up;
            return SurfaceProbe.Cast(position, new Ray(position + away * .15f, -away), .4f, out support);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetRegistry()
        {
            all.Clear();
            Following = null;
        }

        /// <summary>횃불을 세운다. left는 남은 시간(초).</summary>
        public static PlacedTorch Build(Vector3 position, Quaternion rotation, float left)
        {
            var go = new GameObject("Placed torch");
            go.transform.SetPositionAndRotation(position, rotation);
            var torch = go.AddComponent<PlacedTorch>();
            if (paint == null) paint = new Material(Resources.Load<Shader>("Hunting/Shaders/IslandPaint")) { name = "Placed torch" };
            torch.visual = new TorchVisual(go.transform, paint);
            Plant(torch.visual.Root);
            torch.fire = SurvivorTorch.NewFire(Mathf.Clamp(left, .1f, SurvivorTorch.BurnSeconds));
            torch.fire.Position = position;
            torch.fire.Register();
            torch.visual.Animate(0, torch.fire);
            return torch;
        }

        /// <summary>불꽃 없는 모양(놓기 미리보기).</summary>
        internal static void Shape(Transform root, Material material)
        {
            var stick = new GameObject("Torch").transform;
            stick.SetParent(root, false);
            Plant(stick);
            TorchVisual.BuildStick(stick, material);
            foreach (var renderer in root.GetComponentsInChildren<Renderer>()) WorldPropModels.SetPreviewMaterial(renderer, material);
        }

        // 자루 끝을 땅에 박는다. 미리보기와 완성된 것이 같은 자세여야 한다.
        static void Plant(Transform stick)
        {
            stick.localPosition = Vector3.up * GripHeight;
            stick.localRotation = Quaternion.Euler(Lean, 0, 0);
        }

        void OnEnable() => all.Add(this);

        void OnDisable()
        {
            all.Remove(this);
            fire?.Unregister();
        }

        void Update()
        {
            bool hung = OnWall;
            weather.Tick(Time.deltaTime, transform.position + (hung ? Out * HungOut : Vector3.zero), hung ? HungRoofFrom : RoofFrom, hung ? 0 : WallFrom, transform);
            fire.Enabled = !weather.TorchOut;
            fire.Dimming = weather.TorchStrength;
            if (fire.Tick(Time.deltaTime * weather.TorchBurnRate))
            {
                BurnedOut = true;
                Remove();
                return;
            }
            visual.Animate(Time.deltaTime, fire);
            CheckSupport();
        }

        void CheckSupport()
        {
            nextSupport -= Time.deltaTime;
            if (nextSupport > 0) return;
            nextSupport = SupportEvery;
            if (holder != null && holder.enabled && holder.gameObject.activeInHierarchy) return;
            holder = null;
            if (TrySupport(transform.position, transform.rotation, out var support))
            {
                if (support.Natural) holder = support.Collider;
                onEarth = support.Collider.gameObject.layer == WorldLayers.Ground;
                supported = true;
                unsupported = 0;
                return;
            }
            nextSupport = SupportRetry;
            unsupported += SupportRetry;
            if (unsupported < (supported ? SupportGone : SupportWait)) return;
            unsupported = 0;
            if (onEarth) Fall();
            else if (Following == null || !Following()) Drop();
        }

        // 남은 시간을 내구도로 가진 바닥 아이템이 된다. 아래에 바닥이 없으면(섬을 아직 불러오는 중) 다음에 다시 본다.
        void Drop()
        {
            var away = OnWall ? Out : Vector3.up;
            var from = transform.position + away * .15f;
            if (!SurfaceProbe.Cast(transform.position, new Ray(from, Vector3.down), 60, out _)) return;
            // 내구도 0은 새것이라는 뜻이라 적어도 1초는 남긴다.
            GroundItem.Spawn(ResourceType.Torch, 1, from, away + Vector3.up, durability: Mathf.Max(1, Mathf.FloorToInt(Left)));
            Remove();
        }

        // 아래 땅에 똑바로 꽂힌다. 물에 떨어지면 꺼진다.
        void Fall()
        {
            var from = transform.position + (OnWall ? Out : Vector3.up) * .15f;
            if (!SurfaceProbe.Cast(transform.position, new Ray(from, Vector3.down), 60, out var floor)) return;
            if (SurfaceProbe.OverWater(floor.Point, floor.Point.y))
            {
                BurnedOut = true;
                Remove();
                return;
            }
            var facing = OnWall ? Out : transform.forward;
            transform.SetPositionAndRotation(floor.Point, Quaternion.LookRotation(facing));
            fire.Position = floor.Point;
        }

        /// <summary>치운다. 횃불을 돌려주는 것은 뽑은 쪽이 한다.</summary>
        public void Remove()
        {
            gameObject.SetActive(false);
            Destroy(gameObject);
        }

        void OnDestroy() => visual?.Dispose();
    }
}
