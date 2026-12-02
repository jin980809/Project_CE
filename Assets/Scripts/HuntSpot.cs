using UnityEngine;

// A place in the level for the hunting game: where rats live, where rabbits may appear again, or where the campfire is.
// Without any spot of a kind, the island defaults are used (six rat clearings, rabbits anywhere on open ground,
// the campfire a few steps in front of the survivor).
public sealed class HuntSpot : MonoBehaviour
{
    public enum Kind { Rats, Rabbits, Campfire }

    public Kind kind;
    [Tooltip("Rats: how far from here they may be placed. Rabbits: how far from here new ones may appear. Unused for the campfire")]
    public float radius = 3;

    void OnDrawGizmos()
    {
        Gizmos.color = kind == Kind.Rats ? new Color(.6f, .6f, .6f) : kind == Kind.Rabbits ? new Color(.8f, .7f, .5f) : new Color(1, .5f, .1f);
        Gizmos.DrawWireSphere(transform.position, kind == Kind.Campfire ? .35f : radius);
    }
}
