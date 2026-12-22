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
            ProjectCE.Core.GamePopup.Close("모두 쓰러졌어요", "그날 아침으로 되돌아가요.\n오늘 한 일은 없던 일이 돼요.");
        }
    }
}
