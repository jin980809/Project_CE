# RabbitIsland 작업 안내

코딩 에이전트(Codex 등)가 이어서 작업할 때 먼저 읽는 문서입니다. 2026-12-01 기준입니다.
**코드와 문서의 값이 다르면 코드가 맞습니다.** 값이나 구조를 바꾸면 이 문서도 함께 고쳐 주세요.

## 1. 프로젝트

- 섬에서 토끼를 사냥하는 3D 서바이벌 게임의 프로토타입입니다. 최종 목표는 흙 파기, 나무 패기, 건축, 사냥, 채집, 무기 주조, 요리, 취침까지 되는 서바이벌 게임입니다.
- Unity **6000.2.8f1**, 내장 렌더 파이프라인, 예전 Input Manager(`activeInputHandler: 0`)를 씁니다. URP와 새 Input System은 쓰지 않습니다.
- 씬은 `Assets/Scenes/Island.unity` 하나입니다.
- 이 폴더(`outputs/RabbitIsland`)가 실제 프로젝트입니다. `../../IslandPrototype`은 **예전 버전**이니 수정하지 말고, 두 폴더 사이에서 `.meta`나 씬 파일을 복사하지 마세요(GUID가 다릅니다).
- **용도**: 이 프로젝트는 사냥과 요리를 개발하는 곳입니다. 결과는 섬(레벨)을 빼고 실제 레벨 디자인 프로젝트로 옮깁니다. 생존자와 허리띠는 그대로 가져가고, 카메라는 미정이라 `FollowCamera`로 떼어 두었습니다. 옮기는 방법은 4장 끝의 "다른 레벨로 옮기기"를 보세요.
- 생성 스크립트, 원본 파일, 백업은 `../../work`에 있습니다. Git 저장소가 아니라서 **백업 파일이 유일한 이전 버전**입니다.

### 사용자 요청과 선호

- Unity/C# 작업을 마치면 이 순서로 답합니다: 수정 파일과 이유, 잔여 참조 검증, `## 최종본 파일별 코드`, 구조 개선 한 줄, `### 반영 시 확인해주실 것`.
- **애니메이션·자세 작업은 항상 뼈 그림을 같이 보여 줍니다**(2026-12-02 요청). 해당 부위(예: 왼손)를 옆·정면·위에서 본 렌더에, 반투명 메시 위로 색을 칠한 뼈와 뼈 이름을 겹칩니다. 오른쪽 아래 원 안에는 Unity 기준 XYZ 축(X 빨강, Y 초록 위, Z 파랑 캐릭터 앞)을 넣습니다. 자세를 바꿀 때는 기본 자세와 바꾼 자세를 나란히 놓고, 마디 각도를 숫자(바로 앞 뼈 기준)로 적습니다. 스크립트: `work\tools\handbones.py`(Blender, `SIDE`/`VIEW=side|front|top`/`POSE=손가락1,2,3,엄지2` 절대각), `work\tools\annot.py`(라벨·축). Blender→Unity 축은 (x, y, z) → (-x, z, -y)입니다.
- 기본 시점은 **GTA 느낌의 쿼터뷰**, 조준할 때는 **백뷰**입니다. 멀고 높은 직교 카메라는 사용자가 거절했습니다.
- 토끼는 걷기와 달리기 모두 이 순서로 움직입니다: 뒷발로 차기 → 앞발 먼저 착지 → **뒷발이 앞발보다 앞에 착지** → 앞발을 앞으로 정돈. 좌우 다리를 번갈아 내딛는 걷기는 틀린 동작입니다. 착지할 때 고개를 조금 숙이고, 다시 뛸 때 살짝 듭니다.
- 토끼는 플레이어보다 빨라야 합니다.
- 죽은 토끼는 사라지지 않고 남고, 새 토끼가 계속 스폰됩니다. 죽을 때는 밀려나는 동안 축 처져야 합니다.
- 주운 토끼는 가방에 넣지 않고 **허리춤에 매답니다**.
- 사용자가 활은 이 정도면 됐다고 했습니다. 그 뒤 화살이 손을 뚫는 문제만 고쳤습니다. **요청이 없으면 활 자세와 수치를 바꾸지 마세요.** 조준을 시작할 때 들어오는 마우스 움직임을 무시하는 처리도 넣지 마세요. 영상에서 시점이 땅을 향한 것은 사용자가 직접 조준한 것이었습니다.

## 2. 조작

| 입력 | 동작 |
|---|---|
| WASD / 왼쪽 Shift | 카메라 방향 기준 이동(1.95) / 달리기(3.35) |
| 휠 / 휠 버튼 드래그 | 카메라 거리(3.5~12) / 카메라 회전 |
| 우클릭 누르고 있기 | 백뷰로 조준 (이동 속도 1.1). 활이 등에 있으면 먼저 꺼내고(0.8초), 계속 누르고 있으면 꺼낸 뒤 조준 |
| Q | 활을 등에 메기 / 꺼내기 (0.98초, 앞→머리 위→어깨 뒤→같은 길로 내림, 조준·줍기·손질 중에는 무시) |
| 조준 중 좌클릭 | 발사. 시위를 40% 이상 당기면 쏠 수 있고, 조금 일찍 누르면 0.4초 동안 기억 |
| E | 1.4 거리 안의 죽은 토끼 줍기 |
| E (떨어진 다람쥐·새 근처) | 다람쥐는 꼬리 끝, 새는 다리를 잡아 줍고 허리에 매달기(최대 4). 토끼, 쥐와 함께 있으면 가장 가까운 것 |
| E (쓰러진 쥐 근처) | 1.4 거리 안의 죽은 쥐를 꼬리를 잡아 줍기. 토끼와 쥐가 함께 있으면 더 가까운 쪽 |
| G / G 길게 | 마지막에 매단 토끼나 쥐 내려놓기 / 0.5초 넘게 누르면 0.3초마다 하나씩 전부. 토끼는 앞으로 살짝 밀려 발 앞에 떨어짐 |
| F 길게 (사체 근처) | 1.4 거리 안의 땅에 있는 죽은 토끼, 쥐, 다람쥐, 새 손질. 다가가서 무릎 꿇은 뒤 2초. 떼면 취소. 근처 땅에 사체가 없고 모닥불 곁이 아니면 F가 마지막에 매단 것을 내려놓고 바로 손질 |
| F (모닥불 1.8m 안) | 다 구운 고기가 있으면 꺼내고, 없으면 날고기를 꼬챙이에 올림. 사체가 손 닿는 곳에 있으면 손질이 우선 |

## 3. 파일 구조

| 파일 | 역할 |
|---|---|
| `Assets/Scripts/IslandField.cs` | 게임 전체 흐름: 이동, 카메라 연결, 토끼 AI, 점프, 풀 감지, 화살, 에임, 줍기 순서, 스폰과 시체 정리 |
| `Assets/Scripts/HuntWorld.cs` | 지면·장애물 판정. 물리 레이어 마스크로 레이를 쏨(섬 메시 이름에 묶이지 않음). 지면 콜라이더 전체 범위(`Area`) |
| `Assets/Scripts/FollowCamera.cs` | 3인칭 카메라(쿼터뷰, 휠 줌, 휠 버튼 회전, 조준 어깨 시점, 보류 중인 줍기 시점). IslandField는 `Yaw`, `View`, `Reach`만 씀 |
| `Assets/Scripts/CritterTree.cs` | 다람쥐·새 나무 컴포넌트(기둥 높이·반지름, 새 자리, 가지 시작점). 섬에서는 FBX 표식으로 자동 생성(`FromMarkers`) |
| `Assets/Scripts/HuntSpot.cs` | 씬에 놓는 위치 표시: 쥐 출현(`Rats`), 토끼 재출현 범위(`Rabbits`), 모닥불(`Campfire`). 없으면 섬 기본값 |
| `Assets/Scripts/FieldMotion.cs` | PlayableGraph로 클립을 섞음. 0번은 Idle, 1~2번은 같은 위상을 쓰는 걷기/달리기, 3번부터는 `Act()`로 재생하는 동작. `Stop()`은 랙돌로 바뀔 때 애니메이션을 멈춤 |
| `Assets/Scripts/Archer.cs` | 활과 화살 메시(코드로 생성), 당기기, 오차, 재장전, 상체와 팔 IK, 무릎 꿇을 때의 상체와 손 |
| `Assets/Scripts/Legs.cs` | 무릎 꿇기 다리 IK. 왼쪽 무릎은 90°, 오른쪽 무릎은 땅 |
| `Assets/Scripts/Ragdoll.cs` | 토끼 뼈 15개의 Rigidbody와 관절, 멈추면 고정, 뒷발 묶기, 귀 잡기 |
| `Assets/Scripts/RatRagdoll.cs` | 쥐 뼈 11개(Body, Head, Tail0~4, ForeL/R, HindL/R)의 Rigidbody와 관절, 멈추면 고정, 꼬리 끝 잡기 |
| `Assets/Scripts/FieldRat.cs` | 쥐 이동·도주, 죽음(랙돌), 꼬리 잡기 훅 |
| `Assets/Scripts/TreeCritters.cs` | 빈 가지 나무의 다람쥐와 새: 모델 생성, 행동, 화살 판정, 놀람 |
| `Assets/Scripts/Camp.cs` | 손질 결과물 개수(인벤토리)와 화면 표시, 모닥불 모델·불꽃·조명, 꼬챙이 굽기 |
| `Assets/Scripts/Belt.cs` | 허리에 토끼를 매다는 위치와 끈, 토끼 귀를 잡는 손, 플레이어 다리 충돌체 |
| `Assets/Editor/IslandModelImport.cs` | 모델과 텍스처 임포트 설정을 자동으로 적용 |
| `Assets/Editor/IslandSceneSetup.cs` | 씬이 비어 있으면 모델을 한 번 배치 |
| `Assets/Resources/IslandPaint.shader` | 섬, 토끼, 활에 쓰는 버텍스 컬러 셰이더 |
| `Assets/Resources/CampFlame.shader` | 모닥불 불꽃용 조명 없는 가산 셰이더(버텍스 컬러). `Camp`가 `Resources.Load("CampFlame")`로 찾음 |
| `Assets/Resources/SurvivorSkin.shader` | 플레이어 전용 셰이더 (Color, Normal, ORM 텍스처) |
| `Assets/Resources/Models/*.fbx` | `Island`, `FieldRabbit`, `Survivor`. 코드가 `Resources.Load`로 이름을 찾으니 파일 이름을 바꾸지 마세요 |

