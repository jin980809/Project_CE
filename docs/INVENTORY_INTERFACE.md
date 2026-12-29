# 인벤토리 · 수치표 인터페이스 합의서 (초안)

> 상태: **12-07 초안. 합의하지 않은 채 구현이 먼저 진행됐습니다.** 지금 코드와 다른 곳은 바로 아래 [0장](#0-지금-코드와-다른-곳-2026-12-28)에 적었습니다.
> 게임 규칙과 수치는 [GDD.md](GDD.md)와 기획 시트가 기준입니다. 가방 7-3, 제작 7-2, 기절 5-3, 저장 10-1.
> 2장부터는 처음 제안을 기록으로 남긴 것입니다. 기획 값이 바뀐 곳만 2026-12-28에 고쳤습니다.
> 아래 담당 표와 10장의 작업 나누기는 12-07 당시의 제안이며, 지금 담당은 클라이언트 두 사람이 정합니다.

| 항목 | 담당 | 기능 ID |
| --- | --- | --- |
| 인벤토리 본체, 손 장비, 복장 슬롯, 보관함 | 박진호 | I-01~I-06, R-07~R-09 |
| 수치표 구조와 로더 | 박진호 | B-01 |
| 기절·구조·전원 기절 롤백 | 박진호 | H-02~H-05 |
| 채집, 제작, 작업대, 음식·물·불, 연료통, 거점 소생 | 김표진 | C-01~C-06, F-01~F-07, G-01·G-07, K-04 |
| 저장 데이터 구조, 로컬 저장, 불러오기 | 김표진 | SV-01·SV-02·SV-04 |
| 수치표 버전 고정·배포, 클라우드 저장 | 박지은 | B-02, D-05, SV-03 |

---

## 0. 지금 코드와 다른 곳 (2026-12-28)

dev 5d63692의 코드를 읽고 적었습니다.

| 이 문서의 제안 | 지금 코드 |
| --- | --- |
| 아이템 ID를 문자열로 바꾸고 enum을 걷어 냄 (2-1) | 표와 저장본은 문자열 ID(`Data/Tables/items.json`의 `id`), 코드는 `ResourceType` enum을 그대로 씀. `ItemDef`가 둘을 이어 줌(`legacy` 칸) |
| `IInventory`, `IHands`, `IEquipment`, `ItemStack` (3장) | 만들지 않음. `IResourceStore`를 넓혀 쓰고, 손에 든 것은 `IHeldItem`, 복장은 `PlayerEquipment` |
| 칸마다 상태 값 하나 (3-1) | 칸에 남은 내구도(`Durability`)만 있음 |
| 음식 부패도를 칸마다 계산 (3-1, F-02) | 부패도 수치는 없음. 날고기와 날생선만 아침에 상한 음식 아이템으로 바뀜(`Spoilage`, `WorldMorning`, GDD 5-4) |
| 수치표는 JSON (6장) | 기획 시트(구글 시트)가 원본이고 서버에서 받음(`Core/Scripts/Tables/`). `items.json`과 `recipes.json`은 아이템 목록과 코드 연결용 |
| `IDownable`, `IBaseZone` (7장) | 만들지 않음. 기절은 `SurvivorHealth`와 `IslandField.Rescue.cs`가 맡음 |
| `ISaveParticipant` (8장) | `ISaveSection`(`Core/Scripts/Save/`)으로 구현 |

---

## 1. 지금 코드 현황

인벤토리와 다른 기능은 Core 인터페이스로 이어져 있습니다.

| 파일 (`Assets/_Project/`) | 하는 일 | 누가 쓰나 |
| --- | --- | --- |
| `Core/Scripts/Items/ResourceType.cs` | 아이템 종류 enum (번호로 저장되므로 뒤에만 추가) | 전부 |
| `Core/Scripts/Items/ResourceTypeNames.cs` | 한국어 이름, 도구 여부, 칸당 개수, 퀵슬롯 가능 여부 | 인벤토리·UI |
| `Core/Scripts/Interfaces/IResourceStore.cs` | 넣기·빼기 API (`Get`, `Add`, `SpaceFor`, `TrySpend`, `Clear`) | 건설, 사냥(Camp·IslandField), 제작, 채집 |
| `Core/Scripts/Items/ResourceCost.cs` | (종류, 개수) 한 쌍 | 레시피, 건설 단계 |
| `Core/Scripts/Interfaces/IHeldItem.cs` | 지금 손에 든 것 | 채집(도끼·곡괭이), 사냥(활) |
| `Core/Scripts/Interfaces/IEater.cs`, `Food.cs` | 먹기와 음식 수치(기획 시트 Food 표가 먼저) | 가방 창, 퀵슬롯, 생존자 |
| `Core/Scripts/Interfaces/IDeathDrop.cs` | 기절에서 깨어날 때 재료와 음식을 쓰러진 자리에 떨어뜨리기(장비는 남김) | 생존자 |
| `Core/Scripts/Interfaces/IInventorySection.cs` | 가방 창에 다른 기능의 칸을 끼워 넣기 | 가방 창 |
| `Features/Inventory/Scripts/Player/PlayerInventory.cs` | 칸 배열 가방 (앞 10칸이 퀵슬롯, 그 뒤 가방 20칸), `Changed` 이벤트 | — |
| `Features/Inventory/Scripts/Crafting/CraftingRecipe.cs` | 레시피. 목록은 `recipes.json`, 재료와 개수는 기획 시트 Recipe 표가 먼저 | Crafter |
| `Features/Inventory/Scripts/Crafting/Crafter.cs` | 제작: 재료를 칸에 다 넣으면 기다리지 않고 바로 만듦 | — |
| `Features/Inventory/Scripts/Items/ResourceNode.cs`, `ResourceGatherer.cs` | 채집: 노드에서 `GroundItem`을 떨구고, 2m 안이면 자동으로 주워 `Add` | — |
| `Features/Survival/Scripts/SurvivalTuning.cs` | 생존 수치 입구. 기획 시트에 있는 값은 시트에서, 없는 값만 에셋에서 읽음 | 생존자 |

**기획서와 다른 점**

- 배낭: 칸 수는 코드와 기획이 같음(가방 20칸, 퀵슬롯 10칸은 따로). 기획에는 구멍 난 배낭에서 물건이 떨어지고 배낭을 고치는 규칙이 더 있음(GDD 7-3).
- 겹치기: 종류별 개수는 GDD 7-3을 따름(재료 30, 음식·물 10, 횃불 1 등. 복장, 도구, 무기는 1개).

---

## 2. 아이템 ID

### 2-1. 제안: 문자열 ID를 기준으로 하고, enum은 단계적으로 걷어 낸다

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
  "stack": 1,                // 칸당 최대 개수 (GDD 7-3: 재료 30, 도구·복장 1)
  "hold": true,              // 손에 들 수 있는지 (I-04)
  "equipSlot": null,         // 복장이면 "top" | "bottom" | "shoes" | "hat" | "gloves" (R-07)
  "durability": 0,           // 0이면 내구도 없음 (R-08)
  "keepOnSoloFaint": true,   // 혼자 기절 때 지니는지 (GDD 5-3: 장비는 지님, 재료·음식은 쓰러진 자리에 5분 남음)
  "legacy": "StoneAxe"       // 옮기는 동안만 쓰는 옛 enum 이름
}
```

`keepOnSoloFaint`를 따로 두지 않고 `category`로 정할 수도 있습니다(tool·equipment면 유지).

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
        /// 아이템마다 다른 상태 값 하나. 도구·복장=남은 내구도, 그 외 0.
        public float State;
        public bool Empty => Count <= 0;
    }
}
```

