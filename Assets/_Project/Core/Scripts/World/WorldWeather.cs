using System;
using UnityEngine;

namespace ProjectCE.Core
{
    /// <summary>
    /// 오늘의 날씨(GDD 6-2). 매일 아침 바뀌고 다음 아침까지 이어진다. 확률은 기획 시트 Weather 표의 TriggerChance(맑음 50·흐림 30·비 20%).
    /// 섬 시드와 날짜만으로 정한다. 그래서 방장이 따로 보내거나 저장하지 않아도 모두에게 같은 날씨이고, 이어하기·아침 되감기에도 그대로다.
    /// </summary>
    public static class WorldWeather
    {
        private static ulong _seed;
        private static bool _picked;
        private static int _pickedDay;
        private static WeatherKind _pickedKind;

        /// <summary>섬 시드. 섬을 만들 때 넣는다. 0이면(테스트 씬) 늘 맑음.</summary>
        public static ulong Seed
        {
            get => _seed;
            set
            {
                _seed = value;
                _picked = false;
            }
        }

        /// <summary>테스트용으로 정한 날씨(에디터 F12). 없으면 null.</summary>
        public static WeatherKind? Override { get; set; }

        public static WeatherKind Today
        {
            get
            {
                if (Override.HasValue) return Override.Value;
                if (_seed == 0 || !WorldClock.Running) return WeatherKind.Clear;
                if (!_picked || _pickedDay != WorldClock.Day)
                {
                    _pickedDay = WorldClock.Day;
                    _pickedKind = Pick(_seed, _pickedDay);
                    _picked = true;
                }
                return _pickedKind;
            }
        }

        /// <summary>하늘에서 비가 내리는 날씨인지(비·폭풍우).</summary>
        public static bool Raining => IsRain(Today);

        public static bool IsRain(WeatherKind kind) => kind == WeatherKind.Rain || kind == WeatherKind.Storm;

        /// <summary>이 PC의 생존자가 지붕 아래에 있는지. 생존자 쪽이 적고, 빗소리가 읽는다.</summary>
        public static bool UnderRoof { get; set; }

        /// <summary>이 PC의 생존자가 물속에 잠겨 있는지. 생존자 쪽이 적고, 비 화면이 읽는다.</summary>
        public static bool Submerged { get; set; }

        public static string Korean(WeatherKind kind) => kind switch
        {
            WeatherKind.Cloudy => "흐림",
            WeatherKind.Rain => "비",
            WeatherKind.Storm => "폭풍우",
            _ => "맑음",
        };

        /// <summary>그 섬의 그날 날씨. 같은 시드·날짜면 언제 어느 PC에서 불러도 같다.</summary>
        public static WeatherKind Pick(ulong seed, int day)
        {
            // 기상이변(폭풍우·폭설)은 비 오는 날 따로 확률을 굴리는 규칙이라 여기서 뺀다.
            int total = 0;
            foreach (var row in Tables.Weather)
                if (Everyday(row)) total += row.TriggerChance ?? 0;
            if (total <= 0) return WeatherKind.Clear;

            int roll = (int)(Mix(seed, day) % (ulong)total);
            foreach (var row in Tables.Weather)
            {
                if (!Everyday(row)) continue;
                roll -= row.TriggerChance ?? 0;
                if (roll < 0) return Enum.TryParse(row.WeatherKey, out WeatherKind kind) ? kind : WeatherKind.Clear;
            }
            return WeatherKind.Clear;
        }

        /// <summary>오늘의 index번째 난수(0 이상 1 미만). 시드·날짜가 같으면 모든 PC에서 같아, 번개처럼 같이 봐야 하는 것에 쓴다.</summary>
        public static float Roll(int index) =>
            (Mix(unchecked(_seed + (ulong)(index + 1) * 0xD6E8FEB86659FD93UL), WorldClock.Day) >> 40) / (float)(1 << 24);

        private static bool Everyday(WeatherRow row) => row.ContentEnabled && !row.IsExtreme;

        // splitmix64. System.Random은 이웃한 시드끼리 결과가 비슷해서 날마다 고르게 섞이지 않는다.
        private static ulong Mix(ulong seed, int day)
        {
            unchecked
            {
                ulong x = seed + (ulong)day * 0x9E3779B97F4A7C15UL;
                x = (x ^ (x >> 30)) * 0xBF58476D1CE4E5B9UL;
                x = (x ^ (x >> 27)) * 0x94D049BB133111EBUL;
                return x ^ (x >> 31);
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset()
        {
            Seed = 0;
            Override = null;
            UnderRoof = Submerged = false;
        }
    }
}
