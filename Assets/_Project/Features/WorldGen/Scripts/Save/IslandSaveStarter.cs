using System.Collections;
using ProjectCE.Core;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ProjectCE.Features.WorldGen
{
    /// <summary>
    /// 아웃게임에서 월드를 골라 방장으로 섬에 들어왔을 때(<see cref="WorldLaunch.HasWorld"/>) 저장을 켠다.
    /// 섬이 만들어지면(<see cref="IslandWorld.Built"/>) 저장본을 되살리고 저장 시계(<see cref="WorldSaveRunner"/>)를 켠다.
    ///
    /// 누가 섬을 만들든(지금은 임시 로컬 멀티의 섬 시작 코드) 상관없이 동작하게, 그 코드를 고치지 않고 씬이 열릴 때 섬을 찾아 붙는다.
    /// WorldLaunch는 아웃게임의 방 만들기에서만 채워지므로, 임시 로비나 테스트 씬으로 들어오면 아무것도 하지 않는다.
    ///
    /// 왜 한 프레임 기다리나: 섬 기능들이 켜지고(OnEnable·Start) 난 뒤에 되살려야 한다.
    /// 예를 들어 DayNightCycle은 켜질 때 날짜를 1일로 되돌리므로, 먼저 되살리면 저장된 날짜가 지워진다.
    /// </summary>
    public sealed class IslandSaveStarter : MonoBehaviour
    {
        private IslandWorld _world;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Hook()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
        }

        // 씬의 Awake·OnEnable 뒤, Start 전에 불린다. 섬은 Awake에서 이미 만들어졌을 수도, 아직일 수도 있다.
        private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            var world = IslandWorld.Current;
            if (!WorldLaunch.HasWorld || world == null || world.gameObject.scene != scene) return;
            if (world.GetComponent<IslandSaveStarter>() != null) return;

            if (world.Map != null)
            {
                world.gameObject.AddComponent<IslandSaveStarter>()._world = world;
                return;
            }

            void OnBuilt(IslandWorld built)
            {
                built.Built -= OnBuilt;
                if (built != null && built.GetComponent<IslandSaveStarter>() == null)
                    built.gameObject.AddComponent<IslandSaveStarter>()._world = built;
            }
            world.Built += OnBuilt;
        }

        private IEnumerator Start()
        {
            yield return null;

            if (!WorldLaunch.HasWorld || WorldLaunch.Session == null) yield break;

            // 다른 seed로 만든 섬을 이 월드에 저장하면 저장본이 망가진다. 그럴 땐 저장을 켜지 않는다.
            if (_world == null || _world.Seed != (ulong)WorldLaunch.Seed)
            {
                Debug.LogError($"[Save] 섬 seed({(_world != null ? _world.Seed : 0)})가 월드 seed({WorldLaunch.Seed})와 달라 저장을 켜지 않습니다.", this);
                yield break;
            }

            var session = WorldLaunch.Session;
            if (WorldLaunch.Save != null && !SaveRegistry.RestoreFrom(WorldLaunch.Save, session.Problems))
            {
                // 일부 칸을 못 되살렸다. 이대로 저장하면 빠진 칸이 새 상태로 덮이므로 저장을 켜지 않는다.
                foreach (var problem in session.Problems) Debug.LogError("[Save] " + problem, this);
                Debug.LogError("[Save] 저장본을 되살리지 못해 저장을 켜지 않습니다. 방을 나갔다가 다시 열어 주세요.", this);
                yield break;
            }

            WorldSaveRunner.Begin(session);
            Debug.Log($"[Save] 월드 {WorldLaunch.World.WorldId} 저장 시작 (저장본 {(WorldLaunch.Save == null ? "없음, 새 섬" : WorldLaunch.Save.SaveIndex.ToString())})", this);
        }
    }
}
