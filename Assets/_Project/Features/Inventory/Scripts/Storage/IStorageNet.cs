using ProjectCE.Core;

namespace ProjectCE.Features.Inventory
{
    /// <summary>
    /// 상자에 넣고 빼는 것을 네트워크로 보내는 쪽(로컬 멀티의 LocalStorageSync). 없으면(혼자) 상자에 바로 넣고 뺀다.
    /// 멀티에서는 방장이 순서대로 판정해서, 넣은 것 중 못 들어간 것과 뺀 것을 돌려준다(StorageChest.GiveToLocal).
    /// </summary>
    public interface IStorageNet
    {
        /// <summary>가방에서 이미 뺀 type amount개(남은 내구도 durability)를 chest에 넣어 달라고 한다.</summary>
        void RequestPut(StorageChest chest, ResourceType type, int amount, int durability);

        /// <summary>chest의 slot 칸에서 type을 amount개까지 빼 달라고 한다.</summary>
        void RequestTake(StorageChest chest, int slot, ResourceType type, int amount);
    }
}