### 한 프레임의 순서 (바꾸면 자세가 깨질 수 있음)

1. `Update`: 입력과 `Look` → `UpdatePickUp`(줍지 않을 때 먼저 `UpdateButcher`, 그다음 모닥불 F) → 이동(줍는 중에는 `Approach`) → `archer.Tick` → `archer.Reset` → `playerMotion.Pose` → 토끼 `Advance` → 쥐·다람쥐·새 `Tick` → `camp.Tick` → `Repopulate` → `ClearBodies`
2. `LateUpdate`: `cam.Follow`(카메라) → `AimPoint` → `PosePickUp` → `archer.Pose` → `belt.Follow` → `FlyArrows` → 발사
3. `FixedUpdate`(0.01초, `Time.fixedDeltaTime`을 코드에서 바꿈): `belt.Step`

`archer.Reset()`은 클립을 재생하기 **전에** 뼈를 기본 자세로 되돌립니다. 코드로 새 뼈를 돌리면 `Archer`의 `posed`에도 추가해야 합니다. 빠뜨리면 회전이 계속 쌓이거나 동작이 끝나도 남습니다.

## 4. 기능과 주요 수치

### 카메라 (`FollowCamera.cs`)
- 기본: 원근, `ViewYaw 32`, `ViewPitch 24`, `ViewFov 50`, 거리 6. Play할 때 코드가 적용하므로 씬에 저장된 카메라는 예전 직교 카메라입니다. Play 전 Game 뷰가 다르게 보이는 것은 정상입니다.
- 조준: `AimShoulder (.68, 1.6, 0)`, `AimDistance 2.2`, `AimFov 45`, 시작 각도 `AimStartPitch 11`.
- 줍기 카메라는 **보류 중**입니다(`CloseView = false`). 지금은 주울 때도 일반 뷰를 유지합니다. 아래 값은 다시 켤 때를 위해 남겨 두었습니다.
- 줍기(보류): 오른쪽 어깨 뒤로 당겨 몸으로 손동작을 일부 가립니다. `CloseShoulder (.40, 1.50, 0)`, `CloseDrop .50`, `CloseDistance 1.20`, `ClosePitch 22`, `CloseFov 48`. 전환에는 0.6~1.3초 걸리고, 많이 돌아야 할수록 느립니다. `yaw`와 `pitch`는 바꾸지 않아서 끝나면 원래 시점으로 돌아갑니다. 왼쪽 어깨 뒤(`x = -.30`)에서는 대부분의 구간이 85~100% 가려져서 쓰지 않았습니다.
- 나무, 바위, 땅이 막으면 카메라가 앞으로 당겨집니다.
- 조준 중 가슴에서 화살 끝·활 양 끝까지, 그리고 활 위아래 끝 사이의 선이 나무나 바위(scenery)에 닿으면 조준이 풀립니다(`BowTouches`, `LateUpdate`에서 `archer.Pose` 직후). 우클릭을 뗐다가 다시 눌러야 조준할 수 있습니다. 땅(지면 레이어)은 검사하지 않습니다.
- 에임이 바로 옆 나뭇잎을 가리키면 팔이 옆이나 뒤로 돌아갔습니다. 이제 `Ahead()`가 가슴에서 시선 방향으로 `AimNear 1.8`보다 가까운 점을 앞으로 밀어, 활을 들고 내리는 동안에도 팔이 돌아가지 않습니다. 목표가 화살 끝에서 앞으로 `ShotNear .3`도 떨어져 있지 않으면 화살은 활이 향한 방향으로 곧게 나갑니다.

### 섬 지형과 쥐
- Island.fbx의 Shore는 외곽 메시 기준 약 71.1 × 52.9m입니다. 해수면 -0.21m, 최고 지면 7.69m입니다. 중앙 초지와 산길, 능선과 낮은 언덕이 있으며 Shore, TidalWater, PinesStonesAndGrass 이름은 충돌체와 풀 감지에서 사용합니다.
- 나무 77그루 중 19그루는 잎 없이 가지만 있는 **빈 가지 나무**입니다(`forest_island.py`의 `BARE_SHARE .25`, 별도 난수 `bare_rng` 5170). 기둥은 그대로 `PinesStonesAndGrass`에 있어 충돌·스폰·조준 판정이 같고, 가지는 별도 메시 `BareBranches`(3,712 삼각형)라 **충돌체가 없습니다**(화살·카메라가 통과). 빈 가지 나무 선택은 기존 난수와 분리돼 있어서 나머지 나무, 바위, 풀의 위치는 이전과 같습니다. 가지는 지면에서 1.9m 위부터 납니다.
- 빈 가지 나무에는 빈 오브젝트 표식이 있습니다: `BareTrunkNN`(기둥 밑, 지면 0.13m 아래), `BareTopNN`(기둥 꼭대기), `PerchNN_M`(가지 위 앉을 자리, 117곳), `BranchNN_M`(같은 가지가 기둥 축에서 시작하는 점, 117곳). `TreeCritters`가 이 이름으로 나무와 자리를 찾습니다. 기둥 반지름은 생성기와 같은 공식(전체 높이 = 꼭대기 높이 / .79, 밑 .046, 위 .024 배)으로 계산합니다. **표식 이름이나 기둥 공식을 바꾸면 `TreeCritters.cs`도 같이 고치세요.**

