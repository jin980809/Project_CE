using UnityEngine;

namespace ProjectCE.Features.LocalMulti
{
    /// <summary>
    /// 예전 F8 "방 나가기" 창 자리. 12-22에 없앴다(Esc 메뉴의 "타이틀로"와 같은 일이고, 개발용 회색 창이라 게임 화면과 안 어울림).
    /// Island 씬에 아직 붙어 있어 지우면 Missing Script가 되므로 빈 채로 둔다. 씬에서 이 컴포넌트를 떼면 파일도 지운다.
    /// </summary>
    public sealed class LocalSessionHud : MonoBehaviour
    {
    }
}
