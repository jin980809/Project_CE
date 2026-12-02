using UnityEngine;

namespace ProjectCE.Features.Hunting
{
    // A place in the level for the hunting game: where rats live, where rabbits may appear again, or where the campfire is.
    // Without any spot of a kind, the island defaults are used (six rat clearings, rabbits anywhere on open ground,
    // the campfire a few steps in front of the survivor).
    public sealed class HuntSpot : MonoBehaviour
    {
        public enum Kind { Rats, Rabbits, Campfire }

        [SerializeField] private Kind _kind;
        [Tooltip("Rats: how far from here they may be placed. Rabbits: how far from here new ones may appear. Unused for the campfire")]
        [SerializeField] private float _radius = 3;

        public Kind SpotKind => _kind;
        public float Radius => _radius;

        void OnDrawGizmos()
        {
            Gizmos.color = _kind == Kind.Rats ? new Color(.6f, .6f, .6f) : _kind == Kind.Rabbits ? new Color(.8f, .7f, .5f) : new Color(1, .5f, .1f);
            Gizmos.DrawWireSphere(transform.position, _kind == Kind.Campfire ? .35f : _radius);
        }
    }
}
