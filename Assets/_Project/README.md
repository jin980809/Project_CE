# Assets 폴더 구조 (기능별 구조)

**기능(Feature) 단위로 폴더를 나누고, 한 기능에 필요한 스크립트·프리팹·아트·애니메이션을 그 기능 폴더 안에 모읍니다.**
팀원마다 맡은 기능 폴더가 달라서 같은 파일을 동시에 건드릴 일이 줄고, 기능 하나를 통째로 찾고·옮기고·지우기 쉽습니다.

## 1. 전체 구조

```
Assets/
├── _Project/                    우리 팀이 만드는 모든 것 (맨 위에 정렬되도록 _ 붙임)
│   ├── Core/                    게임 뼈대와 기능끼리 연결하는 약속
│   │   ├── Scripts/
│   │   │   ├── Api/             로비 API 클라이언트 (LobbyApi.Current), Models/
│   │   │   ├── Interfaces/      기능끼리 연결하는 인터페이스 (I*.cs)
│   │   │   ├── Items/           아이템·자원 종류, 비용, 음식, 시설 종류, 불
│   │   │   └── World/           하루 시계, 레이어, 물 종류, 상태 태그, 입력 포커스
│   │   ├── Prefabs/
│   │   └── ProjectCE.Core.asmdef
│   ├── Features/                기능별 폴더
│   │   ├── Construction/        건설
│   │   │   ├── Art/{Models, Materials, Shaders}
│   │   │   └── Prefabs/{Structures, Modular}       단계 건설물, 조립식 부품
│   │   ├── DayNight/            낮밤 주기
│   │   ├── Hunting/
│   │   │   ├── Scripts/{Wildlife, Survivor, World}   동물, 생존자 장비·입력·카메라, 사냥 월드 흐름
│   │   │   └── Resources/Hunting/{Shaders, Materials, Models, Textures}   Resources.Load로 읽음
│   │   ├── Inventory/
│   │   │   ├── Scripts/{Items, Crafting, UI, Player} 바닥 물건·채집, 제작·작업대, 가방 창·퀵슬롯, 가방·장비
│   │   │   └── Art/Resources/InventoryIcons/         아이콘 (Resources.Load)
│   │   ├── Outgame/             로그인·로비·방 흐름 (Scripts/Steps, Scripts/Views)
│   │   ├── Player/              플레이어 (Art/Character/{Models, Textures, Materials})
│   │   ├── Survival/            생존 수치 (체력, 허기, 수분, 체온, 상태 이상)
│   │   ├── UI/                  공용 HUD
│   │   ├── WorldGen/            시드 섬 생성
│   │   │   ├── Scripts/{Generation, Building, Network}
│   │   │   ├── Prefabs/{Environment, Camp, Harvest}
│   │   │   └── Art/{CoastalFloatplane, FreshwaterPond, WreckageProps, Ocean, PostProcess}  각각 Models·Materials·Prefabs 등으로 나눔
│   │   ├── Combat/              (비어 있음, 전투 기능용 자리)
│   │   └── ProjectCE.Features.asmdef
│   ├── Shared/                  두 개 이상 기능이 같이 쓰는 것
│   │   ├── Scripts/Procedural/
│   │   ├── Art/{Environment/Island/{Models, Materials}, Materials, Shaders, Fonts/Pretendard}
│   │   ├── Audio/
│   │   ├── Prefabs/
│   │   └── ProjectCE.Shared.asmdef
│   ├── Data/                    ScriptableObject 데이터
│   │   ├── Construction/{Blueprints, Modular}   건설 설계도
│   │   └── WorldGen/            섬 생성 설정·프로필·검증 시드, Terrain/
│   ├── Scenes/
│   │   ├── Main/                게임 흐름 씬 (Outgame)
│   │   ├── Levels/              스테이지·레벨 씬
│   │   └── Test/                팀 공용 테스트 씬 (기능 검증용)
│   ├── Settings/
│   │   ├── URP/                 렌더 파이프라인 에셋
│   │   └── Input/               Input Actions (InputSystem_Actions)
│   └── Editor/                  에디터 전용 스크립트 (빌드에 포함 안 됨), 기능별 하위 폴더
│       ├── Construction/ Hunting/ Outgame/ Survival/ WorldGen/ Backend/
│       ├── Tools/               팀 공용 도구 (SmartMergeAutoConfig 등)
│       └── ProjectCE.Editor.asmdef
├── _Sandbox/                    개인 실험 공간
│   └── <이름>/
├── Plugins/                     외부 라이브러리 (_Project 밖, 수정하지 않기)
│   └── Mirror/ 등
└── BK/                          외부 에셋 팩 Pure Nature 2 Islands (약 1GB, 옮기지 않기. WorldGen이 경로로 참조)
```

> 파일을 넣을 때 맞는 하위 폴더가 없으면 **새 역할의 폴더를 만들어** 넣습니다(`Scripts/UI/`, `Scripts/Crafting/` 등). 폴더 루트에 파일을 흩어 두지 않습니다(자세한 규칙은 [AGENTS.md](../../AGENTS.md) 5장). 폴더를 옮겨도 네임스페이스는 바꾸지 않습니다(다른 브랜치와 충돌을 줄이기 위해).
> 빈 폴더는 `.gitkeep`으로 유지됩니다. 폴더에 파일이 생기면 `.gitkeep`은 지워도 됩니다.

## 2. 어디에 둘까? 판단 기준

