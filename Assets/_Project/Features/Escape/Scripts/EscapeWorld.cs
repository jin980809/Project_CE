using ProjectCE.Core;
using UnityEngine;

namespace ProjectCE.Features.Escape
{
    /// <summary>
    /// 섬이 만들어지면(<see cref="EscapeSites.Built"/>) 연료통에 <see cref="FuelCan"/>을 붙이고, 기장 자리에 기장 모델을 세우고,
    /// 내 생존자에게 <see cref="FuelCarrier"/>를 붙인다. 씬·프리팹을 고치지 않고 섬 생성에 따라 붙으므로
    /// 혼자 테스트 씬과 로컬 멀티 섬 씬 모두 그대로 동작한다.
    /// 기장 모델: Assets/_Project/Features/Escape/Resources/Escape/Captain.prefab (기장 패키지의 Captain 프리팹).
    /// </summary>
    public static class EscapeWorld
    {
        private const string CaptainPath = "Escape/Captain";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Hook()
        {
            EscapeSites.Built -= OnBuilt;
            EscapeSites.Built += OnBuilt;
            FuelCanRelease.AtHome = AtHome;
            FuelCanRelease.Rest = Release;
            FuelCanRelease.Carried = Carried;
            FuelCanRelease.DropMine = () => { if (FuelCarrier.Local != null) FuelCarrier.Local.DropNow(); };
            _water = null;
        }

        private static IWaterMap _water;

        /// <summary>섬의 물. 없으면 null.</summary>
        internal static IWaterMap Water
        {
            get
            {
                if (_water is Object alive && alive != null) return _water;
                _water = null;
                foreach (var behaviour in Object.FindObjectsByType<MonoBehaviour>(FindObjectsSortMode.None))
                    if (behaviour is IWaterMap water)
                    {
                        _water = water;
                        break;
                    }
                return _water;
            }
        }

        private static bool Carried(FuelSite site, out Vector3 position)
        {
            foreach (var can in FuelCan.All)
                if (can != null && can.Site == site && can.State == FuelCanState.Carried)
                {
                    position = can.transform.position;
                    return true;
                }
            position = default;
            return false;
        }

        /// <summary>
        /// 기믹이 아직 끝나지 않아 들 수 없는 통이면 그 까닭(안내 문구), 들 수 있으면 null.
        /// 늑대 굴(GDD 4-1): 우두머리를 잡아야 굴 안 통을 꺼낼 수 있다. 우두머리 결과는 모든 PC가 같게 받는다(Core GimmickStates).
        /// </summary>
        internal static string PickUpBlocked(FuelCan can)
        {
            if (can != null && can.Site == FuelSite.WolfHabitat && !can.Moved && GimmickStates.Get(GimmickKeys.WolfAlphaKilled) == 0)
                return "우두머리 늑대가 굴을 지키고 있어요. 우두머리를 잡아야 통을 꺼낼 수 있어요";
            return null;
        }

        // 기믹(큰 나무·둥지 등)이 걸려 있던 통을 떨어뜨린다. 모든 PC가 같은 기믹 결과로 같은 자리에 놓으므로 방장에게 묻지 않는다.
        // 이미 누가 옮긴 통(저장본·늦게 들어와 받은 자리)은 그대로 둔다.
        private static bool AtHome(GameObject prop)
        {
            var can = prop != null ? prop.GetComponent<FuelCan>() : null;
            return can == null || can.State == FuelCanState.Resting && !can.Moved;
        }

        private static void Release(GameObject prop, Vector3 ground, float yaw)
        {
            var can = prop != null ? prop.GetComponent<FuelCan>() : null;
            if (can == null || can.State != FuelCanState.Resting || can.Moved) return;
            can.SetResting(ground, yaw);
        }

        private static void OnBuilt()
        {
            // 에디터 메뉴(시드 검증 등)로 섬을 만들 때는 붙이지 않는다.
            if (!Application.isPlaying) return;
            EscapeFuel.ResetIsland();
            FuelCan.All.Clear();
            var sites = EscapeSites.FuelCans;
            for (int i = 0; i < sites.Count; i++)
            {
                var prop = sites[i].Prop;
                if (prop == null) continue;
                var can = prop.GetComponent<FuelCan>();
                if (can == null) can = prop.AddComponent<FuelCan>();
                can.Init(i, sites[i].Site);
            }
            // 비행기 모델 바꾸기(부서짐·고치는 중·고침)는 기장보다 먼저 붙여 기장이 날개 자리를 물을 수 있게 한다.
            if (EscapeSites.PlaneDamaged != null && EscapeSites.Root != null) EscapeSites.Root.gameObject.AddComponent<EscapePlane>();
            if (EscapeSites.HasCaptain) SpawnCaptain();
            AttachCarrier();
        }

        private static void SpawnCaptain()
        {
            var prefab = Resources.Load<GameObject>(CaptainPath);
            if (prefab == null)
            {
                Debug.LogWarning("[Escape] 기장 모델이 없습니다: Resources/" + CaptainPath + ".prefab (Features/Escape/Resources/Escape/Captain.prefab).");
                return;
            }
            var go = Object.Instantiate(prefab, EscapeSites.CaptainPosition, Quaternion.Euler(0f, EscapeSites.CaptainYaw, 0f), EscapeSites.Root);
            go.name = "Captain";
            FitHeight(go);
            go.AddComponent<CaptainNpc>();
        }

        // 기장 모델의 크기 단위가 생존자 모델과 달라서 작게 나온다(12-09). 생존자 키에 맞춰 통째로 키운다.
        private static void FitHeight(GameObject captain)
        {
            float height = Height(captain);
            if (height < .05f) return;
            float target = EscapeTuning.Current.CaptainHeight;
            var survivor = FindSurvivor();
            if (survivor != null)
            {
                float measured = Height(survivor.gameObject);
                if (measured > .5f && measured < 6f) target = measured;
            }
            target *= EscapeTuning.Current.CaptainHeightScale;
            captain.transform.localScale *= target / height;
        }

        // 렌더러를 모두 감싼 상자의 높이(원점부터 머리 끝까지).
        private static float Height(GameObject go)
        {
            float top = float.MinValue;
            foreach (var r in go.GetComponentsInChildren<Renderer>())
            {
                if (r is ParticleSystemRenderer || r is TrailRenderer || r is LineRenderer) continue;
                top = Mathf.Max(top, r.bounds.max.y);
            }
            return top == float.MinValue ? 0f : top - go.transform.position.y;
        }

        private static MonoBehaviour FindSurvivor()
        {
            foreach (var behaviour in Object.FindObjectsByType<MonoBehaviour>(FindObjectsSortMode.None))
                if (behaviour is IHeldItem) return behaviour;
            return null;
        }

        /// <summary>내 생존자(퀵슬롯으로 손에 드는 쪽, IHeldItem)에 연료통 들기를 붙인다. 남의 아바타에는 IHeldItem이 없다.</summary>
        internal static void AttachCarrier()
        {
            if (FuelCarrier.Local != null) return;
            var survivor = FindSurvivor();
            if (survivor != null && survivor.GetComponent<FuelCarrier>() == null) survivor.gameObject.AddComponent<FuelCarrier>();
        }
    }
}