- **연료통은 가방에 넣지 않는다**고 제안합니다. 기획에서 연료통은 두 손으로 1개만 들고 옮기는 월드 오브젝트입니다(GDD 4-1·7-3). 가방 칸이 아니라 손 슬롯이 연료통 오브젝트(`NetworkIdentity`)를 참조하게 합니다(3-4).
- 음식 부패도는 두지 않습니다. 날고기와 날생선만 아침이 되면 상한 음식 아이템으로 바뀝니다(알파, GDD 5-4).

### 3-2. `IInventory` (지금 `IResourceStore`를 넓힌 것)

모든 **바꾸는** 호출은 **호스트(서버)에서만** 합니다(5장). 읽기는 어디서나 됩니다.

```csharp
namespace ProjectCE.Core
{
    public interface IInventory
    {
        // ── 읽기 (서버·클라이언트 모두) ──
        int SlotCount { get; }                       // 퀵슬롯 10칸 + 가방 20칸 (GDD 7-3)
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

        /// 칸의 상태 값만 바꾼다 (내구도).
        void SetState(int index, float state);

        /// 조건에 맞는 칸을 모두 빼서 돌려준다 (혼자 기절 H-05).
        List<ItemStack> RemoveWhere(Predicate<ItemStack> match, ItemChangeReason reason);

        /// 칸 수를 바꾼다 (지금 기획은 20칸 고정이라 쓰는 곳이 없음). 줄어들면 넘치는 칸을 돌려준다.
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
        bool CarryingFuelCan { get; }               // 연료통을 들고 있는지 (이동속도는 GDD 5-5)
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
| C-03 작업대 | 작업대가 가까이 있는지 확인 (인벤토리와 무관. 작업대 단계는 없어짐) | `Workbench.Near` |
| C-06 배낭 고치기 | 완료 때 배낭을 고친 상태로 바꿈(칸 수와 안의 물건은 그대로) | 없음 |
| F-01 먹기 | 가방 창·퀵슬롯(박진호)이 `IEater.CanEat` → `TrySpend(1개, reason: Eat)` → `IEater.Eat(id)` | `IEater` 그대로 |
| F-02 상한 음식 (알파) | 아침에 호스트가 가방·보관함·바닥의 날고기와 날생선을 같은 개수의 상한 음식으로 바꿈 | `Spoilage`, `WorldMorning` |
| F-03 굽기 | 불 쪽이 `TrySpend(raw_meat)` → `Add(roast_meat)` | `Camp`가 같은 방식 |
| F-06 그릇 | 물 1잔이 든 그릇 = 아이템 1개. 마시면 빈 그릇이 남음(GDD 5-2) | 같음 |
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

### 6-1. 형식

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
  food.json          음식·물 회복량              — 김표진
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
      "costs": [ { "id": "stone", "count": 2 }, { "id": "wood", "count": 1 }, { "id": "rope", "count": 1 } ],
      "seconds": 2.5,
      "place": "hand"            // hand | workbench
    }
  ]
}

// food.json 한 줄 (모양만 보이는 예시. 값은 GDD 5-2와 기획 시트)
{ "id": "roast_meat", "hunger": 35, "thirst": 5, "sickChance": 0, "leaves": null }
{ "id": "pond_water", "hunger": 0, "thirst": 25, "sickChance": 0.2, "leaves": "bowl" }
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

> 기획이 바뀌었습니다(GDD 5-3). 쓰러진 동료는 거점이 아니어도 어디서나 E를 4초 길게 눌러 살리고, HP는 50%, 쉼터 안이면 100%로 일어납니다. 60초 안에 구조받지 못하거나 혼자 기절하면 마지막에 앉은 모닥불 곁에서 깨어납니다. 아래 인터페이스는 12-07의 제안 기록입니다.

거점 쪽은 플레이어 구현을 몰라도 되게 Core 인터페이스로 잇습니다.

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
        Vector3 WakeUpPoint { get; }                 // H-05 혼자 기절 때 깨어나는 곳(지금 기획은 마지막에 앉은 모닥불)
    }
}
```

