# 사냥·요리 시스템 (Features/Hunting)

RabbitIsland 테스트베드(Unity 6000.2, 내장 파이프라인)에서 만든 사냥·요리 1차 버전을 팀 프로젝트로 옮긴 것입니다. 2026-12-02 기준.
섬(레벨)은 가져오지 않았고, 시스템만 있습니다. 싱글 플레이 전용이며 Mirror 네트워크는 아직 붙이지 않았습니다.

## 1. 테스트하기

1. Unity에서 메뉴 **ProjectCE > Hunting > Build Test Scene** 실행 → `Assets/_Project/Scenes/Test/HuntingTest.unity`가 생깁니다.
   (평면 지면, 바위 3개, 다람쥐·새 나무 3그루, 쥐·토끼·모닥불 위치 표시, 생존자와 토끼 5마리 자리)
2. Play. 생존자와 토끼 모델은 Play할 때 빈 자리에 채워집니다.

### 랜덤 시드 섬에서 건축·사냥 같이 하기 (SurvivalTest)

1. 메뉴 **ProjectCE > Test > Build Survival Test Scene** 실행 → `Assets/_Project/Scenes/Test/SurvivalTest.unity`.
   - 섬: `IslandTerrainBuilder`(Play할 때마다 시드가 바뀜. Island의 `Random Seed On Play`를 끄고 `Seed`를 넣으면 고정).
   - 플레이어: 사냥 생존자. 건설·나무 베기·재료 줍기는 `HuntingWorker`로 연결(망치·도끼 동작은 아직 없어 멈춰 서기만 함).
   - 재료: 나무(Oak·Pine, E 길게 = 나무 3), 바위 옆 돌무더기(E = 돌 2), 나뭇가지(E = 나무 1), 캠프의 천 꾸러미(E = 천 1).
     재료용 프리팹 변형은 `Features/Inventory/Prefabs/WorldProps/`, 카탈로그는 `Data/Survival/WorldPropCatalog_Survival.asset`.
2. 동물 배치
   - 섬 생성이 시드마다 서식지 점을 계산합니다(`IslandHabitat`): 26m 간격 격자를 흔들어 고르게 깔고, 주변 15m 안 나무가 많을수록 남깁니다. 바다가 22m 안에 보이면 제외, 45m 안이면 확률을 낮춥니다. 연못·장소·가파른 곳·바위 지대도 제외.
   - 사냥(`WildlifeSpawner`)은 15~35초마다 한 번, 플레이어 80m 안에 살아 있는 토끼가 2마리·쥐가 1마리보다 적으면 30~70m 떨어진 서식지(화면 밖 우선, 다른 동물과 20m 이상)에서 한 마리만 내보냅니다. 120m 넘게 멀어지고 안 보이는 살아 있는 동물은 치웁니다.
   - 멧돼지는 따로 셉니다: 시작 60초 뒤부터 40~90초마다 확인해, 80m 안에 살아 있는 멧돼지가 없으면 40~70m 떨어진 서식지에 한 마리.
   - 숫자는 `WildlifeSpawner`·`IslandHabitat` 맨 위 상수에서 조정합니다.
3. 키가 겹치는 곳: E(사냥감 줍기 / 재료 줍기·나무 베기), F(손질·모닥불 / 건설 시작). 손 닿는 곳에 사냥감이 있거나 모닥불 옆이면 사냥이 먼저입니다. 이 씬에서는 F로 허리의 짐승을 내려 바로 손질하는 기능을 끕니다(G로 내려놓고 F).

## 2. 조작

