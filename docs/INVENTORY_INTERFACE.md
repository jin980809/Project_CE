# 인벤토리 · 수치표 인터페이스 합의서 (초안)

> 상태: **초안 — 합의 전**. 1단계(12/20까지) 안에 김표진·박진호가 이 문서를 같이 고쳐서 확정합니다.
> 확정되면 맨 위 상태를 "확정 (날짜)"로 바꾸고, 이후 바꿀 때는 아래 [변경 기록](#11-변경-기록)에 남깁니다.
> 기준 코드: `dev` 브랜치(feature/construction-system 머지 후) 2026-12-07.

| 항목 | 담당 | 기능 ID |
| --- | --- | --- |
| 인벤토리 본체, 손 장비, 복장 슬롯, 보관함 | 박진호 | I-01~I-06, R-07~R-09 |
| 수치표 구조와 로더 | 박진호 | B-01 |
| 기절·구조·전원 기절 롤백 | 박진호 | H-02~H-05 |
| 채집, 제작, 작업대, 음식·물·불, 연료통, 거점 소생 | 김표진 | C-01~C-06, F-01~F-07, G-01·G-07, K-04 |
| 저장 데이터 구조, 로컬 저장, 불러오기 | 김표진 | SV-01·SV-02·SV-04 |
| 수치표 버전 고정·배포, 클라우드 저장 | 박지은 | B-02, D-05, SV-03 |

이 문서에서 **"합의 필요"**로 표시한 곳이 이번에 정할 것입니다. 나머지는 지금 코드를 그대로 이어 가자는 제안입니다.

---

## 1. 지금 코드 현황

인벤토리와 다른 기능은 이미 Core 인터페이스로 이어져 있습니다. 이 구조를 유지하고 넓히는 쪽으로 제안합니다.

| 파일 (`Assets/_Project/`) | 하는 일 | 누가 쓰나 |
| --- | --- | --- |
| `Core/Scripts/Items/ResourceType.cs` | 아이템 종류 enum (28종, 번호로 저장되므로 뒤에만 추가) | 전부 |
| `Core/Scripts/Items/ResourceTypeNames.cs` | 한국어 이름, 도구 여부, 칸당 개수, 퀵슬롯 가능 여부 | 인벤토리·UI |
| `Core/Scripts/Interfaces/IResourceStore.cs` | 넣기·빼기 API (`Get`, `Add`, `SpaceFor`, `TrySpend`, `Clear`) | 건설, 사냥(Camp·IslandField), 제작, 채집 |
| `Core/Scripts/Items/ResourceCost.cs` | (종류, 개수) 한 쌍 | 레시피, 건설 단계 |
| `Core/Scripts/Interfaces/IHeldItem.cs` | 지금 손에 든 것 | 채집(도끼·곡괭이), 사냥(활) |
| `Core/Scripts/Interfaces/IEater.cs`, `Food.cs` | 먹기와 음식 수치(하드코딩) | 가방 창, 퀵슬롯, 생존자 |
| `Core/Scripts/Interfaces/IDeathDrop.cs` | 사망 시 가방 전체를 바닥에 쏟기 | 생존자 |
| `Core/Scripts/Interfaces/IInventorySection.cs` | 가방 창에 다른 기능의 칸을 끼워 넣기 | 가방 창 |
| `Features/Inventory/Scripts/Player/PlayerInventory.cs` | 칸 배열 가방 (20칸 × 20개, 임시), `Changed` 이벤트 | — |
| `Features/Inventory/Scripts/Crafting/CraftingRecipe.cs` | 레시피 13개 (하드코딩, 임시) | Crafter |
| `Features/Inventory/Scripts/Crafting/Crafter.cs` | 제작: 시작 때 재료를 한꺼번에 빼고, 취소하면 돌려줌, 가방이 차면 바닥에 떨굼 | — |
| `Features/Inventory/Scripts/Items/ResourceNode.cs`, `ResourceGatherer.cs` | 채집: 노드에서 `GroundItem`을 떨구고, 2m 안이면 자동으로 주워 `Add` | — |
| `Features/Survival/Scripts/SurvivalTuning.cs` | 생존 수치표 (ScriptableObject) — B-01의 첫 표 | 생존자 |

**기획서와 다른 점** (코드가 임시 값이라 생긴 차이):

- 칸 수: 코드 20칸 → 기획 I-01은 가방 없으면 4칸, 가방 제작 후 16칸.
- 겹치기: 코드 재료 20개 → 기획 I-02는 재료 10개, 복장·도구 1개.
- 저장: `PlayerInventory`는 저장하지 않음 → SV에서 저장 대상이 됨.
- 네트워크: 지금 인벤토리는 `MonoBehaviour`라 동기화하지 않음 → Mirror 호스트 권한으로 바꿔야 함.
- 부패도(F-02), 연료통 잔량(G-01), 복장 내구도(R-08)처럼 **아이템마다 상태 값**이 필요한데 지금 칸은 (종류, 개수)뿐임.

---

## 2. 아이템 ID

### 2-1. 제안: 문자열 ID를 기준으로 하고, enum은 단계적으로 걷어 낸다 — 합의 필요

| | A. `ResourceType` enum 유지 | B. 문자열 ID (`"wood"`, `"stone_axe"`) **← 제안** |
| --- | --- | --- |
| 수치표(JSON)·저장본·서버 배포 | 번호로 적어야 해서 사람이 읽기 어렵다 | 그대로 읽힌다 |
| 두 사람이 동시에 새 아이템 추가 | enum 끝에 같이 추가하면 번호가 겹쳐 머지 때 깨진다 | 이름만 다르면 안 겹친다 |
| 기획이 아이템 추가 | 코드 수정 필요 | 표에 줄만 추가 |
| 오타 | 컴파일러가 잡음 | 로더가 시작할 때 "없는 ID" 검사로 잡음 |

전환 방법 (한 번에 다 바꾸지 않음):

1. **1단계(12/20까지)**: `ItemId`(문자열 래퍼 구조체)와 `items.json` 표를 만든다. 표의 각 줄에 지금 enum 이름을 `legacy` 칸으로 적어 둔다.
2. 새로 만드는 API(아래 3장)는 `ItemId`를 받는다. 옛 `IResourceStore`는 enum → `ItemId`로 바꿔 넘기는 어댑터로 남긴다. 건설·사냥 코드는 당장 고치지 않아도 된다.
3. 2단계 안에 각자 자기 기능 코드를 `ItemId`로 옮기고, 다 옮기면 enum을 지운다.

```csharp
namespace ProjectCE.Core
{
    /// 아이템 종류. 수치표·저장본·네트워크에서 모두 이 문자열을 쓴다.
    [Serializable]
    public readonly struct ItemId : IEquatable<ItemId>
    {
        public readonly string Value;          // 소문자 snake_case, 예: "stone_axe"
        public ItemId(string value) { Value = value; }
        public bool IsNone => string.IsNullOrEmpty(Value);
        // Equals / GetHashCode / ==, != / ToString 생략
    }
}
```

ID 규칙: 영어 소문자 `snake_case`, 한 번 정하면 바꾸지 않는다(저장본이 깨짐). 이름을 바꾸고 싶으면 표의 `name`만 바꾼다.

### 2-2. 아이템 정의 (`items.json` 한 줄)

```jsonc
{
  "id": "stone_axe",
  "name": "돌도끼",
  "category": "tool",        // material | tool | equipment | food | drink | fuel_can | placeable | misc
  "stack": 1,                // 칸당 최대 개수 (I-02: 재료 10, 도구·복장 1)
  "hold": true,              // 손에 들 수 있는지 (I-04)
  "equipSlot": null,         // 복장이면 "top" | "bottom" | "shoes" | "hat" | "gloves" (R-07)
  "durability": 0,           // 0이면 내구도 없음 (R-08)
  "keepOnSoloFaint": true,   // 솔로 기절 때 유지하는지 (H-05: 장비 유지, 재료·음식 잃음)
  "legacy": "StoneAxe"       // 옮기는 동안만 쓰는 옛 enum 이름
}
```

`keepOnSoloFaint`를 따로 두지 않고 `category`로 정할 수도 있습니다(tool·equipment면 유지). — **합의 필요**

---

## 3. 인벤토리 API

### 3-1. 칸과 아이템 상태

```csharp
namespace ProjectCE.Core
{
    /// 가방 한 칸. 네트워크로 보내고 저장본에 그대로 쓴다.
    [Serializable]
    public struct ItemStack
    {
        public ItemId Id;
        public int Count;
        /// 아이템마다 다른 상태 값 하나. 음식=부패도(0~1), 복장=남은 내구도, 그 외 0.
        public float State;
        public bool Empty => Count <= 0;
    }
}
```

- **연료통은 가방에 넣지 않는다**고 제안합니다. 기획 I-04·G-01에서 연료통은 "손에 들고 운반"하고 이동속도 -10%가 붙는 월드 오브젝트입니다. 가방 칸이 아니라 손 슬롯이 연료통 오브젝트(`NetworkIdentity`)를 참조하게 합니다(3-4). — **합의 필요**
- 음식 부패도: 같은 칸에 합칠 때 개수로 가중 평균합니다. 부패도를 올리는 것은 F-02(김표진)가 `SlotCount`·`GetSlot`으로 칸을 돌며 `SetState`를 부릅니다. — **합의 필요** (칸마다 따로 둘지, 평균 낼지)

### 3-2. `IInventory` (지금 `IResourceStore`를 넓힌 것)

모든 **바꾸는** 호출은 **호스트(서버)에서만** 합니다(5장). 읽기는 어디서나 됩니다.

```csharp
namespace ProjectCE.Core
{
    public interface IInventory
    {
        // ── 읽기 (서버·클라이언트 모두) ──
        int SlotCount { get; }                       // I-01: 4 또는 16
        ItemStack GetSlot(int index);
        int Count(ItemId id);
        int SpaceFor(ItemId id);                      // 지금 더 넣을 수 있는 개수
        bool Has(IReadOnlyList<ItemCost> costs, List<ItemCost> missing = null);

        // ── 바꾸기 (서버 전용) ──
        /// 들어가는 만큼만 넣고 실제 넣은 개수를 돌려준다. 남는 것을 바닥에 떨굴지는 부른 쪽이 정한다.
        int Add(ItemId id, int count, float state = 0, ItemChangeReason reason = ItemChangeReason.Other);

        /// 전부 있으면 한꺼번에 빼고 true. 하나라도 모자라면 아무것도 빼지 않고 false (원자적).
        bool TrySpend(IReadOnlyList<ItemCost> costs, List<ItemCost> missing, ItemChangeReason reason);

        /// 칸 하나를 통째로 비우고 내용을 돌려준다 (버리기, 보관함 옮기기).
        ItemStack TakeSlot(int index, ItemChangeReason reason);

        /// 칸의 상태 값만 바꾼다 (부패도, 내구도).
        void SetState(int index, float state);

        /// 조건에 맞는 칸을 모두 빼서 돌려준다 (솔로 기절 H-05, 사망 드롭).
        List<ItemStack> RemoveWhere(Predicate<ItemStack> match, ItemChangeReason reason);

        /// 칸 수를 바꾼다 (가방 제작 I-01). 줄어들면 넘치는 칸을 돌려준다.
        List<ItemStack> Resize(int slotCount);

        // ── 이벤트 (5-2) ──
        event Action Changed;
        event Action<ItemChange> ItemChanged;
    }

    [Serializable] public struct ItemCost { public ItemId Id; public int Count; }
}
```

지금 `IResourceStore`와의 관계:

| 지금 (`IResourceStore`) | 새 API (`IInventory`) | 비고 |
| --- | --- | --- |
| `Get(type)` | `Count(id)` | |
| `Add(type, n)` | `Add(id, n, state, reason)` | 반환값 의미 같음 |
| `SpaceFor(type)` | `SpaceFor(id)` | |
| `TrySpend(costs, missing)` | `TrySpend(costs, missing, reason)` | 원자적 동작 같음 |
| `Clear()` | `RemoveWhere(_ => true, reason)` | |
| `IDeathDrop.DropAll` | `RemoveWhere` + 바닥 드롭은 부른 쪽 | 드롭 위치·연출은 기절 쪽이 정함 |

### 3-3. 기존 동작 그대로 이어 갈 규칙

지금 코드가 이미 이렇게 동작하고 있고, 제작·채집 코드가 여기에 기대고 있으니 바꾸지 않습니다.

1. `Add`는 같은 종류가 쌓인 칸을 먼저 채우고, 남으면 앞쪽 빈 칸부터 쓴다.
2. 빼기는 뒤쪽 칸부터 뺀다 (앞쪽에 모아 둔 칸이 오래 남게).
3. 가방이 가득 차서 못 넣은 것은 **부른 쪽**이 바닥(`GroundItem`)에 떨군다. 인벤토리는 떨구지 않는다.
4. 제작은 시작할 때 재료를 한꺼번에 빼고, 취소하면 돌려준다.

### 3-4. 손 장비 (I-04)와 복장 (I-03, R-07)

```csharp
namespace ProjectCE.Core
{
    public interface IHands                       // 지금 IHeldItem을 넓힌 것
    {
        bool TryGetHeld(out ItemId id);            // 도구·횃불·음식
        bool CarryingFuelCan { get; }               // 연료통을 들고 있는지 (이동속도 -10%)
        IFuelCan HeldFuelCan { get; }               // 들고 있는 연료통 (없으면 null)
        void PutAway();                              // [서버] 맨손으로

        [Server] bool TryPickUpFuelCan(IFuelCan can);   // 손이 비어야 함
        [Server] IFuelCan DropFuelCan();                // 내려놓기, 기장에게 넘기기 전
    }

    public interface IFuelCan                      // 김표진(G-01)이 구현
    {
        float Liters { get; }
        [Server] float Drain(float liters);         // 급유(G-07) 때 뺀 양을 돌려줌
    }

    public enum EquipSlot { Top, Bottom, Shoes, Hat, Gloves }

    public interface IEquipment                    // 박진호(R-07)가 구현
    {
        ItemStack Get(EquipSlot slot);
        [Server] bool TryEquip(int inventoryIndex);  // 가방 칸 → 복장 칸
        [Server] bool TryUnequip(EquipSlot slot);    // 복장 칸 → 가방 (자리 없으면 false)
        event Action Changed;
    }
}
```

`[Server]`는 설명용 표시입니다. 인터페이스에는 붙일 수 없으니 구현 메서드에 붙입니다.

---

## 4. 기능별 접점 (김표진 쪽이 부르는 방법)

| 기능 | 부르는 것 | 지금 코드 |
| --- | --- | --- |
| C-01 채집 | 노드가 `GroundItem`을 떨굼 → 줍기(I-05, 박진호)가 `Add(id, n, reason: Pickup)` | `ResourceGatherer`가 직접 `Add` — 줍기 부분만 박진호 쪽으로 옮김 |
| C-01 도구 검사 | `IHands.TryGetHeld(out id)` 후 `tools.json`의 도구 등급 확인 | `ResourceGatherer`가 `IHeldItem` 씀 |
| C-02 제작 | `Has` → `TrySpend(costs, reason: Craft)` → 완료 때 `Add`, 남으면 바닥에 | `Crafter` 그대로, 레시피만 `recipes.json`으로 |
| C-03 작업대 단계 | 레시피의 `workbenchLevel`과 근처 작업대 레벨 비교 (인벤토리와 무관) | `Workbench.Near` |
| C-06 가방 제작 | 완료 때 `Resize(16)` | 없음 |
| F-01 먹기 | 가방 창·퀵슬롯(박진호)이 `IEater.CanEat` → `TrySpend(1개, reason: Eat)` → `IEater.Eat(id, state)` | `IEater` 그대로, 부패도 인자만 추가 |
| F-02 부패도 | 호스트에서 일정 간격으로 `GetSlot` → `SetState` | 없음 |
| F-03 굽기 | 불 쪽이 `TrySpend(raw_meat)` → `Add(roast_meat)` | `Camp`가 같은 방식 |
| F-06 수통 | 수통은 `category: drink`, 남은 잔 수를 `State`에 | 지금은 그릇 1잔 = 아이템 1개 |
| F-07 땔감 | 불 쪽이 `TrySpend(wood, reason: Fuel)` | `Camp`가 같은 방식 |
| G-01·G-07 연료통 | `IHands.TryPickUpFuelCan` / `IFuelCan.Drain` | 없음 |
| K-04 거점 보관 | 보관함(I-06)도 `IInventory`를 구현 → 칸 옮기기는 `TakeSlot` + `Add` | 없음 |

`ItemChangeReason`(5-2)은 UI 알림과 디버그 로그에만 씁니다. 동작을 바꾸지 않습니다.

---

## 5. 네트워크와 이벤트

### 5-1. 권한 (Mirror, 호스트 판정)

- 인벤토리 본체는 플레이어 프리팹의 `NetworkBehaviour`(`NetworkInventory`)가 갖고, 칸은 `SyncList<ItemStack>`으로 동기화합니다.
- **바꾸는 호출은 호스트에서만.** 제작·먹기·채집 판정도 호스트에서 돌기 때문에, 김표진 쪽 코드는 서버 코드 안에서 `IInventory`를 그냥 부르면 됩니다.
- 클라이언트 입력(버리기, 칸 옮기기, 먹기 버튼)은 `[Command]`로 호스트에 요청하고, 결과는 `SyncList`로 돌아옵니다. 클라이언트에서 미리 바꿔 보이게 하지 않습니다(MVP).
- 기능끼리 직접 참조하지 않는 규칙(AGENTS.md 6장)대로 `IInventory`·`IHands`·`IEquipment`·`ItemStack`·`ItemId`는 `Core`에 둡니다.

### 5-2. 이벤트

```csharp
public enum ItemChangeReason { Other, Pickup, Drop, Craft, CraftRefund, Eat, Fuel, Build, Store, Faint, Death, Load }

public readonly struct ItemChange
{
    public readonly ItemId Id;
    public readonly int Delta;              // +넣음, -뺌
    public readonly ItemChangeReason Reason;
}
```

| 이벤트 | 어디서 | 언제 | 누가 듣나 |
| --- | --- | --- | --- |
| `IInventory.Changed` | 서버·클라이언트 | 칸이 하나라도 바뀌면 (클라이언트는 `SyncList` 콜백에서) | 가방 창, 퀵슬롯, HUD |
| `IInventory.ItemChanged` | 서버만 | 넣고 뺄 때마다 | "나무 +3" 알림, 퀘스트·대사(N-02) |
| `IEquipment.Changed` | 서버·클라이언트 | 복장이 바뀌면 | 체온·방어 계산, 외형 |

---

## 6. 수치표 (B-01)

### 6-1. 형식 — 합의 필요

| | ScriptableObject | JSON **← 제안** |
| --- | --- | --- |
| 에디터에서 고치기 | 인스펙터로 편함 | 텍스트 편집 (스프레드시트에서 내보내기 가능) |
| 서버 배포(D-05)·버전 고정(B-02) | 빌드에 묶여서 따로 내려받을 수 없음 | 서버에서 내려받아 그대로 읽음 |
| 기획이 직접 수정 | Unity가 필요 | 시트나 텍스트로 가능 |
| 머지 충돌 | `.asset` YAML이라 텍스트로 고치면 안 됨 | 일반 텍스트 머지 |

제안: **원본은 JSON**, 게임 안에서는 C# 클래스로 읽어 씁니다. 이미 있는 `SurvivalTuning`(ScriptableObject)은 같은 필드로 `survival.json`을 만들고, 옮기는 동안 둘 다 읽을 수 있게 합니다.

### 6-2. 파일 위치와 구성

```
Assets/_Project/Data/Tables/
  manifest.json      버전과 파일 목록
  items.json         아이템 정의 (2-2)            — 박진호
  recipes.json       제작법                       — 김표진
  tools.json         도구 등급·채집 속도           — 김표진
  food.json          음식·물 회복량, 부패 속도      — 김표진
  survival.json      생존 수치 (지금 SurvivalTuning) — 박진호
  status.json        상태이상 (A, R)              — 박진호
  equipment.json     복장 추위·방어·내구도 (R-07)   — 박진호
  inventory.json     칸 수, 칸당 개수 (I-01·I-02)   — 박진호
  animals.json       동물 (M)                     — 김표진
  difficulty.json    인원수별 배율 (B-05)          — 김표진
```

- 표 하나에 담당 한 명. 다른 사람 표를 고칠 때는 담당자에게 알립니다.
- 공개 저장소라도 수치표에는 비밀 정보가 없으므로 `Assets/` 안에 둬도 됩니다.

### 6-3. 공통 형식

```jsonc
// manifest.json
{ "version": "2026.12.20-1", "tables": ["items", "recipes", "food", "..."] }

// 각 표
{
  "table": "recipes",
  "rows": [
    {
      "id": "stone_axe",
      "output": { "id": "stone_axe", "count": 1 },
      "costs": [ { "id": "stone", "count": 2 }, { "id": "wood", "count": 1 }, { "id": "herb", "count": 1 } ],
      "seconds": 2.5,
      "place": "hand",           // hand | workbench | base
      "workbenchLevel": 0        // C-03: 0이면 맨손, 1~3
    }
  ]
}

// food.json 한 줄 (지금 Food.cs 값을 옮긴 것)
{ "id": "roast_meat", "hunger": 35, "thirst": 5, "sickChance": 0, "spoilPerMinute": 0.02, "leaves": null }
{ "id": "pond_water", "hunger": 0, "thirst": 25, "sickChance": 0.1, "spoilPerMinute": 0, "leaves": "bowl" }
```

- 모든 표는 `rows` 배열, 줄마다 `id`. 다른 표를 가리킬 때는 아이템 ID 문자열.
- 숫자 단위: 시간은 초(`seconds`) 또는 분당(`perMinute`)을 이름에 적고, 확률은 0~1.

### 6-4. 읽는 API

```csharp
namespace ProjectCE.Core
{
    public static class Tables
    {
        public static string Version { get; }
        public static ItemDef Item(ItemId id);            // 없으면 예외 (시작 때 검사했으므로)
        public static bool TryItem(ItemId id, out ItemDef def);
        public static IReadOnlyList<RecipeDef> Recipes { get; }
        public static FoodDef Food(ItemId id);
        // ... 표마다 하나

        /// 판 시작 때 한 번. 호스트가 고정한 버전(B-02)을 받는다.
        public static void Load(TableSource source);
        public static event Action Loaded;
    }
}
```

- **시작할 때 검사**: 없는 아이템 ID를 가리키는 레시피, `stack` 0, 중복 `id`가 있으면 에러 로그를 남기고 시작을 막습니다.
- 판 도중에는 다시 읽지 않습니다(B-02: 새 배포는 다음 판부터).
- 호스트가 쓰는 버전을 참가자에게 알려 주고, 참가자 버전이 다르면 접속 때 같은 버전을 받습니다(박지은 D-05와 맞출 것).

---

## 7. 기절·소생 접점 (H-03 ↔ K-04)

박진호가 기절 상태를, 김표진이 거점에서 깨우는 것을 맡습니다. 거점 쪽은 플레이어 구현을 몰라도 되게 Core 인터페이스로 잇습니다.

```csharp
namespace ProjectCE.Core
{
    public interface IDownable                     // 박진호(H-02) 구현
    {
        uint NetId { get; }
        bool IsDowned { get; }
        bool IsBeingCarried { get; }                // H-03 옮기는 중
        Vector3 Position { get; }

        /// [서버] 거점에서 깨운다. hpRatio는 깨어날 때 HP 비율 (수치표 survival.json).
        void Revive(float hpRatio);

        event Action<IDownable> Downed;              // 서버에서 발생
        event Action<IDownable> Revived;
    }

    public static class Downables                  // FireSource.All처럼 등록부
    {
        public static IReadOnlyList<IDownable> All { get; }
        public static event Action AllDowned;        // H-04: 살아 있는 사람이 없으면 서버에서 한 번
    }

    public interface IBaseZone                     // 김표진(K-01~K-04) 구현
    {
        bool Contains(Vector3 position);
        Vector3 WakeUpPoint { get; }                 // H-05 솔로 기절 때 깨어나는 곳
    }
}
```

흐름 (제안):

1. HP 0 → 박진호 쪽이 `IsDowned = true`, `Downed` 발생.
2. 동료가 옮겨서(H-03) 거점 영역에 들어가면, 김표진 쪽 거점이 `Contains`로 확인하고 정해진 시간(수치표) 뒤 `Revive(hpRatio)`를 부릅니다.
3. **솔로 기절(H-05)**: 혼자면 박진호 쪽이 `IBaseZone.WakeUpPoint`로 옮기고 `RemoveWhere(s => !Tables.Item(s.Id).keepOnSoloFaint, Faint)`로 재료·음식을 잃게 한 뒤 깨웁니다. 잃은 물건을 바닥에 남길지 그냥 없앨지 — **합의 필요**.
4. 소생 대기 시간, 소생 HP 비율, 소생을 시작하는 조건(옮긴 사람이 상호작용 키를 눌러야 하는지)은 — **합의 필요**.

---

## 8. 아침 저장본 로드 접점 (H-04 ↔ SV)

```csharp
namespace ProjectCE.Core
{
    /// 저장에 참여하는 것. 저장 시스템(김표진 SV-01)이 모아서 한 파일로 쓴다.
    public interface ISaveParticipant
    {
        string SaveKey { get; }                     // 예: "inventory", "equipment", "survival"
        object Capture();                            // [서버] 지금 상태를 직렬화할 수 있는 객체로
        void Restore(object data);                   // [서버] 불러올 때
    }

    public static class SaveEvents                  // 김표진 구현
    {
        public static event Action<SaveSlotKind> BeforeLoad;   // 각자 하던 일(제작·옮기기) 정리
        public static event Action<SaveSlotKind> AfterLoad;    // UI 새로 그리기
        public static void RequestLoad(SaveSlotKind slot);     // [서버]
    }

    public enum SaveSlotKind { Latest, Morning }      // 서버 SaveSlot(latest, morning)과 같은 이름
}
```

플레이어별 저장 데이터 (인벤토리 쪽이 `Capture`로 내주는 것):

```jsonc
{
  "playerKey": "account-1234",       // 계정 ID (박지은 D-01). 재접속해도 같은 사람을 찾기 위해
  "inventory": { "slotCount": 16, "slots": [ { "id": "wood", "count": 7, "state": 0 }, null, "..." ] },
  "hands": { "held": "stone_axe" },  // 연료통은 월드 오브젝트로 따로 저장 (G-01)
  "equipment": { "shoes": { "id": "sneakers", "count": 1, "state": 87 } }
}
```

흐름:

1. 전원 기절 → `Downables.AllDowned` (박진호, 서버).
2. 김표진 쪽 저장 시스템이 그걸 듣고 `RequestLoad(Morning)`.
3. `BeforeLoad` → 각 `ISaveParticipant.Restore` → `AfterLoad`. 인벤토리는 `Restore`에서 `SyncList`를 통째로 바꾸고 `Changed`를 한 번만 발생시킵니다(`reason: Load`).
4. 저장본에 없는 플레이어(그날 아침 뒤에 들어온 사람)는 빈 가방, 기본 복장으로 시작 — **합의 필요**.

---

## 9. 합의할 것 체크리스트

12/20까지 두 사람이 아래를 정하고 이 문서를 고칩니다.

- [ ] 아이템 ID를 문자열(`ItemId`)로 바꿀지, enum을 유지할지 (2-1)
- [ ] 솔로 기절 때 유지할 것을 `keepOnSoloFaint` 칸으로 둘지, `category`로 정할지 (2-2)
- [ ] 연료통을 가방 아이템이 아니라 손에 드는 월드 오브젝트로 할지 (3-1, 3-4)
- [ ] 음식 부패도를 칸마다 평균으로 할지 (3-1)
- [ ] `IInventory` 시그니처 (3-2)와 기존 동작 규칙 유지 (3-3)
- [ ] 수치표 형식 JSON + 파일별 담당 (6-1, 6-2)
- [ ] `IDownable` / `IBaseZone` 시그니처와 소생 조건 (7)
- [ ] 솔로 기절 때 잃은 물건을 바닥에 남길지 (7)
- [ ] `ISaveParticipant`와 플레이어 저장 형식, 늦게 들어온 사람 처리 (8)
- [ ] 수치표 버전 전달 방법을 박지은(D-05)과 확인 (6-4)

## 10. 1단계 작업 나누기 (제안)

| 순서 | 할 일 | 담당 |
| --- | --- | --- |
| 1 | 이 문서 확정 | 김표진·박진호 |
| 2 | `Core`에 `ItemId`, `ItemStack`, `ItemCost`, `IInventory`, `IHands`, `ItemChange` 추가 (빈 구현) | 박진호 |
| 3 | `Tables` 로더와 `items.json`·`inventory.json`, 시작 검사 | 박진호 |
| 4 | `recipes.json`·`food.json`을 지금 `CraftingRecipe.cs`·`Food.cs` 값으로 채우기 | 김표진 |
| 5 | `PlayerInventory`를 `NetworkInventory`(`IInventory` 구현)로 옮기고, `IResourceStore` 어댑터 남기기 | 박진호 |
| 6 | `Crafter`, `ResourceGatherer`, `Camp`를 새 API로 옮기기 | 김표진 |
| 7 | `IDownable`, `IBaseZone`, `ISaveParticipant`는 인터페이스만 먼저 Core에 넣고 구현은 3단계 | 각자 |

2번이 들어가기 전까지 김표진 쪽은 지금 `IResourceStore`를 계속 써도 됩니다.

## 11. 변경 기록

| 날짜 | 바꾼 사람 | 내용 |
| --- | --- | --- |
| 2026-12-07 | 김표진 (Claude 초안) | 초안 작성 |
