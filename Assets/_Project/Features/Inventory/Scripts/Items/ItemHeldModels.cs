using System;
using System.Collections.Generic;
using ProjectCE.Core;
using UnityEngine;

namespace ProjectCE.Features.Inventory
{
    /// <summary>
    /// 아이템을 손에 들었을 때와, 퀵슬롯에 넣어 둔 도구를 몸(등·허리)에 붙였을 때 보여 줄 모델과 자리(HeldItemView가 씀).
    /// 모델·애니메이션은 아트 담당이 통째로 바꿀 예정이라, 자리는 특정 모델이 아니라 Humanoid 뼈(손·가슴·엉덩이) 기준으로 적는다.
    /// 사용법: Project 창에서 Create > ProjectCE > Item Held Models로 만들고 이름을 ItemHeldModels로 해서
    /// 아무 Resources 폴더에 두면 자동으로 읽는다(씬 수정 없음). 항목이 없는 아이템은 HeldItemView의 기본 자리와 임시 도형을 쓴다.
    /// </summary>
    [CreateAssetMenu(menuName = "ProjectCE/Item Held Models", fileName = "ItemHeldModels")]
    public class ItemHeldModels : ScriptableObject
    {
        public const string ResourcePath = "ItemHeldModels";

        public enum Hand { Right, Left }

        /// <summary>퀵슬롯에 있고 손에 안 들었을 때 붙는 자리. None이면 몸에 붙이지 않는다.</summary>
        public enum StowPlace { None, BackRight, BackLeft, BackCenter, HipRight, HipLeft }

        [Serializable]
        public class Entry
        {
            public ResourceType Item;
            [Tooltip("비워 두면 임시 도형")]
            public GameObject Prefab;
            [Tooltip("모델 크기 배율")]
            public float Scale = 1f;

            [Header("손에 들었을 때")]
            public Hand HeldHand = Hand.Right;
            [Tooltip("손 뼈 기준 위치(m). 몸 방향 기준(앞 +z, 위 +y, 오른쪽 +x)")]
            public Vector3 HeldPosition;
            [Tooltip("몸 방향 기준 회전(도)")]
            public Vector3 HeldRotation;

            [Header("퀵슬롯에 넣어 두었을 때 (도구만)")]
            public StowPlace Stow = StowPlace.None;
            [Tooltip("자리 기준 위치(m). 몸 방향 기준")]
            public Vector3 StowPosition;
            [Tooltip("몸 방향 기준 회전(도)")]
            public Vector3 StowRotation;
        }

        [SerializeField] private List<Entry> _entries = new List<Entry>();

        public bool TryGet(ResourceType item, out Entry entry)
        {
            foreach (var e in _entries)
                if (e != null && e.Item == item)
                {
                    entry = e;
                    return true;
                }
            entry = null;
            return false;
        }

        private static ItemHeldModels _loaded;
        private static bool _tried;

        /// <summary>Resources의 ItemHeldModels. 없으면 null.</summary>
        public static ItemHeldModels Load()
        {
            if (!_tried)
            {
                _tried = true;
                _loaded = Resources.Load<ItemHeldModels>(ResourcePath);
            }
            return _loaded;
        }
    }
}
