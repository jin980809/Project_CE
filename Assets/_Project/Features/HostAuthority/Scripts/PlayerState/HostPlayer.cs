using System;
using ProjectCE.Core;

namespace ProjectCE.Features.HostAuthority
{
    /// <summary>
    /// 방장이 들고 있는 참가자 한 명의 상태. 지금은 가방(B4)만, 체력 등(B2)은 이후 추가한다.
    ///
    /// 전환 기간 메모: 줍기·채집·제작 같은 "가방에 들어오는 일"이 아직 참가자 PC에서 일어난다.
    /// 그래서 당분간은 참가자가 가방이 바뀔 때마다 통째로 보고하고(<see cref="AcceptReport"/>), 방장은 그걸 사본으로 받는다.
    /// 들어오는 일을 하나씩 방장 판정으로 바꾸면 그만큼 보고를 믿지 않아도 되고, 다 바꾸면 보고를 없앤다.
    /// </summary>
    public sealed class HostPlayer
    {
        public HostPlayer(int connectionId, int slotCount, Func<ResourceType, int> stackFor)
        {
            ConnectionId = connectionId;
            Bag = new HostBag(slotCount, stackFor);
        }

        public int ConnectionId { get; }
        public HostBag Bag { get; }

        /// <summary>참가자에게서 가방 보고를 한 번이라도 받았다. 그 전에는 가방 판정을 모두 거절한다.</summary>
        public bool BagKnown { get; private set; }

        /// <summary>방장이 마지막으로 답한 요청 번호. 참가자는 결과를 적용한 뒤 이 번호를 보고에 실어 보낸다.</summary>
        public int LastAnswered { get; private set; }

        /// <summary>새 요청 번호를 받았을 때 부른다. 같은 번호를 두 번 처리하지 않게 한다(재전송·조작). 처음 보는 번호면 true.</summary>
        public bool TryBegin(int requestId)
        {
            if (requestId <= LastAnswered) return false;
            LastAnswered = requestId;
            return true;
        }

        /// <summary>
        /// 참가자의 가방 보고를 받는다. 방장이 답한 결과를 아직 적용하지 않은 보고(appliedRequest &lt; LastAnswered)는 버린다.
        /// 예: 철 3개 버리기를 허락해 사본에서 뺐는데, 참가자가 빼기 전에 보낸 보고로 다시 3개가 생기면 또 버릴 수 있다(복사).
        /// 받아들였으면 true.
        /// </summary>
        public bool AcceptReport(int appliedRequest, int[] types, int[] counts)
        {
            if (appliedRequest < LastAnswered) return false;
            if (!Bag.Load(types, counts)) return false;
            BagKnown = true;
            return true;
        }
    }
}
