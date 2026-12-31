using System;
using System.Collections.Generic;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using ProjectCE.Core;
using UnityEngine;

namespace ProjectCE.Features.Hunting
{
    /// <summary>
    /// 저장 칸 "world.dishes": 모닥불 옆에서 들어 옮긴 요리(<see cref="FieldDish"/>). 불 옆에 그대로 있는 요리는 "build.stations"가 적는다.
    /// 들고 있던 요리는 그 아래 땅에 놓은 것으로 적는다(되살릴 때 들고 있을 사람이 없으므로).
    /// </summary>
    public sealed class FieldDishSaveSection : ISaveSection
    {
        public string Id => "world.dishes";
        public int Version => 1;
        public int Order => SaveOrder.World;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Register() => SaveRegistry.Register(new FieldDishSaveSection());

        public JToken Capture()
        {
            var entries = new List<Entry>();
            foreach (var dish in FieldDish.All)
            {
                var meal = dish.Contents;
                if (meal == null) continue;
                // 머리 위 지붕이나 위층 바닥이 잡히지 않게 그릇 바로 위에서부터 내려다본다.
                var at = dish.Carried ? FieldDishes.GroundUnder(dish.Spot + Vector3.down * 1.2f, dish.Spot, null) : dish.Spot;
                var entry = new Entry { P = SaveVectors.Write(at), Yaw = dish.Yaw, Pan = meal.Tool == SignatureDishes.Tool.Pan, Stars = meal.Stars, Left = meal.Left };
                for (int i = 0; i < Meal.SlotCount; i++) entry.Items.Add(meal.Item(i)?.ToString());
                entries.Add(entry);
            }
            return JToken.FromObject(entries);
        }

        public void Restore(JToken data, int version)
        {
            FieldDishes.Clear();
            foreach (var entry in data?.ToObject<List<Entry>>() ?? new List<Entry>())
            {
                var items = new ResourceType?[Meal.SlotCount];
                for (int i = 0; entry.Items != null && i < items.Length && i < entry.Items.Count; i++)
                    if (!string.IsNullOrEmpty(entry.Items[i]) && Enum.TryParse(entry.Items[i], out ResourceType type)) items[i] = type;
                var meal = Meal.Make(items, entry.Pan ? SignatureDishes.Tool.Pan : SignatureDishes.Tool.Pot, entry.Stars)?.WithLeft(entry.Left);
                if (meal == null || !SaveVectors.TryRead(entry.P, out Vector3 at) || !SaveVectors.Finite(entry.Yaw))
                {
                    Debug.LogWarning("[Save] world.dishes: 읽지 못한 요리 한 줄을 건너뜁니다.");
                    continue;
                }
                FieldDishes.Restore(meal, at, entry.Yaw);
            }
            FieldDishes.RaiseRestored();
        }

        /// <summary>파일 모양: [{"p":[x,y,z],"yaw":90,"stars":3,"left":2,"items":["PondWater","RabbitMeat","Berry",null,"Salt"]}]</summary>
        sealed class Entry
        {
            [JsonProperty("p")]
            public float[] P { get; set; }

            [JsonProperty("yaw")]
            public float Yaw { get; set; }

            [JsonProperty("pan", DefaultValueHandling = DefaultValueHandling.Ignore)]
            public bool Pan { get; set; }

            [JsonProperty("stars")]
            public int Stars { get; set; }

            [JsonProperty("left")]
            public int Left { get; set; }

            /// <summary>칸 순서대로 재료 이름. 빈칸은 null.</summary>
            [JsonProperty("items")]
            public List<string> Items { get; set; } = new List<string>();
        }
    }
}