### 다람쥐와 새 (`TreeCritters.cs`, 1차)
- 모델은 코드로 만든 로우폴리 덩어리(버텍스 컬러)입니다. 다람쥐 6마리(크기 1.4), 새 10마리(크기 1.3, 색 3종).
- 다람쥐: 기둥에 배를 붙이고 오르내리며(.55m/s), 25% 확률로 내려와 12m 안의 다른 빈 가지 나무로 뛰어갑니다(1.4m/s, `RatStep`으로 지면 이동). 플레이어가 3.5m 안에 오거나 화살이 5m 안에 꽂히면 기둥 반대편으로 돌며 꼭대기로 도망(1.8m/s), 땅에 있으면 위협 반대쪽 나무로 달립니다(3.2m/s).
- 다람쥐 가지 타기: 쉬다가 45% 확률로 같은 나무의 가지 하나를 골라 그 높이까지 오르내리고, 가지가 난 쪽으로 돌아간 뒤 가지 위를 걸어 새 자리(`PerchNN_M`)까지 갑니다(.72m/s). 가지 축은 `BranchNN_M`에서 앉을 자리 밑까지이고, 반지름은 시작점 기둥 반지름의 .62배에서 자리까지 .403만큼 가늘어집니다(생성기 공식과 같음). 2~6초 앉아 있다가 기둥으로 돌아갑니다. 가지 하나에는 다람쥐 한 마리만 갑니다. 가지의 35%까지 오면 그 자리의 새는 다른 자리로 날아가고, 다람쥐가 자리를 차지해 새가 내려앉지 않습니다. 새가 날 곳이 없거나 그 자리로 날아오는 중이면 다람쥐는 가지 45% 지점에서 멈춥니다. 가지 위에서 놀라면 가지 끝으로 달려가 가만히 있다가, 진정되면 돌아옵니다. 기둥과 가지 사이를 옮길 때 0.25초 동안 몸을 돌립니다. `BranchNN_M`이 없는 예전 모델에서는 가지를 타지 않습니다.
- 새: 가지 자리에 앉아 가끔 몸을 돌리고, 8~20초마다 15m 안의 빈 자리로 날아갑니다. 플레이어 4.5m 안, 화살 7m 안이면 위협에서 8m 넘게 떨어진 자리로 포물선을 그리며 날아갑니다(5.5m/s). 한 자리에 한 마리만 앉습니다.
- 화살: `IslandField.HitAlong`이 토끼, 쥐 다음에 검사합니다(구 판정). 맞으면 Rigidbody 하나로 떨어지고(관절 랙돌 아님), 멈추면 고정합니다. 충돌체는 구가 아니라 상자(다람쥐 .055×.055×.13, 새 .055×.05×.10, 크기 1 기준)라서 굴러가지 않고 넘어져 멈춥니다. 회전 감쇠 2.5, 처음 회전 3rad/s.
- 줍기(E): 쥐와 같은 접근·무릎 꿇기 순서로, 손은 다람쥐 꼬리 끝 `(0, .15, -.075)`이나 새 다리 `(0, .005, 0)`으로 갑니다. 잡으면 kinematic으로 바꾸고 충돌을 끈 채 `HoldAt`이 매 `LateUpdate`(`HangRats` 안)에 위치를 맞춥니다. 잡은 점에서 몸 중심이 아래를 향하게 매달리고, 초당 10의 비율로 그 자세로 흔들려 갑니다. 허리 자리는 `CritterPlaces`(뒤 가운데, 앞 왼쪽·오른쪽, 앞 가운데, `CritterCapacity 4`)이고 배가 몸 쪽을 향합니다. 토끼·쥐 정원과 따로 세고 `hungOrder`에 들어가서 G와 F(허리에서 손질)에 함께 쓰입니다. 내려놓으면 앞으로 0.72m/s로 떨어져 다시 멈추면 고정합니다. 화살은 몸에 붙습니다. 죽은 것은 화살을 막지 않습니다.
- 아직 없음: 관절 랙돌, 리스폰, 새가 땅에 내려앉기.
- 지면 검사는 지면 레이어 콜라이더 전체 범위(`HuntWorld.Area`)의 꼭대기에서 아래로 쏩니다. 토끼 재출현 후보는 `HuntSpot`(Rabbits)이 있으면 그 원 안, 없으면 이 범위 안에서 고릅니다. 높이 -0.04m 아래 지점은 물로 보고 버립니다.
- 플레이 시작 시 SpawnRats가 여섯 지점 근처에서 육지와 장애물을 검사하고 쥐를 배치합니다. FieldRat.cs는 대기와 이동을 번갈아 실행하며 플레이어가 2.5m 안에 오면 도망치고 4.2m 밖에서 진정합니다. 평시 0.70m/s, 도주 2.7m/s이며 지면 법선에 맞춰 몸을 기울입니다.
- FieldRat.fbx의 Unity 임포트에서 파일 배율(useFileScale)을 켭니다. 끄면 cm 단위 좌표가 m로 해석되어 쥐가 100배 커집니다. 출현 오브젝트의 1.4배는 게임용 크기입니다.
- FieldRat.fbx는 원본 Rat.glb에서 만든 5,626삼각형, 11개 뼈 모델입니다. Sniff와 Scurry 클립을 사용합니다.
- 화살은 살아 있는 쥐에도 맞습니다. 판정은 `FieldRat`의 엉덩이 `(0, .040, -.075)`~코 `(0, .045, .130)` 캡슐(반지름 .045, 크기 1 기준)이고, `IslandField.HitAlong`이 토끼 다음에 검사합니다. 맞으면 `FieldRat.Kill`이 애니메이션을 멈추고 `RatRagdoll.Drop`으로 랙돌이 됩니다(유지 속도 .7, 밀림 1.2, 튀어오름 .4, 회전 8, 충격 .06). 멈추면 `Freeze`로 고정합니다. 화살은 랙돌의 몸통이나 머리 뼈에 붙고, 죽은 쥐는 남지만 화살을 막지 않습니다. 쥐는 다시 스폰되지 않습니다.
- 쥐 줍기(E): 토끼와 같은 접근·무릎 꿇기 순서를 쓰고, 손은 꼬리 끝(`Tail4` 뼈 끝)으로 갑니다. 잡으면 `FieldRat.Grab`이 kinematic 훅을 꼬리 끝에 관절로 묶고, 훅은 `FixedUpdate`에서 손이나 허리 위치(`HoldAt`)를 따라갑니다. 매달린 동안 꼬리는 무겁게(`HungTailMass .04`), 몸통은 가볍게(×.6) 바꿔 관절이 버티게 합니다. 무게감: `HungDrag 2.2`, `HungSpinDrag 16`, `HungMaxSpeed 2.5`, `HungMaxSpin 2.5`, 관절 감쇠 `HungJointDamper .3`(질량 배수). 훅은 보간(Interpolate)하고, `Belt`처럼 손 속도로 다음 물리 스텝 위치를 앞서 맞춥니다(`MaxLead .05`). 끈은 4m/s로 `GripLength .002`까지 당겨 꼬리 끝이 손가락에 바로 붙습니다. 허리에 걸면(`FieldRat.Pin`) 꼬리를 놓고 **몸통을 벨트에 고정**합니다: 몸통 뼈만 kinematic으로 바꿔 `RatRagdoll.PinTo`가 0.25초 동안 옮기고, 머리·꼬리·다리만 흔들립니다. 엉덩이를 벨트 밑에 끼운 모양으로 몸통 중심이 벨트 0.10m 아래·엉덩이에서 0.03m 바깥(`RatTuck`, `RatOut`), 머리는 아래로 약간 앞(`RatHang`), 등은 바깥을 향합니다. 벨트 위의 쥐는 아무것과도 부딪히지 않습니다(고정된 몸통이 옆 칸 토끼를 계속 밀어냈기 때문). 매달린 쥐의 최대 속도는 5, 최대 회전은 4입니다. 손에서 `IslandField.RatPlaces`(엉덩이 기준 허벅지 바깥 4곳, `RatCapacity 4`)로 옮겨 매답니다. 토끼 벨트(`Belt.Capacity`)와 따로 셉니다. `hungOrder`가 매단 순서를 기억해서 G는 토끼든 쥐든 마지막 것을 내려놓습니다(쥐는 꼬리를 놓아 떨어뜨리고 다시 고정될 때까지 물리로 움직입니다). 쥐에 꽂힌 화살은 E를 누를 때 제거합니다.
- 도망 피드백: 화살이 꽂힌 지점에서 3.5m(`ScareRadius`) 안의 살아 있는 토끼와 쥐는 그 지점 반대쪽으로 도망갑니다. 토끼는 최소 2.5초(`HareScareSeconds`), 쥐는 2초 동안 플레이어 대신 그 지점을 피합니다. 명중한 화살도 주변 동물을 놀라게 합니다.
- 끼임 방지: 나무 기둥은 바닥이 열려 있고 `ObstacleAt`(0.6m 위에서 아래로 검사)보다 높아서, 기둥 안의 점이 위에서 보면 빈 땅으로 보였습니다. `OpenAround`가 `Enclosed`(바깥 8방향에서 안쪽으로 쏜 레이가 모두 막히면 내부)도 검사합니다. 살아 있는 토끼와 쥐가 1.5초(`StuckSeconds`) 동안 계속 움직이지 못하면 `Unwedge`가 0.2m 간격 8개 고리 안에서 가장 가까운 열린 땅으로 옮깁니다. 씬에 배치된 플레이어와 토끼도 시작할 때 같은 검사를 받습니다(`Settle`). 쥐는 0.35m로 길을 못 찾으면 0.12m로 한 번 더 찾습니다.
- 재생성 시 Blender의 스크립트 인수로 forest_island.py에는 임시 출력 폴더를, forest_rat.py에는 원본 Rat.glb의 절대 경로와 임시 출력 폴더를 전달합니다. 두 생성기는 ../../work에 있습니다.

### 토끼
- 상태: Idle, Walk, Run, Graze, Turn, Leap, Dead. 씬의 토끼 크기는 1.4입니다.
- 플레이어가 2.6(`HareAlarm`) 안으로 오면 도망가고, 4.5(`HareSafe`)보다 멀어지면 멈춥니다. 속도는 걷기 0.5, 달리기 4.4입니다.
- 클립은 이동 거리에 맞춰 재생합니다. 한 주기 이동 거리(크기 1 기준)는 `HareWalkStride .24`, `HareRunStride .75`입니다. **이 값은 `rabbit_gait.py`의 `stride`와 같아야 하고, 다르면 발이 미끄러집니다.** `LongLeap`의 `reach 1.57`, `lead`, `tail`도 `LeapLong` 클립과 맞아야 합니다.
- 점프: `LongLeap`(도망칠 때 가끔), `HighLeap`(올라갈 수 있는 바위가 앞에 있을 때), `DropLeap`(바위에서 내려올 때, `LeapLong` 클립 사용).
- `SplitGrass`가 섬 메시에서 풀잎을 나눠 풀 위치를 저장하고, 충돌체에는 나무와 바위만 남깁니다. 입 근처에 풀이 있으면 Idle이 끝날 때 75% 확률로 `Graze`를 시작합니다.
- 한 마리를 잡으면 6초 뒤 한 마리를 스폰합니다. 처음에는 화면 밖에서 자리를 찾고, 계속 없으면 화면 안도 씁니다. 시체가 20마리를 넘으면 화면 밖의 오래된 것부터, 30마리를 넘으면 화면 안에 있어도 치웁니다.

