using System;
using System.Globalization;
using System.IO;
using System.Threading.Tasks;
using UnityEngine;

namespace ProjectCE.Core
{
    /// <summary>
    /// 섬 씬에서 방장 PC만 돌리는 저장 시계. <see cref="WorldSaveSession"/>을 Unity 시간에 맞춰 부른다.
    /// - 1분마다 로컬 최신 칸 저장
    /// - 날짜가 바뀌면(아침) 아침+최신 칸 저장 후 클라우드에 올림
    /// - 수동 저장(<see cref="SaveManualAsync"/>), 종료 때 저장 후 올림
    /// - 방장이 방을 나갈 때 저장 후 올림(<see cref="SaveOnLeave"/>), 에디터에서 플레이를 멈출 때 로컬 저장
    /// - 전원 기절 때 <see cref="RollbackToMorning"/> (기절 판정하는 쪽이 부른다)
    ///
    /// 쓰는 법(방장, 섬을 seed로 만들고 저장본을 되살린 뒤):
    /// <code>
    /// var store = new LocalSaveStore(WorldSaveRunner.DirectoryFor(accountId, world.WorldId));
    /// var session = new WorldSaveSession(LobbyApi.Current, world, store, IslandMapGenerator.GenVersion);
    /// var save = await session.OpenAsync();          // 새 섬이면 null, 열 수 없으면 SaveFileException
    /// // ... seed로 섬 만들기 ...
    /// if (save != null) SaveRegistry.RestoreFrom(save, session.Problems);
    /// WorldSaveRunner.Begin(session);
    /// </code>
    /// 순서 주의: 되살리기는 섬의 기능들이 켜진 <b>뒤에</b> 한다. 예를 들어 DayNightCycle은 켜질 때(OnEnable) 날짜를 1일로 되돌리므로,
    /// 그보다 먼저 되살리면 저장된 날짜가 지워진다.
    /// </summary>
    public sealed class WorldSaveRunner : MonoBehaviour
    {
        [SerializeField] private float _autosaveSeconds = 60f;
        [SerializeField] private float _quitUploadTimeoutSeconds = 10f;

        private float _sinceSave;
        private int _lastDay;
        private bool _quitting;
        private bool _left;

        // 날짜가 바뀌었는데 아침 저장을 아직 못 함(파일 잠김 등). 성공할 때까지 자동 저장 간격마다 다시 시도한다.
        private bool _morningPending;

        public static WorldSaveRunner Current { get; private set; }

        /// <summary>아침으로 되감은 직후. 참가자에게 섬 상태를 다시 보내는 쪽(LocalMulti 등)이 구독한다.</summary>
        public static event Action RolledBack;

        public WorldSaveSession Session { get; private set; }

        /// <summary>버틴 일수 = 며칠째 - 1.</summary>
        public static int DaysSurvived => Math.Max(0, WorldClock.Day - 1);

        public static string DirectoryFor(long accountId, long worldId) =>
            Path.Combine(Application.persistentDataPath, "saves",
                accountId.ToString(CultureInfo.InvariantCulture), worldId.ToString(CultureInfo.InvariantCulture));

        /// <summary>저장 시계를 켠다. 섬 씬이 내려가면 같이 사라진다.</summary>
        public static WorldSaveRunner Begin(WorldSaveSession session)
        {
            if (session == null) throw new ArgumentNullException(nameof(session));
            if (Current != null) Destroy(Current.gameObject);

            var runner = new GameObject(nameof(WorldSaveRunner)).AddComponent<WorldSaveRunner>();
            runner.Session = session;
            runner._lastDay = WorldClock.Day;
            Current = runner;

            // 아침 칸이 없으면(새 섬 첫날 등) 되감을 곳이 있도록 시작 상태를 아침 칸에 둔다.
            if (session.Store.Index.Morning == 0)
            {
                runner._morningPending = !runner.Save(morning: true);
            }

            runner.Run(session.UploadPendingAsync(), "못 올린 저장본 올리기");
            return runner;
        }

        /// <summary>지금 상태를 로컬 최신 칸에 저장. 성공하면 true.</summary>
        public bool SaveNow() => Save(morning: false);

        /// <summary>
        /// 방장이 방을 나간다(나가기 버튼·탈출·로그인 끊김): 섬이 닫히기 전에 저장하고 클라우드 올리기를 시작한다.
        /// 올리기는 기다리지 않는다. 실패하거나 끊기면 다음에 이 월드를 열 때 올린다(<see cref="Begin"/>).
        /// 한 번만 한다. 그 뒤 섬이 닫히는 동안 자동 저장이 반쯤 치워진 섬을 저장하지 않게 멈춘다.
        /// </summary>
        public void SaveOnLeave()
        {
            if (Session == null || _left) return;
            _left = true;
            if (Save(morning: false)) Run(Session.UploadPendingAsync(), "나갈 때 올리기");
        }

