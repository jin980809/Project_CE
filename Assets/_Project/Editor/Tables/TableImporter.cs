using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using ProjectCE.Core;
using ProjectCE.Features.Construction;
using ProjectCE.Features.Inventory;
using UnityEditor;
using UnityEngine;

namespace ProjectCE.Editor
{
    /// <summary>
    /// 수치표 원본(Data/Tables/*.json)을 읽어 게임이 쓰는 SO(Data/Generated/Resources/)를 갱신합니다.
    /// 기획은 JSON만 고치고, 이 가져오기가 없는 ID·빠진 재료 같은 실수를 오류로 잡습니다. 오류가 하나라도 있으면 아무 에셋도 바꾸지 않습니다.
    /// JSON이 바뀌면 TableAutoImport가 자동으로 부르고, 메뉴로도 실행할 수 있습니다.
    /// </summary>
    public static class TableImporter
    {
        public const string TablesDir = "Assets/_Project/Data/Tables";
        public const string GeneratedDir = "Assets/_Project/Data/Generated/Resources";
        private const string BlueprintRoot = "Assets/_Project/Data/Construction";

        private static readonly Regex IdPattern = new Regex("^[a-z][a-z0-9_]*$");

        // ---------------- JSON 모양 (JsonUtility는 필드 이름이 JSON 키와 같아야 함) ----------------

        [Serializable] private class ItemTable { public ItemRow[] rows; }
        // sheet: 기획 시트 Item 표 ID(6001~). 있으면 name·stack은 시트에서 읽으므로 비워 둡니다.
        // durability: 새것의 내구도(한 칸에 하나인 것만). 시트 Durability가 비어 있을 때 씁니다.
        [Serializable] private class ItemRow { public string id; public int sheet; public string name; public string category; public int stack; public bool hold; public int durability; public string legacy; }

        [Serializable] private class RecipeTable { public RecipeRow[] rows; }
        [Serializable] private class RecipeRow { public string id; public string name; public string place; public float seconds; public CostRow output; public CostRow[] costs; }

        [Serializable] private class BuildableTable { public BuildableRow[] rows; }
        [Serializable] private class BuildableRow { public string id; public string name; public StageRow[] stages; }
        [Serializable] private class StageRow { public string name; public float seconds; public CostRow[] costs; }

        [Serializable] private class CostRow { public string id; public int count; }

        // ---------------- 메뉴 ----------------

        [MenuItem("ProjectCE/Tables/Import")]
        private static void ImportMenu()
        {
            if (Import())
                EditorUtility.DisplayDialog("수치표 가져오기", "items·recipes·buildables를 가져왔습니다.", "확인");
            else
                EditorUtility.DisplayDialog("수치표 가져오기", "오류가 있어 가져오지 않았습니다. Console을 확인하세요.", "확인");
        }

        /// <summary>세 표를 모두 읽고 검사한 뒤 SO를 갱신합니다. 오류가 있으면 false이고 에셋은 그대로 둡니다.</summary>
        public static bool Import()
        {
            var errors = new List<string>();
            var warnings = new List<string>();

            var itemRows = Read<ItemTable>("items", errors)?.rows ?? Array.Empty<ItemRow>();
            var recipeRows = Read<RecipeTable>("recipes", errors)?.rows ?? Array.Empty<RecipeRow>();
            var buildableRows = Read<BuildableTable>("buildables", errors)?.rows ?? Array.Empty<BuildableRow>();

            var items = BuildItems(itemRows, errors);
            var typeById = items.ToDictionary(item => item.Id, item => item.Type);
            var recipes = BuildRecipes(recipeRows, typeById, errors);
            var buildables = BuildBuildables(buildableRows, typeById, errors);
            var blueprints = MatchBlueprints(buildables, warnings);

            foreach (var warning in warnings) Debug.LogWarning("[수치표] " + warning);
            if (errors.Count > 0)
            {
                foreach (var error in errors) Debug.LogError("[수치표] " + error);
                Debug.LogError($"[수치표] 오류 {errors.Count}개로 가져오기를 멈췄습니다. 이전 에셋을 그대로 씁니다.");
                return false;
            }

            Directory.CreateDirectory(GeneratedDir);
            LoadOrCreate<ItemDatabase>(ItemDatabase.ResourceName).EditorSetItems(items.ToArray());
            LoadOrCreate<RecipeDatabase>(RecipeDatabase.ResourceName).EditorSetRecipes(recipes.ToArray());
            foreach (var pair in blueprints)
            {
                pair.Value.EditorSetTableData(pair.Key.id, pair.Key.name, pair.Key.Stages);
                EditorUtility.SetDirty(pair.Value);
            }
            LoadOrCreate<BuildableDatabase>(BuildableDatabase.ResourceName)
                .EditorSetBlueprints(buildables.Select(row => blueprints.TryGetValue(row, out var bp) ? bp : null).Where(bp => bp != null).ToArray());
            AssetDatabase.SaveAssets();
            Debug.Log($"[수치표] 가져오기 완료: 아이템 {items.Count}, 제작법 {recipes.Count}, 건설 {blueprints.Count}/{buildables.Count}");
            return true;
        }

