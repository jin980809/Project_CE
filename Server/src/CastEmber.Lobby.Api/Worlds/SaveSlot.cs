namespace CastEmber.Lobby.Api.Worlds;

/// <summary>
/// 월드 저장본 칸. 주소와 DB에는 소문자 이름(latest, morning)으로 쓴다.
/// </summary>
public enum SaveSlot
{
    /// <summary>가장 최근 저장본. 모든 업로드가 이 칸을 갱신한다.</summary>
    Latest,

    /// <summary>그날 아침 자동 저장본. 전원이 기절하면 이 시점으로 롤백한다.</summary>
    Morning,
}

public static class SaveSlotNames
{
    public const string Latest = "latest";
    public const string Morning = "morning";

    public static string ToName(this SaveSlot slot) => slot == SaveSlot.Morning ? Morning : Latest;

    public static bool TryParse(string? name, out SaveSlot slot)
    {
        switch (name)
        {
            case Latest:
                slot = SaveSlot.Latest;
                return true;
            case Morning:
                slot = SaveSlot.Morning;
                return true;
            default:
                slot = default;
                return false;
        }
    }
}
