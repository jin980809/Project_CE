using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace ProjectCE.Core
{
    /// <summary>
    /// 저장 칸 "world.gimmicks": 연료통 기믹 상태 값(<see cref="GimmickStates"/>). 파일 모양: {"박치기바위.횟수": 3, ...}
    /// 떨어진 연료통의 자리는 탈출 칸이 따로 담고, 여기는 둥지가 떨어졌는지·우두머리를 잡았는지 같은 기믹 쪽 모습만 담는다.
    /// </summary>
    public sealed class GimmickSaveSection : ISaveSection
    {
        public static readonly GimmickSaveSection Instance = new GimmickSaveSection();

        public string Id => "world.gimmicks";

        public int Version => 1;

        public int Order => SaveOrder.World;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void RegisterOnLoad() => SaveRegistry.Register(Instance);

        public JToken Capture()
        {
            var data = new JObject();
            foreach (var pair in GimmickStates.All) data[pair.Key] = pair.Value;
            return data;
        }

        public void Restore(JToken data, int version)
        {
            var saved = new Dictionary<string, int>();
            if (data is JObject values)
                foreach (var pair in values)
                    if (pair.Value != null && pair.Value.Type == JTokenType.Integer) saved[pair.Key] = (int)pair.Value;
            GimmickStates.Replace(saved);
        }
    }
}
