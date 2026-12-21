using System.Collections.Generic;
using UnityEngine;

namespace ProjectCE.Features.Inventory
{
    /// <summary>
    /// 지금 할 일이 있는 채집물(흔들리는 중, 사라져 있는 중)만 매 프레임 돌린다.
    /// 섬의 채집물은 1만 개가 넘는데 대부분 가만히 있다. 저마다 Update를 두면 불리는 것만으로 프레임마다 몇 ms가 든다(12-21 게임 CPU 측정).
    /// </summary>
    internal sealed class ResourceNodeTicker : MonoBehaviour
    {
        private static readonly List<ResourceNode> Awakened = new List<ResourceNode>();
        private static ResourceNodeTicker _instance;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetAll()
        {
            Awakened.Clear();
            _instance = null;
        }

        /// <summary>node를 다음 프레임부터 돌린다. 같은 것을 두 번 넣지 않는 것은 부르는 쪽(ResourceNode.Wake)이 지킨다.</summary>
        internal static void Add(ResourceNode node)
        {
            Awakened.Add(node);
            if (_instance != null) return;
            var go = new GameObject(nameof(ResourceNodeTicker));
            DontDestroyOnLoad(go);
            _instance = go.AddComponent<ResourceNodeTicker>();
        }

        private void Update()
        {
            // 도는 중에 새로 들어온 것은 맨 뒤에 붙으므로 뒤에서부터 돈다.
            for (int i = Awakened.Count - 1; i >= 0; i--)
            {
                var node = Awakened[i];
                if (node != null && node.Tick()) continue;
                int last = Awakened.Count - 1;
                Awakened[i] = Awakened[last];
                Awakened.RemoveAt(last);
            }
        }
    }
}
