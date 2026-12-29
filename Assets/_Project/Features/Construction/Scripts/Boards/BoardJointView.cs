using System.Collections.Generic;
using ProjectCE.Core;
using UnityEngine;

namespace ProjectCE.Features.Construction
{
    /// <summary>
    /// 이음부 마감 통나무(BoardJoints)를 그린다(12-23). 보이기만 하고 충돌체가 없어 걷기·놓기·회수에 영향을 주지 않는다.
    /// 부품의 자식으로 붙여, 부품이 떨어지면 같이 내려가고 회수되면 같이 사라진다. BoardSupport가 배치가 바뀔 때마다 부른다.
    /// </summary>
    internal sealed class BoardJointView : MonoBehaviour
    {
        // 1칸을 온전히 채운다. 맞닿은 면끼리 깜빡이지 않게 아주 조금만 가늘게.
        private const float Thick = .998f;

        private static readonly List<PlacedBoard> Boards = new List<PlacedBoard>();
        private static readonly List<BoardSlots.Piece> Pieces = new List<BoardSlots.Piece>();
        private static readonly List<BoardJoints.Joint> Joints = new List<BoardJoints.Joint>();
        // 비스듬한 판과 그 양 끝(판마다 두 점)·방향.
        private static readonly List<PlacedBoard> Slopes = new List<PlacedBoard>();
        private static readonly List<Vector3> Ends = new List<Vector3>(), Alongs = new List<Vector3>();
        private static readonly List<float> Trims = new List<float>();

        private readonly List<BoardJoints.Joint> _wanted = new List<BoardJoints.Joint>();
        private readonly List<BoardJoints.Joint> _shown = new List<BoardJoints.Joint>();
        private readonly List<GameObject> _logs = new List<GameObject>();

        public static void Refresh(List<PlacedBoard> boards)
        {
            var model = WorldPropModels.Load("log_single");
            if (model == null) return;
            Boards.Clear();
            Pieces.Clear();
            Slopes.Clear();
            Ends.Clear();
            Alongs.Clear();
            foreach (var board in boards)
            {
                if (board.Joints != null) board.Joints._wanted.Clear();
                // 이음부 계산은 축에 나란한 부품만 안다. 비스듬한 판은 끝끼리 만나는 모서리만 채운다.
                if (board.Sloped)
                {
                    Slopes.Add(board);
                    Ends.Add(board.EndPoint(-1f));
                    Ends.Add(board.EndPoint(1f));
                    Alongs.Add(board.transform.forward);
                    continue;
                }
                Boards.Add(board);
                Pieces.Add(board.Piece);
            }
            BoardJoints.Collect(Pieces, Joints);
            Want(Boards);
            // 꼭대기에서 맞은편 판 너머로 튀어나온 끝을 자르고, 자른 끝에서 만나는 것으로 본다.
            Trims.Clear();
            for (int i = 0; i < Slopes.Count; i++) Trims.Add(BoardSlope.Trim(Ends, Alongs, i));
            for (int i = 0; i < Slopes.Count; i++)
            {
                Slopes[i].TrimTop(Trims[i]);
                Ends[i * 2 + 1] -= Alongs[i] * Trims[i];
            }
            BoardSlope.CollectJoints(Ends, Alongs, Joints);
            Want(Slopes);
            foreach (var board in boards)
                if (board.Joints != null) board.Joints.Apply(model);
        }

        private static void Want(List<PlacedBoard> owners)
        {
            foreach (var joint in Joints)
            {
                var board = owners[joint.Owner];
                if (board.Joints == null) board.Joints = board.gameObject.AddComponent<BoardJointView>();
                // 부품 기준 자리로 바꿔 두면, 덩어리가 통째로 떨어져도 다시 만들지 않는다.
                var at = board.transform.position;
                board.Joints._wanted.Add(new BoardJoints.Joint { From = joint.From - at, To = joint.To - at });
            }
        }

        private void Apply(GameObject model)
        {
            if (Same()) return;
            foreach (var log in _logs) Destroy(log);
            _logs.Clear();
            _shown.Clear();
            foreach (var joint in _wanted)
            {
                _shown.Add(joint);
                var line = joint.To - joint.From;
                bool up = Mathf.Abs(line.y) > .01f;
                var log = new GameObject("Joint Log") { layer = gameObject.layer };
                log.transform.SetParent(transform, false);
                // 모델은 로컬 z로 1m.
                log.transform.SetPositionAndRotation(transform.position + (joint.From + joint.To) * .5f, Quaternion.LookRotation(line, up ? Vector3.forward : Vector3.up));
                log.transform.localScale = new Vector3(Thick, Thick, line.magnitude);
                foreach (var part in WorldPropModels.Create(model, log.transform).GetComponentsInChildren<Transform>()) part.gameObject.layer = gameObject.layer;
                _logs.Add(log);
            }
        }

        private bool Same()
        {
            if (_wanted.Count != _shown.Count) return false;
            for (int i = 0; i < _wanted.Count; i++)
                if ((_wanted[i].From - _shown[i].From).sqrMagnitude > 1e-4f || (_wanted[i].To - _shown[i].To).sqrMagnitude > 1e-4f) return false;
            return true;
        }
    }
}
