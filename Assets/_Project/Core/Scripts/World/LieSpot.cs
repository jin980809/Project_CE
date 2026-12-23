using System.Collections.Generic;
using UnityEngine;

namespace ProjectCE.Core
{
    /// <summary>
    /// 생존자가 E로 누울 수 있는 곳(침대). 침대(Inventory)가 붙이고, 생존자(Hunting)가 찾아 쓰고, 멀티(LocalMulti)가 누가 누웠는지 맞춘다.
    /// 기능끼리 직접 참조하지 않도록 Core에 둔다.
    /// </summary>
    public sealed class LieSpot : MonoBehaviour
    {
        private static readonly List<LieSpot> Spots = new List<LieSpot>();

        private Vector3 _at, _facing = Vector3.forward;

        /// <summary>섬에 놓인 누울 곳 전부.</summary>
        public static IReadOnlyList<LieSpot> All => Spots;

        /// <summary>이 PC의 생존자가 지금 누워 있는 곳. 없으면 null.</summary>
        public static LieSpot Mine { get; set; }

        /// <summary>이 거리(m) 안(가장자리에서)에서 E로 눕는다.</summary>
        public float Reach { get; private set; } = 1.3f;

        /// <summary>다른 PC의 사람이 누워 있으면 true(한 침대에 한 명).</summary>
        public bool Taken { get; set; }

        /// <summary>누운 뒤에 방장이 다른 사람 자리라고 알려 왔다. 생존자 쪽이 보고 일어난다.</summary>
        public bool Evicted { get; set; }

        /// <summary>몸을 둘 자리(발 기준점)와 몸이 보는 쪽.</summary>
        public Vector3 LiePoint => transform.TransformPoint(_at);
        public Quaternion LieRotation => Quaternion.LookRotation(transform.TransformDirection(_facing), Vector3.up);

        /// <summary>at·facing은 이 오브젝트 기준.</summary>
        public void Setup(Vector3 at, Vector3 facing)
        {
            _at = at;
            _facing = facing;
        }

        private void OnEnable() => Spots.Add(this);
        private void OnDisable() => Spots.Remove(this);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetRegistry()
        {
            Spots.Clear();
            Mine = null;
        }
    }
}