        /// <summary>
        /// 세팅 메뉴(ConstructionSetup 등)가 설계도 에셋을 새로 만들 때 buildables.json의 이름·단계를 채웁니다.
        /// 표에 그 id가 없으면 오류를 남기고 false.
        /// </summary>
        public static bool ApplyBuildable(ConstructionBlueprint blueprint, string id)
        {
            var errors = new List<string>();
            var itemRows = Read<ItemTable>("items", errors)?.rows ?? Array.Empty<ItemRow>();
            var typeById = BuildItems(itemRows, errors).ToDictionary(item => item.Id, item => item.Type);
            var rows = BuildBuildables(Read<BuildableTable>("buildables", errors)?.rows ?? Array.Empty<BuildableRow>(), typeById, errors);
            var row = rows.FirstOrDefault(r => r.id == id);
            if (row == null) errors.Add($"buildables.json에 '{id}'가 없습니다.");
            if (errors.Count > 0)
            {
                foreach (var error in errors) Debug.LogError("[수치표] " + error);
                return false;
            }
            blueprint.EditorSetTableData(row.id, row.name, row.Stages);
            EditorUtility.SetDirty(blueprint);
            return true;
        }

        // ---------------- 읽기·검사 ----------------

        private static T Read<T>(string table, List<string> errors) where T : class
        {
            string path = $"{TablesDir}/{table}.json";
            if (!File.Exists(path))
            {
                errors.Add($"{path} 파일이 없습니다.");
                return null;
            }
            try
            {
                var result = JsonUtility.FromJson<T>(File.ReadAllText(path));
                if (result == null) errors.Add($"{table}.json을 읽지 못했습니다.");
                return result;
            }
            catch (Exception e)
            {
                errors.Add($"{table}.json 형식 오류(쉼표·따옴표·괄호 확인): {e.Message}");
                return null;
            }
        }

        private static List<ItemDef> BuildItems(ItemRow[] rows, List<string> errors)
        {
            var result = new List<ItemDef>();
            var ids = new HashSet<string>();
            var types = new HashSet<ResourceType>();
            for (int i = 0; i < rows.Length; i++)
            {
                var row = rows[i];
                string where = $"items.json {i + 1}번째 줄('{row.id}')";
                bool ok = CheckId(row.id, where, ids, errors);
                if (row.sheet > 0)
                {
                    if (!Tables.Item.TryGet(row.sheet, out _)) { errors.Add($"{where}: sheet {row.sheet}가 기획 시트 Item 표에 없습니다."); ok = false; }
                }
                else if (string.IsNullOrWhiteSpace(row.name)) { errors.Add($"{where}: name이 비었습니다(기획 시트에 있는 아이템이면 sheet 칸에 Item ID를 적습니다)."); ok = false; }
                if (row.stack < 0) { errors.Add($"{where}: stack은 0(가방 기본값) 이상이어야 합니다."); ok = false; }
                if (row.durability < 0) { errors.Add($"{where}: durability는 0(닳지 않음) 이상이어야 합니다."); ok = false; }
                if (row.durability > 0 && row.sheet <= 0 && row.stack != 1) { errors.Add($"{where}: durability가 있는 아이템은 stack이 1이어야 합니다(쌓이면 낱개 내구도를 둘 수 없음)."); ok = false; }
                if (!TryParseEnum(row.category, out ItemCategory category))
                {
                    errors.Add($"{where}: category '{row.category}'를 모릅니다. ({string.Join(", ", Enum.GetNames(typeof(ItemCategory)).Select(ToTableId))})");
                    ok = false;
                }
                // legacy는 대소문자까지 enum 이름과 같아야 합니다(코드 이름이라서).
                if (string.IsNullOrEmpty(row.legacy) || !Enum.TryParse(row.legacy, false, out ResourceType type) || !Enum.IsDefined(typeof(ResourceType), type))
                {
                    errors.Add($"{where}: legacy '{row.legacy}'는 ResourceType에 없습니다. 새 아이템은 아직 ResourceType 맨 뒤에도 추가해야 합니다.");
                    continue;
                }
                if (!types.Add(type)) { errors.Add($"{where}: legacy '{row.legacy}'가 다른 줄과 겹칩니다."); ok = false; }
                if (ok) result.Add(new ItemDef(row.id, type, row.name?.Trim() ?? "", category, row.stack, row.hold, row.sheet, row.durability));
            }
            // 삭제한 아이템(번호 자리만 남긴 것, [Obsolete])은 줄이 없어도 된다.
            foreach (ResourceType type in Enum.GetValues(typeof(ResourceType)))
                if (!types.Contains(type) && !typeof(ResourceType).GetField(type.ToString()).IsDefined(typeof(ObsoleteAttribute), false)) errors.Add($"items.json에 ResourceType.{type} 줄(legacy \"{type}\")이 없습니다.");
            return result;
        }

