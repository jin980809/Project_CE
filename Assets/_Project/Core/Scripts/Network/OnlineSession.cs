using System;
using System.Threading;
using System.Threading.Tasks;
using Mirror;
using UnityEngine;

namespace ProjectCE.Core
{
    /// <summary>
    /// 인터넷 플레이(EOS P2P)를 아웃게임·로컬 멀티가 EOS 기능 폴더를 직접 참조하지 않고 쓰게 하는 연결점.
    /// EosNetwork 기능이 게임 시작 때 <see cref="Register"/>로 채운다. 채워지지 않았으면(설정 파일 없음 등) 지금처럼 LAN(KCP)만 쓴다.
    ///
    /// 주소 규칙: 인터넷 방장 주소는 "eos:" + EOS ProductUserId(32자), 같은 공유기 방장 주소는 IP. 참가자는 주소 모양으로 연결 방법을 고른다.
    /// 방장은 둘 다 방에 올리고, 참가자는 <see cref="PickAddress"/>로 자기가 쓸 수 있는 쪽을 고른다.
    ///
    /// 한 PC에서 두 개를 띄워 시험할 때는 EOS ID가 같아 서로 접속할 수 없으므로 LAN만 쓴다:
    /// 빌드는 실행할 때 <c>-lan</c>, 에디터는 메뉴 ProjectCE/Network/LAN만 쓰기.
    /// </summary>
    public static class OnlineSession
    {
        public const string AddressPrefix = "eos:";
        public const string LanArgument = "-lan";
        public const string EditorLanPref = "ProjectCE.Network.LanOnly";

        private static Func<string> _localAddress;
        private static Func<bool> _starting;
        private static Action<NetworkManager> _install;
        private static bool? _lanOnly;

        /// <summary>LAN(KCP)만 쓰는지. 실행 인자 -lan 또는 에디터 메뉴.</summary>
        public static bool LanOnly
        {
            get
            {
                if (_lanOnly == null)
                {
                    var lan = Array.IndexOf(Environment.GetCommandLineArgs(), LanArgument) >= 0;
#if UNITY_EDITOR
                    lan |= UnityEditor.EditorPrefs.GetBool(EditorLanPref, false);
#endif
                    _lanOnly = lan;
                }

                return _lanOnly.Value;
            }
        }

        /// <summary>인터넷 플레이를 쓸 수 있는지(EOS 로그인 끝남).</summary>
        public static bool Ready => !string.IsNullOrEmpty(LocalAddress);

        /// <summary>방에 등록할 이 PC의 인터넷 주소("eos:..."). 쓸 수 없으면 null.</summary>
        public static string LocalAddress => LanOnly ? null : _localAddress?.Invoke();

        /// <summary>EOS 로그인이 아직 진행 중인지(곧 <see cref="Ready"/>가 될 수 있음). 실패했거나 EOS를 안 쓰면 false.</summary>
        public static bool Starting => !LanOnly && _starting != null && _starting();

        /// <summary>
        /// EOS 로그인이 진행 중이면 끝날 때까지(최대 seconds초) 기다린다. 게임을 켜자마자 방을 만들면
        /// 로그인 전이라 인터넷 주소 없이 방이 올라가 다른 공유기 사람이 못 들어오므로, 방 만들기·참가 전에 부른다.
        /// </summary>
        public static async Task WaitUntilSettledAsync(float seconds = 10f, CancellationToken ct = default)
        {
            var giveUpAt = DateTime.UtcNow.AddSeconds(seconds);
            while (Starting && DateTime.UtcNow < giveUpAt)
            {
                await Task.Delay(100, ct);
            }
        }

        /// <summary>
        /// 참가자: 방장이 올린 두 주소 중 접속할 주소를 고른다. 내 PC가 EOS를 쓸 수 있고 방장도 EOS 주소가 있으면 EOS(다른 공유기에서도 됨),
        /// 아니면 IP(같은 공유기에서만 됨).
        /// </summary>
        public static string PickAddress(string lanAddress, string onlineAddress) =>
            Ready && IsOnlineAddress(onlineAddress) ? onlineAddress : lanAddress;

        /// <summary>인터넷 주소인지(아니면 IP).</summary>
        public static bool IsOnlineAddress(string address) =>
            address != null && address.StartsWith(AddressPrefix, StringComparison.OrdinalIgnoreCase);

        /// <summary>
        /// NetworkManager가 LAN(KCP)과 인터넷(EOS)을 같이 쓰게 한다. 방장은 둘 다 듣고, 참가자는 주소 모양으로 고른다.
        /// StartHost·StartClient 전에 부른다. 여러 번 불러도 된다. EOS를 쓸 수 없으면 아무것도 하지 않는다.
        /// </summary>
        public static void Prepare(NetworkManager manager)
        {
            if (manager == null || LanOnly || _install == null)
            {
                return;
            }

            _install(manager);
        }

        /// <summary>
        /// 방장이 같은 공유기용 포트(KCP)를 못 열고 인터넷(EOS)으로만 방을 열었는지. 방을 열 때마다 다시 정해진다.
        /// 왜: 유니티 에디터나 다른 게임 창이 7777번을 쓰고 있으면 예전에는 방 자체가 안 열렸다(12-18 빌드 테스트).
        /// </summary>
        public static bool LanBlocked { get; private set; }

        /// <summary>EosNetwork가 방을 열 때 부른다.</summary>
        public static void ReportLanBlocked(bool blocked) => LanBlocked = blocked;

        /// <summary>EosNetwork가 부른다.</summary>
        public static void Register(Func<string> localAddress, Func<bool> starting, Action<NetworkManager> install)
        {
            _localAddress = localAddress;
            _starting = starting;
            _install = install;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetOnPlay()
        {
            // 에디터에서 Play마다 메뉴 설정을 다시 읽는다.
            _lanOnly = null;
            _localAddress = null;
            _starting = null;
            _install = null;
            LanBlocked = false;
        }
    }
}
