# 사냥·요리 시스템 (Features/Hunting)

RabbitIsland 테스트베드에서 만든 사냥·요리 1차 버전을 팀 프로젝트로 옮긴 뒤 계속 키워 온 기능입니다. 이 문서는 **코드 구조와 구현 메모**를 적습니다.

> 2026-12-28에 GDD와 dev(5d63692)에 맞춰 고쳤습니다.
> **게임 규칙과 수치는 [GDD.md](GDD.md)와 기획 시트가 기준입니다.** 이 문서와 다르면 GDD를 따릅니다. 조작 8-1, 기절 5-3, 음식·물·불 5-2, 상태이상 5-4, 야생동물 6-3, 제작 7-2, 가방 7-3.

## 1. 테스트하기

1. Unity에서 메뉴 **ProjectCE > Hunting > Build Test Scene** 실행 → `Assets/_Project/Scenes/Test/HuntingTest.unity`가 생깁니다.
   (평면 지면, 바위 3개, 다람쥐·새 나무 3그루, 쥐·토끼·모닥불 위치 표시, 생존자와 토끼 5마리 자리)
2. Play. 생존자와 토끼 모델은 Play할 때 빈 자리에 채워집니다.

### 랜덤 시드 섬에서 건축·사냥 같이 하기 (SurvivalTest)

1. 메뉴 **ProjectCE > Test > Build Survival Test Scene** 실행 → `Assets/_Project/Scenes/Test/SurvivalTest.unity`.
   - 섬: `IslandWorld`(`Random Seed On Play`를 켜면 Play할 때마다 시드가 바뀌고, 끄고 `Seed`를 넣으면 고정).
   - 플레이어: 사냥 생존자. 건설·나무 베기·재료 줍기는 `HuntingWorker`로 연결.
   - 채집과 줍기는 GDD 5-2·7-2를 따릅니다. 캔 재료는 바닥에 떨어지고 2m 안에 들어가면 자동으로 주워 가방에 들어갑니다(코코넛과 방금 버린 물건은 E).
2. 동물 배치
   - 섬 생성이 시드마다 서식지 점과 멧돼지·늑대 서식지 구역을 정하고, 사냥은 `IWildlifeHabitat`으로 읽습니다.
   - 사냥(`WildlifeSpawner`)은 15~35초마다 한 번, 플레이어 80m 안에 살아 있는 토끼가 2마리보다 적으면 30~70m 떨어진 서식지(화면 밖 우선, 다른 동물과 20m 이상)에서 한 마리만 내보냅니다. 120m 넘게 멀어지고 안 보이는 살아 있는 동물은 치웁니다.
   - 서식지 밖의 멧돼지는 따로 셉니다: 시작 60초 뒤부터 40~90초마다 확인해, 80m 안에 살아 있는 멧돼지가 없으면 40~70m 떨어진 서식지에 한 마리.
   - 새와 야생 닭도 같은 방식입니다(12-31). 80m 안에 새가 2마리보다 적으면 15~35초마다 30~70m 떨어진 가지에 한 마리, 닭이 한 마리도 없으면 45~90초마다 맹수 서식지 밖에 2~3마리 한 무리가 나옵니다. 120m 넘게 멀어지고 안 보이면 치웁니다.
   - 늑대·멧돼지 서식지의 무리와 떠도는 늑대, 사슴도 `WildlifeSpawner`가 내보냅니다. 서식지에서 잡힌 늑대와 멧돼지는 다음 날 아침에 다시 채웁니다. 섬에는 다람쥐와 쥐를 두지 않습니다(쥐는 12-29에 뺌, 사냥 테스트 씬에만 있음).
   - 숫자는 `WildlifeSpawner` 맨 위 상수에서 조정합니다.
3. E를 받을 대상이 여럿이면 GDD 5-4의 우선순위로 하나만 고릅니다(`Core/Scripts/World/Interact/`). 손질은 돌칼을 들고 좌클릭 길게로만 합니다. 퀵슬롯이 없는 사냥 테스트 씬만 예전처럼 E 길게입니다.

## 2. 조작

키와 동작은 [GDD.md](GDD.md) 8-1이 기준입니다. 기본 키는 `Core/Scripts/Input/GameKeys.cs`에 있고 설정의 조작 탭에서 바꿀 수 있습니다. 사냥 쪽 입력은 `HuntInput.cs`가 읽습니다.