### 랙돌 (`Ragdoll.cs`)
- 첫 클립이 자세를 바꾸기 **전에** 기본 자세에서 만들어야 관절 제한이 맞습니다(`AddHare`의 순서).
- 살아 있을 때는 kinematic이고 충돌하지 않습니다. 죽으면 `motion.Stop()` 다음에 `Drop()`을 실행하고, 멈추면 `Freeze()`로 고정합니다.
- **관성 텐서는 직접 설정합니다.** 충돌체를 추가한 직후 자동 값을 읽었더니 (1,1,1)이 나와서 관절이 굳었습니다.
- 골반과 가슴은 **상자 충돌체**입니다. 둥근 충돌체를 쓰면 굴러서 배를 깔고 멈추는 일이 많았습니다.
- 허리에 매단 토끼: 사용자 요청으로 무게감을 주었습니다. `HungSpinDrag 7`(처음 4)만 올렸습니다. 최대 속도·회전(`HungMaxSpeed 5`, `HungMaxSpin 9`)과 `HungDrag 1.2`는 처음 값입니다. 한때 3.5/4/1.6으로 낮췄더니 달리기(3.35)와 거의 같은 속도 상한 때문에 몸이 끈에 끌려가며 관절이 벌어져 이상해 보였습니다. **속도 상한은 낮추지 마세요.**
- 맞을 때의 힘: `KeptSpeed .7`, `KnockSpeed 1.8`, `KnockHop .6`, `KnockImpulse .8`, `RollSpin 8`.
- 화살은 골반, 가슴, 머리 중 가까운 곳에만 붙입니다.

### 활 (`Archer.cs`)
- 드는 데 0.45초 걸립니다. 당기는 속도는 `LightDraw 2.2`에서 `HeavyDraw .35`로 줄어, 끝까지 당기는 데 약 1초 걸립니다. 재장전은 0.8초입니다.
- 최대 오차: 40% 당겼을 때 4.5°, 막 다 당겼을 때 2°, 다 당기고 1초 동안 멈춰 있으면 0.9°, 걸으면 1.5° 추가. 에임 간격은 실제 오차 범위입니다.
- 화살 속도는 다 당겼을 때 32이고, 덜 당길수록 느립니다. 에임이 무언가를 가리키면 그곳까지 중력으로 떨어지는 만큼 보정합니다. 움직이는 토끼는 앞을 예측해서 쏴야 합니다. 화살은 무제한이고 최대 40개까지 남습니다.
- **활의 원점은 화살이 지나가는 위치입니다.** 손잡이는 `Grip (.026, -.090, 0)`만큼 옆과 아래에 있어서, 화살이 왼손 위와 활 나무 왼쪽으로 지나갑니다. 왼손의 가장 높은 부분이 화살 중심보다 약 0.4cm 낮으니 크게 올리지 마세요. 오른손은 화살보다 `HookBelow .064` 아래의 시위를 당깁니다.
- 손의 x축은 왼손에서는 손바닥 바깥쪽, 오른손에서는 안쪽을 향한다고 가정합니다. `UpperArmTwist` 보조 뼈는 코드가 위팔의 절반만큼 돌립니다. **이 뼈가 없는 예전 `Survivor.fbx`에서는 현재 `Archer.cs`가 오류를 냅니다.**
- 넣고 빼기(35번, 사용자 요청): Q로 `Archer.Toggle()`. 0.8초(`SwitchSeconds`, 46번부터 0.98초) 동안 왼손이 활을 왼쪽 어깨 위로 올려 등 위(`UpperChest` 기준 `BackGrip (0, 1.18, -.21)`, 44번에서 가방 없는 모델에 맞춰 -.40→-.21, 활이 몸에서 약 1.5cm 떨어짐, 위 끝이 왼쪽 어깨 쪽 `BackLimb`)에 놓고 내려옵니다. 손이 잡는 곳은 손잡이에서 위 날개(`UpperHold`)로 옮겨갑니다. 꺼내기는 반대 순서. 절반 지점에서 `Stowed`가 바뀝니다. `Armed`(손에 있고 움직이는 중 아님)일 때만 조준이 올라갑니다. 등 위치는 시작할 때 Idle 자세에서 계산해 가슴뼈 기준으로 고정합니다.
- 등에 메기 키프레임(45번, 2026-12-02 사용자가 옆·위 뼈 그림을 보며 칸별로 정함): 위 넣고 빼기의 손 경로와 `UpperHold`는 없어졌습니다. `Switch()`는 `StowKeys` 표대로 왼팔을 클립 자세 위에 **정해진 축으로만** 돌립니다(최단 회전으로 조준하면 손이 저절로 비틀려서 바꿈). 열: 시각(초), 위팔·아래팔·손을 캐릭터 오른쪽 축으로 앞(Z)으로 굽힘, 아래팔을 캐릭터 오른쪽(X)으로 돌림. 46번에서 0.98초(`SwitchSeconds`, 0.18초 늘림)로 바꾸고 돌아오는 길에 ③·①자세를 넣었습니다: 0 → .08 (45,20,20) → .16 (85,20,20) → .24 (130,20,20) → .32 (175,65,20,X30) → .41 (130,20,20, 빈손) → .50 (85,20,20) → .59 (45,20,20) → .98 (0). `StowRelease .32`초까지 활은 주먹에 고정(`HoldBow`, 손과 수직)이고, .32~.41초에 손이 놓은 자리에서 등으로 옮겨집니다(`StowLaid`). 꺼내기는 같은 표를 거꾸로. 등 위치는 A안: 활 평면이 등에 붙고(활대·시위 모두), 아래 끝 오른쪽 허리, 위 끝 왼쪽 어깨 위, 활대는 왼쪽 허리 쪽으로 휨(`BackBulge (-1,-.55,0)`), 시위는 오른쪽 어깨 쪽. `BackGrip (0, 1.10, -.195)`(가장 가까운 곳 약 1.5cm). 조준하지 않을 때 손에 쥔 위치는 `HeldReach .14`(손가락 가운데)이고 조준은 `FistReach .095` 그대로, 조준 무게로 둘 사이를 섞습니다. 미리보기: Blender 에뮬레이션(`bow_stow_side.png`, `bow_stow_top.png`)이며 **Unity에서 아직 눈으로 확인하지 않았습니다.** 47번(사용자: Unity에서 활이 휙휙 돈다): 원인은 칸마다 `SmoothStep`이라 팔이 키마다 멈췄다 다시 빨라진 것(0.08초마다 박동, 활 최고 약 2500°/초)과 놓은 뒤 등으로 눕히는 0.09초. 키 사이를 끊김 없는 곡선(`StowCurve`/`StowSlope`, 키를 멈추지 않고 지나감, 처음·끝과 되돌아가는 키에서만 감속)으로 바꾸고 시각을 0 → .10 → .20 → .30 → .40(놓음, `StowRelease`) → .52 → .62 → .72 → .98, 등에 눕히기 .40~.56(`StowLaid`)로 늘림. 에뮬 기준 활 최고 회전 약 1400°/초. 각도는 그대로. 48번(사용자, 14:16 "우선 이정도로 테스트"): ⑤와 다시 ⑤ 사이에 ⑤-1(⑤에서 아래팔 Z+20, 65→85)을 넣고 총 1.14초. 키: 0 → .10 → .20 → .30 → .40 ⑤(175,65,20,X30) → .48 ⑤-1(175,85,20,X30) → .56 ⑤ → .68 (130,20,20) → .78 (85) → .88 (45) → 1.14. 표에 6번째 열(목을 앞(+Z)으로 숙임, 머리가 따라감)을 추가: ④→⑤에서 +10, ⑥까지 유지, ⑥→⑦에서 0으로. 활은 이제 손을 놓은 뒤 허공에서 옮기지 않고, 손에 쥔 채(매 프레임 `HoldBow` 결과에서) `StowRelease .36`초부터 등 자세로 섞여 `StowLaid .48`초(⑤-1, 손 놓음)에 ⑥과 같은 모양으로 등에 눕습니다. 미리보기 `bow_stow_5_extra_v2.png`, `bow_stow_neck10.png`. 49번: 조준하지 않을 때 쥔 활은 시위(손잡이 뒤 12cm)가 손목을 뚫어서, `HoldBow`의 손 기준 회전에 활 길이축(로컬 위) -35°(`HeldSpin`)를 곱함. 조준·달리기는 그 회전에서 각자 회전으로 섞이는 것 그대로. 미리보기 `bow_hold_string_spin.png`.
- 활 들고 달리기(36번, 사용자 원화 9안): 달리기(`runBlend > .5`)이고 조준 중이 아니면 `running`이 0→1(`CarryRate 4`/초)로 올라 `Carry()`가 덮어씁니다. 왼팔은 어깨에서 곧게 앞아래(`CarryArm`, 길이 `CarryArmReach .40`)로 내려 손잡이를 쥐고(손등이 앞), 활은 몸 앞에 세워 양 끝이 좌우(`CarryLimb`, 왼쪽 끝이 약간 높음), 시위는 위(`CarryString`)입니다. 오른손은 손잡이에서 시위를 따라 오른쪽으로 주먹 하나(`CarryHold .10`) 떨어진 곳을 손바닥이 아래로 쥡니다(아래팔이 배 앞을 가로지름, `CarryStringElbow`). 37번(9b)에서 양팔을 옆에서 봤을 때 약 20° 더 앞으로 들고(`CarryArm`이 수직에서 44°), 시위를 위·뒤(몸 쪽)로 눕혀 왼팔과 몸 사이(왼팔 뒤 약 8cm, 배 앞 약 6cm)로 넣었고, 오른팔 팔꿈치를 바깥으로 빼 겨드랑이에서 띄웠습니다. 38번(9c)에서 정면에서 볼 때 오른팔 위팔이 겨드랑이에서 약 10° 벌어지도록 `CarryHold`를 .10→.13으로, `CarryStringElbow`를 바로 옆(1, -.3, 0)으로 바꿨습니다(손이 시위 .10 지점에 있으면 팔 길이 때문에 5° 이상 벌어지지 않음). 39번(9d)에서 왼손 주먹을 눕혔습니다: 팔 방향(`CarryArm`)과 손 방향(`CarryFist`, 앞으로 거의 수평)을 나눠 손목을 위로 꺾고, 손바닥은 아래(`CarryPalm`), 손등은 하늘을 향합니다. 40번(9e)에서 `CarryFist`를 없애고, 손 방향을 아래팔 방향에서 위로 `CarryWristBend 15`°만 꺾도록 바꿨습니다(옆으로 비틀지 않아 손등은 하늘 쪽, 다만 팔이 앞아래로 뻗어 있어 하늘에서 약 24° 기움). 엄지는 `Arm.thumb`에 따로 모아 `CarryThumb {65, 90}`만큼 손가락 말리는 축으로 감고, `posed`에 넣어 매 프레임 초기화합니다. 손목을 덜 꺾으면 시위가 아래팔을 지나가서, `CarryString`을 (.071, .284, -.956)으로 더 뒤로 눕혀 아래팔 중심에서 약 6.6cm, 몸에서 약 10cm 떨어지게 했습니다. 41번: 엄지를 손가락 축으로만 접으면 뿌리가 주먹 위 안쪽이라 활대 위에 얹혀 하늘 쪽으로 보였습니다. 그래서 먼저 손 길이 축(`hand.up`)으로 `CarryThumbTuck 20`° 돌려 손바닥 밑으로 넣고, `CarryThumb {105, 90}`으로 접어 엄지 끝이 활대 뒤 아래(중심보다 약 2cm 아래)로 오게 했습니다. 42번(2026-12-02): 엄지 감기(`CarryThumbTuck`, `CarryThumb`)를 없애고 왼손 주먹을 각도로 정했습니다. 클립과 `Fist` 말림이 끝난 뒤 `GripFist()`가 각 마디를 바로 앞 뼈와 이루는 각도로 맞춥니다(손가락이 말리는 면 안에서): 손가락1 45°, 손가락2 90°, 손가락3 45°(`CarryFingerBend`), 엄지2 45°(`CarryThumbBend`)이고 엄지1은 클립 그대로입니다. 말리는 축은 쉬는 자세에서 손가락1·2(엄지1·2) 뼈로 잡아 `Arm.fingerAxis`/`thumbAxis`에 넣어 둡니다. 활 손잡이는 손가락이 만든 고리 가운데에 오도록 손목에서 손 방향 `CarryGripReach .132`, 손바닥 쪽 `CarryGripDepth .041`에 둡니다(조준·기본 들기는 그대로 `FistReach`/`FistDepth`). 뼈는 y축이 뼈 방향이라고 보고 계산합니다. 각도는 Blender 미리보기(`bow_run_finger_45_90_45.png`) 기준입니다. Unity에서 손가락이 손등 쪽으로 젖혀지면 축 부호가 반대인 것입니다. **Unity에서 아직 눈으로 확인하지 못한 수치**입니다.

