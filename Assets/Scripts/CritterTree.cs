using System.Collections.Generic;
using UnityEngine;

// A tree squirrels can climb and birds can sit in. Put it on an object at the foot of the trunk, on the trunk's axis.
// Squirrels climb from here up to height; birds sit on the perches. For each perch, a branch start (where its branch
// leaves the trunk axis) lets squirrels walk out to it; leave that entry empty and they stay on the trunk.
// On the island these are added at start from the BareTrunk/BareTop/Perch/Branch markers in Island.fbx (FromMarkers).
public sealed class CritterTree : MonoBehaviour
{
    [Tooltip("Climbable trunk height above this object, in metres")]
    public float height = 3;
    [Tooltip("Trunk radius at the foot and at the top, in metres")]
    public float baseRadius = .14f, topRadius = .07f;
    [Tooltip("Bird seats on the branches")]
    public Transform[] perches = new Transform[0];
    [Tooltip("Same order as perches: where each perch's branch leaves the trunk axis (may be left empty)")]
    public Transform[] branchStarts = new Transform[0];

    // Island trunk shape from work/forest_island.py: radius at the base and at the top, as shares of the full tree height (top / .79).
    const float TrunkBase = .046f, TrunkTop = .024f, TrunkShare = .79f;

    public Transform BranchStart(int perch) => perch < branchStarts.Length ? branchStarts[perch] : null;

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
            tree.height = top.position.y - trunk.position.y;
            float full = tree.height / TrunkShare;
            tree.baseRadius = full * TrunkBase;
            tree.topRadius = full * TrunkTop;
            var seats = new List<Transform>();
            var starts = new List<Transform>();
            for (int k = 0; marks.TryGetValue("Perch" + id + "_" + k, out var seat); k++)
            {
                seats.Add(seat);
                // Models from before BranchNN_M still get birds, only without squirrels on the branches.
                starts.Add(marks.TryGetValue("Branch" + id + "_" + k, out var from) ? from : null);
            }
            tree.perches = seats.ToArray();
            tree.branchStarts = starts.ToArray();
        }
    }

    void OnDrawGizmosSelected()
    {
        var foot = transform.position;
        Gizmos.color = new Color(.6f, .4f, .2f);
        Gizmos.DrawWireSphere(foot, baseRadius);
        Gizmos.DrawLine(foot, foot + Vector3.up * height);
        Gizmos.DrawWireSphere(foot + Vector3.up * height, topRadius);
        Gizmos.color = Color.cyan;
        for (int i = 0; i < perches.Length; i++)
        {
            if (!perches[i]) continue;
            Gizmos.DrawWireSphere(perches[i].position, .05f);
            var start = BranchStart(i);
            if (start) Gizmos.DrawLine(start.position, perches[i].position);
        }
    }
}