| 예전 문서에 있던 조작 | 지금 |
|---|---|
| F로 횃불 들기 | 퀵슬롯에서 골라 들면 켜짐 |
| H 길게로 응급 처치 | 붕대·부목을 손에 들고 좌클릭 길게 |
| V로 시점 바꾸기, 휠로 확대·축소 | 없음. 3인칭 백뷰 하나이고 휠은 퀵슬롯 선택 |
| N으로 지도 | M |
| 숫자 1~5 | 퀵슬롯 10칸(1~9·0, 휠) |
| 창 낚시 겨누기 뒤 찌르기 | 우클릭으로 조준하고 좌클릭으로 던짐(아래 "창 던지기와 창 낚시") |

개발 입력은 에디터에서만 쓰는 F10 길게(시간 가속), F11(테스트 피해), F12(테스트 날씨)입니다. 아이템 넣기와 동물 소환은 키 대신 에디터 메뉴 `ProjectCE > Test > 아이템 넣기`, `ProjectCE > Test > 동물 소환` 창으로 합니다.

## 3. 파일

| 파일 | 역할 |
|---|---|
| `Features/Hunting/Scripts/World/IslandField.cs` | 게임 흐름: 이동, 카메라 연결, 토끼 AI, 화살, 에임, 줍기·손질 순서, 스폰 |
| `IslandField.*.cs` | `IslandField`를 기능별로 나눈 파일(침대, 늑대, 사슴, 낚시, 사다리, 뗏목, 구조, 네트워크, 냄비 요리 등) |
| `Archer.cs` | 활과 화살 메시(코드 생성), 당기기, 상체·팔 IK, 활 메기 키프레임 |
| `Belt.cs` | 허리에 토끼 매달기(끈 물리), 다리 충돌체 |
| `Ragdoll.cs` / `RatRagdoll.cs` | 토끼(뼈 15개) / 쥐(뼈 11개) 랙돌 |
| `FieldRat.cs` | 쥐 이동·도주·죽음 |
| `FieldBoar.cs` / `BoarRagdoll.cs` | 멧돼지(맞아야 덤비는 동물) 배회·경계·돌진·피격 / 랙돌 |
| `SurvivorBlade.cs` | 손에 드는 돌 창 모양(찌르기와 던지기 판정은 `IslandField`) |
| `FishSchool.cs` | 생존자 근처 얕은 물(바다·강)에서 헤엄치는 물고기(창 낚시). 연못에는 살지 않음 |
| `SurvivorRod.cs` | 손에 드는 나무 낚시대 모양(대·줄·찌·걸린 물고기). 던지기·입질 판정은 `IslandField.Rod.cs` |
| `SurvivorGear.cs` | 로컬 멀티: 다른 사람 아바타 손의 활·돌 창·횃불을 그림(받은 상태는 `NetworkSurvivor`가 줌) |
| `SurvivorHealth.cs` | 생존자 HP와 기절. `Core/Scripts/Interfaces/IDamageable.cs` 구현. 상태이상은 `SurvivorStatusEffects.cs`, 체온은 `SurvivorTemperature.cs`, 모두 묶는 곳은 `SurvivorVitals.cs` |
| `Features/Inventory/Scripts/UI/InventoryWindow.cs` | Tab 가방 창. 가방 칸(`PlayerInventory`)과 장면의 다른 `IInventorySection`(식량·사냥감은 `IslandField`) |
| `Features/Inventory/Scripts/Player/PlayerInventory.cs` | 가방: 앞 10칸이 퀵슬롯이고 그 뒤가 가방 칸. 가방은 20칸 고정이고, 구멍 난 배낭 규칙(GDD 7-3)은 아직 넣지 않음. 가득 차면 `Add`가 들어간 만큼만 받음 |
| `Features/Inventory/Scripts/Items/ResourceGatherer.cs` / `GroundItem.cs` | 좌클릭 길게 채집, 바닥에 떨어진 재료(3분 뒤, 기절한 자리의 재료는 5분 뒤 사라짐), 2m 자동 줍기 |
| `Features/Inventory/Scripts/Crafting/Crafter.cs` / `CraftingRecipe.cs` / `Workbench.cs` | 제작, 제작법(목록은 `Data/Tables/recipes.json`, 재료와 개수는 기획 시트 Recipe 표가 먼저), 작업대(놓기·가까이 있는지), `FacilityPlacement.cs` 작업대·모닥불 놓을 자리 고르기 |
| `Core/Scripts/Items/Facilities.cs` | 시설 종류와 짓는 방법(`IFacilityBuilder`) 등록. 작업대는 인벤토리, 모닥불·횃불·사다리·뗏목·정찰 망루는 사냥(`CampfireBuilder.cs` 등)이 등록 |
| `Core/Scripts/Items/FireSource.cs` | 불 하나의 연료·세기·빛 반경과 모든 불 목록(모닥불·횃불). 장작 1개 = 2분, 연료 1분 아래부터 불이 작아짐. 밤 생물이 "빛 안"을 확인할 때 쓸 `InLight` |
| `Core/Scripts/World/WorldClock.cs` / `Features/DayNight/Scripts/DayNightCycle.cs` | 하루 시계(낮 10분 + 밤 7분)와 해·달·주변광·안개, 화면 위 시계. 씬에 없으면 생존자 씬에 자동으로 생김 |
| `Core/Scripts/Items/Food.cs` / `IEater.cs`, `Features/Survival/Scripts/SurvivorHunger.cs` | 음식별 포만감·수분·HP 회복과 중독 확률(기획 시트 Food 표가 먼저), 먹기, 포만감 |
| `Features/Hunting/Scripts/Survivor/SurvivorTorch.cs` | 퀵슬롯에서 드는 횃불(5분, 점점 약해지는 불꽃과 빛). 땅이나 벽에 세우는 것은 `Scripts/Torch/` |
| `Core/Scripts/Interfaces/IDemolishable.cs` | 돌도끼로 회수할 수 있는 다른 기능의 시설. 건설 쪽은 이 인터페이스만 안다 |
| `Features/Inventory/Scripts/UI/Quickbar.cs` / `Core/Scripts/Interfaces/IHeldItem.cs` | 퀵슬롯 10칸과 손에 든 물건(사냥·채집이 `IHeldItem`으로 확인) |
| `Core/Scripts/World/PlayerFocus.cs` | 기능끼리 마우스를 나눠 쓰는 신호(가방 창이 커서를 씀, 건설이 좌클릭을 씀, UI가 떠서 커서를 풀어야 함 `CursorWanted`) |
| `TreeCritters.cs`, `CritterTree.cs` | 다람쥐·새와 그들이 쓰는 나무 표시(섬에는 새만 나옴), 야생 닭 |
| `Camp.cs` | 모닥불, 연료, 굽기, 물 끓이기, 냄비(`Camp.Stew.cs`). 가방이 있으면 고기·가죽은 가방에, 없는 HuntingTest는 여기서 셈 |
| `FollowCamera.cs` | 3인칭 백뷰 카메라와 우클릭 조준 어깨 시점. 쿼터뷰와 탑뷰는 코드만 남아 있음 |
| `SurvivorStamina.cs` | 스태미나. 소모와 회복 값은 GDD 5-4 |
| `HuntWorld.cs`, `HuntSpot.cs` | 지면·장애물 판정(물리 레이어), 동물·모닥불 위치 표시 |
| `Legs.cs`, `FieldMotion.cs` | 무릎 꿇기 다리 IK, 애니메이션 믹서(PlayableGraph) |
| `HuntInput.cs` | 입력 |
| `Assets/_Project/Features/Hunting/Resources/Hunting/` | `Shaders/` 셰이더(URP), `Materials/` FieldPalette, 생존자·토끼·쥐·멧돼지 FBX, 생존자 텍스처 |
| `Tools/Blender/field_boar.py` | 멧돼지 FBX 생성 스크립트(Blender 또는 pip `bpy`): `blender -b -P field_boar.py -- <출력 폴더>` |
| `_Project/Editor/Hunting/` | 모델 임포트 설정, 테스트 씬 만들기 메뉴 |

