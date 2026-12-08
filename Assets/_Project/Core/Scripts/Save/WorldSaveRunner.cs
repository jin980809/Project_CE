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
    /// </summary>
    public sealed class WorldSaveRunner : MonoBehaviour
    {
        [SerializeField] private float _autosaveSeconds = 60f;
        [SerializeField] private float _quitUploadTimeoutSeconds = 10f;

        private float _sinceSave;
        private int _lastDay;
        private bool _quitting;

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

            // 새 섬 첫날: 되감을 아침이 있도록 시작 상태를 아침 칸에 둔다.
            if (session.Store.Index.Morning == 0)
            {
                runner.Save(morning: true);
            }

            runner.Run(session.UploadPendingAsync(), "못 올린 저장본 올리기");
            return runner;
        }

        /// <summary>지금 상태를 로컬 최신 칸에 저장.</summary>
        public void SaveNow() => Save(morning: false);

        /// <summary>수동 저장 버튼: 로컬 저장 후 클라우드에 올린다.</summary>
        public async Task SaveManualAsync()
        {
            Save(morning: false);
            await Session.UploadPendingAsync();
            Report();
        }

        /// <summary>
        /// 전원 기절: 아침 저장본으로 모든 칸(플레이어 포함)을 되돌린다. 아침 저장본이 없으면 false.
        /// 되돌린 뒤 <see cref="RolledBack"/>을 알린다.
        /// </summary>
        public bool RollbackToMorning()
        {
            var restored = Session.RollbackToMorning();
            Report();
            if (restored == null) return false;

            _lastDay = WorldClock.Day; // 되감은 날짜로 맞춘다. (다음 아침에 다시 아침 저장)
            _sinceSave = 0;
            RolledBack?.Invoke();
            return true;
        }

        private void OnEnable() => Application.wantsToQuit += OnWantsToQuit;

        private void OnDisable() => Application.wantsToQuit -= OnWantsToQuit;

        private void OnDestroy()
        {
            if (Current == this) Current = null;
        }

        private void Update()
        {
            if (Session == null) return;

            if (WorldClock.Day > _lastDay)
            {
                _lastDay = WorldClock.Day;
                Save(morning: true);
                Run(Session.UploadPendingAsync(), "아침 저장 올리기");
                return;
            }

            _sinceSave += Time.unscaledDeltaTime;
            if (_sinceSave >= _autosaveSeconds)
            {
                Save(morning: false);
            }
        }

        private void Save(bool morning)
        {
            _sinceSave = 0;
            try
            {
                Session.SaveLocal(morning, DaysSurvived);
            }
            catch (Exception e)
            {
                Debug.LogError("[WorldSaveRunner] 로컬 저장 실패: " + e);
            }

            Report();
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
                Save(morning: false);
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