| 이런 것이면 | 여기에 |
| --- | --- |
| 한 기능에서만 쓰는 스크립트·프리팹·아트·사운드 | `Features/<기능>/` |
| 두 개 이상 기능이 같이 쓰기 시작함 | `Shared/`로 이동 |
| 게임 전체가 의존하는 시스템 (게임 흐름, 저장, 입력, 씬 전환) | `Core/` |
| 기획자가 수치를 바꾸는 데이터 에셋 (`.asset`) | `Data/<기능>/` |
| 데이터의 클래스 정의 (`ScriptableObject`를 상속한 `.cs`) | 해당 기능의 `Scripts/` |
| 팀이 같이 보는 테스트 씬 | `Scenes/Test/` |
| 나만 쓰는 실험, 임시 에셋 | `_Sandbox/<내 이름>/` |
| 에셋 스토어·외부 패키지 | `Plugins/` (수정하지 않기) |
| `Resources.Load`로 꼭 불러와야 하는 것 | `Features/<기능>/Resources/<기능>/` (남용하지 않기, 가능하면 직렬화 참조) |
| `UnityEditor`를 쓰는 스크립트 | `Editor/` |

## 3. 팀 작업 규칙

- **기능 폴더마다 담당자 1명.** 담당자가 아닌 사람이 수정하면 PR에서 담당자를 리뷰어로 지정합니다. (AGENTS.md와 CODEOWNERS의 담당 표 참고)
- **기능끼리 직접 참조하지 않는 것을 원칙으로 합니다.** 예를 들어 Combat이 Player 클래스를 직접 부르기보다, Core나 Shared에 둔 이벤트·인터페이스를 통해 주고받습니다. 그래야 한 기능을 고쳐도 다른 사람 작업이 깨지지 않습니다.
- **`Data/`를 따로 둔 이유:** 기획자가 수치를 한곳에서 조정할 수 있고, 프로그래머의 기능 폴더와 작업이 겹치지 않습니다. 기능 이름으로 하위 폴더를 만듭니다. (`Data/Player/PlayerStats.asset`)
- **씬은 프리팹 배치만.** 실제 구성과 수치는 기능 폴더의 프리팹과 `Data/`에서 수정합니다.

### _Sandbox 규칙

- 자기 이름 폴더(`_Sandbox/<영문 이름>/`)를 직접 만들고 그 안에서만 작업합니다.
- **다른 사람의 Sandbox 폴더, 또는 Sandbox 밖에서 Sandbox 에셋을 참조하지 않습니다.** 쓰게 되면 알맞은 `_Project/` 폴더로 옮깁니다.
- Sandbox 씬은 Build Settings에 넣지 않습니다.
- 커밋은 해도 되지만, 용량이 큰 임시 파일은 올리지 않습니다.

## 4. 어셈블리 정의 (asmdef)

코드를 몇 덩어리로 나눠서 **컴파일 시간을 줄이고 의존 방향을 강제**합니다. 스크립트를 수정하면 그 덩어리만 다시 컴파일됩니다.

```
ProjectCE.Shared    ← 아무것도 참조하지 않음
ProjectCE.Core      → Shared
ProjectCE.Features  → Core, Shared
ProjectCE.Editor    → 전부 (에디터에서만)
```

- 화살표 반대 방향 참조(예: Core가 Features의 클래스를 사용)는 컴파일 에러가 납니다. 이 경우 Core에 인터페이스나 이벤트를 만들고 Features가 그것을 구현하게 합니다.
- Input System, TextMeshPro, Mirror 등 패키지를 쓰면 해당 asmdef의 **Assembly Definition References**에 추가해야 합니다. (예: `Unity.InputSystem`, `Unity.TextMeshPro`, `Mirror`)
- `Plugins/`의 DLL(MySql.Data, LitJson)은 asmdef에서 **Override References**를 켜고 Assembly References에 DLL을 추가해야 쓸 수 있습니다. (또는 DLL의 Auto Reference를 켜 둠)
- `Features/` 안에 `Editor` 폴더를 만들면 런타임 어셈블리에 섞여 **빌드가 실패**합니다. 에디터 스크립트는 `_Project/Editor/`에 둡니다.
- 기능이 많아지면 `Features/Player/ProjectCE.Features.Player.asmdef`처럼 기능별로 더 쪼갤 수 있습니다.
- asmdef가 부담되면 `.asmdef` 파일 4개를 지우면 됩니다. 폴더 구조는 그대로 써도 됩니다.

## 5. 네이밍

- 영어 **PascalCase**, 공백·한글 금지: `PlayerController.cs`, `Player.prefab`
- 변형·상태·번호는 `_`로 구분: `Slime_Red.prefab`, `Player_Idle.anim`, `Hit_01.wav`
- 스크립트 파일명 = 클래스명 (MonoBehaviour는 필수)
- 네임스페이스는 폴더를 따라갑니다: `ProjectCE.Core`, `ProjectCE.Shared`, `ProjectCE.Features.Player`
- 종류는 폴더(Scripts/, Prefabs/ 등)로 구분하므로 접두어(`PF_`, `M_`)는 쓰지 않습니다. _(필요하면 팀 합의로 추가)_
- `New Material`, `Untitled`, `test123` 같은 이름은 커밋 전에 바꿉니다.

## 6. 에셋 규칙

- 아트 원본(`.psd`, `.blend`, `.aseprite`)은 저장소 루트의 `/ArtSource/`(git 제외) 또는 공유 드라이브에 두고, Unity에서 쓰는 결과물만 넣습니다.
- 100MB가 넘는 파일은 GitHub에 올라가지 않습니다. (LFS 미사용)
- 텍스처는 가능하면 2의 거듭제곱 크기, 3D 모델은 **1 Unit = 1m**, FBX 익스포트 시 스케일 1.
- 모델 Pivot은 발 밑 중앙, 정면은 +Z 방향으로 맞춥니다.