`Resources.Load`로 이름을 찾으니 `Assets/_Project/Features/Hunting/Resources/Hunting/` 안의 파일 이름과 경로를 바꾸지 마세요.

### 활 탄도와 낙차 보정선 (수치는 `IslandField` 맨 위 `ArrowSpeed`, `ZeroRange`, `ArrowDrag`, `MaxArrowRange`, `DropMarks`)

- 화살은 끝까지 당기면 55m/s, 덜 당기면 최소 60%(33m/s)로 나갑니다. 중력과 공기 저항(속도 제곱 비례)을 받습니다.
- 십자선은 **15m에 영점**이 맞아 있습니다. 십자선이 15m 안의 물체에 닿으면 그 점에 그대로 꽂히고, 그보다 먼 곳은 낙차만큼 아래로 떨어집니다. 예전처럼 십자선이 가리키는 곳까지 자동으로 보정해 주지 않습니다.
- 조준하면 십자선 아래에 **25 · 50 · 100m 낙차 보정선**이 나옵니다. 그 거리의 표적에 해당 선을 맞추고 쏘면 맞습니다. 지금 쏠 화살의 길을 매 프레임 미리 계산하므로, 덜 당기면 선이 더 아래로 내려가고 위·아래로 겨눌 때도 맞습니다.
- 생존자에게서 120m를 넘게 날아간 화살은 사라져 맞지 않습니다. 그 전에 닿지 못하는 거리의 보정선은 그리지 않습니다(덜 당긴 활의 100m 등).