        private static List<CraftingRecipe> BuildRecipes(RecipeRow[] rows, Dictionary<string, ResourceType> items, List<string> errors)
        {
            var result = new List<CraftingRecipe>();
            var ids = new HashSet<string>();
            for (int i = 0; i < rows.Length; i++)
            {
                var row = rows[i];
                string where = $"recipes.json {i + 1}번째 줄('{row.id}')";
                bool ok = CheckId(row.id, where, ids, errors);
                if (string.IsNullOrWhiteSpace(row.name)) { errors.Add($"{where}: name이 비었습니다."); ok = false; }
                if (row.seconds <= 0) { errors.Add($"{where}: seconds는 0보다 커야 합니다."); ok = false; }
                if (!TryParseEnum(row.place, out CraftingRecipe.Place place)) { errors.Add($"{where}: place는 hand 또는 workbench입니다."); ok = false; }
                if (row.output == null || !items.TryGetValue(row.output.id ?? "", out var output))
                {
                    errors.Add($"{where}: output id '{row.output?.id}'가 items.json에 없습니다.");
                    continue;
                }
                if (row.output.count < 1) { errors.Add($"{where}: output count는 1 이상이어야 합니다."); ok = false; }
                var costs = BuildCosts(row.costs, items, where, errors, ref ok);
                if (costs.Length == 0) { errors.Add($"{where}: costs(재료)가 비었습니다."); ok = false; }
                if (ok) result.Add(new CraftingRecipe(row.id, row.name.Trim(), place, row.seconds, output, row.output.count, costs));
            }
            return result;
        }

        /// <summary>검사를 통과한 건설 줄. Stages는 바로 설계도에 넣을 수 있게 만든 것.</summary>
        private sealed class CheckedBuildable
        {
            public string id, name;
            public ConstructionStage[] Stages;
        }

        private static List<CheckedBuildable> BuildBuildables(BuildableRow[] rows, Dictionary<string, ResourceType> items, List<string> errors)
        {
            var result = new List<CheckedBuildable>();
            var ids = new HashSet<string>();
            for (int i = 0; i < rows.Length; i++)
            {
                var row = rows[i];
                string where = $"buildables.json {i + 1}번째 줄('{row.id}')";
                bool ok = CheckId(row.id, where, ids, errors);
                if (string.IsNullOrWhiteSpace(row.name)) { errors.Add($"{where}: name이 비었습니다."); ok = false; }
                if (row.stages == null || row.stages.Length == 0) { errors.Add($"{where}: stages(단계)가 비었습니다."); continue; }
                var stages = new ConstructionStage[row.stages.Length];
                for (int s = 0; s < row.stages.Length; s++)
                {
                    var stage = row.stages[s];
                    string stageWhere = $"{where} {s + 1}단계";
                    if (string.IsNullOrWhiteSpace(stage.name)) { errors.Add($"{stageWhere}: name이 비었습니다."); ok = false; }
                    if (stage.seconds < .1f) { errors.Add($"{stageWhere}: seconds는 0.1 이상이어야 합니다."); ok = false; }
                    var costs = BuildCosts(stage.costs, items, stageWhere, errors, ref ok);
                    stages[s] = new ConstructionStage(stage.name?.Trim(), stage.seconds, costs);
                }
                if (ok) result.Add(new CheckedBuildable { id = row.id, name = row.name.Trim(), Stages = stages });
            }
            return result;
        }