### 줍기 (E)
1. `Approach`: 오른손이 귀에 닿는 위치(`EarsAhead .61`, `EarsAside .16`)까지 걸어갑니다. 길이 막히거나 1.5초가 넘으면 그 자리에서 진행합니다.
2. 무릎 꿇기 0.7초 → 귀 잡기 0.3초 → 일어서기 0.9초 → 허리에 매달기 0.8초(모두 2.7초). 이동과 조준은 할 수 없습니다.
3. `belt.Grip`이 두 귀를 손에 연결하고, `belt.Hang`이 뒷발을 허리에 묶습니다. 끈을 다 감으면 귀를 놓습니다. 토끼에게 꽂힌 화살은 E를 누를 때 제거합니다.
- 최대 4마리(`Belt.Capacity`)입니다. 더 늘리려면 `Belt.Places`에도 위치를 추가하세요. 매단 토끼는 `hares`가 아니라 `carried`에 있어서 시체 수에 들어가지 않고 화살에도 맞지 않습니다.
- 허리에 매단 토끼, 매다는 고정점, 귀를 잡는 손, 플레이어 다리 충돌체는 **물리 레이어 30번**을 씁니다. 이 레이어는 같은 레이어끼리만 부딪히니 다른 용도로 쓰지 마세요.
- `CanMove()`는 거의 움직이지 않을 때 레이캐스트를 건너뜁니다. 길이가 0에 가까운 레이가 `IsNormalized(direction)` 오류의 원인으로 보이기 때문입니다. 실제 에디터에서 오류가 사라졌는지는 아직 확인하지 못했습니다.

### 손질과 요리 (`IslandField.UpdateButcher`, `Camp.cs`, 1차)
- 손질 대상: `hares`의 죽은 토끼, `Lying` 쥐, 멈춘(kinematic) 다람쥐·새. 플레이어와 수평 1.4m, 높이 ±0.8m 안에서 가장 가까운 것(`NearestCarcass`). 허리에 매단 것은 대상이 아닙니다.
- F를 누르면 사체 쪽으로 돌아 `ButcherReach .55`m까지 걸어가고(막히거나 1.5초가 넘으면 그 자리), 0.45초 동안 무릎을 꿇은 뒤(`ButcherKneelSeconds`) 2초(`ButcherSeconds`) 동안 오른손이 사체 위에서 좌우로 움직입니다. 자세는 줍기와 같은 `archer.PickUp`(무릎, 손 뻗기)을 씁니다. F를 떼면 취소되고 다시 처음부터입니다. 손질 중에는 이동, 조준, 줍기를 할 수 없습니다.
- 끝나면 사체와 꽂힌 화살을 없애고 결과물을 더합니다: 토끼 고기 2·가죽 1, 쥐 작은 고기 1, 다람쥐 고기 1·가죽 1, 새 고기 1·깃털 2. 토끼 재출현은 죽을 때 이미 예약되므로 바뀌지 않습니다. 쥐, 다람쥐, 새는 다시 생기지 않습니다.
- 인벤토리: `Camp`가 개수만 기억하고, 0이 아닌 것만 화면 왼쪽 위에 표시합니다. 손질이나 꺼내기 직후 화면 가운데 아래에 2.5초 동안 얻은 것을 보여줍니다. 저장은 없습니다.
- 모닥불: 시작 위치에서 플레이어 앞 2.6m 근처의 평평하고 트인 땅(법선 y ≥ .9, `OpenAround`, 플레이어와 1.4m 이상)에 코드로 만든 돌·장작·Y자 받침·꼬챙이를 놓습니다. 불꽃은 `CampFlame` 셰이더, 주황색 점광원(범위 5, 그림자 없음)이 함께 깜박입니다. 충돌체는 없고, 플레이어만 불 중심 0.5m 안으로 들어가지 못합니다(`Camp.Blocks`, 이동과 줍기·손질 접근). 화살과 동물은 통과합니다.
- 굽기: 꼬챙이 3칸. 고기를 먼저, 없으면 작은 고기를 올립니다. 고기 14초, 작은 고기 9초에 다 익고(빨강 → 갈색), 그 뒤 12초가 지나면 탑니다(검정). 다 익은 뒤 F로 꺼내면 구운 고기, 구운 작은 고기, 또는 탄 고기가 됩니다. 덜 익은 것은 꺼낼 수 없습니다.
- 허리에서 바로 손질: 손 닿는 곳에 땅의 사체가 없고 모닥불 1.8m 밖이면(`BeltButcher`) F가 `PutDown()`으로 마지막 것을 내려놓고 그 사체를 손질합니다. F를 일찍 떼면 땅에 놓인 채로 남습니다.
- 아직 없음: 먹기와 배고픔, 가죽·깃털 사용, 모닥불 피우기·옮기기, 손질 칼이나 작업대, 저장.