### 멧돼지

| 상태 | 내용 (수치는 `FieldBoar.cs` 맨 위 상수) |
|---|---|
| 배회 | 1.2m/s로 2~5초 걷고 2~5초 쉼 |
| 덤비는 때 | 먼저 덤비지 않습니다(12-31, 대머리 멧돼지도 같음). 맞아야 덤비고, 포기하면 다시 순해집니다. 근처에 화살이 떨어지면 잠깐 멈춰 섭니다 |
| 경계 0.8초 | 생존자 쪽으로 돌며 머리 숙이고 앞발 긁기(Paw). 이때 피할 준비 |
| 돌진 | 7m/s(0.4초 가속), 초당 25°만 꺾음. 주둥이 0.9m 안이면 들이받음 → 25 피해를 주고 뒤로 밀어냄 |
| 멈춤 | 들이받았거나 1.5m 지나치면 3m 미끄러져 서고 1.5초 숨 고르기. 나무·바위에 박으면 2.5초 멍함(박치기 바위에 박은 대머리 멧돼지는 5.2초) → 다시 경계. 25m 넘게 멀어지면 포기 |
| 피격 | HP 90(시트 Animal 3001). 머리에 맞으면 피해 2배. 맞으면 0.5초 멈칫하고 다시 땅을 긁은 뒤 돌진. 0이면 랙돌 |

다른 동물의 HP와 공격, 손질하면 나오는 것은 GDD 6-3에 있습니다. 사냥 테스트 씬은 메뉴로 다시 만들면 `Boar` 자리(12, 0, 12)에 한 마리가 나옵니다. 다른 씬은 빈 오브젝트에 `HuntSpot`(Kind: Boar)을 두면 됩니다.

### HP와 기절 (GDD 5-3·5-4)

예전의 부상 단계(경상·중상·위급·사망), 풀잎으로 감기, 불로 지지기는 없어졌습니다.

- HP가 0이 되면 기절합니다(`SurvivorHealth.Fainted`). 동료가 E 길게로 살리거나, 60초가 지나면 마지막에 앉은 모닥불 곁에서 깨어납니다. 살리기와 업기는 `IslandField.Rescue.cs`에 있습니다.
- 깨어날 때 들고 있던 재료와 음식은 쓰러진 자리에 5분 동안 남고 장비는 그대로 지닙니다(`IDeathDrop`이 남길 종류를 받아 나머지를 떨어뜨림).
- 출혈은 붕대, 휴식, 침대, 소금물로 다룹니다. 출혈 중에는 바닥에 핏자국이 남습니다(`Survival/Scripts/BloodTrail.cs`, 셰이더 `Features/Hunting/Resources/Hunting/Shaders/BloodDrop.shader`).

### 채집, 가방, 제작 (GDD 5-2·7-2·7-3)

- 채집: 도구를 들고 좌클릭을 길게 누릅니다. 도끼질 동작에서 날이 닿을 때마다 한 번 찍고, 찍을 때마다 도구 내구도가 1 줄어듭니다. 캔 재료는 바닥에 떨어집니다.
- 자동 줍기: 반경 2m 안의 바닥 재료가 가방에 들어갑니다. 통째로 들어가지 않으면 바닥에 남습니다. 내가 버린 것은 3m 넘게 멀어졌다 돌아오거나 3초가 지나면 다시 자동으로 줍습니다.
- 퀵슬롯은 가방의 앞 10칸 자체입니다. 새 아이템은 같은 아이템이 쌓인 칸, 퀵슬롯 빈 칸, 가방 빈 칸 순서로 들어갑니다. 모든 아이템을 넣을 수 있습니다.
- 제작: 재료를 칸에 다 넣고 만들면 기다리지 않고 바로 가방에 들어갑니다(`Crafter.TryCraftNow`). 만드는 곳과 재료는 GDD 7-2 표와 기획 시트를 따릅니다. 돌망치와 작업대 단계는 없어졌습니다.

