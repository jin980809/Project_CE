using ProjectCE.Core;
using UnityEditor;

namespace ProjectCE.Editor
{
    /// <summary>
    /// 에디터에서 인터넷 연결(EOS)을 끄고 LAN(KCP)만 쓰는 스위치. 한 PC에서 에디터 + 빌드로 시험할 때 켠다.
    /// (같은 PC는 EOS ID가 같아 EOS로는 서로 접속할 수 없다. 빌드 쪽은 실행 인자 -lan)
    /// 이 PC의 에디터에만 저장되고 저장소에는 올라가지 않는다. 다음 Play부터 적용된다.
    /// </summary>
    public static class LanOnlyMenu
    {
        private const string MenuPath = "ProjectCE/Network/LAN만 쓰기 (EOS 끄기)";

        [MenuItem(MenuPath)]
        private static void Toggle()
        {
            EditorPrefs.SetBool(OnlineSession.EditorLanPref, !EditorPrefs.GetBool(OnlineSession.EditorLanPref, false));
        }

        [MenuItem(MenuPath, true)]
        private static bool Validate()
        {
            Menu.SetChecked(MenuPath, EditorPrefs.GetBool(OnlineSession.EditorLanPref, false));
            return true;
        }
    }
}
