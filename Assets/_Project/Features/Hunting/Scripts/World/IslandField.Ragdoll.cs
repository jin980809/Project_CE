using UnityEngine;

namespace ProjectCE.Features.Hunting
{
    // 쓰러지면 힘이 빠져 넘어지고(랙돌), 깨어나면 누운 자리에서 일어난다(12-29 사용자). 몸을 굴리는 것은 SurvivorRagdoll이 한다.
    public sealed partial class IslandField
    {
        SurvivorRagdoll selfRagdoll;

        // 물에서는 떠 있고, 뗏목은 움직이고, 업히면 어깨에 걸쳐지므로 예전처럼 눕는 클립을 쓴다.
        bool Limp => Health.Fainted && !Pinned && !Carried && !swimming && !underwater && ridingRaft == null && PlayerDeck == null;

        // 클립과 활·창 자세가 다 정해진 뒤(LateUpdate) 부른다.
        void TickRagdoll(float dt)
        {
            if (selfRagdoll == null) return;
            if (Limp)
            {
                if (!selfRagdoll.Down) selfRagdoll.Drop(knock);
            }
            else if (selfRagdoll.Down)
            {
                if (Health.Fainted) selfRagdoll.Cancel();
                else selfRagdoll.Release();
            }
            selfRagdoll.Apply(dt);
            playerMotion.FaintCovered = selfRagdoll.Down;
        }

        // 깨어난 뒤 부른다. 남아 있던 한 번 동작은 쓰러지면서 못 한 것이라 버린다.
        void StandUp()
        {
            oneShot = nextOneShot = SurvivorMotion.Activity.None;
            oneShotEffect = null;
            oneShotFace = null;
            PlayOnce(SurvivorMotion.Activity.GetUp);
        }

        /// <summary>발이 여기면 헤엄치는 깊이인지. 다른 사람 아바타가 물에서 쓰러졌는지 볼 때 쓴다.</summary>
        public bool InDeepWater(Vector3 feet) => DeepWaterAt(feet, out _);
    }
}
