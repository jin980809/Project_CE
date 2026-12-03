namespace ProjectCE.Core
{
    /// <summary>음식을 먹는 생존자. 가방 창·퀵슬롯은 이 인터페이스로 먹이고, 허기는 생존자 쪽이 관리합니다.</summary>
    public interface IEater
    {
        /// <summary>지금 먹을 수 있는지(쓰러짐·다른 동작 중이면 false)와 그 까닭.</summary>
        bool CanEat(out string reason);

        /// <summary>food 1개를 먹습니다. 가방에서 빼는 것은 부른 쪽이 합니다.</summary>
        void Eat(ResourceType food);
    }
}