### 다른 레벨로 옮기기 (섬 의존)
- 섬에만 있는 것: `landscape`(Island.fbx), Shore/PinesStonesAndGrass 이름으로 만드는 충돌체, 풀 감지(`SplitGrass`, 풀이 없으면 토끼는 덜 뜯어먹을 뿐), 나무 표식(`CritterTree.FromMarkers`), 쥐 기본 출현 좌표 6곳, 모닥불 기본 위치. `landscape`를 비우면 이 부분은 모두 건너뜁니다.
- **지면과 장애물은 물리 레이어로 찾습니다.** 기본은 지면 28번, 장애물(나무, 바위) 29번이고 `IslandField`의 `groundLayers`, `obstacleLayers`(Inspector)로 바꿀 수 있습니다. 섬은 시작할 때 Shore를 28번, 나무·바위 메시를 29번으로 옮깁니다. 새 레벨에서는 지면(Terrain 포함)과 장애물을 이 레이어에 두거나 마스크를 그 레벨의 레이어로 바꾸세요. 동물 랙돌(0번)과 허리띠(30번)가 지면 레이어에 들어가면 안 됩니다.
- 장애물 판정은 아래로 0.6m 레이, 이동 방향 레이, 8방향 안쪽 레이(나무 속 판정)를 씁니다. 메시 콜라이더는 뒷면을 맞히지 않으니, 기둥은 바깥에서 막혀 보여야 합니다.
- 다람쥐·새: 나무 밑동에 `CritterTree`를 붙이고 높이, 반지름, 새 자리(빈 오브젝트), 가지 시작점(선택)을 넣습니다. 선택하면 기즈모가 보입니다.
- 쥐, 토끼 재출현, 모닥불: 빈 오브젝트에 `HuntSpot`을 붙이고 종류와 반지름을 고릅니다. 쥐는 쥐 스폿마다 한 마리입니다. 처음 토끼는 지금처럼 `rabbits` 배열의 씬 오브젝트입니다(최소 1마리 필요: 크기와 부모를 여기서 가져옴).
- 함께 옮길 프로젝트 설정: 물리 레이어 28·29·30(30번 허리띠 충돌은 `Belt`가 코드로 설정), `Time.fixedDeltaTime 0.01`(IslandField.Start가 바꿈), 예전 Input Manager(`Horizontal`, `Vertical`, `Mouse X`, `Mouse Y`, 키 E·F·G·Q·Shift), 내장 렌더 파이프라인용 셰이더.
- 함께 옮길 에셋: `Assets/Scripts`의 사냥·요리 스크립트 전부, `Assets/Resources`의 `IslandPaint`, `SurvivorSkin`, `CampFlame` 셰이더, `Textures/Survivor_*`, `Models/Survivor.fbx`, `FieldRabbit.fbx`, `FieldRat.fbx`(Island.fbx는 빼도 됨), `Assets/Editor/IslandModelImport.cs`(임포트 설정). 코드가 `Resources.Load`로 이름을 찾으니 경로와 이름을 바꾸지 마세요. Unity에서 폴더째 옮기면 `.meta`가 따라갑니다(탐색기에서 옮기지 마세요).
- 주의: `IslandField.Start`는 자기 자식의 모든 Renderer에 섬 페인트 재질을 씌웁니다. 새 레벨의 오브젝트를 IslandField 아래에 두지 마세요.
- 카메라를 바꾸려면 `FollowCamera` 대신 `Yaw`(이동 기준 방향), `View`(Camera), `Reach`(조준 레이 시작 거리)를 주는 클래스를 쓰고, `IslandField`의 `cam.Turn`, `cam.Close`, `cam.Follow`, `cam.StartAim` 호출을 그 카메라에 맞게 바꾸면 됩니다.

## 5. 모델 다시 만들기 (Blender 5.2)

아래 명령은 PowerShell에서 **RabbitIsland 폴더를 기준으로** 실행합니다. 먼저 **임시 폴더에** 내보내 확인한 뒤 FBX만 바꾸고 **`.meta`는 그대로 두세요.**

```powershell
New-Item -ItemType Directory -Force ..\..\work\export | Out-Null
$out = (Resolve-Path ..\..\work\export).Path
$work = (Resolve-Path ..\..\work).Path
$blender = "C:\Program Files\Blender Foundation\Blender 5.2\blender.exe"

# 토끼: FieldRabbit.fbx
& $blender -b --factory-startup -P "$work\rabbit_gait.py" -- $out

# 플레이어: Survivor.fbx
& $blender -b --factory-startup --disable-autoexec -P "$work\survivor_model.py" -- "$work\A_male_nobag\A_male_nobag_50k_merge_notex.fbx" "$work\A_male_nobag\A_male_nobag_Color.png" $out
```

- **`work\actors.py`는 실행하지 마세요.** 예전 플레이어와 점프 토끼를 만들어 `IslandPrototype`에 저장합니다. `work\island.py`도 `IslandPrototype`에 저장합니다.
- 토끼: `outputs/Rabbit_Woodland.glb`로 만듭니다. 뼈 15개, 8,718 트라이앵글입니다. 클립은 Idle, Walk, Run, LeapLong, LeapHigh, Graze, Collapse이고, **`Collapse`는 랙돌로 바꾼 뒤 쓰지 않습니다.** `nod` 값은 고개 움직임입니다. 바탕화면 `Model_Forest\animals\Rabbit.fbx`는 게임에서 쓰지 않는 다른 모델입니다.
- 플레이어: 사용자가 준 남성 모델로 만듭니다. 44번(2026-12-02)부터 원본은 가방을 뺀 `work\A_male_nobag`(CE_A_B_C.zip의 A_male_nobag)이고, 텍스처 `Survivor_Color/Normal/ORM.png`도 이 모델의 Color/NormalGL/ORM입니다. 예전 `work\A_male`(배낭·침낭 있음)도 같은 생성기로 만들 수 있습니다(뒤로 30cm 넘게 튀어나온 버텍스가 있으면 배낭 웨이트 규칙을 켬). 뼈 34개, 5만 트라이앵글, Idle, Walk, Run 클립이 있습니다. 원본에는 뼈대, 웨이트, 애니메이션이 없어서 스크립트가 만듭니다. 양손의 네 손가락은 각각 한 묶음(뼈 3개)이라 **사이를 벌릴 수 없습니다.** 배낭과 침낭이 있는 모델이면 `UpperChest`에 고정합니다. 기본 이동은 Walk, Shift 이동은 Run입니다. 한 주기 거리는 Walk 1.32m, Run 2.4m입니다(사용자 요청으로 2.05에서 늘려 발 놀림을 늦춤). 생성기의 stride와 IslandField의 PlayerWalkStride / PlayerRunStride를 함께 바꾸세요. 수평 이동 거리로 위상을 정하며 걷기와 달리기는 같은 발의 착지 위상에서 섞습니다. 조준 이동과 줍기 접근에는 걷기를 씁니다.
- 걷기(34·35번): 사용자 요청으로 다리를 펴고 걷습니다. 엉덩이 높이 `WalkHips .03`±.004(34번 -.014±.008, 그 전 -.041±.023)로 다리 길이보다 높게 요청해서 IK 한계가 엉덩이를 정하므로 디딘 다리는 무릎 12°로 거의 곧게 펴집니다. 흔드는 발 높이는 .075(전 .094). 뒤로 차는 순간(약 60°)과 두 발이 다 닿는 순간 엉덩이가 내려가는 것은 그대로입니다.
- 달리기(33·34번, "위로 뛰는 느낌"과 "체공 없음" 수정): 한 발이 땅에 있는 시간은 주기의 30%(`stance .30`, 전에는 .375)라서 **40%는 두 발이 모두 뜬 체공**입니다. 엉덩이 높이 = `RunHips -.045` + 체공 포물선(`RunFlight .05`, 체공 가운데서 최고) − 디딤 때 가라앉음(`RunSink .035`, 디딤 가운데서 최저). 체공 동안 두 발도 같은 만큼 올라갑니다. 발은 몸 바로 앞에 딛고(디딤 시작 위치를 보폭×stance×.3 앞) 멀리 뒤로 밀어냅니다. 앞발이 너무 멀면 IK가 엉덩이를 눌러 체공이 사라지므로 이 비율을 늘리지 마세요. 스윙 발은 sin^1.2로 빨리 들려 뒤꿈치가 바로 차오릅니다(높이 .15). 상체 숙임 20°(±2), 골반 앞으로 6°, 팔 흔들기 40°, 팔꿈치 82°(±14), 가슴 비틀기 9°. 보폭 2.4m.
- 플레이어 모델을 바꾸면 `Archer.cs`, `Legs.cs`, `Belt.cs`의 위치와 크기도 다시 맞춰야 합니다.
- 가져온 뼈의 스케일은 100입니다. 소품을 뼈의 자식으로 만들고 로컬 위치를 넣으면 100배로 커집니다. 활과 허리춤은 이 때문에 월드 좌표로 배치합니다.

## 6. 테스트 방법

열려 있는 에디터와 부딪히지 않도록 **프로젝트를 임시 폴더에 복사해서** 테스트했습니다. `Assets`, `Packages`, `ProjectSettings`만 복사하면 됩니다. 테스트용 스크립트는 복사본에만 넣었고 이 프로젝트에는 없습니다.

1. 복사본의 `Assets/Editor`에 씬을 열고 `EditorApplication.EnterPlaymode()`를 부르는 정적 메서드를 넣습니다.
2. `Unity.exe -batchmode -projectPath <복사본> -executeMethod <클래스.메서드> -logFile <로그>`로 실행합니다. **`-quit`은 넣지 마세요.** 렌더하려면 `-nographics`도 빼야 합니다.
3. 테스트용 `MonoBehaviour`에서 리플렉션으로 `Kill`, `PickUp`, `Shoot` 등을 부르고, 끝나면 `EditorApplication.Exit(0)`을 부릅니다. `Time.captureDeltaTime`을 설정하면 프레임 간격이 일정합니다.

- 플레이어 자세는 `LateUpdate`에서 정해지므로 측정과 렌더는 **`IslandField`의 `LateUpdate`가 끝난 뒤**에 하세요. 테스트 스크립트에 `[DefaultExecutionOrder(30000)]`을 붙이면 됩니다.
- 배치 모드에는 포커스가 없어서 `Look()`이 조준을 풉니다. 조준 자세를 테스트할 때는 `LateUpdate` 전에 `Aim`과 `Draw` 값을 직접 넣었습니다.
- 손과 화살의 겹침은 `SkinnedMeshRenderer.BakeMesh`로 만든 메시와 화살 선의 교차로 확인했습니다. `sharedMesh`는 삼각형을 읽을 수 없습니다(`isReadable`이 꺼져 있음).
- 손 위치만 맞아도 어깨나 팔꿈치가 어색할 수 있습니다. **앞, 뒤, 양옆, 위에서 렌더해** 확인하세요.
- float을 더하면서 끝값과 비교하는 반복문은 쓰지 마세요. 그런 반복문을 넣은 테스트에서 Unity가 멈췄고, 정해진 횟수만 반복하게 바꾸자 해결됐습니다.
- 배치 테스트로는 실제 키보드와 마우스 입력, `OnGUI` 표시(에임, 안내 문구), 실제 화면의 프레임 속도를 확인할 수 없습니다.

