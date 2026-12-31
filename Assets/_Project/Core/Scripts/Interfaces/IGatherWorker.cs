using UnityEngine;

namespace ProjectCE.Core
{
    /// <summary>재료 수급(나무 베기·줍기) 동작을 하는 캐릭터.</summary>
    public interface IGatherWorker
    {
        Transform WorkerTransform { get; }
        bool IsBusy { get; }

        /// <summary>스태미나가 바닥나 힘쓰는 일을 할 수 없는지(12-31). 하던 일은 멈추고, 다시 찰 때까지 시작하지 않는다.</summary>
        bool Tired => false;

        /// <summary>나무·바위를 한 번 찍었거나 땅을 한 번 팠다. 그만큼 스태미나를 쓴다.</summary>
        void SpendStrike() { }

        void BeginChop(Vector3 lookAt);
        /// <summary>바위 캐기 동작을 시작합니다. 멈출 때는 StopChop. 따로 구현하지 않으면 벌목 동작으로 대신합니다.</summary>
        void BeginMine(Vector3 lookAt) => BeginChop(lookAt);

        /// <summary>바닥의 것(코코넛)을 내려쳐 깨는 동작을 시작합니다. 멈출 때는 StopChop.</summary>
        void BeginCrack(Vector3 lookAt) => BeginChop(lookAt);

        void StopChop();

        /// <summary>지금 동작이 빨라서 두 번 닿아야 한 번 찍은 것으로 치는지(바위 캐기).</summary>
        bool StrikesInPairs => false;

        /// <summary>
        /// 도끼질 동작에서 날이 줄기·바위에 닿은 횟수(12-15). 늘어날 때마다 한 번 찍은 것으로 친다.
        /// 동작으로 셀 수 없는 작업자는 -1을 돌려주고, 그러면 채집 쪽이 일정한 간격으로 대신 센다.
        /// </summary>
        int ChopStrikes => -1;

        /// <summary>나무·바위를 찍을 기운이 있는지. 지쳤거나 골절이면 false이고 reason에 안내 문구가 담깁니다.</summary>
        bool CanStrike(out string reason)
        {
            reason = null;
            return true;
        }

        /// <summary>나무·바위를 한 번 친 만큼 스태미나를 씁니다. light: 곡괭이·맨손처럼 두 번 쳐야 한 번 찍은 것으로 치는 가벼운 타격.</summary>
        void SpendStrike(bool light) { }

        /// <summary>줍기 동작을 재생하고 동작 길이(초)를 돌려줍니다.</summary>
        float PlayPickup(Vector3 lookAt);

        /// <summary>삽질 동작을 시작합니다(lookAt = 파는 땅). 따로 구현하지 않으면 벌목 동작으로 대신합니다.</summary>
        void BeginDig(Vector3 lookAt) => BeginChop(lookAt);

        void StopDig() => StopChop();

        /// <summary>괭이질 동작을 시작합니다(lookAt = 가는 땅). 멈출 때는 StopDig. 따로 구현하지 않으면 삽질 동작으로 대신합니다.</summary>
        void BeginTill(Vector3 lookAt) => BeginDig(lookAt);

        /// <summary>농사 동작을 한 번 재생하고, 손이 닿는 때까지의 시간(초)을 돌려줍니다. 그때 효과를 줍니다. 따로 구현하지 않으면 줍기 동작으로 대신합니다.</summary>
        float PlayFarm(FarmMotion motion, Vector3 lookAt)
        {
            PlayPickup(lookAt);
            return 0f;
        }
    }
}
