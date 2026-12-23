namespace ProjectCE.Core
{
    /// <summary>음식·물을 먹고 마시는 생존자. 가방 창·퀵슬롯은 이 인터페이스로 먹이고, 포만감·수분은 생존자 쪽이 관리합니다.</summary>
    public interface IEater
    {
        /// <summary>지금 food를 먹을(마실) 수 있는지(쓰러짐·다른 동작 중·배부름·목마르지 않음이면 false)와 그 까닭.</summary>
        bool CanEat(ResourceType food, out string reason);

        /// <summary>
        /// food 1개를 먹기(마시기) 시작합니다. 좌클릭을 누르고 있는 동안 이어지고, 삼키기 전에 떼면 그만둡니다.
        /// 삼키는 순간 먹는 쪽이 가방에서 1개를 빼고 효과를 줍니다(물이면 빈 그릇도 돌려줌).
        /// </summary>
        void Eat(ResourceType food);
    }
}
