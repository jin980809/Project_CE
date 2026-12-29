using System;
using System.Collections.Generic;
using System.Linq;
using ProjectCE.Core;

namespace ProjectCE.Features.Inventory
{
    // 기획 시트 Recipe 표에서 만드는 곳·재료·개수를 읽는 부분(12-22). 서버에서 새 표를 받으면(/tables) 빌드 없이 따라간다.
    // 작업대 단계(StationLevel 2)는 아직 업그레이드 기능이 없어 1단계와 똑같이 작업대로 본다.
    public sealed partial class CraftingRecipe
    {
        private sealed class Values
        {
            public GameTableSet From;
            public string Name;
            public Place Where;
            public int Amount;
            public ResourceCost[] Costs;
        }

        // 창이 매 프레임 읽으므로 표가 바뀔 때만 다시 만든다.
        [NonSerialized] private Values _now;

        private Values Now
        {
            get
            {
                var tables = GameTables.Current;
                if (_now == null || !ReferenceEquals(_now.From, tables)) _now = Read(tables);
                return _now;
            }
        }

        private Values Read(GameTableSet tables)
        {
            var fromJson = new Values { From = tables, Name = _name, Where = _where, Amount = _outputAmount, Costs = _costs };
            int item = ItemDatabase.Find(_output)?.Sheet ?? 0;
            var row = item > 0 ? SheetRow(item) : null;
            if (row == null) return fromJson;

            var costs = new List<ResourceCost>();
            if (!Add(costs, row.Mat1ItemID, row.Mat1Count) || !Add(costs, row.Mat2ItemID, row.Mat2Count ?? 0) || !Add(costs, row.Mat3ItemID, row.Mat3Count ?? 0))
            {
                UnityEngine.Debug.LogWarning($"[제작법] 시트 Recipe {row.ID}의 재료를 읽지 못해 recipes.json 값을 씁니다({_id}).");
                return fromJson;
            }
            // 시트 재료 칸은 3개라 넷째 재료(정찰 망루의 사다리)는 recipes.json에서 이어 받는다.
            if (_costs.Length > 3)
                foreach (var cost in _costs)
                    if (costs.All(c => c.Type != cost.Type)) costs.Add(cost);

            string name = ResourceTypeNames.Korean(_output);
            return new Values
            {
                From = tables,
                Name = row.ResultCount > 1 ? name + " " + row.ResultCount + "개" : name,
                Where = row.Station == "Hand" ? Place.Hand : Place.Workbench,
                Amount = row.ResultCount,
                Costs = costs.ToArray(),
            };
        }

        // 완성품이 같은 제작법이 여럿이면(소금물: 끓인 물·정제수, 증류 장치: 그릇·껍데기) 재료가 같은 줄을 읽는다.
        // 맞는 줄이 없으면 그 완성품의 첫 제작법만 시트를 따르고(시트에서 재료를 바꾼 경우), 나머지는 recipes.json 값을 쓴다.
        private RecipeRow SheetRow(int item)
        {
            RecipeRow first = null;
            foreach (var row in Tables.Recipe)
            {
                if (row.ResultItemID != item) continue;
                if (SameMaterials(row)) return row;
                first ??= row;
            }
            var main = RecipeDatabase.All.FirstOrDefault(r => r._output == _output);
            return main == null || main._id == _id ? first : null;
        }

        private bool SameMaterials(RecipeRow row)
        {
            var sheet = new[] { row.Mat1ItemID, row.Mat2ItemID, row.Mat3ItemID }.Where(id => id != 0);
            return new HashSet<int>(sheet).SetEquals(_costs.Select(c => ItemDatabase.Find(c.Type)?.Sheet ?? -1));
        }

        // 재료 한 칸. 빈 칸(0)이면 넘어가고, 게임에 없는 아이템이면 false.
        private static bool Add(List<ResourceCost> costs, int sheetItem, int count)
        {
            if (sheetItem == 0) return true;
            var def = ItemDatabase.Current != null ? ItemDatabase.Current.Items.FirstOrDefault(d => d.Sheet == sheetItem) : null;
            if (def == null || count < 1) return false;
            costs.Add(new ResourceCost(def.Type, count));
            return true;
        }
    }
}
