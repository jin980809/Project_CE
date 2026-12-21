using System.Collections.Generic;
using Mirror;
using UnityEngine;

namespace ProjectCE.Features.LocalMulti
{
    // 전원 기절 되돌리기: 방장이 각자에게 "아침으로 돌아갔다"고 알린다(판정은 MorningRollback).
    // 가방·수치(PlayerRestore)를 먼저 보내고 같은 순서 보장 채널로 보내므로, 받았을 때는 이미 되돌아와 있다.
    public sealed partial class NetworkSurvivor
    {
        [Server]
        internal void SendRolledBack(bool restored, Vector3Int[] bushKeys, float[] bushLefts) => TargetRolledBack(restored, bushKeys, bushLefts);

        [TargetRpc]
        private void TargetRolledBack(bool restored, Vector3Int[] bushKeys, float[] bushLefts)
        {
            var field = Field;
            if (field == null) return;
            // 방장 섬의 덤불은 저장 칸이 이미 맞췄다.
            if (!isServer) field.RestoreClearedBushes(new List<Vector3Int>(bushKeys), new List<float>(bushLefts));
            if (restored) field.RollbackToStart();
            // 기획서 3장 "전원 기절 롤백" 클로즈 팝업.
            ProjectCE.Core.GamePopup.Close("모든 생존자가 쓰러졌습니다", "해당 일차의 시작 시점으로 되돌아갑니다.\n일차가 롤백되었습니다.");
        }
    }
}
