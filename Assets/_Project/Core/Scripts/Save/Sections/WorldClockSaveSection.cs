using System;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace ProjectCE.Core
{
    /// <summary>
    /// 저장 칸 견본: 섬 날짜·시각(<see cref="WorldClock"/>). 다른 기능의 저장 칸도 이 모양을 따라 만든다.
    /// - 저장할 값만 담는 작은 클래스(<see cref="ClockSave"/>)를 두고 JToken.FromObject / ToObject로 바꾼다.
    /// - 칸 형식을 바꾸면 Version을 올리고, Restore에서 옛 version도 읽는다.
    /// - 이상한 값(음수 날짜 등)은 고쳐서 받는다.
    /// WorldClock이 어디서나 쓰는 전역 시계라서, 이 칸도 게임이 켜질 때 한 번 등록해 둔다(<see cref="RegisterOnLoad"/>).
    /// 장면에 붙는 기능은 MonoBehaviour의 OnEnable/OnDisable에서 등록·해제하면 된다.
    /// </summary>
    public sealed class WorldClockSaveSection : ISaveSection
    {
        public static readonly WorldClockSaveSection Instance = new WorldClockSaveSection();

        public string Id => "world.clock";

        public int Version => 1;

        public int Order => SaveOrder.Clock;

        public JToken Capture() => JToken.FromObject(new ClockSave { Day = WorldClock.Day, Time = WorldClock.Time });

        public void Restore(JToken data, int version)
        {
            // 저장본에 시계가 없으면(있을 수 없지만) 낮밤 기능이 처음 정한 시각을 그대로 둔다.
            if (data == null) return;

            var save = data.ToObject<ClockSave>() ?? new ClockSave();
            WorldClock.Day = Math.Max(1, save.Day);
            WorldClock.Time = save.Time >= 0 && save.Time < WorldClock.CycleSeconds ? save.Time : 0;
        }

#if UNITY_5_3_OR_NEWER
        [UnityEngine.RuntimeInitializeOnLoadMethod(UnityEngine.RuntimeInitializeLoadType.SubsystemRegistration)]
#endif
        public static void RegisterOnLoad() => SaveRegistry.Register(Instance);

        /// <summary>파일에 들어가는 모양: {"day":3,"time":512.5}</summary>
        private sealed class ClockSave
        {
            [JsonProperty("day")]
            public int Day { get; set; } = 1;

            [JsonProperty("time")]
            public float Time { get; set; }
        }
    }
}
