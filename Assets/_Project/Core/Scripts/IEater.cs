namespace ProjectCE.Core
{
    /// <summary>음식·물을 먹고 마시는 생존자. 가방 창·퀵슬롯은 이 인터페이스로 먹이고, 포만감·수분은 생존자 쪽이 관리합니다.</summary>
    public interface IEater
    {
        /// <summary>지금 food를 먹을(마실) 수 있는지(쓰러짐·다른 동작 중·배부름·목마르지 않음이면 false)와 그 까닭.</summary>
        bool CanEat(ResourceType food, out string reason);

        /// <summary>food 1개를 먹습니다(마십니다). 가방에서 빼는 것은 부른 쪽이 합니다. 물이면 빈 그릇은 먹는 쪽이 돌려줍니다.</summary>
        void Eat(ResourceType food);
    }
}
