using ProjectCE.Core;
using UnityEngine;

namespace ProjectCE.Features.Hunting
{
    /// <summary>
    /// 요리 모델(WorldProps/Dishes, Tools/Blender/dish_stages.py). 그릇(Vessel) 위에 먹은 만큼 줄어든 음식(Stage3 가득 ~ Stage1) 가운데 하나만 보인다.
    /// </summary>
    sealed class DishModel
    {
        readonly GameObject[] stages = new GameObject[SignatureDishes.EatStages];

        /// <summary>id는 <see cref="Meal.ArtId"/>. parent가 없어지면 같이 없어진다.</summary>
        public DishModel(string id, Transform parent)
        {
            var root = WorldPropModels.Create("Dishes/" + id, parent);
            if (root == null) return;
            foreach (var part in root.GetComponentsInChildren<Transform>(true))
                for (int i = 0; i < stages.Length; i++)
                    if (part.name == "Stage" + (i + 1)) stages[i] = part.gameObject;
        }

        /// <summary>left는 남은 양(0~1).</summary>
        public void Show(float left)
        {
            int stage = Mathf.CeilToInt(Mathf.Clamp01(left) * stages.Length - .001f);
            for (int i = 0; i < stages.Length; i++)
                if (stages[i] != null && stages[i].activeSelf != (i + 1 == stage)) stages[i].SetActive(i + 1 == stage);
        }
    }
}
