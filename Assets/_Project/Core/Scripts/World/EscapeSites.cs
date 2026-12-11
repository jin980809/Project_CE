using System;
using System.Collections.Generic;
using UnityEngine;

namespace ProjectCE.Core
{
    /// <summary>
    /// 섬 생성(WorldGen)이 놓은 연료통과 기장 자리를 탈출 기능(Escape)에 알리는 곳.
    /// 기능끼리 직접 참조하지 않으려고 Core에 둔다. 섬 생성은 모델을 놓고 여기에 적기만 하고,
    /// 연료통 들기·기장 대화는 탈출 기능이 <see cref="Built"/>를 받아 붙인다.
    /// 연료통 번호는 놓은 순서다. 같은 시드면 모든 PC에서 순서가 같아 멀티에서 번호로 맞출 수 있다.
    /// </summary>
    public static class EscapeSites
    {
        public struct FuelCanSite
        {
            public GameObject Prop;
            /// <summary>통이 놓인 구조물. 연료 양은 탈출 기능이 이것으로 정한다(L02).</summary>
            public FuelSite Site;
            /// <summary>연료가 미량인 금 간 통(시작 위치, 해안·작은 섬).</summary>
            public bool Small => Site == FuelSite.Start || Site == FuelSite.Trace;
        }

        private static readonly List<FuelCanSite> _fuelCans = new List<FuelCanSite>();

        public static IReadOnlyList<FuelCanSite> FuelCans => _fuelCans;
        public static bool HasCaptain { get; private set; }
        public static Vector3 CaptainPosition { get; private set; }
        public static float CaptainYaw { get; private set; }
        /// <summary>비행기 모델 세 가지(부서짐·고치는 중·고침). 섬 생성이 같은 자리에 놓고 앞의 것만 켜 둔다. 없으면 null.</summary>
        public static GameObject PlaneDamaged { get; private set; }
        public static GameObject PlaneRepairing { get; private set; }
        public static GameObject PlaneRepaired { get; private set; }
        /// <summary>기장을 넣을 부모(섬을 다시 만들면 같이 지워짐).</summary>
        public static Transform Root { get; private set; }

        /// <summary>섬 구조물을 다 놓은 순간. 탈출 기능이 연료통·기장을 붙인다.</summary>
        public static event Action Built;

        /// <summary>섬을 새로 만들기 시작할 때 지난 섬의 자리를 지운다.</summary>
        public static void Begin(Transform root)
        {
            _fuelCans.Clear();
            HasCaptain = false;
            Root = root;
            ClearPlane();
        }

        public static void AddFuelCan(GameObject prop, FuelSite site)
        {
            if (prop != null) _fuelCans.Add(new FuelCanSite { Prop = prop, Site = site });
        }

        public static void SetCaptain(Vector3 position, float yaw)
        {
            HasCaptain = true;
            CaptainPosition = position;
            CaptainYaw = yaw;
        }

        /// <summary>비행기 모델을 알린다. 탈출 기능이 수리 단계에 따라 하나만 켠다.</summary>
        public static void SetPlane(GameObject damaged, GameObject repairing, GameObject repaired)
        {
            PlaneDamaged = damaged;
            PlaneRepairing = repairing;
            PlaneRepaired = repaired;
        }

        private static void ClearPlane() => SetPlane(null, null, null);

        public static void Finish() => Built?.Invoke();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset()
        {
            _fuelCans.Clear();
            HasCaptain = false;
            Root = null;
            ClearPlane();
        }
    }
}