### 마지막 테스트 결과 (2026-12-01)
- 27번(팔이 돌아가는 문제) 적용 코드를 임시 복사본의 Play 모드로 확인했습니다. 나무나 바위가 가까운 120곳 중 활이 시선과 45° 넘게 벌어진 곳은 들거나 조준할 때 19곳 → 0곳(최대 135° → 28°), 내릴 때 59곳 → 0곳(최대 144° → 37°)입니다. 조준이 자동으로 풀린 곳은 95곳 → 104곳입니다. 트인 곳 40곳에서는 잘못 풀리지 않았습니다. 각도는 활을 85% 넘게 들었을 때만 쟀습니다. 살아 있는 쥐를 향해 4.4m 이상에서 쏜 24발 중 20발이 맞았고(수정 전 코드는 22발), 맞은 쥐는 모두 랙돌로 쓰러져 고정됐습니다. 빗나간 원인은 따로 확인하지 않았지만, 화살 오차와 쥐의 움직임이 영향을 줄 수 있습니다. 줍기, 허리춤, 다람쥐와 새는 이번에 테스트하지 않았습니다. Play 오류는 없었습니다.
- 확장 섬과 쥐는 C# 컴파일, FBX 재임포트, 지면·장애물 레이 검사, 쥐 두 클립의 루프와 메시 변형을 확인했습니다. Unity 복사본은 라이선스 IPC 시간 초과로 Play 검증을 마치지 못했습니다.
- 플레이어 이동 수정 후 FBX 재임포트로 34개 뼈와 Idle 관절 위치, Walk/Run의 처음·끝 자세 일치를 검사했습니다. 평지 측면에서 골반–목의 전방 기울기는 걷기 1~2°, 달리기 6~8°입니다. Unity 6000.2.8f1 참조로 C# 컴파일을 확인했습니다. 이번 복사본 배치 실행은 라이선스 IPC 연결 시간 초과로 Play 검사까지 진행하지 못했습니다.
- 이번 줍기 카메라까지 적용한 코드에서 실제 화살 5발이 명중했고, 토끼 줍기 4번이 정상이었습니다(왼쪽 무릎 90°, 귀를 잡기 전 손과의 거리 1.5~2.8cm). Play 오류는 없었습니다.
- 줍기 카메라는 3방향에서 확인했고, 끝난 뒤 위치, 각도와 FOV가 원래대로 돌아왔습니다. 손가락, 손, 토끼의 귀와 머리를 포함한 7개 점 중 가려지거나 화면 밖에 있는 비율은 귀를 잡을 때 28~71%, 일어설 때 63~73%, 매달 때 84~94%였습니다.
- 6가지 조준 자세에서 화살이 손, 몸, 활을 뚫지 않았습니다. 이 테스트는 줍기 카메라를 넣기 전에 했고, 그 뒤 `Archer.cs`는 바뀌지 않았습니다.
- 4마리를 매달고 걷기, 달리기(30·60·144fps)와 내려놓기는 화살이 손을 뚫는 문제를 고치기 전에 통과했습니다.
- 섬 곳곳에서 56마리를 랙돌로 바꾼 테스트(옆으로 47, 배를 깔고 7, 바다 가장자리 2)는 귀 잡기를 넣기 전에 했습니다.
- 토끼 AI의 10분 이동과 점프 테스트는 랙돌을 넣기 전에 마지막으로 했습니다.

## 7. 백업

위치는 `../../work/backup_RabbitIsland_20261201/`입니다. `_before_<이름>`은 **그 작업을 하기 직전** 파일입니다.