        private static ResourceCost[] BuildCosts(CostRow[] rows, Dictionary<string, ResourceType> items, string where, List<string> errors, ref bool ok)
        {
            var result = new List<ResourceCost>();
            foreach (var cost in rows ?? Array.Empty<CostRow>())
            {
                if (cost == null || !items.TryGetValue(cost.id ?? "", out var type)) { errors.Add($"{where}: 재료 id '{cost?.id}'가 items.json에 없습니다."); ok = false; continue; }
                if (cost.count < 1) { errors.Add($"{where}: 재료 '{cost.id}'의 count는 1 이상이어야 합니다."); ok = false; continue; }
                result.Add(new ResourceCost(type, cost.count));
            }
            return result.ToArray();
        }

        private static bool CheckId(string id, string where, HashSet<string> seen, List<string> errors)
        {
            if (string.IsNullOrEmpty(id) || !IdPattern.IsMatch(id))
            {
                errors.Add($"{where}: id는 영어 소문자 snake_case여야 합니다(예: stone_axe).");
                return false;
            }
            if (!seen.Add(id))
            {
                errors.Add($"{where}: id '{id}'가 다른 줄과 겹칩니다.");
                return false;
            }
            return true;
        }

        // "workbench" → Workbench, "equipment" → Equipment. 표에는 소문자로 적습니다.
        private static bool TryParseEnum<T>(string text, out T value) where T : struct, Enum
        {
            value = default;
            if (string.IsNullOrEmpty(text)) return false;
            string pascal = string.Concat(text.Split('_').Select(part => part.Length == 0 ? "" : char.ToUpperInvariant(part[0]) + part.Substring(1)));
            return Enum.TryParse(pascal, false, out value) && Enum.IsDefined(typeof(T), value);
        }

        /// <summary>코드 이름을 표 id로: WindowWall → window_wall.</summary>
        public static string ToTableId(string pascal) => Regex.Replace(pascal, "(?<!^)([A-Z])", "_$1").ToLowerInvariant();

        // ---------------- 설계도 에셋 찾기 ----------------

        /// <summary>
        /// 표의 id에 맞는 설계도 에셋을 찾습니다. 이미 id가 적힌 에셋이 먼저이고,
        /// 처음 가져올 때는 파일 이름으로 찾습니다(BP_FencePost.asset·Wall.asset ↔ fence_post·wall).
        /// </summary>
        private static Dictionary<CheckedBuildable, ConstructionBlueprint> MatchBlueprints(List<CheckedBuildable> rows, List<string> warnings)
        {
            var assets = AssetDatabase.FindAssets("t:" + nameof(ConstructionBlueprint), new[] { BlueprintRoot })
                .Select(guid => AssetDatabase.LoadAssetAtPath<ConstructionBlueprint>(AssetDatabase.GUIDToAssetPath(guid)))
                .Where(bp => bp != null)
                .ToList();
            var result = new Dictionary<CheckedBuildable, ConstructionBlueprint>();
            var used = new HashSet<ConstructionBlueprint>();
            foreach (var row in rows)
            {
                var found = assets.FirstOrDefault(bp => bp.Id == row.id)
                    ?? assets.FirstOrDefault(bp => string.IsNullOrEmpty(bp.Id) && FileId(bp) == row.id);
                if (found == null)
                {
                    warnings.Add($"buildables.json '{row.id}'에 맞는 설계도 에셋이 {BlueprintRoot}에 없습니다. 세팅 메뉴로 에셋을 만들면 그때 채워집니다.");
                    continue;
                }
                if (!used.Add(found)) continue;
                result[row] = found;
            }
            foreach (var bp in assets.Where(bp => !used.Contains(bp)))
                warnings.Add($"설계도 {AssetDatabase.GetAssetPath(bp)}에 맞는 buildables.json 줄이 없어 그대로 둡니다.");
            return result;
        }

        private static string FileId(ConstructionBlueprint blueprint)
        {
            string name = Path.GetFileNameWithoutExtension(AssetDatabase.GetAssetPath(blueprint));
            if (name.StartsWith("BP_", StringComparison.Ordinal)) name = name.Substring(3);
            return ToTableId(name);
        }

        private static T LoadOrCreate<T>(string name) where T : ScriptableObject
        {
            string path = $"{GeneratedDir}/{name}.asset";
            var asset = AssetDatabase.LoadAssetAtPath<T>(path);
            if (asset == null)
            {
                asset = ScriptableObject.CreateInstance<T>();
                AssetDatabase.CreateAsset(asset, path);
            }
            EditorUtility.SetDirty(asset);
            return asset;
        }
    }
}
