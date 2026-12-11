namespace ProjectCE.Core
{
    /// <summary>
    /// 모닥불·증류기 칸에 넣고 빼는 것을 네트워크로 보내는 쪽(로컬 멀티의 LocalStationSync). 없으면(혼자) 칸에 바로 넣고 뺀다.
    /// 보관 상자(IStorageNet)와 같은 방식: 방장이 순서대로 판정하고, 못 들어간 것과 꺼낸 것을 부탁한 사람 가방에 돌려준다.
    /// </summary>
    public interface IProcessStationNet
    {
        /// <summary>가방에서 이미 뺀 type amount개를 station의 빈 칸에 넣어 달라고 한다.</summary>
        void RequestPut(ProcessStation station, ResourceType type, int amount);

        /// <summary>station의 slot 칸을 비우고 받을 것을 달라고 한다.</summary>
        void RequestTake(ProcessStation station, int slot);
    }
}
