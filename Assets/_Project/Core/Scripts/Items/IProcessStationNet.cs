namespace ProjectCE.Core
{
    /// <summary>
    /// 모닥불·정제기 칸에 넣고 빼는 것을 네트워크로 보내는 쪽(로컬 멀티의 LocalStationSync). 없으면(혼자) 칸에 바로 넣고 뺀다.
    /// 보관 상자(IStorageNet)와 같은 방식: 방장이 순서대로 판정하고, 못 들어간 것과 꺼낸 것을 부탁한 사람 가방에 돌려준다.
    /// </summary>
    public interface IProcessStationNet
    {
        /// <summary>이 PC가 칸의 결과를 정하는지(방장). 아니면 증류가 끝난 것을 방장이 알려 줄 때까지 기다린다.</summary>
        bool Decides { get; }

        /// <summary>가방에서 이미 뺀 type amount개를 station의 빈 칸에 넣어 달라고 한다.</summary>
        void RequestPut(ProcessStation station, ResourceType type, int amount);

        /// <summary>station의 slot 칸을 비우고 받을 것을 달라고 한다.</summary>
        void RequestTake(ProcessStation station, int slot);

        /// <summary>조리를 마친 요리를 station 옆 side 자리에 놓아 달라고 한다. 재료는 가방에서 이미 뺀 뒤 부른다(빈 물그릇과, 놓지 못했을 때의 재료는 방장이 돌려준다).</summary>
        void RequestMeal(ProcessStation station, int side, Meal meal);

        /// <summary>side 자리의 요리를 한 그릇 떠 달라고 한다. 뜬 그릇은 <see cref="Meal.Served"/>로 온다.</summary>
        void RequestBowl(ProcessStation station, int side);
    }
}
