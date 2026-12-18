using System;
using System.Collections.Generic;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using ProjectCE.Core;
using UnityEngine;

namespace ProjectCE.Features.LocalMulti
{
    /// <summary>
    /// 저장 칸 "players.spots": 사람마다 마지막으로 서 있던 자리와 보던 방향, 마지막으로 앉은 모닥불(기절하면 깨어나는 곳). 이름은 "players" 칸과 같다("owner", "account:번호").
    /// 자리를 적고 돌려보내는 것은 <see cref="PlayerSpotKeeper"/>가 한다. 여기는 기억과 파일만 맡는다.
    /// </summary>
    public sealed class PlayerSpotSaveSection : ISaveSection
    {
        public readonly struct Spot
        {
            public Spot(Vector3 feet, float yaw)
            {
                Feet = feet;
                Yaw = yaw;
            }

            public Vector3 Feet { get; }
            public float Yaw { get; }
        }

        /// <summary>마지막으로 앉은 모닥불: 앉았던 자리와 불의 자리.</summary>
        public readonly struct Rest
        {
            public Rest(Vector3 seat, Vector3 fire)
            {
                Seat = seat;
                Fire = fire;
            }

            public Vector3 Seat { get; }
            public Vector3 Fire { get; }
        }

        public static readonly PlayerSpotSaveSection Instance = new PlayerSpotSaveSection();

        private readonly Dictionary<string, Spot> _spots = new Dictionary<string, Spot>(StringComparer.Ordinal);
        private readonly Dictionary<string, Rest> _rests = new Dictionary<string, Rest>(StringComparer.Ordinal);
        private long _worldId;

        public string Id => "players.spots";

        public int Version => 1;

        public int Order => SaveOrder.Players;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void RegisterOnLoad()
        {
            Instance._spots.Clear();
            Instance._rests.Clear();
            Instance._worldId = 0;
            SaveRegistry.Register(Instance);
        }

        public bool TryGet(string key, out Spot spot)
        {
            ForgetOtherWorld();
            return _spots.TryGetValue(key, out spot);
        }

        public void Set(string key, Spot spot)
        {
            ForgetOtherWorld();
            _spots[key] = spot;
        }

        public bool TryGetRest(string key, out Rest rest)
        {
            ForgetOtherWorld();
            return _rests.TryGetValue(key, out rest);
        }

        public void SetRest(string key, Rest rest)
        {
            ForgetOtherWorld();
            _rests[key] = rest;
        }

        public JToken Capture()
        {
            ForgetOtherWorld();
            var save = new SpotsSave();
            foreach (var pair in _spots)
                save.Players[pair.Key] = new SpotEntry { P = SaveVectors.Write(pair.Value.Feet), Yaw = pair.Value.Yaw };
            foreach (var pair in _rests)
                save.Rests[pair.Key] = new RestEntry { P = SaveVectors.Write(pair.Value.Seat), Fire = SaveVectors.Write(pair.Value.Fire) };
            return JToken.FromObject(save);
        }

        public void Restore(JToken data, int version)
        {
            var save = data?.ToObject<SpotsSave>() ?? new SpotsSave();
            ForgetOtherWorld();
            _spots.Clear();
            _rests.Clear();
            foreach (var pair in save.Rests ?? new Dictionary<string, RestEntry>())
                if (!string.IsNullOrEmpty(pair.Key) && pair.Value != null
                    && SaveVectors.TryRead(pair.Value.P, out Vector3 seat) && SaveVectors.TryRead(pair.Value.Fire, out Vector3 fire))
                    _rests[pair.Key] = new Rest(seat, fire);
            foreach (var pair in save.Players ?? new Dictionary<string, SpotEntry>())
            {
                if (string.IsNullOrEmpty(pair.Key) || pair.Value == null || !SaveVectors.TryRead(pair.Value.P, out Vector3 feet)) continue;
                _spots[pair.Key] = new Spot(feet, SaveVectors.Finite(pair.Value.Yaw) ? pair.Value.Yaw : 0f);
            }
        }

        // 새 섬은 저장본이 없어 Restore가 불리지 않는다. 앞서 열었던 섬의 자리로 보내지 않게 월드가 바뀌면 잊는다.
        private void ForgetOtherWorld()
        {
            long world = WorldLaunch.World?.WorldId ?? 0;
            // 섬을 나가며 월드가 비워진 뒤에 마지막 저장이 올 수 있어 0일 때는 지우지 않는다.
            if (world == 0 || world == _worldId) return;
            _worldId = world;
            _spots.Clear();
            _rests.Clear();
        }

        /// <summary>파일 모양: {"players":{"owner":{"p":[x,y,z],"yaw":90}}, "rests":{"owner":{"p":[x,y,z],"fire":[x,y,z]}}}</summary>
        private sealed class SpotsSave
        {
            [JsonProperty("players")]
            public Dictionary<string, SpotEntry> Players { get; set; } = new Dictionary<string, SpotEntry>(StringComparer.Ordinal);

            [JsonProperty("rests")]
            public Dictionary<string, RestEntry> Rests { get; set; } = new Dictionary<string, RestEntry>(StringComparer.Ordinal);
        }

        private sealed class RestEntry
        {
            [JsonProperty("p")]
            public float[] P { get; set; }

            [JsonProperty("fire")]
            public float[] Fire { get; set; }
        }

        private sealed class SpotEntry
        {
            [JsonProperty("p")]
            public float[] P { get; set; }

            [JsonProperty("yaw")]
            public float Yaw { get; set; }
        }
    }
}