### 낮밤 · 모닥불 · 횃불 · 음식 (GDD 5-2·6-1·6-2)

- 하루: 낮 10분 + 밤 7분(`WorldClock`, 시트 DayPhase).
- 모닥불: 빛 반경 12m. 처음 붙이면 3분, 장작(나무) 1개에 2분, 최대 20분입니다. 연료가 1분 아래로 내려가면 불꽃과 빛이 점점 작아지고, 다 타면 꺼집니다. 모닥불 칸은 4개이고 날음식을 넣으면 시간이 지나 익습니다(`ProcessStation`).
- 비와 폭풍우를 맞는 불은 `FireWeather`가 다룹니다. 비를 맞으면 빨리 타고, 폭풍우 때 쉼터 밖의 불은 곧 꺼집니다.
- 횃불: 1개 5분. 타는 동안 불꽃과 빛(반경 6m)이 서서히 작아집니다. 횃불마다 남은 시간을 내구도로 가져, 들고 있거나 세워 둔 동안만 닳고 넣거나 뽑아도 이어집니다. 비를 맞으면 2배로 타고, 폭풍우여도 쉼터 안이면 평소 속도로 탑니다. 꽂은 나무·바위·구조물이 없어지면 남은 시간 그대로 꺼진 아이템으로 떨어지고(방장만 만듦), 꽂은 땅을 파면 파인 바닥에 다시 꽂힙니다.
- 모닥불 요리(12-29에 바꿈, GDD 5-2): 돌 냄비(작업대, 돌 5개)·양철 냄비·프라이팬(선착장 기념품점)을 손에 들고 불 앞에서 E를 누르면 큰 조리 화면이 뜹니다. 불에 거는 것이 아니라서 그동안에도 모닥불 칸에 고기를 구울 수 있고, 여러 사람이 저마다 요리할 수 있습니다. 재료를 고르고 「요리 시작」을 누르면 요리마다 정해진 순서대로 하는 미니게임이 시작됩니다(약 10~20초). 재료는 카드를 눌러 넣고, 손질(뒤집기·볶기·젓기 등)은 고기·손잡이·국물에 뜨는 동그라미를 직접 누릅니다(E도 됨). 바늘이 금색 칸이면 완벽, 초록 칸이면 좋음이고, 다른 카드를 누르거나 때를 놓치면 점수가 낮아집니다. 못해도 요리는 나오고, 별 1~3개에 따라 회복량이 1배·1.1배·1.2배입니다. 재료는 다 만든 순간에 한꺼번에 빠지므로 도중에 맞거나 불이 꺼지거나 Esc로 그만두면 그대로 남습니다. 물그릇은 비워서 돌려받습니다. 다 된 요리는 불 옆 여덟 자리 가운데 하나에 놓이고, 누구나 그 앞에서 E로 먹기 창(`Scripts/Cooking/DishWindow.cs`)을 열어 한 그릇씩 먹습니다. 가방에는 담지 못하고, 모닥불을 회수하면 같이 사라집니다. 냄비는 물 1잔과 재료 1~3개를 마음대로 섞을 수 있고, 프라이팬은 물 없이 요리법에 있는 조합만 됩니다. 순서와 점수는 `Core/Scripts/Items/Cooking/CookingStep.cs`·`CookingRun.cs`, 회복량은 `StewRules.cs`, 놓인 요리는 `Meal.cs`·`MealSpots.cs`(`ProcessStation.Meals`), 조리 화면은 `Inventory/Scripts/Cooking/CookingWindow.cs`(그림은 `Tools/Blender/cooking_art.py`), 조작은 `Camp.Stew.cs`·`IslandField.Stew.cs`, 놓인 모습은 `Scripts/Cooking/MealView.cs`에 있습니다. 멀티는 `LocalStationSync`(방장이 놓고 뜸), 저장은 `build.stations`가 맡습니다.
- 상한 음식(12-28, GDD 5-4): 날고기·작은 날고기·날생선은 밤이 지나 아침이 되면 같은 개수의 상한 음식이 됩니다(가방·보관 상자·바닥, 나가 있는 사람의 가방은 돌아올 때). 모닥불에 올려 둔 것, 구운 것, 만든 요리는 그대로입니다. 먹으면 포만감 +5에 반드시 중독되고, 굽거나 냄비에 넣을 수 없습니다. 모닥불에 넣으면 1개에 30초 탑니다(`Spoilage`, `WorldMorning`).
- 날고기는 짐승·물고기마다 따로 있습니다(12-29, 11종): 토끼고기·사슴고기·멧돼지고기·늑대고기·새고기·닭고기·상어고기·통게·농어·강꼬치고기·연어. 이름과 모양만 다르고 수치·굽는 시간·구운 결과는 짝이 되는 날고기·작은 날고기(게)·날생선과 같습니다(`Core/Scripts/Items/RawMeats.cs`). 게는 손질하지 않고 통게째 가방에 들어갑니다. 구우면 종류마다 구운 토끼고기·구운 통게·구운 연어처럼 따로 나오고, 모델이나 아이콘이 없는 것은 원래 구운 고기·구운 생선 것을 빌려 씁니다. 새끼 늑대·늑대·우두머리는 모두 늑대고기이고 개수만 1·2·4로 다릅니다. 모델과 아이콘은 `Tools/Blender/meat_models.py`가 만듭니다.
- 대표 요리(12-29): 날고기마다 하나씩 11가지(`Core/Scripts/Items/Cooking/SignatureDishes.cs`). 냄비 6가지, 프라이팬 5가지이고, 적힌 재료와 소금만 넣어야 그 요리가 됩니다. 한 그릇의 포만감·수분 보너스가 +30% 더 붙고 HP는 10 대신 20이 찹니다(`StewRules.cs`). 조리 화면의 요리법 목록에서 요리를 누르면 가방의 재료가 칸에 골라지고, 모닥불 창 왼쪽에서는 보기만 합니다(`RecipeList.cs`). 불 옆에 놓이는 모델은 `WorldProps/Dishes/<Id>`이고, 대표 요리가 아닌 냄비 요리는 모두 `PlainStew`를 씁니다. 요리 모델은 그릇(`Vessel`)과 먹은 만큼 줄어든 음식(`Stage3`~`Stage1`)으로 나뉘어 있고(`DishModel.cs`), 먹기 창은 같은 단계의 그림(`DishIcons/<Id>`, `_2`, `_1`, `_0`)을 서서히 바꿔 보여 줍니다. 요리 모델을 새로 뽑으면 `Tools/Blender/dish_stages.py`를 다시 돌립니다. 모델 주문서는 `Tools/Blender/model_requests.json`입니다.
- 음식이 채우는 포만감·수분·HP는 기획 시트 Food 표에서 읽습니다. 날고기, 날생선, 연못 물은 20% 확률로 중독됩니다. 식중독(배탈)은 중독으로 합쳐졌습니다.
- 손질한 고기·가죽·깃털은 가방에 들어갑니다. 가방이 없는 HuntingTest는 예전처럼 왼쪽 위에 세고, 모닥불 연료가 줄지 않습니다.