| 입력 | 동작 |
|---|---|
| WASD / 왼쪽 Shift | 몸 방향 기준 이동(A/D 옆걸음, S 뒷걸음) / 달리기 |
| 마우스 이동 | 시점 회전. 몸 방향도 같이 돈다 (플레이 중 커서 잠금) |
| Alt 누른 채 마우스 | 시점만 돌려 둘러보기. 떼면 몸 방향으로 돌아옴 |
| Space | 점프 (0.5m, 조준·줍기·손질·건설 중에는 안 됨) |
| 휠 | 카메라 거리(3.5~12) |
| 우클릭 누르고 있기 | 백뷰로 조준. 활이 등에 있으면 먼저 꺼냄 |
| 조준 중 좌클릭 | 발사 (시위를 40% 이상 당겼을 때) |
| Q | 활을 등에 메기 / 꺼내기 (1.14초) |
| E | 가까운 죽은 토끼(귀), 쥐(꼬리), 다람쥐(꼬리), 새(다리) 줍기 → 허리에 매달기 |
| G / G 길게 | 마지막에 매단 것 내려놓기 / 0.5초 넘게 누르면 전부 |
| F 길게 (사체 근처) | 무릎 꿇고 2초 손질 → 고기·가죽·깃털 (멧돼지는 4초, 고기 4·가죽 2. 줍기·허리띠는 안 됨) |
| F (모닥불 1.8m 안) | 날고기를 꼬챙이에 올리기 / 다 구운 고기 꺼내기 |
| H 길게 (중상·위급일 때) | 응급 처치: 풀잎 2개로 감기 3초, 풀잎이 없으면 모닥불 옆에서 불로 지지기 2.5초(체력 -8) |
| Tab / I | 인벤토리 창 열기·닫기 (재료, 식량·사냥감, 허리에 매단 짐승). 보기 전용이라 열어 둔 채 움직일 수 있음 |

입력은 `HuntInput.cs` 한 곳에서 새 Input System 장치(Keyboard/Mouse)를 직접 읽습니다. 팀 Input Actions로 옮길 때는 이 파일만 바꾸면 됩니다.

## 3. 파일

| 파일 | 역할 |
|---|---|
| `Features/Hunting/Scripts/IslandField.cs` | 게임 흐름: 이동, 카메라 연결, 토끼 AI, 화살, 에임, 줍기·손질 순서, 스폰 |
| `Archer.cs` | 활과 화살 메시(코드 생성), 당기기, 상체·팔 IK, 활 메기 키프레임 |
| `Belt.cs` | 허리에 토끼 매달기(끈 물리), 다리 충돌체 |
| `Ragdoll.cs` / `RatRagdoll.cs` | 토끼(뼈 15개) / 쥐(뼈 11개) 랙돌 |
| `FieldRat.cs` | 쥐 이동·도주·죽음 |
| `FieldBoar.cs` / `BoarRagdoll.cs` | 멧돼지(적대 동물) 배회·발견·경계·돌진·피격 / 랙돌(뼈 16개, 약 88kg) |
| `SurvivorHealth.cs` | 생존자 체력과 부상 단계(경상·중상·위급·사망), 출혈, 치료. `Core/Scripts/IDamageable.cs` 구현 |
| `Features/Inventory/Scripts/InventoryWindow.cs` | Tab/I 인벤토리 창. 장면의 `IInventorySection`(Core)을 모아 칸별로 보여 줌. 재료는 `PlayerInventory`, 식량·사냥감은 `IslandField`가 채움 |
| `TreeCritters.cs`, `CritterTree.cs` | 다람쥐·새(코드 생성 모델)와 그들이 쓰는 나무 표시 |
| `Camp.cs` | 손질 결과물 개수와 화면 표시, 모닥불, 굽기 |
| `FollowCamera.cs` | 3인칭 카메라(쿼터뷰, 조준 어깨 시점). 교체 가능하게 분리됨 |
| `HuntWorld.cs`, `HuntSpot.cs` | 지면·장애물 판정(물리 레이어), 쥐·토끼·멧돼지·모닥불 위치 표시 |
| `Legs.cs`, `FieldMotion.cs` | 무릎 꿇기 다리 IK, 애니메이션 믹서(PlayableGraph) |
| `HuntInput.cs` | 입력 |
| `Assets/Resources/Hunting/` | 셰이더 3개(URP), 생존자·토끼·쥐·멧돼지 FBX, 생존자 텍스처 |
| `Tools/Blender/field_boar.py` | 멧돼지 FBX 생성 스크립트(Blender 또는 pip `bpy`): `blender -b -P field_boar.py -- <출력 폴더>` |
| `_Project/Editor/Hunting/` | 모델 임포트 설정, 테스트 씬 만들기 메뉴 |

