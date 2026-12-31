namespace ProjectCE.Features.Farming
{
    /// <summary>농사·목축에서 사람이 하는 일. 멀티에서 번호로 보내므로 순서를 바꾸지 않는다.</summary>
    public enum FarmOp : byte
    {
        Till,
        /// <summary>괭이로 밭을 도로 맨땅으로.</summary>
        Untill,
        Plant,
        Water,
        /// <summary>다 자란 밭작물 거두기, 들작물 캐기.</summary>
        Harvest,
        PlaceTrough,
        /// <summary>먹이통에 먹이 넣기.</summary>
        Feed,
        /// <summary>올가미로 야생 동물 잡기.</summary>
        Catch,
        /// <summary>다 자란 가축을 도로 안아 들기.</summary>
        Lift,
        /// <summary>잡은 동물 내려놓기.</summary>
        Release,
    }
}
