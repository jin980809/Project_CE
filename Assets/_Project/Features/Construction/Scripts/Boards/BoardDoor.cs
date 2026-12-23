using System.Collections.Generic;
using ProjectCE.Core;
using UnityEngine;

namespace ProjectCE.Features.Construction
{
    /// <summary>
    /// 문(12-10). 문으로 놓은 통나무 묶음(PlacedBoard, 세운 것)에 붙어 문짝을 경첩(한쪽 세로 변) 둘레로 90° 여닫는다.
    /// 상태: 0 닫힘, +1·-1 열림(문 두께 방향 앞·뒤 중 어느 쪽으로 열렸는지). 여는 사람 반대쪽으로 열린다.
    /// 나란히 놓은 두 문은 경첩이 바깥쪽이라 양옆으로 열린다(12-23, DoorPairs). 한 짝을 여닫으면 다른 짝도 같은 쪽으로 같이 움직인다.
    /// 문짝에 충돌체가 있어 닫히면 막고, 열리면 지나갈 수 있다. 자리·받침·회수는 PlacedBoard 그대로.
    /// 로컬 멀티는 LocalBuildSync가 State 변화를 훑어 다른 PC에 알린다.
    /// </summary>
    public sealed class BoardDoor : MonoBehaviour, IMovingSurface
    {
        // 여닫는 데 걸리는 시간(초).
        private const float SwingSeconds = .35f;

        private static readonly List<BoardDoor> AllDoors = new List<BoardDoor>();
        public static IReadOnlyList<BoardDoor> All => AllDoors;

        private Transform _hinge, _leaf;
        // 경첩이 로컬 +x 변에 있는지(양문의 한 짝). 놓을 때는 -x 변.
        private bool _right;
        private float _angle;

        public int State { get; private set; }

        public bool IsOpen => State != 0;

        public PlacedBoard Board { get; private set; }

        /// <summary>양문의 다른 짝(BoardSupport가 정한다). 없으면 null.</summary>
        internal BoardDoor Partner { get; set; }

        internal void Setup(PlacedBoard board, Transform hinge, Transform leaf)
        {
            Board = board;
            _hinge = hinge;
            _leaf = leaf;
        }

        /// <summary>경첩을 어느 변에 둘지(BoardSupport가 짝을 보고 정한다). 문짝은 길이 축으로 반 바퀴 돌려 손잡이가 늘 경첩 반대쪽에 오게 한다.</summary>
        internal void SetHinge(bool right)
        {
            if (_right == right || _hinge == null || _leaf == null) return;
            _right = right;
            float side = right ? .5f : -.5f;
            _hinge.localPosition = new Vector3(PlacedBoard.Width * side, 0f, 0f);
            _leaf.localPosition = new Vector3(-PlacedBoard.Width * side, 0f, 0f);
            _leaf.localRotation = Quaternion.Euler(0f, 0f, right ? 180f : 0f);
            Apply();
        }

        private void OnEnable() => AllDoors.Add(this);

        private void OnDisable() => AllDoors.Remove(this);

        /// <summary>내가 E로 여닫는다. 열 때는 나와 반대쪽으로. 양문이면 두 짝을 같이(다른 PC에는 짝마다 상태가 따로 전해진다).</summary>
        public void Toggle(Vector3 opener)
        {
            ToggleLeaf(opener);
            if (Partner == null) return;
            // 두 짝은 앞뒤가 서로 반대로 놓였을 수 있어, 같은 쪽으로 열리게 부호를 맞춘다.
            bool same = Vector3.Dot(transform.up, Partner.transform.up) > 0f;
            Partner.SetState(same ? State : -State);
        }

        private void ToggleLeaf(Vector3 opener)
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
            if (_hinge != null) _hinge.localRotation = Quaternion.Euler(0f, 0f, _right ? -_angle : _angle);
        }
    }
}
