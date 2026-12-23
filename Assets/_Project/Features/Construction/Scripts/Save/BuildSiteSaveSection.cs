using System;
using System.Collections.Generic;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using ProjectCE.Core;
using UnityEngine;

namespace ProjectCE.Features.Construction
{
    /// <summary>
    /// 저장 칸 "build.sites": 건축 현장(울타리 기둥, 울타리 판). 다 지은 것도, 짓는 중인 것도.
    /// - 설계도는 id 문자열("plank")로 적는다. 설계도 목록 순서 번호는 표가 바뀌면 밀리므로 저장에 쓰지 않는다.
    /// - 기대는 곳은 "on"에 저장 번호(<see cref="BuildIds"/>)로 적는다: 판은 [기둥A, 기둥B], 그 밖에는 [받침].
    ///   나중 스냅 건축(바닥 위 벽 등)도 같은 칸을 쓴다. 저장은 "지금 서 있는 것"만 담고, 연쇄 붕괴는 게임 규칙이 한다.
    /// - 지금은 멀티에서 다른 PC에 만들 수 있는 현장(PlaceRemote가 받는 것)만 저장한다. 조립식(기초·벽)은 프로토 단계에서 쓰지 않는다.
    ///
    /// 되살리기: 지금 현장을 재료 없이 모두 치우고, 기대는 곳이 먼저 생기도록 다시 놓는다.
    /// 새 현장은 멀티 번호가 없어서 LocalBuildSync가 다음 확인 때 참가자에게 알린다(치운 것도).
    /// </summary>
    public sealed class BuildSiteSaveSection : ISaveSection
    {
        public static readonly BuildSiteSaveSection Instance = new BuildSiteSaveSection();

        public string Id => "build.sites";

        public int Version => 1;

        public int Order => SaveOrder.Build;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void RegisterOnLoad() => SaveRegistry.Register(Instance);

        public JToken Capture()
        {
            var save = new SitesSave();
            // ConstructionSite.All은 생긴 순서. 기대는 곳이 앞에 오므로 되살릴 때도 대부분 한 번에 놓인다.
            foreach (var site in ConstructionSite.All)
            {
                if (site == null || !site.gameObject.activeInHierarchy || site.Blueprint == null) continue;
                if (site.Blueprint.Piece != ConstructionPiece.Legacy || string.IsNullOrEmpty(site.Blueprint.Id)) continue;
                var entry = new SiteEntry
                {
                    Uid = BuildIds.Of(site),
                    Blueprint = site.Blueprint.Id,
                    P = SaveVectors.Write(site.transform.position),
                    R = SaveVectors.Write(site.transform.rotation),
                    Span = site.SpanLength,
                    Skirt = site.FoundationSkirt,
                    Stage = site.IsComplete ? site.StageCount : site.StageIndex,
                    Paid = site.StagePaid,
                    Progress = site.StageProgress,
                };
                if (site.Blueprint.IsPlank && site.PlankA != null && site.PlankB != null)
                {
                    entry.On.Add(BuildIds.Of(site.PlankA));
                    entry.On.Add(BuildIds.Of(site.PlankB));
                }
                if (site.Support != null) entry.On.Add(BuildIds.Of(site.Support));
                save.Sites.Add(entry);
            }
            return JToken.FromObject(save);
        }

        public void Restore(JToken data, int version)
        {
            var entries = data?.ToObject<SitesSave>()?.Sites ?? new List<SiteEntry>();
            var controller = UnityEngine.Object.FindFirstObjectByType<ConstructionController>();
            if (controller == null)
            {
                if (entries.Count > 0) throw new InvalidOperationException("건설 기능(ConstructionController)이 없어 건축 현장을 되살리지 못했습니다.");
                return;
            }

            // 저장본(없으면 빈 섬)으로 바꾼다. 아침 되감기에서도 불리므로 재료는 돌려주지 않는다.
            foreach (var site in new List<ConstructionSite>(ConstructionSite.All))
                if (site != null && site.gameObject.activeInHierarchy) controller.RemoveRemote(site);

            // 기대는 곳이 다 생긴 줄부터 놓는다. 한 바퀴에 하나도 못 놓으면 남은 줄은 기댈 곳이 없는 것(경고 후 버림).
            var placed = new Dictionary<long, ConstructionSite>();
            var waiting = new List<SiteEntry>(entries);
            // 텐트는 12-23에 게임에서 뺐다. 옛 저장의 텐트는 재료도 돌려주지 않고 조용히 버린다(사용자 결정).
            waiting.RemoveAll(entry => entry.Blueprint == ConstructionController.RemovedTentId);
            bool progress = true;
            while (waiting.Count > 0 && progress)
            {
                progress = false;
                for (int i = 0; i < waiting.Count; i++)
                {
                    var entry = waiting[i];
                    if (!Resolve(entry, placed, out var on)) continue;
                    waiting.RemoveAt(i--);
                    progress = true;
                    var site = Place(controller, entry, on);
                    if (site != null && entry.Uid > 0) placed[entry.Uid] = site;
                }
            }
            foreach (var entry in waiting)
                Debug.LogWarning($"[Save] build.sites: {entry.Blueprint}(#{entry.Uid})가 기대던 곳이 없어 놓지 않았습니다.");
        }

