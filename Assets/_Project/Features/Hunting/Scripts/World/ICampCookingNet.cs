namespace ProjectCE.Features.Hunting
{
    /// <summary>
    /// 로컬 멀티에서 모닥불 꼬치·그릇을 방장 기준으로 맞추는 쪽(LocalMulti의 LocalCampSync가 구현).
    /// <see cref="Camp.Net"/>가 있으면 모닥불은 직접 올리거나 꺼내지 않고 여기에 부탁한다.
    /// 올릴 재료는 부탁하기 전에 가방에서 빼고, 방장이 못 올리면 돌려받는다. 꺼낸 것은 방장이 허락한 뒤 가방에 들어온다.
    /// </summary>
    public interface ICampCookingNet
    {
        /// <summary>날고기 한 점을 꼬치에 올려 달라(small = 작은 고기).</summary>
        void RequestPut(Camp camp, Camp.Item from);

        /// <summary>그릇을 올려 달라(kind = <see cref="Camp.PotKind"/>).</summary>
        void RequestPot(Camp camp, byte kind);

        /// <summary>꼬치 slot의 다 구운 고기를 꺼내 달라.</summary>
        void RequestTakeMeat(Camp camp, int slot);

        /// <summary>다 끓은(증류된) 그릇을 꺼내 달라.</summary>
        void RequestTakePot(Camp camp);
    }
}
