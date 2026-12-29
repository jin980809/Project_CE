namespace ProjectCE.Core
{
    /// <summary>냄비나 프라이팬에서 뜬 요리 한 그릇. 가방에 담지 않고 뜬 사람이 그 자리에서 먹는다.</summary>
    public struct StewBowl
    {
        public string Name;
        public float Hunger, Thirst;
        /// <summary>먹으면 차는 HP. 대표 요리가 더 많다.</summary>
        public float Heal;
        /// <summary>독 열매가 들어간 요리인지. 먹으면 중독되고, 섬에서 독 열매가 밝혀진다.</summary>
        public bool PoisonBerry;
    }
}
