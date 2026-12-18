using System;
using System.Collections.Generic;
using ProjectCE.Core;
using UnityEngine;

namespace ProjectCE.Features.Inventory
{
    /// <summary>
    /// 제작법 모음. 원본은 Data/Tables/recipes.json이고, 이 에셋은 에디터 가져오기가 Data/Generated/Resources/에 만듭니다(손으로 고치지 않음).
    /// 목록 순서가 제작 창에 나오는 순서입니다.
    /// </summary>
    public sealed class RecipeDatabase : ScriptableObject
    {
        public const string ResourceName = "RecipeDatabase";

        [SerializeField] private CraftingRecipe[] _recipes = Array.Empty<CraftingRecipe>();

        private Dictionary<string, CraftingRecipe> _byId;

        private static RecipeDatabase _current;
        private static bool _missingLogged;

        public static RecipeDatabase Current
        {
            get
            {
                if (_current == null)
                {
                    _current = Resources.Load<RecipeDatabase>(ResourceName);
                    if (_current == null && !_missingLogged)
                    {
                        _missingLogged = true;
                        Debug.LogError("RecipeDatabase가 없습니다. 메뉴 ProjectCE > Tables > Import를 실행하세요.");
                    }
                }
                return _current;
            }
        }

        /// <summary>모든 제작법(표 순서). 표가 없으면 빈 목록.</summary>
        public static IReadOnlyList<CraftingRecipe> All => Current != null ? Current._recipes : Array.Empty<CraftingRecipe>();

        /// <summary>id로 찾기. 예: RecipeDatabase.Get("workbench"). 없으면 null.</summary>
        public static CraftingRecipe Get(string id)
        {
            var db = Current;
            if (db == null || string.IsNullOrEmpty(id)) return null;
            if (db._byId == null)
            {
                db._byId = new Dictionary<string, CraftingRecipe>();
                foreach (var recipe in db._recipes) db._byId[recipe.Id] = recipe;
            }
            return db._byId.TryGetValue(id, out var found) ? found : null;
        }

#if UNITY_EDITOR
        /// <summary>에디터 가져오기 전용.</summary>
        public void EditorSetRecipes(CraftingRecipe[] recipes)
        {
            _recipes = recipes;
            _byId = null;
        }
#endif

        private void OnEnable() => _byId = null;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            _current = null;
            _missingLogged = false;
            // 회수할 때 킷을 재료로 분해하려면 제작법이 필요하다(Core는 이 클래스를 모르므로 넘겨준다).
            Salvage.RecipeOf = RecipeFor;
        }

        private static (IReadOnlyList<ResourceCost> Costs, int Makes) RecipeFor(ResourceType item)
        {
            foreach (var recipe in All)
                if (recipe.Output == item) return (recipe.Costs, recipe.OutputAmount);
            return (null, 1);
        }
    }
}
