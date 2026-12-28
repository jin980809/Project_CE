namespace ProjectCE.Core
{
    /// <summary>섬의 날씨. 이름은 기획 시트 Weather 표의 WeatherKey와 같다. 폭풍우(Storm)는 알파라 아직 저절로 오지 않는다(에디터 F12로만).</summary>
    public enum WeatherKind { Clear, Cloudy, Rain, Storm }
}