`Resources.Load`로 이름을 찾으니 `Assets/Resources/Hunting/` 안의 파일 이름과 경로를 바꾸지 마세요.

### 멧돼지 (첫 적대 동물)

| 상태 | 내용 (수치는 `FieldBoar.cs` 맨 위 상수) |
|---|---|
| 배회 | 1.2m/s로 2~5초 걷고 2~5초 쉼 |
| 발견 | 앞쪽 120° 안 18m(나무·바위에 가리면 못 봄), 또는 10m 안에서 생존자가 뛰고 있으면. 근처에 화살이 떨어져도 |
| 경계 0.8초 | 생존자 쪽으로 돌며 머리 숙이고 앞발 긁기(Paw). 이때 피할 준비 |
| 돌진 | 7m/s(0.4초 가속), 초당 25°만 꺾음. 주둥이 0.9m 안이면 들이받음 → 25 피해, 4m 넉백, 0.6초 조작 불가, 1초 무적 |
| 멈춤 | 들이받았거나 1.5m 지나치면 3m 미끄러져 서고 1.5초 숨 고르기. 나무·바위에 박으면 2.5초 멍함 → 다시 경계. 25m 넘게 멀어지면 포기 |
| 피격 | 체력 3(몸통 화살 1, 주둥이 0.45m 안 머리 2). 맞으면 0.3초 멈칫 후 바로 돌진. 0이면 랙돌 |

체력 막대는 화면 왼쪽 아래(75·50 눈금), 그 위에 부상 단계와 치료 안내가 나옵니다. 생존자 체력과 부상은 아래 절을 보세요.

### 부상 단계와 사망 (`SurvivorHealth.cs`, 수치는 `SurvivorHealth`·`IslandField` 맨 위 상수)

| 단계 | 체력 | 상태 | 회복 |
|---|---|---|---|
| 경상 | 75 이상 | 지장 없음 | 10초 안 맞으면 초당 2 |
| 중상 | 50 이상 | 절뚝임: 걷기 60%(다친 다리를 디딜 때 더 느려짐), 달리기·점프 안 됨 | 치료 전에는 회복 안 함. 치료하면 10초 뒤부터 초당 1 |
| 위급 | 50 미만 | 기어 다님 0.45m/s. 활은 무릎 꿇은 채 쏠 수 있음(조준하는 동안은 기지 못하고 몸만 돌림). 점프·짐승 줍기·손질·건설 안 됨(재료 줍기는 됨). 위급이 된 자리에서 5m 넘게 멀어지는 쪽은 20% 속도 | 지혈 전에는 출혈로 초당 0.5 감소. 지혈하면 초당 0.25 회복, 50이 되면 중상(일어섬) |
| 사망 | 0 | 4초 사망 화면 | 재료·고기·가죽·깃털·허리에 매단 짐승을 모두 잃고 처음 선 자리에서 체력 100으로 다시 시작 |

- 75 아래로 떨어지는 피해를 받으면 상처가 (다시) 열립니다. 치료한 뒤 또 맞으면 다시 치료해야 합니다.
- 응급 처치(H 길게): 풀잎 2개가 있으면 풀잎으로 감고, 없으면 사냥 모닥불(`Camp`) 1.8m 안에서 불로 지집니다. 불은 체력 8을 쓰지만 1 아래로는 내려가지 않습니다. H를 떼거나 맞으면 멈추고, 재료는 끝까지 해야 씁니다.
- 풀잎: SurvivalTest에서 덤불(Bush)에 다가가 E → 풀잎 2. 다 뜯은 덤불은 45초 뒤 다시 자랍니다.
- 출혈 중에는 화면이 붉게 맥박 치고, 지혈하면 옅은 붉은색으로 고정됩니다.
사냥 테스트 씬은 메뉴로 다시 만들면 `Boar` 자리(12, 0, 12)에 한 마리가 나옵니다. 다른 씬은 빈 오브젝트에 `HuntSpot`(Kind: Boar)을 두면 됩니다.

## 4. 새 레벨에 넣을 때