        private static bool Resolve(SiteEntry entry, Dictionary<long, ConstructionSite> placed, out List<ConstructionSite> on)
        {
            on = new List<ConstructionSite>();
            foreach (long uid in entry.On)
            {
                if (!placed.TryGetValue(uid, out var site)) site = BuildIds.Find<ConstructionSite>(uid);
                if (site == null) return false;
                on.Add(site);
            }
            return true;
        }

        private static ConstructionSite Place(ConstructionController controller, SiteEntry entry, List<ConstructionSite> on)
        {
            int index = Array.FindIndex(controller.Blueprints ?? Array.Empty<ConstructionBlueprint>(), b => b != null && b.Id == entry.Blueprint);
            if (index < 0 || !SaveVectors.TryRead(entry.P, out Vector3 position) || !SaveVectors.TryRead(entry.R, out Quaternion rotation)
                || !SaveVectors.Finite(entry.Span) || !SaveVectors.Finite(entry.Skirt) || !SaveVectors.Finite(entry.Progress))
            {
                Debug.LogWarning($"[Save] build.sites: {entry.Blueprint}(#{entry.Uid}) 줄이 망가졌거나 모르는 설계도라 놓지 않았습니다.");
                return null;
            }

            bool plank = controller.Blueprints[index].IsPlank && on.Count >= 2;
            var support = plank ? (on.Count > 2 ? on[2] : null) : (on.Count > 0 ? on[0] : null);
            var site = controller.PlaceRemote(index, position, rotation, entry.Span, entry.Skirt, support, plank ? on[0] : null, plank ? on[1] : null);
            if (site == null)
            {
                Debug.LogWarning($"[Save] build.sites: {entry.Blueprint}(#{entry.Uid})는 지금 놓을 수 없는 설계도라 건너뜁니다.");
                return null;
            }
            site.ApplyRemoteState(entry.Stage, entry.Paid, entry.Progress);
            BuildIds.Set(site, entry.Uid);
            return site;
        }

        /// <summary>파일 모양: {"sites":[{"uid":3,"id":"plank","p":[..],"r":[..],"span":3,"skirt":0,"on":[1,2],"stage":0,"paid":true,"progress":.4}]}</summary>
        private sealed class SitesSave
        {
            [JsonProperty("sites")]
            public List<SiteEntry> Sites { get; set; } = new List<SiteEntry>();
        }

        private sealed class SiteEntry
        {
            [JsonProperty("uid")]
            public long Uid { get; set; }

            [JsonProperty("id")]
            public string Blueprint { get; set; }

            [JsonProperty("p")]
            public float[] P { get; set; }

            [JsonProperty("r")]
            public float[] R { get; set; }

            [JsonProperty("span")]
            public float Span { get; set; }

            [JsonProperty("skirt")]
            public float Skirt { get; set; }

            /// <summary>기대는 곳(저장 번호). 판은 [기둥A, 기둥B(, 받침)], 그 밖에는 [받침]. 없으면 빈 목록.</summary>
            [JsonProperty("on")]
            public List<long> On { get; set; } = new List<long>();

            [JsonProperty("stage")]
            public int Stage { get; set; }

            [JsonProperty("paid")]
            public bool Paid { get; set; }

            [JsonProperty("progress")]
            public float Progress { get; set; }
        }
    }
}