흐름 (제안):

1. HP가 0이 되면 `IsDowned = true`, `Downed`가 발생합니다.
2. 동료가 쓰러진 자리에서 살리거나, 업어서 옮긴 뒤 살립니다. 쉼터 안인지에 따라 `Revive(hpRatio)`의 값이 다릅니다.
3. **혼자 기절**: 마지막에 앉은 모닥불 곁으로 옮기고, 재료와 음식은 쓰러진 자리에 5분 동안 남긴 뒤 깨웁니다. HP는 절반, 포만감과 수분은 70입니다.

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
  "inventory": { "slotCount": 14, "slots": [ { "id": "wood", "count": 7, "state": 0 }, null, "..." ] },
  "hands": { "held": "stone_axe" },  // 연료통은 월드 오브젝트로 따로 저장 (G-01)
  "equipment": { "shoes": { "id": "sneakers", "count": 1, "state": 87 } }
}
```

흐름:

1. 전원 기절 → `Downables.AllDowned` (박진호, 서버).
2. 김표진 쪽 저장 시스템이 그걸 듣고 `RequestLoad(Morning)`.
3. `BeforeLoad` → 각 `ISaveParticipant.Restore` → `AfterLoad`. 인벤토리는 `Restore`에서 `SyncList`를 통째로 바꾸고 `Changed`를 한 번만 발생시킵니다(`reason: Load`).
4. 저장본에 없는 플레이어(그날 아침 뒤에 들어온 사람)는 빈 가방, 기본 복장으로 시작(지금 기획은 구멍 난 배낭과 비상용 도끼 1개도 가짐, GDD 7-3).

---

## 9. 합의할 것 체크리스트

12-07에 정하려던 것과 지금 상태입니다.

| 정하려던 것 | 지금 |
| --- | --- |
| 아이템 ID를 문자열로 바꿀지 (2-1) | 표와 저장본은 문자열, 코드는 enum |
| 혼자 기절 때 지닐 것 (2-2) | 종류로 정함. 장비는 지니고 재료와 음식은 쓰러진 자리에 남음 |
| 연료통을 월드 오브젝트로 할지 (3-1) | 두 손으로 드는 월드 오브젝트. 가방에 넣지 않음 |
| 음식 부패도 (3-1) | 두지 않음 |
| `IInventory` 시그니처 (3-2) | 만들지 않고 `IResourceStore`를 넓혀 씀 |
| 수치표 형식 (6장) | 기획 시트를 서버에서 받음 |
| `IDownable` / `IBaseZone` (7장) | 만들지 않음 |
| 혼자 기절 때 물건을 바닥에 남길지 (7장) | 쓰러진 자리에 5분 동안 남김 |
| 저장 형식 (8장) | `ISaveSection`으로 구현 |

## 10. 1단계 작업 나누기 (12-07 제안 기록)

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
| 2026-12-28 | 김현호 (Claude) | 지금 코드와 다른 곳(0장) 추가, 바뀐 기획 값(배낭 칸, 겹침, 상한 음식, 작업대 단계, 기절)을 GDD에 맞춰 고침 |
| 2026-12-29 | 김현호 (Claude) | 배낭 3단계를 구멍 난 배낭으로 바꾼 결정(12-29 15:14)에 맞춰 배낭 설명을 고침 |
