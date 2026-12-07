using System.Collections.Generic;
using UnityEngine;

namespace ProjectCE.Features.Hunting
{
    // A tree squirrels can climb and birds can sit in. Put it on an object at the foot of the trunk, on the trunk's axis.
    // Squirrels climb from here up to height; birds sit on the perches. For each perch, a branch start (where its branch
    // leaves the trunk axis) lets squirrels walk out to it; leave that entry empty and they stay on the trunk.
    // On the island these are added at start from the BareTrunk/BareTop/Perch/Branch markers in Island.fbx (FromMarkers).
    public sealed class CritterTree : MonoBehaviour
    {
        [Tooltip("Climbable trunk height above this object, in metres")]
        [SerializeField] private float _height = 3;
        [Tooltip("Trunk radius at the foot and at the top, in metres")]
        [SerializeField] private float _baseRadius = .14f, _topRadius = .07f;
        [Tooltip("Bird seats on the branches")]
        [SerializeField] private Transform[] _perches = new Transform[0];
        [Tooltip("Same order as perches: where each perch's branch leaves the trunk axis (may be left empty)")]
        [SerializeField] private Transform[] _branchStarts = new Transform[0];

        public float Height => _height;
        public float BaseRadius => _baseRadius;
        public float TopRadius => _topRadius;
        public Transform[] Perches => _perches;

        // Island trunk shape from work/forest_island.py: radius at the base and at the top, as shares of the full tree height (top / .79).
        const float TrunkBase = .046f, TrunkTop = .024f, TrunkShare = .79f;

        public Transform BranchStart(int perch) => perch < _branchStarts.Length ? _branchStarts[perch] : null;

        // Island only: turns the empties exported from Blender into CritterTree components on the BareTrunkNN objects.
        public static void FromMarkers(Transform landscape)
        {
            var marks = new Dictionary<string, Transform>();
            foreach (var t in landscape.GetComponentsInChildren<Transform>()) marks[t.name] = t;
            for (int i = 0; ; i++)
            {
                string id = i.ToString("00");
                if (!marks.TryGetValue("BareTrunk" + id, out var trunk) || !marks.TryGetValue("BareTop" + id, out var top)) break;
                if (trunk.GetComponent<CritterTree>()) continue;
                var tree = trunk.gameObject.AddComponent<CritterTree>();
                tree._height = top.position.y - trunk.position.y;
                float full = tree._height / TrunkShare;
                tree._baseRadius = full * TrunkBase;
                tree._topRadius = full * TrunkTop;
                var seats = new List<Transform>();
                var starts = new List<Transform>();
                for (int k = 0; marks.TryGetValue("Perch" + id + "_" + k, out var seat); k++)
                {
                    seats.Add(seat);
                    // Models from before BranchNN_M still get birds, only without squirrels on the branches.
                    starts.Add(marks.TryGetValue("Branch" + id + "_" + k, out var from) ? from : null);
                }
                tree._perches = seats.ToArray();
                tree._branchStarts = starts.ToArray();
            }
        }

        void OnDrawGizmosSelected()
        {
            var foot = transform.position;
            Gizmos.color = new Color(.6f, .4f, .2f);
            Gizmos.DrawWireSphere(foot, _baseRadius);
            Gizmos.DrawLine(foot, foot + Vector3.up * _height);
            Gizmos.DrawWireSphere(foot + Vector3.up * _height, _topRadius);
            Gizmos.color = Color.cyan;
            for (int i = 0; i < _perches.Length; i++)
            {
                if (!_perches[i]) continue;
                Gizmos.DrawWireSphere(_perches[i].position, .05f);
                var start = BranchStart(i);
                if (start) Gizmos.DrawLine(start.position, _perches[i].position);
            }
        }
    }
}