| 순서 | 이름 | 작업 | 함께 되돌릴 파일 |
|---|---|---|---|
| 1 | 접미사 없음 | 처음 상태 (점프 토끼, 직교 카메라) | `IslandField`, `FieldMotion`, `IslandSceneSetup`, `FieldRabbit.fbx`, `FieldRabbit.fbx.meta` |
| 2 | `head_nod` | 토끼 고개 움직임 | `FieldRabbit.fbx` |
| 3 | `gta_camera` | 원근 쿼터뷰 | `IslandField` |
| 4 | `leaps` | 점프와 풀 뜯기 | `IslandField`, `FieldMotion`, `FieldRabbit.fbx`, `rabbit_gait.py` |
| 5 | `speed` | 토끼 속도 4.4 | `IslandField`, `FieldRabbit.fbx`, `rabbit_gait.py` |
| 6 | `bow` | 활 추가 (`Archer.cs`가 생김) | `IslandField` |
| 7 | `death` | 넉백과 리스폰 | `IslandField`, `FieldRabbit.fbx`, `rabbit_gait.py` |
| 8 | `spawn` | 시체를 남기고 새 토끼 스폰 | `IslandField`, `FieldRabbit.fbx`, `rabbit_gait.py` |
| 9 | `ragdoll` | 랙돌과 화살 오차 (`Ragdoll.cs`가 생김) | `IslandField`, `Archer`, `FieldMotion` |
| 10 | `belt` | 줍기와 허리춤 (`Belt.cs`가 생김) | `IslandField`, `Archer`, `Ragdoll` |
| 11 | `player` | 플레이어 모델 교체 (`SurvivorSkin.shader`와 `Textures`가 생김) | `IslandField`, `Archer`, `Belt`, `IslandModelImport`, `Survivor.fbx`, `Survivor.fbx.meta` |
| 12 | `aim` | 조준 자세, 어깨, 시위 당기는 속도 | `IslandField`, `Archer`, `Belt`, `Survivor.fbx`, `survivor_model.py` |
| 13 | `kneel` | 무릎 꿇고 귀 잡기 (`Legs.cs`가 생김) | `IslandField`, `Archer`, `Belt`, `Ragdoll` |
| 14 | `arrow_rest` | 화살이 손을 뚫는 문제 수정 | `Archer` |
| 15 | `pickup_camera` | 줍기 카메라 | `IslandField` |
| 16 | before_player_gaits_20261201_165131 | 플레이어 걷기와 전용 달리기 | IslandField.cs, Survivor.fbx, survivor_model.py, AGENTS.md |
| 17 | before_island_rat_20261201_171153 | 섬 확장과 지형 높낮이, 야생 쥐 | Island.fbx, IslandField.cs, AGENTS.md. 새 FieldRat.cs 및 FieldRat.fbx는 별도 보관 |
| 18 | before_rat_unit_fix_20261201_172401 | 쥐 FBX 단위 변환 | FieldRat.fbx.meta, IslandModelImport.cs, AGENTS.md |
| 19 | before_rat_arrow_unstick_20261201_1755 | 쥐 화살 판정과 끼임 방지 | IslandField.cs, FieldRat.cs, AGENTS.md |
| 20 | before_aim_block_rat_pickup_20261201_1810 | 조준 막힘 해제, 쥐 꼬리 줍기, 빗나간 화살 도망 | IslandField.cs, FieldRat.cs, Archer.cs, Belt.cs, AGENTS.md |
| 21 | before_rat_ragdoll_20261201_1815 | 쥐 랙돌, 줍기 카메라 보류, 매단 토끼 무게 (`RatRagdoll.cs`가 생김) | IslandField.cs, FieldRat.cs, Belt.cs, Ragdoll.cs, AGENTS.md |
| 22 | before_rat_weight_grip_20261201_1835 | 매단 쥐 무게감, 꼬리 잡기 위치 | FieldRat.cs, RatRagdoll.cs, AGENTS.md |
| 23 | before_rat_belt_pin_20261201_1845 | 허리띠에 쥐 몸통 고정 | FieldRat.cs, RatRagdoll.cs, IslandField.cs, AGENTS.md |
| 24 | before_hare_belt_fix_20261201_1850 | 매단 토끼 회귀 복구, 벨트 위 쥐 충돌 끄기 | Ragdoll.cs, RatRagdoll.cs, AGENTS.md |
| 25 | before_bare_trees_20261201_1915 | 빈 가지 나무 (`BareBranches` 메시) | Island.fbx(.meta는 그대로), ../../work/forest_island.py, AGENTS.md |
| 26 | before_tree_critters_20261201_1935 | 다람쥐와 새 (`TreeCritters.cs`가 생김), 섬 표식 | IslandField.cs, Island.fbx(.meta 그대로), ../../work/forest_island.py, AGENTS.md |
| 27 | before_aim_ahead_20261201_1927 | 나무 옆에서 조준할 때 팔이 돌아가는 문제 | IslandField.cs, AGENTS.md |
| 28 | before_squirrel_branches_20261201_2005 | 다람쥐 가지 타기, 섬 가지 표식 | TreeCritters.cs, Island.fbx(.meta 그대로), ../../work/forest_island.py, AGENTS.md |
| 29 | before_butcher_cook_20261201_2025 | 손질, 인벤토리, 모닥불 굽기 (`Camp.cs`, `CampFlame.shader`가 생김) | IslandField.cs, TreeCritters.cs, AGENTS.md |
| 30 | before_drop_belt_20261201_2030 | G 길게 전부 내려놓기, 토끼 앞으로 떨구기, 허리에서 바로 손질 | IslandField.cs, AGENTS.md |
| 31 | before_port_ready_20261201_2045 | 섬 의존 분리: 레이어 기반 지면(`HuntWorld`), `CritterTree`, `HuntSpot`, 카메라 분리(`FollowCamera`) (4개 파일이 생김) | IslandField.cs, TreeCritters.cs, AGENTS.md |
| 32 | before_critter_pickup_20261201_2050 | 다람쥐·새 줍기와 허리에 매달기, 맞으면 덜 구르게(상자 충돌체) | IslandField.cs, TreeCritters.cs, AGENTS.md |
| 33 | before_run_forward_20261201_2055 | 달리기를 앞으로 뛰는 느낌으로 (숙임, 출렁임 줄임, 보폭 2.4) | Survivor.fbx(.meta 그대로), ../../work/survivor_model.py, IslandField.cs, AGENTS.md |
| 34 | before_run_flight_20261201_2105 | 달리기 체공 구간, 걷기 무릎 펴기 | Survivor.fbx(.meta 그대로), ../../work/survivor_model.py, AGENTS.md |
| 35 | before_bow_stow_20261201_2135 | 활 등 가방에 넣고 빼기(Q), 활 들고 달릴 때 두 손 내려 시위 잡기, 걷기 다리 더 펴기 | Archer.cs, IslandField.cs, Survivor.fbx(.meta 그대로), ../../work/survivor_model.py, AGENTS.md |
| 36 | before_bow_carry9_20261201_2315 | 활 들고 달리기 자세를 원화 9안으로(왼팔 곧게, 활 몸 앞에 세움, 오른손 시위) | Archer.cs, AGENTS.md |
| 37 | before_bow_carry9b_20261201_2320 | 활 들고 달리기 9b: 양팔 약 20° 들기, 시위를 왼팔과 몸 사이로, 오른팔 겨드랑이에서 띄우기 | Archer.cs, AGENTS.md |
| 38 | before_bow_carry9c_20261201_2325 | 활 들고 달리기 9c: 오른팔을 정면 기준 겨드랑이에서 약 10° 벌리기 | Archer.cs, AGENTS.md |
| 39 | before_bow_carry9d_20261201_2330 | 활 들고 달리기 9d: 왼손 주먹 눕혀 손등이 하늘로 | Archer.cs, AGENTS.md |
| 40 | before_bow_carry9e_20261201_2340 | 활 들고 달리기 9e: 왼손목 15°, 엄지까지 활대 감싸기, 시위를 아래팔에서 떼기 | Archer.cs, AGENTS.md |
| 41 | before_bow_thumb_20261201_2350 | 활 들고 달리기: 왼손 엄지를 손바닥 밑으로 돌려 활대 뒤로 감기 | Archer.cs, AGENTS.md |
| 42 | before_bow_fist_angles_20261202_0945 | 활 들고 달리기: 왼손 주먹을 마디 각도(45/90/45, 엄지2 45)로, 손잡이를 고리 가운데로 | Archer.cs, AGENTS.md |
| 43 | before_bone_view_rule_20261202_1032 | 규칙 추가: 애니메이션·자세 작업 때 여러 각도 뼈 그림 + XYZ 축 (코드 변경 없음) | AGENTS.md |
| 44 | before_nobag_survivor_20261202_1115 | 플레이어를 가방 없는 A_male_nobag으로 교체, 활 등 위치 `BackGrip` z -.40→-.21, "활을 등에 메는 중" | Survivor.fbx(.meta 그대로), Survivor_Color/Normal/ORM.png(.meta 그대로), ../../work/survivor_model.py, Archer.cs, IslandField.cs, AGENTS.md |
| 45 | before_bow_stow_keys_20261202_1215 | 활 등에 메기를 사용자 키프레임으로(앞→머리 위→어깨 뒤, 손에 고정), 등 위치 A안(평면이 등에 붙음), 쥐는 위치 `HeldReach .14` | Archer.cs, AGENTS.md |
| 46 | before_bow_stow_back_keys_20261202_1225 | 메기 0.98초로, 활 놓은 뒤 팔이 ③·② 자세를 거쳐 내려옴(키 9개) | Archer.cs, AGENTS.md |
| 47 | before_bow_stow_smooth_20261202_1235 | 메기 중 활이 휙휙 도는 것: 키마다 멈추지 않는 곡선, 올리기·등에 눕히기 시간 늘림(놓기 .40, 눕힘 .56) | Archer.cs, AGENTS.md |
| 48 | before_bow_stow_neck_20261202_1420 | 메기에 ⑤-1(아래팔 +20) 추가, 1.14초, 손에 쥔 채 등에 눕히기(.36~.48), 목 앞으로 +10(④→⑤, ⑥→⑦ 복귀) | Archer.cs, AGENTS.md |
| 49 | before_bow_held_spin_20261202_1430 | 조준 안 할 때 쥔 활을 손잡이 축으로 -35°(`HeldSpin`) 돌려 시위가 손목을 뚫지 않고 손과 다리 사이로 지나게 함 | Archer.cs, AGENTS.md |

- 각 파일은 서로 의존하니 **가장 최근 작업부터 순서대로** 되돌리세요. 중간 작업만 되돌리면 컴파일되지 않거나 자세가 깨질 수 있습니다.
- 새 파일이 생긴 작업까지 되돌릴 때는 그 파일과 `.meta`도 프로젝트 밖으로 옮겨야 합니다. 삭제하지 말고 보관하세요.
- 작업을 시작하기 전에 **새 이름으로 백업**하고, 기존 백업은 덮어쓰지 마세요. 백업은 `Assets` 밖에 둬야 Unity가 컴파일하지 않습니다.

## 8. 남은 문제와 아직 없는 기능

**확인되거나 예상되는 문제**
- 경사진 곳에서 무릎을 꿇으면 발과 무릎이 뜨거나 묻힐 수 있습니다. 다리 높이를 플레이어가 선 곳을 기준으로 맞추기 때문입니다. 테스트하지 않았습니다.
- 길이 막혀 제자리에서 주우면 귀가 손으로 끌려올 수 있습니다. 이때와 나무나 바위 옆에서 주울 때의 카메라는 테스트하지 않았습니다.
- 토끼가 옆이나 뒤에 있으면 줍기 카메라가 크게 돕니다. 테스트에서는 150°를 돌 때 최고 초당 약 196°였습니다.
- 4마리를 매달고 급하게 돌면 잠깐 거칠게 흔들리고 관절이 벌어집니다. 귀를 놓을 때도 토끼가 크게 흔들립니다.
- 매단 토끼는 땅, 나무, 바위와 부딪히지 않습니다. 무릎을 꿇으면 다른 매단 토끼가 다리나 땅과 겹쳐 보일 수 있습니다.
- 앞이나 뒤에서 맞은 토끼, 경사진 곳의 토끼는 배를 깔고 멈출 수 있습니다. 시체도 화살을 막습니다.
- 오른쪽 겨드랑이 아래 멜빵과, 활을 쥔 왼손의 엄지와 손가락 사이에 작은 틈이 보입니다.
- 조준을 시작하면 발걸음을 옮기지 않고 발이 돌아서 미끄러져 보일 수 있습니다. 활을 들거나 내릴 때와 걸으면서 조준할 때 화살이 손과 겹치는지는 검사하지 않았습니다.
- 가까운 땅을 40° 아래로 조준하면 활과 카메라 방향이 약 17° 다릅니다. 활이 에임이 가리키는 곳을 향하기 때문입니다.

- 21번(쥐 랙돌)은 C# 컴파일만 확인했습니다. 쥐 부위 크기는 `forest_rat.py`의 뼈 좌표로 정했고, 뼈 축 방향이 토끼와 같다고 가정했습니다.
- 20번(조준 막힘 해제, 쥐 꼬리 줍기, 도망 피드백)도 C# 컴파일만 확인했습니다. 매단 쥐는 다리와 충돌하지 않아 걸을 때 겹쳐 보일 수 있습니다.
- 쥐 화살 판정과 끼임 방지(19번)는 C# 컴파일만 확인했고 Play로는 검증하지 않았습니다. 쥐 캡슐 위치는 `forest_rat.py`의 뼈 좌표에서 정했습니다.

**사용자 확인이 필요한 것**
- 최근에 바꾼 무릎 꿇고 줍기, 화살 위치, 줍기 카메라
- 실제 Play 화면의 프레임 속도와 Console의 `IsNormalized(direction)` 오류

**아직 없는 기능**
- 먹기와 배고픔, 가죽·깃털 사용, 화살 개수 제한과 회수, 손가락별 뼈, 손으로 끈을 묶는 동작
- 땅 파기, 나무 패기, 건축, 채집, 무기 주조, 취침

**구조 개선 후보**: `IslandField.cs`가 길어서 `FollowCamera`, `HareAgent`, `ArrowFlight`, `PickupSequence`로 나누는 것이 좋습니다. 나누더라도 3장의 실행 순서는 유지하세요.
