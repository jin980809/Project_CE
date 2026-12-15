using ProjectCE.Core;
using UnityEngine;

namespace ProjectCE.Features.EosNetwork
{
    /// <summary>
    /// 게임이 켜지면 EOS 로그인을 미리 시작하고, 아웃게임·로컬 멀티가 쓸 수 있게 <see cref="OnlineSession"/>에 등록한다.
    /// 방을 만들 때쯤이면 로그인이 끝나 있어 방장 인터넷 주소를 바로 올릴 수 있다.
    /// 설정 파일(Config/eos.secret.json)이 없거나 LAN만 쓰기면 아무것도 하지 않는다(지금처럼 KCP만).
    /// </summary>
    internal static class EosNetworkBootstrap
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Start()
        {
            if (OnlineSession.LanOnly)
            {
                Debug.Log("[EOS] LAN만 쓰기라 인터넷 연결(EOS)을 켜지 않습니다.");
                return;
            }

            if (!System.IO.File.Exists(EosConfig.FilePath))
            {
                return;
            }

            EosPlatform.Ensure();
            OnlineSession.Register(
                () => EosPlatform.Instance != null && EosPlatform.Instance.IsLoggedIn ? OnlineSession.AddressPrefix + EosPlatform.Instance.LocalAddress : null,
                () => EosPlatform.Instance != null && EosPlatform.Instance.IsStarting,
                SessionTransport.Install);
        }
    }
}
