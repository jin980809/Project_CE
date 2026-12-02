# 사냥·요리 시스템 (Features/Hunting)

RabbitIsland 테스트베드(Unity 6000.2, 내장 파이프라인)에서 만든 사냥·요리 1차 버전을 팀 프로젝트로 옮긴 것입니다. 2026-12-02 기준.
섬(레벨)은 가져오지 않았고, 시스템만 있습니다. 싱글 플레이 전용이며 Mirror 네트워크는 아직 붙이지 않았습니다.

## 1. 테스트하기

1. Unity에서 메뉴 **ProjectCE > Hunting > Build Test Scene** 실행 → `Assets/_Project/Scenes/Test/HuntingTest.unity`가 생깁니다.
   (평면 지면, 바위 3개, 다람쥐·새 나무 3그루, 쥐·토끼·모닥불 위치 표시, 생존자와 토끼 5마리 자리)
2. Play. 생존자와 토끼 모델은 Play할 때 빈 자리에 채워집니다.

## 2. 조작

| 입력 | 동작 |
|---|---|
| WASD / 왼쪽 Shift | 카메라 방향 기준 이동 / 달리기 |
| 휠 / 휠 버튼 드래그 | 카메라 거리(3.5~12) / 카메라 회전 |
| 우클릭 누르고 있기 | 백뷰로 조준. 활이 등에 있으면 먼저 꺼냄 |
| 조준 중 좌클릭 | 발사 (시위를 40% 이상 당겼을 때) |
| Q | 활을 등에 메기 / 꺼내기 (1.14초) |
| E | 가까운 죽은 토끼(귀), 쥐(꼬리), 다람쥐(꼬리), 새(다리) 줍기 → 허리에 매달기 |
| G / G 길게 | 마지막에 매단 것 내려놓기 / 0.5초 넘게 누르면 전부 |
| F 길게 (사체 근처) | 무릎 꿇고 2초 손질 → 고기·가죽·깃털 |
| F (모닥불 1.8m 안) | 날고기를 꼬챙이에 올리기 / 다 구운 고기 꺼내기 |

입력은 `HuntInput.cs` 한 곳에서 새 Input System 장치(Keyboard/Mouse)를 직접 읽습니다. 팀 Input Actions로 옮길 때는 이 파일만 바꾸면 됩니다.

## 3. 파일

| 파일 | 역할 |
|---|---|
| `Features/Hunting/Scripts/IslandField.cs` | 게임 흐름: 이동, 카메라 연결, 토끼 AI, 화살, 에임, 줍기·손질 순서, 스폰 |
| `Archer.cs` | 활과 화살 메시(코드 생성), 당기기, 상체·팔 IK, 활 메기 키프레임 |
| `Belt.cs` | 허리에 토끼 매달기(끈 물리), 다리 충돌체 |
| `Ragdoll.cs` / `RatRagdoll.cs` | 토끼(뼈 15개) / 쥐(뼈 11개) 랙돌 |
| `FieldRat.cs` | 쥐 이동·도주·죽음 |
| `TreeCritters.cs`, `CritterTree.cs` | 다람쥐·새(코드 생성 모델)와 그들이 쓰는 나무 표시 |
| `Camp.cs` | 손질 결과물 개수와 화면 표시, 모닥불, 굽기 |
| `FollowCamera.cs` | 3인칭 카메라(쿼터뷰, 조준 어깨 시점). 교체 가능하게 분리됨 |
| `HuntWorld.cs`, `HuntSpot.cs` | 지면·장애물 판정(물리 레이어), 쥐·토끼·모닥불 위치 표시 |
| `Legs.cs`, `FieldMotion.cs` | 무릎 꿇기 다리 IK, 애니메이션 믹서(PlayableGraph) |
| `HuntInput.cs` | 입력 |
| `Assets/Resources/Hunting/` | 셰이더 3개(URP), 생존자·토끼·쥐 FBX, 생존자 텍스처 |
| `_Project/Editor/Hunting/` | 모델 임포트 설정, 테스트 씬 만들기 메뉴 |

`Resources.Load`로 이름을 찾으니 `Assets/Resources/Hunting/` 안의 파일 이름과 경로를 바꾸지 마세요.

## 4. 새 레벨에 넣을 때

- **물리 레이어:** 지면 28, 장애물(나무·바위) 29, 허리띠 30을 코드가 씁니다. 레벨의 지면(Terrain 포함)과 장애물을 이 레이어에 두거나, `IslandField`의 `Ground Layers`/`Obstacle Layers`를 바꾸세요. 레이어 이름은 붙이지 않아도 동작합니다(이름 붙이기는 `ProjectSettings` 변경이라 팀 합의 필요).
- **IslandField 오브젝트 밑에 레벨을 두지 마세요.** Start에서 자식 Renderer 전부에 사냥용 버텍스 컬러 재질을 씌웁니다.
- 다람쥐·새: 나무 밑동에 `CritterTree`(높이, 반지름, 새 자리, 가지 시작점). 쥐·토끼 재출현·모닥불: 빈 오브젝트에 `HuntSpot`.
- 처음 토끼는 `IslandField`의 `Rabbits` 배열(최소 1마리, 크기와 부모를 여기서 가져옴).
- `Time.fixedDeltaTime`을 `IslandField.Start`가 0.01로 바꿉니다(작은 몸 물리용). 다른 시스템과 겹치면 조정이 필요합니다.
- 카메라를 바꾸려면 `FollowCamera` 대신 `Yaw`, `View`, `Reach`를 주는 클래스를 쓰고 `IslandField`의 `cam.*` 호출을 바꾸면 됩니다.
- 섬 전용 코드(`_landscape`, `CritterTree.FromMarkers`, 쥐 기본 좌표 6곳)는 `Landscape`를 비워 두면 건너뜁니다.

## 5. 한 프레임의 순서 (바꾸면 자세가 깨질 수 있음)

1. `Update`: 입력 → 줍기·손질 → 이동 → `archer.Tick` → `archer.Reset` → `playerMotion.Pose` → 토끼 → 쥐·다람쥐·새 → `camp.Tick` → 재스폰 → 시체 정리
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

- 네트워크(Mirror) 동기화, 먹기·배고픔, 가죽·깃털 사용, 화살 개수와 회수, 다람쥐·새 관절 랙돌.
- 내부 private 필드 이름은 아직 RabbitIsland 그대로(`_` 없음)입니다. 컴파일 확인 후 따로 정리할 예정입니다.
- `IslandField.cs`가 1,700줄이라 카메라 연결, 토끼 AI, 화살, 줍기 순서로 나누는 것이 좋습니다(나눠도 5장 순서는 유지).
- 경사에서 무릎 꿇기, 매단 동물과 지형 겹침 등 RabbitIsland에서 알려진 문제는 그대로입니다.