        /// <summary>수동 저장 버튼: 로컬 저장 후 클라우드에 올린다.</summary>
        public async Task SaveManualAsync()
        {
            if (!Save(morning: false)) return;
            await Session.UploadPendingAsync();
            Report();
        }

        /// <summary>
        /// 전원 기절: 아침 저장본으로 모든 칸(플레이어 포함)을 되돌린다.
        /// 되돌리지 못하면 false(아침 저장본 없음·다른 월드 파일·칸 되살리기 실패, 이유는 콘솔 경고). 성공하면 <see cref="RolledBack"/>을 알린다.
        /// </summary>
        public bool RollbackToMorning()
        {
            var restored = Session.RollbackToMorning();
            Report();
            if (restored == null) return false;

            _lastDay = WorldClock.Day; // 되감은 날짜로 맞춘다. (다음 아침에 다시 아침 저장)
            _morningPending = false;
            _sinceSave = 0;
            RolledBack?.Invoke();
            return true;
        }

        // 도메인 리로드를 끈 에디터에서 다시 플레이해도 지난 판의 구독·참조가 남지 않게 비운다.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            Current = null;
            RolledBack = null;
        }

        private void OnEnable() => Application.wantsToQuit += OnWantsToQuit;

        private void OnDisable() => Application.wantsToQuit -= OnWantsToQuit;

#if UNITY_EDITOR
        // 에디터에서 플레이를 멈추면 wantsToQuit이 오지 않는다. 테스트 중 마지막 1분을 잃지 않게 로컬에만 저장한다(올리기는 다음에 열 때).
        private void OnApplicationQuit()
        {
            if (Session == null || _left || _quitting) return;
            _left = true;
            Save(morning: false);
        }
#endif

        private void OnDestroy()
        {
            if (Current == this) Current = null;
        }

        private void Update()
        {
            if (Session == null || _left) return;

            // 아침에 바뀌는 것(상한 음식)이 다 바뀐 뒤를 저장한다.
            WorldMorning.Tick();
            if (WorldClock.Day > _lastDay)
            {
                // 하루가 바뀜(여러 날을 한 번에 건너뛰어도 아침 저장은 한 번).
                _lastDay = WorldClock.Day;
                _morningPending = true;
                _sinceSave = _autosaveSeconds; // 바로 저장
            }

            _sinceSave += Time.unscaledDeltaTime;
            if (_sinceSave < _autosaveSeconds) return;

            bool morning = _morningPending;
            if (Save(morning) && morning)
            {
                _morningPending = false;
                Run(Session.UploadPendingAsync(), "아침 저장 올리기");
            }
        }

        // 실패하면 false. _sinceSave를 0으로 돌려 자동 저장 간격 뒤에 다시 시도한다.
        private bool Save(bool morning)
        {
            _sinceSave = 0;
            var ok = true;
            try
            {
                Session.SaveLocal(morning, DaysSurvived);
                Debug.Log($"[Save] {(morning ? "아침·최신" : "최신")} 칸 저장 (저장본 {Session.Store.Index.Latest})");
            }
            catch (Exception e)
            {
                ok = false;
                Debug.LogError((morning ? "[WorldSaveRunner] 아침 저장 실패(다시 시도함): " : "[WorldSaveRunner] 로컬 저장 실패: ") + e);
            }

            Report();
            return ok;
        }

        // 게임을 끄려 하면 한 번 막고, 저장·올리기를 기다린 뒤(최대 _quitUploadTimeoutSeconds) 다시 끈다.
        private bool OnWantsToQuit()
        {
            if (_quitting || Session == null) return true;
            _quitting = true;
            QuitAfterUpload();
            return false;
        }

        private async void QuitAfterUpload()
        {
            try
            {
                // 이미 나가며 저장했으면(탈출 성공 포함) 그 저장본을 덮지 않는다.
                if (!_left) Save(morning: false);
                var upload = Session.UploadPendingAsync();
                await Task.WhenAny(upload, Task.Delay(TimeSpan.FromSeconds(_quitUploadTimeoutSeconds)));
                if (upload.IsFaulted) Debug.LogWarning("[WorldSaveRunner] 종료 전 올리기 실패(다음에 열 때 다시 올림): " + upload.Exception?.GetBaseException().Message);
                Report();
            }
            catch (Exception e)
            {
                Debug.LogError("[WorldSaveRunner] 종료 저장 실패: " + e);
            }
            finally
            {
                Application.Quit();
            }
        }

        private async void Run(Task task, string what)
        {
            try
            {
                await task;
            }
            catch (Exception e)
            {
                // 오프라인 등. 로컬에는 남아 있고, 다음 기회(아침·수동·종료·다음 접속)에 다시 올린다.
                Debug.LogWarning($"[WorldSaveRunner] {what} 실패(다음에 다시 올림): {e.GetBaseException().Message}");
            }

            Report();
        }

        private void Report()
        {
            if (Session == null || Session.Problems.Count == 0) return;
            foreach (var problem in Session.Problems) Debug.LogWarning("[WorldSaveRunner] " + problem);
            Session.Problems.Clear();
        }
    }
}
