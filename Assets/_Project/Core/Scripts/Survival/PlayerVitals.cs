namespace ProjectCE.Core
{
    /// <summary>
    /// 생존자 한 명의 생존 수치 한 장. 참가자가 방장에게 보고하고(B2), 방장이 섬 저장본의 플레이어 칸에 남기고,
    /// 다시 들어온 참가자에게 되돌려 보낼 때 쓴다. 생존(SurvivorVitals)·방장 판정·저장이 같이 쓰도록 Core에 둔다.
    /// 상태이상은 남은 시간(초). 0이면 걸리지 않음.
    /// Unity 없이(서버 테스트) 컴파일되도록 UnityEngine을 쓰지 않는다.
    /// </summary>
    public struct PlayerVitals
    {
        public float Health;
        public float Stamina;
        public float Hunger;
        public float Thirst;
        public float Temperature;
        public float Bleeding;
        public float Venom;
        public float FoodPoisoning;
        public float Stiff;
        public float Fracture;

        /// <summary>피로가 막은 최대 스태미나와 마지막으로 잔 뒤 깨어 있던 시간(초). 12-22 전 저장본에는 없다(0 = 막 잔 상태).</summary>
        public float Fatigue;
        public float Awake;

        /// <summary>값 하나라도 숫자가 아니면(NaN·무한) false. 조작되거나 깨진 보고를 버릴 때 쓴다.</summary>
        public bool IsFinite =>
            Finite(Health) && Finite(Stamina) && Finite(Hunger) && Finite(Thirst) && Finite(Temperature) &&
            Finite(Bleeding) && Finite(Venom) && Finite(FoodPoisoning) && Finite(Stiff) &&
            Finite(Fracture) && Finite(Fatigue) && Finite(Awake);

        private static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
    }
}