## 4. 새 레벨에 넣을 때

- **물리 레이어:** 지면 28, 장애물(나무·바위) 29, 허리띠 30을 코드가 씁니다. 레벨의 지면(Terrain 포함)과 장애물을 이 레이어에 두거나, `IslandField`의 `Ground Layers`/`Obstacle Layers`를 바꾸세요. 레이어 이름은 붙이지 않아도 동작합니다(이름 붙이기는 `ProjectSettings` 변경이라 팀 합의 필요).
- **IslandField 오브젝트 밑에 레벨을 두지 마세요.** Start에서 자식 Renderer 전부에 사냥용 버텍스 컬러 재질을 씌웁니다.
- 다람쥐·새: 나무 밑동에 `CritterTree`(높이, 반지름, 새 자리, 가지 시작점). 쥐·토끼 재출현·모닥불: 빈 오브젝트에 `HuntSpot`.
- 처음 토끼는 `IslandField`의 `Rabbits` 배열(최소 1마리, 크기와 부모를 여기서 가져옴).
- `Time.fixedDeltaTime`을 `IslandField.Start`가 0.01로 바꿉니다(작은 몸 물리용). 다른 시스템과 겹치면 조정이 필요합니다.
- 카메라를 바꾸려면 `FollowCamera` 대신 `Yaw`, `ThirdPerson`, `AimYaw`, `AimRay`, `AimRotation`, `CursorGround`, `View`를 주는 클래스를 쓰고 `IslandField`의 `cam.*` 호출을 바꾸면 됩니다.
- 섬 전용 코드(`_landscape`, `CritterTree.FromMarkers`, 쥐 기본 좌표 6곳)는 `Landscape`를 비워 두면 건너뜁니다.
- 서식지를 알려 주는 컴포넌트(`IWildlifeHabitat`, 예: `IslandWorld`)를 `Habitat Behaviour`에 넣으면 `Rabbits` 배열은 비워도 되고, 동물은 `WildlifeSpawner`가 서식지에서 내보냅니다. 잡은 토끼를 같은 수로 다시 채우는 재스폰은 꺼집니다.
- 지면·장애물 레이어 번호는 `Core/Scripts/World/WorldLayers.cs`에 모았습니다. `IslandWorld`가 지면을 28, 소품을 29에 둡니다.

