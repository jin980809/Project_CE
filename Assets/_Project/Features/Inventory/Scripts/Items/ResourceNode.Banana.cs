using System;
using ProjectCE.Core;
using UnityEngine;

namespace ProjectCE.Features.Inventory
{
    // 바나나 나무(GDD 5-2): E로 따면 바나나 2개, 다음 날 아침 다시 열린다. 열린 채 베면 바나나도 떨어진다.
    // 딴 날(WorldClock.Day)을 GimmickStates에 적어 저장·늦은 입장·아침 되감기·멀티가 함께 맞춰진다.
    public partial class ResourceNode
    {
        /// <summary>한 번에 나오는 바나나 수.</summary>
        public const int BananasPerTree = 2;

        /// <summary>참가자: 이 나무의 바나나를 따겠다고 방장에게 묻는다. 로컬 멀티가 넣고, false면 답을 기다린다. 없으면(혼자) 바로 딴다.</summary>
        public static Func<ResourceNode, bool> BananaGate;

        private string _bananaKey;
        private GameObject _bunch;

        public bool IsBanana => _bananaKey != null;

        /// <summary>지금 딸 바나나가 달려 있는지(서 있는 나무만).</summary>
        public bool BananasRipe => _bananaKey != null && Available && RipeByDay;

        private bool RipeByDay
        {
            get
            {
                int day = GimmickStates.Get(_bananaKey);
                return day == 0 || WorldClock.Day > day;
            }
        }

        /// <summary>방장(혼자면 나): 바나나를 땄다고 적는다. 재료는 부르는 쪽이 떨어뜨린다.</summary>
        public void MarkBananasPicked() => GimmickStates.Set(_bananaKey, WorldClock.Day);

        // 섬에 놓이며 위치가 정해진 뒤에 부른다(Start).
        private void SetUpBananas()
        {
            if (!IsTree || name.IndexOf("Banana", StringComparison.OrdinalIgnoreCase) < 0) return;
            var p = transform.position;
            _bananaKey = "banana." + Mathf.RoundToInt(p.x * 10f) + "_" + Mathf.RoundToInt(p.z * 10f);
            _bunch = BananaModel.Bunch(transform);
            // 잎이 갈라지는 줄기 위쪽에 옆으로 매단다. 나무마다 다른 쪽이지만 모든 PC에서 같다.
            float height = Mathf.Max(1f, Height());
            float yaw = Mathf.Repeat(p.x * 37f + p.z * 53f, 360f);
            var side = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;
            _bunch.transform.SetPositionAndRotation(p + Vector3.up * (height * .55f) + side * .22f, Quaternion.Euler(0f, yaw, 0f));
            var scale = transform.lossyScale;
            _bunch.transform.localScale = new Vector3(1f / Mathf.Max(.01f, scale.x), 1f / Mathf.Max(.01f, scale.y), 1f / Mathf.Max(.01f, scale.z)) * 1.3f;
            InvokeRepeating(nameof(ShowBunch), 0f, .5f);
        }

        private void ShowBunch()
        {
            bool show = BananasRipe;
            if (_bunch != null && _bunch.activeSelf != show) _bunch.SetActive(show);
        }
    }
}
