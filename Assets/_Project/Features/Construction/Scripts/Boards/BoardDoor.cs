using System.Collections.Generic;
using ProjectCE.Core;
using UnityEngine;

namespace ProjectCE.Features.Construction
{
    /// <summary>
    /// 문(12-10). 문으로 놓은 통나무 묶음(PlacedBoard, 세운 것)에 붙어 문짝을 경첩(한쪽 세로 변) 둘레로 90° 여닫는다.
    /// 상태: 0 닫힘, +1·-1 열림(문 두께 방향 앞·뒤 중 어느 쪽으로 열렸는지). 여는 사람 반대쪽으로 열린다.
    /// 문짝에 충돌체가 있어 닫히면 막고, 열리면 지나갈 수 있다. 자리·받침·회수는 PlacedBoard 그대로.
    /// 로컬 멀티는 LocalBuildSync가 State 변화를 훑어 다른 PC에 알린다.
    /// </summary>
    public sealed class BoardDoor : MonoBehaviour, IMovingSurface
    {
        // 여닫는 데 걸리는 시간(초).
        private const float SwingSeconds = .35f;

        private static readonly List<BoardDoor> AllDoors = new List<BoardDoor>();
        public static IReadOnlyList<BoardDoor> All => AllDoors;

        private Transform _hinge;
        private float _angle;

        public int State { get; private set; }

        public bool IsOpen => State != 0;

        public PlacedBoard Board { get; private set; }

        internal void Setup(PlacedBoard board, Transform hinge)
        {
            Board = board;
            _hinge = hinge;
        }

        private void OnEnable() => AllDoors.Add(this);

        private void OnDisable() => AllDoors.Remove(this);

        /// <summary>내가 E로 여닫는다. 열 때는 나와 반대쪽으로.</summary>
        public void Toggle(Vector3 opener)
        {
            if (IsOpen)
            {
                SetState(0);
                return;
            }
            // 문짝은 경첩 둘레로 로컬 z(세운 묶음에서 위쪽)를 축으로 돈다. +90°면 문짝이 로컬 y(두께) 쪽, 즉 transform.up 쪽으로 열린다.
            float side = Vector3.Dot(opener - transform.position, transform.up);
            SetState(side > 0f ? -1 : 1);
        }

        /// <summary>상태를 정한다(내 E, 또는 다른 PC 소식).</summary>
        public void SetState(int state)
        {
            State = Mathf.Clamp(state, -1, 1);
        }

        /// <summary>다른 PC에 막 들어왔을 때처럼 애니메이션 없이 바로.</summary>
        public void SnapState(int state)
        {
            SetState(state);
            _angle = State * 90f;
            Apply();
        }

        private void Update()
        {
            float target = State * 90f;
            if (Mathf.Approximately(_angle, target)) return;
            _angle = Mathf.MoveTowards(_angle, target, 90f / SwingSeconds * Time.deltaTime);
            Apply();
        }

        private void Apply()
        {
            if (_hinge != null) _hinge.localRotation = Quaternion.Euler(0f, 0f, _angle);
        }
    }
}
