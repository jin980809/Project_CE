using System;
using System.Collections.Generic;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace ProjectCE.Core
{
    /// <summary>
    /// 저장 칸 "build.fires": 장작을 넣는 불(<see cref="FireSource.Feedable"/>).
    /// - 모닥불 세트로 피운 불: 자리·남은 연료. 되살릴 때 없으면 모닥불 짓기(<see cref="Facilities"/> Campfire)로 다시 피운다.
    /// - 본진 모닥불(불씨로 남는 불): 자리는 섬 생성이 정하므로 남은 연료만. 자리로 짝을 찾는다.
    /// 횃불(장작을 넣지 않는 불)은 들고 다니는 것이라 저장하지 않는다.
    ///
    /// 모닥불은 아직 치우는 방법이 없다(철거도, 멀티 알림도 없음). 그래서 되살릴 때 지금 있는 불을 지우지 않고
    /// 같은 자리의 불은 연료만 맞추고, 없는 불만 새로 피운다. 아침 되감기 뒤에도 저장 뒤에 피운 불은 남는다(경고만).
    /// 기능 하나(사냥)의 것이 아니라 Core의 불·시설 짓기만 쓰므로 Core에 둔다.
    /// </summary>
    public sealed class BuildFireSaveSection : ISaveSection
    {
        public static readonly BuildFireSaveSection Instance = new BuildFireSaveSection();

        // 같은 불로 보는 거리(m). 모닥불 자리는 피운 자리 그대로라 작아도 된다.
        private const float SameSpot = .5f;

        public string Id => "build.fires";

        public int Version => 1;

        public int Order => SaveOrder.Build;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void RegisterOnLoad() => SaveRegistry.Register(Instance);

        public JToken Capture()
        {
            var save = new FiresSave();
            foreach (var fire in FireSource.All)
            {
                if (fire == null || !fire.Feedable) continue;
                if (fire.KeepsEmber) save.Embers.Add(new FireEntry { P = SaveVectors.Write(fire.Position), Fuel = fire.Fuel });
                else save.Fires.Add(new FireEntry { Uid = BuildIds.Of(fire), P = SaveVectors.Write(fire.Position), Fuel = fire.Fuel });
            }
            return JToken.FromObject(save);
        }

        public void Restore(JToken data, int version)
        {
            // 저장본에 없으면(새 섬) 섬이 처음 만든 본진 모닥불 그대로 둔다.
            if (data == null) return;
            var save = data.ToObject<FiresSave>() ?? new FiresSave();

            foreach (var entry in save.Embers)
            {
                if (!SaveVectors.TryRead(entry.P, out Vector3 at)) continue;
                var ember = Nearest(at, true, null);
                if (ember != null) ember.SetFuel(Fuel(entry.Fuel));
                else Debug.LogWarning($"[Save] build.fires: 본진 모닥불을 {at}에서 찾지 못해 연료를 맞추지 못했습니다.");
            }

            var kept = new HashSet<FireSource>();
            foreach (var entry in save.Fires)
            {
                if (!SaveVectors.TryRead(entry.P, out Vector3 at)) continue;
                var fire = Nearest(at, false, kept) ?? Kindle(at);
                kept.Add(fire);
                fire.SetFuel(Fuel(entry.Fuel));
                BuildIds.Set(fire, entry.Uid);
            }

            foreach (var fire in FireSource.All)
                if (fire != null && fire.Feedable && !fire.KeepsEmber && !kept.Contains(fire))
                    Debug.LogWarning($"[Save] build.fires: 저장본에 없는 모닥불({fire.Position})을 치울 방법이 없어 그대로 둡니다.");
        }

        // 모닥불 짓기로 피우고 새로 생긴 불을 돌려준다. 짓기가 없으면 실패(저장이 켜지지 않아 저장본이 덮이지 않는다).
        private static FireSource Kindle(Vector3 at)
        {
            if (!Facilities.TryGet(FacilityKind.Campfire, out var builder))
                throw new InvalidOperationException("모닥불 짓기가 아직 없어 모닥불을 되살리지 못했습니다.");
            var before = new HashSet<FireSource>(FireSource.All);
            builder.Build(at, Quaternion.identity);
            foreach (var fire in FireSource.All)
                if (!before.Contains(fire) && fire.Feedable && !fire.KeepsEmber) return fire;
            throw new InvalidOperationException($"{at}에 모닥불을 피우지 못했습니다.");
        }

        private static FireSource Nearest(Vector3 at, bool ember, HashSet<FireSource> taken)
        {
            FireSource best = null;
            float bestGap = ember ? 2f : SameSpot;
            foreach (var fire in FireSource.All)
            {
                if (fire == null || !fire.Feedable || fire.KeepsEmber != ember || (taken != null && taken.Contains(fire))) continue;
                var gap = fire.Position - at;
                gap.y = 0;
                if (gap.magnitude > bestGap) continue;
                bestGap = gap.magnitude;
                best = fire;
            }
            return best;
        }

        private static float Fuel(float saved) => SaveVectors.Finite(saved) ? Mathf.Max(0, saved) : 0;

        /// <summary>파일 모양: {"fires":[{"uid":3,"p":[x,y,z],"fuel":120}], "embers":[{"p":[x,y,z],"fuel":40}]}</summary>
        private sealed class FiresSave
        {
            [JsonProperty("fires")]
            public List<FireEntry> Fires { get; set; } = new List<FireEntry>();

            [JsonProperty("embers")]
            public List<FireEntry> Embers { get; set; } = new List<FireEntry>();
        }

        private sealed class FireEntry
        {
            [JsonProperty("uid", DefaultValueHandling = DefaultValueHandling.Ignore)]
            public long Uid { get; set; }

            [JsonProperty("p")]
            public float[] P { get; set; }

            [JsonProperty("fuel")]
            public float Fuel { get; set; }
        }
    }
}
