using System;
using ProjectCE.Core;

namespace ProjectCE.Features.HostAuthority
{
    /// <summary>
    /// 방장이 들고 있는 참가자 한 명의 가방 사본(B4). 칸 배치와 쌓이는 규칙은 PlayerInventory와 같다.
    /// 방장 판정은 참가자 PC가 아니라 이 사본을 보고 한다. 나중에 세이브의 플레이어 칸도 이 값을 저장한다.
    ///
    /// Unity 없이 도는 순수 코드다(서버 테스트 프로젝트에서 자동 테스트). 쌓이는 개수는 밖에서 받는다(데이터 테이블·인벤토리 설정).
    /// </summary>
    public sealed class HostBag
    {
        private readonly ResourceType[] _types;
        private readonly int[] _counts;
        // 남은 내구도. 0이면 닳지 않는 것이거나 새것(Core ItemDurability와 같은 약속).
        private readonly int[] _durabilities;
        private readonly Func<ResourceType, int> _stackFor;

        /// <param name="slotCount">퀵슬롯과 가방을 합친 칸 수 (PlayerInventory.SlotCount).</param>
        /// <param name="stackFor">한 칸에 쌓이는 개수 (PlayerInventory.StackFor).</param>
        public HostBag(int slotCount, Func<ResourceType, int> stackFor)
        {
            if (slotCount < 1) throw new ArgumentOutOfRangeException(nameof(slotCount));
            _types = new ResourceType[slotCount];
            _counts = new int[slotCount];
            _durabilities = new int[slotCount];
            _stackFor = stackFor ?? throw new ArgumentNullException(nameof(stackFor));
        }

        public int SlotCount => _counts.Length;

        /// <summary>바뀔 때마다 1씩 오른다. 참가자와 같은 가방을 보고 있는지 맞춰 볼 때 쓴다.</summary>
        public int Revision { get; private set; }

        public bool InRange(int index) => index >= 0 && index < _counts.Length;
        public bool IsEmpty(int index) => _counts[index] <= 0;
        public ResourceType TypeAt(int index) => _types[index];
        public int CountAt(int index) => _counts[index];
        public int DurabilityAt(int index) => _durabilities[index];
        public int StackFor(ResourceType type) => Math.Max(1, _stackFor(type));

        public int Count(ResourceType type)
        {
            int total = 0;
            for (int i = 0; i < _counts.Length; i++)
                if (_counts[i] > 0 && _types[i] == type) total += _counts[i];
            return total;
        }

        /// <summary>
        /// 가방 전체를 덮어쓴다(참가자 보고, 세이브 되살리기). 칸 수가 다르거나 값이 말이 안 되면 false이고 바꾸지 않는다.
        /// 한 칸 최대치를 넘는 개수도 거절한다(조작이거나 규칙이 서로 다름).
        /// </summary>
        /// <param name="durabilities">칸마다 남은 내구도. null이면 모두 0(새것).</param>
        public bool Load(int[] types, int[] counts, int[] durabilities = null)
        {
            if (types == null || counts == null || types.Length != _counts.Length || counts.Length != _counts.Length) return false;
            if (durabilities != null && durabilities.Length != _counts.Length) return false;
            for (int i = 0; i < counts.Length; i++)
            {
                if (counts[i] < 0 || durabilities != null && durabilities[i] < 0) return false;
                if (counts[i] == 0) continue;
                if (!Enum.IsDefined(typeof(ResourceType), types[i])) return false;
                if (counts[i] > StackFor((ResourceType)types[i])) return false;
            }
            for (int i = 0; i < counts.Length; i++)
            {
                _types[i] = counts[i] > 0 ? (ResourceType)types[i] : default;
                _counts[i] = counts[i];
                _durabilities[i] = counts[i] > 0 && durabilities != null ? durabilities[i] : 0;
            }
            Revision++;
            return true;
        }

        /// <summary>메시지·세이브용으로 지금 가방을 복사한다. 빈 칸은 종류 0, 개수 0. 내구도는 <see cref="DurabilityAt"/>로 따로 읽는다.</summary>
        public void Snapshot(out int[] types, out int[] counts)
        {
            types = new int[_counts.Length];
            counts = new int[_counts.Length];
            for (int i = 0; i < _counts.Length; i++)
            {
                if (_counts[i] <= 0) continue;
                types[i] = (int)_types[i];
                counts[i] = _counts[i];
            }
        }

        /// <summary>한 칸에서 amount개를 뺀다. 판정을 통과한 뒤에만 부른다. 뺀 개수를 돌려준다.</summary>
        public int TakeFrom(int index, int amount)
        {
            if (!InRange(index) || amount <= 0 || _counts[index] <= 0) return 0;
            int take = Math.Min(amount, _counts[index]);
            _counts[index] -= take;
            if (_counts[index] <= 0)
            {
                _types[index] = default;
                _durabilities[index] = 0;
            }
            Revision++;
            return take;
        }

        /// <summary>
        /// 넣는다. PlayerInventory.Add와 같은 순서: 같은 종류가 쌓인 칸 → 빈 칸 앞에서부터. 넣은 개수를 돌려준다.
        /// 참가자 PC와 같은 칸에 들어가야 칸 번호로 주고받는 요청이 어긋나지 않는다.
        /// </summary>
        public int Add(ResourceType type, int amount)
        {
            if (amount <= 0) return 0;
            int stack = StackFor(type);
            int left = amount;
            for (int i = 0; i < _counts.Length && left > 0; i++)
            {
                if (_counts[i] <= 0 || _types[i] != type) continue;
                int put = Math.Min(left, stack - _counts[i]);
                if (put <= 0) continue;
                _counts[i] += put;
                left -= put;
            }
            for (int i = 0; i < _counts.Length && left > 0; i++)
            {
                if (_counts[i] > 0) continue;
                int put = Math.Min(left, stack);
                _types[i] = type;
                _counts[i] = put;
                left -= put;
            }
            int added = amount - left;
            if (added > 0) Revision++;
            return added;
        }
    }
}