## 5. 한 프레임의 순서 (바꾸면 자세가 깨질 수 있음)

1. `Update`: 입력 → 줍기·손질 → 이동 → `archer.Tick` → `archer.Reset` → `playerMotion.Pose` → 토끼 → 쥐·멧돼지·다람쥐·새 → `camp.Tick` → 재스폰 → 시체 정리
2. `LateUpdate`: 카메라 → 에임 → 줍기 자세 → `archer.Pose` → `belt.Follow` → 화살 비행 → 발사
3. `FixedUpdate`: `belt.Step`

`archer.Reset()`은 클립 재생 전에 뼈를 기본 자세로 되돌립니다. 코드로 새 뼈를 돌리면 `Archer`의 `posed`에도 추가하세요.

## 6. RabbitIsland에서 바뀐 것

- 네임스페이스 `ProjectCE.Features.Hunting`, 에디터 스크립트는 `ProjectCE.Editor.Hunting`.
- Inspector 필드를 `[SerializeField] private _camelCase`로 (`IslandField`, `CritterTree`, `HuntSpot`). 다른 클래스는 PascalCase 읽기 전용 프로퍼티로 읽습니다.
- 예전 `Input` 클래스 → `HuntInput`(새 Input System).
- 셰이더 3개(Painted, SurvivorSkin, Flame)를 URP HLSL로 다시 씀.
- `Resources/Models` → `Resources/Hunting/Models` 등 경로 앞에 `Hunting/`.
- 섬 씬과 섬 모델은 제외, 섬 씬을 채우던 에디터 스크립트 대신 테스트 씬 만들기 메뉴.

## 7. 아직 없는 것 / 알려진 문제

2026-12-28에 이미 고쳐졌거나 없어진 항목(부상 단계, 돌망치, 쏜 화살 회수, Mirror 동기화 등)을 뺐습니다. 남은 일의 전체 목록은 클라 전달 문서와 우선순위 문서에 있습니다.

- 구멍 난 배낭(물건이 떨어지고 고치는 규칙)이 아직 없습니다.
- 공격·작업 중에는 상체가 카메라가 보는 쪽으로 돌고 숙여집니다(`IslandField.Lean.cs`). 근접 공격을 하는 동안에는 몸 전체가 카메라 쪽을 보고, 화면에 보이는 무기가 지나간 자리로 맞았는지 정합니다(`IslandField.Melee.cs`). 작업은 대상 높이에 맞춰 숙입니다.
- 근접 공격은 무기마다 동작이 다르고(`SurvivorMotion.Attack.cs`) 나무·바위·벽에 막힙니다.
- 작업 동작은 나무 = 도끼질, 바위 = 곡괭이질, 코코넛 = 무릎 꿇고 내려치기, 땅 = 삽질로 나뉩니다.
- `IslandField.cs`는 기능별 파일로 나누었지만 본체가 아직 6,000줄이 넘습니다(더 나눠도 5장 순서는 유지).
- 내부 private 필드 이름은 아직 RabbitIsland 그대로(`_` 없음)인 것이 많습니다.

### 창 던지기와 창 낚시 (12-10에 바뀜)

