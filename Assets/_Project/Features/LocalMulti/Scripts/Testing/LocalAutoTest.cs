using System;
using System.Collections;
using System.Text;
using Mirror;
using ProjectCE.Core;
using ProjectCE.Features.Hunting;
using ProjectCE.Features.Inventory;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ProjectCE.Features.LocalMulti
{
    /// <summary>
    /// 로컬 멀티 자동 점검. 빌드한 게임을 명령줄 인자로 두 개 띄워, 사람이 누르지 않아도 방을 열고 들어가 동기화를 확인한다.
    ///   방장:   -ce-host -ce-name 방장 -ce-quit 120
    ///   참가자: -ce-join 127.0.0.1 -ce-name 참가자 -ce-quit 110
    /// 방장은 섬에 들어가고 15초 뒤 작업대·보관 상자(나무 5)·바닥 아이템(돌 3)을 만든다.
    /// 양쪽 모두 5초마다 "[LocalMulti 점검]" 줄로 접속 인원·작업대·상자 내용·바닥 아이템·동물 수를 로그에 남긴다.
    /// 인자가 없으면 아무것도 하지 않는다(보통 플레이에는 영향 없음).
    /// </summary>
    public sealed class LocalAutoTest : MonoBehaviour
    {
        private const float StatusInterval = 5f, HostActionDelay = 15f, JoinDelay = 10f, JoinRetry = 6f;
        private const int JoinTries = 8;

        private bool _host;
        private string _joinAddress;
        private float _quitAfter;
        private bool _hostActed;
        private static bool _attached;
        private float _islandSince = -1;

        /// <summary>명령줄에 점검 인자가 있으면 붙인다.</summary>
        public static void AttachIfRequested(LocalNetworkManager manager)
        {
            var args = Environment.GetCommandLineArgs();
            bool host = Has(args, "-ce-host");
            string join = Value(args, "-ce-join");
            if (_attached || (!host && string.IsNullOrEmpty(join))) return;
            _attached = true;
            var test = manager.gameObject.AddComponent<LocalAutoTest>();
            test._host = host;
            test._joinAddress = join;
            string name = Value(args, "-ce-name");
            if (!string.IsNullOrEmpty(name)) LocalSession.Nickname = name;
            float.TryParse(Value(args, "-ce-quit"), out test._quitAfter);
            Debug.Log("[LocalMulti 점검] 시작: " + (host ? "방장" : "참가 " + join) + ", 닉네임 " + LocalSession.Nickname);
        }

        private static bool Has(string[] args, string key) => Array.IndexOf(args, key) >= 0;

        private static string Value(string[] args, string key)
        {
            int i = Array.IndexOf(args, key);
            return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
        }

        private IEnumerator Start()
        {
            var manager = LocalNetworkManager.Instance;
            StartCoroutine(Status());
            if (_quitAfter > 0) StartCoroutine(QuitLater());
            // 로비 씬이 다 뜰 때까지 한 프레임 기다린다.
            yield return null;
            if (_host)
            {
                bool ok = manager.HostRoom("자동 점검", 0);
                Debug.Log("[LocalMulti 점검] 방 만들기 " + (ok ? "성공" : "실패: " + LocalSession.LastMessage));
                yield break;
            }
            yield return new WaitForSecondsRealtime(JoinDelay);
            for (int i = 0; i < JoinTries && !NetworkClient.isConnected; i++)
            {
                LocalSession.LastMessage = null;
                manager.JoinRoom(_joinAddress, LocalSession.GamePort);
                Debug.Log("[LocalMulti 점검] 참가 시도 " + (i + 1));
                yield return new WaitForSecondsRealtime(JoinRetry);
                if (!NetworkClient.isConnected) Debug.Log("[LocalMulti 점검] 아직 접속 안 됨: " + LocalSession.LastMessage);
            }
        }

        private IEnumerator QuitLater()
        {
            yield return new WaitForSecondsRealtime(_quitAfter);
            Debug.Log("[LocalMulti 점검] 끝(" + _quitAfter + "초)");
            Application.Quit();
        }

        private void Update()
        {
            bool onIsland = LocalIslandBootstrap.LocalSurvivor != null;
            if (!onIsland)
            {
                _islandSince = -1;
                return;
            }
            if (_islandSince < 0) _islandSince = Time.unscaledTime;
            if (!_host || _hostActed || Time.unscaledTime - _islandSince < HostActionDelay) return;
            _hostActed = true;
            HostActions(LocalIslandBootstrap.LocalSurvivor);
        }

        // 방장이 직접 지은 것처럼 만든다. 동기화 쪽은 이것이 누가 만든 것인지 모르고 똑같이 보낸다.
        private void HostActions(Transform survivor)
        {
            var forward = survivor.forward;
            forward.y = 0;
            forward = forward.sqrMagnitude > .01f ? forward.normalized : Vector3.forward;
            var right = Vector3.Cross(Vector3.up, forward);
            var bench = Workbench.Build(survivor.position + forward * 3 - right * 1.5f, Quaternion.LookRotation(forward));
            var chest = StorageChest.Build(survivor.position + forward * 3 + right * 1.5f, Quaternion.LookRotation(forward));
            // 자동 줍기에 바로 주워지지 않게 조금 멀리 떨어뜨린다.
            GroundItem.Spawn(ResourceType.Stone, 3, survivor.position - forward * 8f + Vector3.up, Vector3.up);
            Debug.Log("[LocalMulti 점검] 방장: 작업대·보관 상자·바닥 돌 3을 만들었어요 " + (bench != null) + " " + (chest != null));
            StartCoroutine(FillChestLater(chest));
        }

        // 상자 번호가 붙은 뒤(LocalBuildSync가 0.2초마다 붙임) 넣어야 다른 PC에도 간다.
        private static IEnumerator FillChestLater(StorageChest chest)
        {
            yield return new WaitForSecondsRealtime(1f);
            if (chest == null) yield break;
            StorageChest.Net?.RequestPut(chest, ResourceType.Wood, 5);
            Debug.Log("[LocalMulti 점검] 방장: 상자에 나무 5 넣기 요청 (번호 " + chest.NetId + ")");
        }

        private IEnumerator Status()
        {
            var text = new StringBuilder();
            while (true)
            {
                yield return new WaitForSecondsRealtime(StatusInterval);
                text.Clear();
                text.Append("[LocalMulti 점검] 씬 ").Append(SceneManager.GetActiveScene().name)
                    .Append(" | 서버 ").Append(NetworkServer.active).Append(" 접속 ").Append(NetworkClient.isConnected)
                    .Append(" 자리 ").Append(LocalSession.Slot).Append(" 시드 ").Append(LocalSession.Seed)
                    .Append(" | 아바타 ").Append(NetworkSurvivor.All.Count)
                    .Append(" | 작업대 ").Append(Workbench.All.Count)
                    .Append(" | 상자 ").Append(StorageChest.All.Count);
                foreach (var chest in StorageChest.All)
                {
                    int total = 0;
                    for (int i = 0; i < StorageChest.SlotCount; i++) total += chest.GetSlot(i).Count;
                    text.Append(" (안에 ").Append(total).Append(")");
                }
                text.Append(" | 바닥 아이템 ").Append(GroundItem.All.Count);
                var field = FindFirstObjectByType<IslandField>();
                if (field != null) text.Append(" | 동물 ").Append(field.AnimalCount).Append(" (").Append(field.WildlifeRole).Append(")");
                Debug.Log(text.ToString());
            }
        }
    }
}
