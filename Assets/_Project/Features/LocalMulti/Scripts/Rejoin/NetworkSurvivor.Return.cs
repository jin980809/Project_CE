using System.Collections;
using Mirror;
using UnityEngine;

namespace ProjectCE.Features.LocalMulti
{
    // 나간 자리에서 다시 시작하기: 방장이 저장된 자리를 알려 주면 내 PC가 내 생존자를 옮긴다(판단은 PlayerSpotKeeper).
    public sealed partial class NetworkSurvivor
    {
        // 섬이 다 켜질 때까지 기다리는 최대 시간(초).
        private const float ReturnWaitSeconds = 8f;

        [Server]
        internal void SendToSpot(Vector3 feet, float yaw) => TargetReturn(feet, yaw);

        [TargetRpc]
        private void TargetReturn(Vector3 feet, float yaw) => StartCoroutine(ReturnWhenReady(feet, yaw));

        private IEnumerator ReturnWhenReady(Vector3 feet, float yaw)
        {
            float until = Time.unscaledTime + ReturnWaitSeconds;
            while (Field == null || !Field.StartKnown)
            {
                if (Time.unscaledTime >= until) yield break;
                yield return null;
            }
            Field.ReturnTo(feet, yaw);
        }
    }
}