- 돌 창을 들고 우클릭을 누르고 있으면 어깨 너머로 조준하고, 좌클릭으로 던집니다. 물가가 아니어도 어디서나 던질 수 있습니다. 날아가는 거리는 20m, 스태미나는 10을 씁니다.
- 던진 창은 땅·나무·짐승과 구조물(벽·문·목책·보관함)에 박히고, 가까이 가서 E로 회수합니다. 짐승이 멀어져 치워지는 등 창과 함께 사라지면 가방에 돌려줍니다.
- 창이 물에 들어가면 느려지고, 들어간 자리 0.6m 안의 물고기를 잡습니다. 빗나가면 둘레 2.5m 물고기가 흩어집니다. 잡은 물고기는 창을 회수할 때 가방에 들어갑니다.
- 물고기는 생존자가 물가에 있을 때 근처 물에 최대 5마리 생기고, 25m 넘게 멀어지면 사라집니다.
- 강에는 강꼬치고기와 연어, 바다에는 농어와 연어가 삽니다. 강꼬치고기와 농어는 자기 물을 벗어나지 않습니다. 보이는 종이 그대로 가방에 들어갑니다. 멀티에서는 방장이 종류를 정합니다.
- 날생선은 모닥불 칸에 넣어 굽습니다. 굽는 시간과 회복량은 GDD 5-2와 기획 시트에 있습니다.

### 낚시대 낚시 (12-08)

- 나무 낚시대를 들고 물가(7m 안)에서 좌클릭하면 몸 앞 물 위(6m부터 가까운 쪽으로 물인 곳)에 찌를 던집니다(기력 3). 던진 동안은 움직이지 않습니다.
- 3~8초 뒤 가까운 물고기가 찌로 헤엄쳐 와 닿으면 입질이 오고 찌가 툭툭 잠깁니다. 1.1초 안에 좌클릭하면 그 물고기 1마리를 낚고, 늦으면 그 물고기가 달아나 다시 기다립니다. 입질 전에 당기면 빈 낚시를 거둡니다. 우클릭·이동 키·Z(일어나기)로도 거둡니다. 수치는 모두 임시값입니다.
- 서서 던지면 서서 낚는 클립(`IP_fishing_cane_*`), Z로 앉아 있을 때 던지면 앉아서 낚는 클립(`IP_fishing_sit_cane_*`)이 나옵니다. 앉아서 낚으면 거둔 뒤에도 앉은 채입니다.
- 대는 낚시 클립 동안 오른 주먹 방향(엄지·검지 쪽)을 따릅니다. 던지기·거두기 시점은 원본 클립의 소품 뼈(weapon_r)로 대 끝 궤적을 분석해 정했습니다(원본 1배속 기준): 서서 던지면 3.80초(대가 앞 72°), 앉아서 던지면 3.97초(대가 수직을 지나 앞으로)에 찌가 대 끝을 떠나 포물선으로 날아가고, 거둘 때는 대를 홱 들어 올리는 동안(서서 0.73~1.2초, 앉아서 0.95~1.4초) 찌·물고기가 물에서 대 끝으로 올라옵니다. 클립 앞뒤의 가만히 있는 부분은 잘라 냈습니다.
- 앉아서 낚시 클립은 원래 의자에 걸터앉는 동작(엉덩이 0.5m)이라, 엉덩이·몸통·다리는 땅바닥 앉기(`IP_idle_sit_ground`)로 덮고 팔·손가락·머리만 낚시 클립을 씁니다(`SurvivorMotion`의 하체 레이어). 이 레이어는 앉아 있는 동안 계속 켜 두어, 앉은 낚시로 들어가고 나올 때 엉덩이가 들썩이지 않게 했습니다.
- 로컬 멀티에서는 다른 사람의 낚시대·찌·입질·걸린 물고기가 보입니다.

### 로컬 멀티: 손에 든 것·화살 (12-08)

- 다른 사람 아바타에 활(등에 메기·꺼내기·겨누는 방향·당기기), 돌 창(찌르기, 조준, 던지기, 꽂힘, 잡은 물고기), 횃불(불빛 포함)이 보입니다. `IslandField.GearState`를 `NetworkSurvivor`가 보내고, 받은 쪽은 `SurvivorGear`가 그립니다. 겨누는 방향은 0.1초마다 보내고 받는 쪽에서 부드럽게 따라갑니다.
- 쏜 화살은 쏜 순간의 촉 위치·속도만 방장을 거쳐 보내고, 받은 PC는 같은 길로 날아가 박히는 "보이기만 하는 화살"을 날립니다. 맞히기·동물 놀라게 하기는 쏜 사람 PC가 이미 했으므로 이 화살은 아무것도 맞히지 않습니다.
- 다른 사람이 피운 모닥불이 동기화로 생길 때 내 생존자가 뒤로 밀리거나 "모닥불을 피웠어요" 알림이 뜨던 문제를 막았습니다(이 PC에서 나무 비비기를 끝낸 프레임에 생긴 불만 내 것으로 봄).