- **물리 레이어:** 지면 28, 장애물(나무·바위) 29, 허리띠 30을 코드가 씁니다. 레벨의 지면(Terrain 포함)과 장애물을 이 레이어에 두거나, `IslandField`의 `Ground Layers`/`Obstacle Layers`를 바꾸세요. 레이어 이름은 붙이지 않아도 동작합니다(이름 붙이기는 `ProjectSettings` 변경이라 팀 합의 필요).
- **IslandField 오브젝트 밑에 레벨을 두지 마세요.** Start에서 자식 Renderer 전부에 사냥용 버텍스 컬러 재질을 씌웁니다.
- 다람쥐·새: 나무 밑동에 `CritterTree`(높이, 반지름, 새 자리, 가지 시작점). 쥐·토끼 재출현·모닥불: 빈 오브젝트에 `HuntSpot`.
- 처음 토끼는 `IslandField`의 `Rabbits` 배열(최소 1마리, 크기와 부모를 여기서 가져옴).
- `Time.fixedDeltaTime`을 `IslandField.Start`가 0.01로 바꿉니다(작은 몸 물리용). 다른 시스템과 겹치면 조정이 필요합니다.
- 카메라를 바꾸려면 `FollowCamera` 대신 `Yaw`, `View`, `Reach`를 주는 클래스를 쓰고 `IslandField`의 `cam.*` 호출을 바꾸면 됩니다.
- 섬 전용 코드(`_landscape`, `CritterTree.FromMarkers`, 쥐 기본 좌표 6곳)는 `Landscape`를 비워 두면 건너뜁니다.
- 서식지를 알려 주는 컴포넌트(`IWildlifeHabitat`, 예: `IslandTerrainBuilder`)를 `Habitat Behaviour`에 넣으면 `Rabbits` 배열은 비워도 되고, 동물은 `WildlifeSpawner`가 서식지에서 내보냅니다. 잡은 토끼를 같은 수로 다시 채우는 재스폰은 꺼집니다.
- 지면·장애물 레이어 번호는 `Core/Scripts/WorldLayers.cs`에 모았습니다. `IslandTerrainBuilder`가 청크를 28, 소품을 29에 둡니다.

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

- 멧돼지: 생존자와 몸이 부딪히지 않아 서로 통과합니다. 멧돼지끼리·다른 동물과도 통과합니다.
- 부상: 기어가기·절뚝임 전용 동작이 없습니다. 위급은 무릎 꿇은 자세로 미끄러지듯 움직이고, 중상은 걷기 동작의 박자와 속도만 흔듭니다(Blender로 Crawl·Limp 클립을 만들어 `FieldMotion`에 넣을 예정). 사망도 무릎 꿇은 자세입니다.
- 불로 지지기는 사냥 모닥불(`Camp`)에서만 됩니다. 건축으로 지은 모닥불(`BP_Campfire`)은 아직 연결하지 않았습니다.
- 리스폰 위치는 Play를 시작했을 때 생존자가 선 자리입니다(침낭·텐트 같은 리스폰 지점 없음). 꼬챙이에서 굽던 고기는 모닥불에 남습니다.
- 네트워크(Mirror) 동기화, 먹기·배고픔, 가죽·깃털 사용, 화살 개수와 회수, 다람쥐·새 관절 랙돌.
- 내부 private 필드 이름은 아직 RabbitIsland 그대로(`_` 없음)입니다. 컴파일 확인 후 따로 정리할 예정입니다.
- `IslandField.cs`가 1,700줄이라 카메라 연결, 토끼 AI, 화살, 줍기 순서로 나누는 것이 좋습니다(나눠도 5장 순서는 유지).
- 경사에서 무릎 꿇기, 매단 동물과 지형 겹침 등 RabbitIsland에서 알려진 문제는 그대로입니다.
- SurvivalTest: 다람쥐·새는 `CritterTree`가 있는 나무가 없어 나오지 않습니다. 완성한 건축물은 사냥 이동의 장애물(29번 레이어)이 아니라서 통과합니다. 토끼가 연못 안으로 걸어 들어갈 수 있습니다. F로 손질할 때 건축 쪽에 "가까운 미완성 건설물이 없습니다" 메시지가 같이 뜹니다. 건설 배치 중 우클릭하면 활 조준이 됩니다.
