# 플레이어 애니메이션 목록 (505 Survival Mocap)

> 2026-12-08 정리. 원본 팩 구성과, 우리 게임 조작·시스템 기준 추천 클립을 정리한 문서입니다.
> 원본은 유료 에셋이라 저장소에 올리지 않습니다(`Assets/_RawImport/`, git 제외). 변환한 클립(`Features/Player/Resources/Player/Animations/`)은 커밋합니다.

## 1. 팩 개요

| 항목 | 내용 |
| --- | --- |
| 클립 수 | 517개 = **IP**(In Place, 제자리) 353개 + **RM**(Root Motion) 164개 |
| 형식 | UE5 Manny 뼈대용 Generic `.anim` → 그대로는 우리 모델에서 재생 안 됨 |
| 변환 | `ProjectCE → Animation → Manny 클립 → 휴머노이드 변환` (결과: `Features/Player/Resources/Player/Animations/` (게임이 Resources로 불러옴)) |
| 확인 | `ProjectCE → Test → Build Player Model Test Scene` → Play 후 왼쪽 목록에서 재생 |
| 쓸 쪽 | **IP**. 이동은 CharacterController가 맡으므로 루트 모션이 필요 없음 |

없는 동작(따로 구해야 함): **점프**(Space), **검 휘두르기·방패 막기**, **활**(지금은 Archer 코드가 절차적으로 처리), **기절해서 쓰러지기**. **수영**은 Tripo 모델에 들어 있는 `Swim`을 씁니다.

## 2. 추천 — 1차 (프로토타입, 12/31까지)

지금 있는 조작·시스템에 바로 붙일 클립 57개입니다(던지기 조각 3개는 별도). 변환 창의 **추천 세트 선택**이 이 목록과 같습니다.

| 시스템 | 조작·상황 | 클립 |
| --- | --- | --- |
| 기본 이동 | 대기 / 걷기 2.6 m/s / 달리기 5.6 m/s | `IP_idle_normal`, `IP_Walk_Front_Loop`, `IP_Jog_Front`, `IP_Sprint` |
| 조준·방패 중 이동 | 우클릭(활 조준·방패 막기) 중에는 몸이 조준 방향을 봄 → 뒷걸음·옆걸음 | `IP_Walk_Back_Loop`, `IP_Walk_Strafe_Left`, `IP_Walk_Strafe_Right`, `IP_Jog_Back`, `IP_Jog_Strafe_Left`, `IP_Jog_Strafe_Right` |
| 체온 이상 | 저체온·고체온 감속 중 | `IP_Cold_Idle`, `IP_Cold_Walk_Loop_Front`, `IP_Cold_Jog_Front_Loop` |
| 부상 | HP 낮음·출혈 | `IP_Hurt_Idle`, `IP_Walk_Hurt_Front_Loop`, `IP_Jog_Hurt_Front_Loop` |
| 휴식 | Z 앉기 ↔ 일어나기(이동 키로도 일어남). 눕기는 나중에 침대 상호작용으로 | `IP_standing_to_sitting_on_floor`, `IP_idle_sit_ground`, `IP_sitting_on_floor_to_standing`, `IP_sleep_ground_start_01`, `IP_sleep_ground_loop`, `IP_sleep_ground_end_01` |
| 횃불 | 퀵슬롯에서 꺼내기·들고 대기 | `IP_turn_on_torch_01`, `IP_Idle_torch_01`, `IP_Look_around_torch_01` |
| 모닥불 | E 불 붙이기·장작 넣기·꼬치 굽기 | `IP_Fire_Light_Flint_All_In`, `IP_Fire_Add_Wood`, `IP_standed_crouched_fire`, `IP_cook_ground_put_food_on_stick`, `IP_cook_ground_cook_on_stick`, `IP_cook_ground_remove_food_from_stick` |
| 먹기·마시기 | 음식 먹기 / 물병 / 물가에서 마시기 / 물 뜨기 | `IP_eat_standing_01`, `IP_drink_bottle`, `IP_drink_floor`, `IP_fill_bottle` |
| 치료·상태이상 | H 붕대·바닷물 / 중독·식중독 | `IP_healing_torso`, `IP_healing_left_leg`, `IP_vomit` |
| 도축 | 돌칼 들고 좌클릭 길게 | `IP_butcher_start`, `IP_butcher_loop`, `IP_butcher_end` |
| 벌목 | 나무 베기 → 나무 줍기 | `IP_Chop_Start_01`, `IP_Chop_Loop_01`, `IP_Chop_End_01`, `IP_Pick_Up_Wood` |
| 채집 | 열매(서서) / 버섯·풀(앉아서) | `IP_Standing_Harvest_Mid`, `IP_Standing_Harvest_Down`, `IP_Crouch_Harvest_Down` |
| 땅 파기 (12-10) | 삽 들고 좌클릭 길게 | `IP_Dig` |
| 건설 | B 건축·E 이어서 짓기 (서서 / 바닥) | `IP_Build_Standing_Start`, `IP_Build_Standing_Loop`, `IP_Build_Standing_End`, `IP_Build_Ground_Start`, `IP_Build_Ground_Loop`, `IP_Build_Ground_End` |
| 피격 | 동물에게 맞음 | `IP_hit` |
| 기절 | HP 0 누운 자세 (확인 필요: 쓰러진 사람 자세인지) | `IP_loot_body_looted_death_pose_01` |
| 던지기 | 잡고 당기기 → 놓기(거리에 따라 속도) → 복귀 | `IP_throw_01` + 조각 `IP_throw_01_Windup`, `IP_throw_01_Release`, `IP_throw_01_Recover` |

메모

- 평소에는 몸이 이동 방향으로 돌아서 앞으로 걷는 클립만 씁니다. 뒷걸음·옆걸음은 **조준·방패 중**에만 씁니다. 대각선(`*_Strafe_*_Front`, `*_Strafe_*_Back`)은 블렌드가 어색하면 추가합니다.
- **앉아 걷기(Crouch)는 뺐습니다.** 앉기 조작이 없습니다.
- 횃불을 들고 걷는 클립은 없습니다. 걷기 위에 `IP_Idle_torch_01`의 상체만 덮어씌우는 방식(아바타 마스크 레이어)으로 처리합니다.
- 걷기 속도 2.6 m/s는 일반 걷기보다 빨라서 발이 미끄러질 수 있습니다. 테스트 씬에서 `IP_Walk_Front_Loop`과 `IP_Jog_Front` 중 어느 쪽이 맞는지 보고 정합니다.

### 던지기 조각 쓰는 법

변환 도구가 `IP_throw_01`을 구울 때 아래 세 조각도 같은 폴더에 만듭니다. 구간은 변환 결과의 오른팔 근육 값으로 정했고, 어색하면 `MannyHumanoidConverter.ClipSplits`의 숫자만 고칩니다.

| 조각 | 원본 구간 | 길이 | 내용 |
| --- | --- | --- | --- |
| `_Windup` | 0.40~1.45초 | 1.05초 | 팔을 들어 뒤로 젖힘. **마지막 프레임에서 멈추면 '잡고 있는' 자세** |
| `_Release` | 1.45~2.30초 | 0.85초 | 팔꿈치가 펴지며 던짐. **손을 놓는 순간 = 이 조각의 약 26% 지점**(원본 1.67초) |
| `_Recover` | 2.30~3.33초 | 1.03초 | 선 자세로 돌아옴 |

- 잡고 있는 동안: `_Windup`을 재생하고 끝에서 멈춘다(Animator 상태 속도 0 또는 Loop 끄고 대기). 상체 마스크 레이어에 두면 걸으면서 들 수 있다.
- 놓을 때: `_Release` 재생 속도를 거리로 정한다. 예: `speed = Mathf.Lerp(0.8f, 1.5f, 거리 / 최대거리)`.
- 물체를 날리는 시점은 `_Release`의 정규화 시간 0.26으로 잡는다. 재생 속도가 바뀌어도 비율은 같아서 손 놓는 순간과 맞는다.
- 창·작살을 던진다면 이미 나뉘어 있는 `IP_fishing_spear_start` → `IP_fishing_spear_aim_loop` → `IP_fishing_spear_throw`도 후보다.

**결정 (2026-12-08)**: `_Windup` 끝 자세가 조금 어색하지만 우선 조각 방식으로 적용한다. 게임에 붙여 봐서 별로면 아래 대안으로 바꾼다.

- 대안: 조준(줌)하는 동안에는 대기(`IP_idle_normal`) 상태로 두고, 던지기로 결정한 순간 `IP_throw_01`을 통째로 재생한다. 물체는 원본 1.67초(클립의 약 50% 지점)에 날린다. 거리별 속도 조절은 통째 클립의 재생 속도로 한다.

### 게임(Island)에 연결된 클립 (2026-12-08)

생존자 모델은 `Resources/Player/Survivor_Male`(휴머노이드)이고, 클립 재생은 `Hunting/Scripts/Survivor/SurvivorMotion.cs`가 맡는다. 활·조준·줍기 손 뻗기는 지금처럼 `Archer`가 클립 위에 절차적으로 얹는다.

| 상황 | 클립 | 비고 |
| --- | --- | --- |
| 서기 / 걷기 / 달리기 | `IP_idle_normal` / `IP_Walk_Front_Loop` / `IP_Sprint` | 게임 걷기 2.6m/s가 걷기 클립(0.94m/s)보다 빨라 걷기 클립만 최대 1.7배로 틀고 나머지는 발이 조금 미끄러짐(조깅 클립은 뛰는 것처럼 보여 뺌). 다른 걸음은 0.6~1.35배. 활 조준 중에는 서기 첫 프레임으로 고정 |
| 추위(저체온) | `IP_Cold_Idle` / `IP_Cold_Jog_Front_Loop` (걷기·달리기 공통) | 추운 걷기 클립은 0.4m/s라 너무 느림 |
| 부상(체력 30 이하, 경직) | `IP_Hurt_Idle` / `IP_Jog_Hurt_Front_Loop` (걷기·달리기 공통) | 체력 기준은 임시값 |
| 조준·방패 중 옆걸음·뒷걸음 | `IP_Walk_Back_Loop`, `IP_Walk_Strafe_Left/Right` (달리기는 `IP_Jog_Back`, `IP_Jog_Strafe_Left/Right`) | 몸 기준 이동 방향으로 나눠 섞음 |
| 앉아 쉬기 (Z) | `IP_standing_to_sitting_on_floor` → `IP_idle_sit_ground` → `IP_sitting_on_floor_to_standing` | 앞뒤 가만히 있는 구간을 잘라 쓰고(앉기 1.0~3.7초, 일어나기 1.6~4.2초) 1.2배로 틈. 도는 동안은 이동 불가 |
| 누워 쉬기 (지금은 조작 없음, 나중에 침대) | `IP_sleep_ground_start_01` → `IP_sleep_ground_loop` → `IP_sleep_ground_end_01` | 앉은 자세에서 눕고 앉은 자세로 일어나므로 앉기를 거침(일어설 때: 누움 → 앉음 → 섬). 눕기 1.0~3.3초, 앉기 3.4~5.6초 구간을 1.2배로 |
| 클립 사이 연결 | (활동 전체) | 시작 → 반복 → 끝 클립, 앉음 ↔ 누움으로 넘어갈 때 앞 자세를 0.35초 겹쳐서 넘김(툭 끊기지 않게) |
| 수영 | 모델 FBX의 `Swim` | 잠수(Ctrl)는 그 위에서 몸을 앞으로 숙임 |
| 짐승 줍기 | `IP_idle_crouched` (쪼그린 정도만큼 섞음) | 오른손은 Archer가 짐승에 맞춤 |
| 손질(도축) | `IP_butcher_start` → `IP_butcher_loop` → `IP_butcher_end` | |
| 출혈 치료 (H) | `IP_healing_torso` | |
| 벌목 / 건설 / 제작 | `IP_Chop_Loop_01`만 / `IP_Build_Standing_*` / 맨손 제작·시설 설치 `IP_Build_Ground_*`, 작업대 제작 `IP_Build_Standing_*`(작업대 쪽을 보고 서서) | HuntingWorker가 작업 종류를 알려 줌. 벌목 시작·끝 클립은 골반이 60~70° 돌아간 자세라 넘어갈 때 몸이 홱 돌아서 빼고 반복 클립만 씀. 벌목은 줄기 표면에서 (찍는 손까지 거리 + 도끼날 0.3m, 0.6~1.3m) 떨어져 서고, 옆으로 찍는 클립이라 찍는 손이 줄기를 향하게 몸을 돌린 뒤 시작(손 위치는 클립에서 잼, 줄기는 손 높이로 쏴서 찾음) |
| 땅 파기 | `IP_Dig` 반복 (변환 전이면 `IP_Build_Standing_*`로 대신) | 삽을 들고 좌클릭을 누르는 2초 동안 제자리에서 몸 앞 1.5m 땅 쪽을 보고 반복 |
| 손으로 물 마시기 (물가 E, 그릇 없을 때) | `IP_drink_floor` / 물속이면 `IP_Standing_Harvest_Down` → `IP_drink_bottle` | 연못 안에 서 있으면 엎드리지 않고 선 채로 떠 마심. 물가면 가장 가까운 물가(2.5m 안)를 찾아, 엎드렸을 때 땅을 짚은 두 손이 물가 끝에 오는 자리로 걸어가 물 쪽을 본 뒤 클립을 한 번 틂(1.1~11.6초 구간을 1.6배, 약 6.5초). 수분은 엎드리기 시작할 때 오름. 도는 동안은 이동 불가 |
| 채집·나무 줍기 | `IP_Pick_Up_Wood` | 0.8~3.6초를 2.2배로 (허리 굽혀 줍는 구간만) |
| 덤불 열매 따기 (맨손 E) | `IP_Standing_Harvest_Mid` | 덤불(지형 나무 Bush1~3) 가장자리로 걸어가 1.2배로 한 번. 열매 1~2개, 25%는 독 열매, 게임 3일(51분) 뒤 다시 열림. 가지는 덤불 크기에 따라 1·2·3번 꺾을 수 있고 꺾을 때마다 덤불이 작아지며, 다 꺾으면 영영 사라짐 |
| 먹기 / 물(그릇) 마시기 | `IP_eat_standing_01` / `IP_drink_bottle` | 가방·퀵슬롯에서 먹을 때. 효과는 바로, 동작만 한 번(먹기 0.8~8.2초 2배, 물 0.5~4.9초 1.4배) |
| 그릇에 물 뜨기 | `IP_fill_bottle` | 물가 끝에 오른손이 닿는 자리로 걸어가 1.2~10.5초를 1.6배로 |
| 토하기 | `IP_vomit` | 바닷물·식중독으로 토할 때. 마시는 동작이 끝난 다음에 이어서 |
| 모닥불 장작 넣기 / 꼬챙이 올리기 / 꺼내기 | `IP_standed_crouched_fire`(쪼그려 앉기) → `IP_Fire_Add_Wood` / `IP_cook_ground_put_food_on_stick` / `IP_cook_ground_remove_food_from_stick` | 효과는 바로. 불 앞 0.3m에 오른손이 오는 자리로 걸어가서 |
| 모닥불 세트 설치 = 나무 비벼 불 피우기 | `IP_Fire_Stick_Start` → `_Loop` → `_End` (**아직 변환 안 함**) | 모닥불 세트(나무 2개, 맨손 제작)를 놓으면 그 자리 앞에 쪼그려 앉아 6초 비비고, 끝나면 불 붙은 모닥불이 생김. 이동 키를 누르면 그만두고 세트를 돌려받음. 클립을 변환하기 전에는 가만히 서 있음 |
| 창 낚시 (돌 창, 물가 우클릭 → 좌클릭) | `IP_fishing_spear_start` → `IP_fishing_spear_aim_loop` / `IP_fishing_spear_throw` → `IP_fishing_spear_collect_loaded`(잡음) 또는 `_collect_empty`(빗나감) | 찌르는 순간은 던지기 클립에서 오른손이 가장 앞으로 나간 때(클립에서 잼). 변환 전에는 창만 움직임 |
| 낚시대 낚시 (서서) | `IP_fishing_cane_start`(던지기) → `IP_fishing_cane_loop`(기다리기) → `IP_fishing_cane_end_01`(감아 거두기) | 던지기 1.8~4.6초, 거두기 0.5초~ 구간만 1.4배로. 찌를 놓는 때 3.80초, 낚아채기 0.73~1.2초(소품 뼈 weapon_r로 분석). `IP_fishing_cane_end_02`(16.9초)는 쓰지 않음 |
| 낚시대 낚시 (Z로 앉아서) | `IP_fishing_sit_cane_start` → `IP_fishing_sit_cane_loop` → `IP_fishing_sit_cane_end` | 원래 의자에 걸터앉는 동작이라 엉덩이·몸통·다리는 `IP_idle_sit_ground`로 덮고 팔·머리만 씀. 던지기 1.6~5.6초, 거두기 0.7초~ 구간, 찌를 놓는 때 3.97초, 낚아채기 0.95~1.4초. 앉은 자세를 거쳐 들어가고 끝나면 앉은 자세로 돌아감 |
| 횃불 켜기 / 들고 있기 | `IP_turn_on_torch_01` / `IP_Idle_torch_01`(오른팔만, 아바타 마스크 레이어) | 퀵슬롯에서 횃불을 들면 켜는 동작(0.4~5.5초 1.5배) 뒤 오른팔을 들고 다님. 횃불은 오른손에 붙음 |
| 기절 | `IP_loot_body_looted_death_pose_01` | |
| 맞았을 때 | `IP_hit` | 잠깐 섞었다가 빠짐 |
| 점프 | (점프 클립 없음) `IP_idle_crouched`를 아주 약하게 섞어 대신 | 공중 0.15초 뒤부터 무릎을 살짝 당기고(10%), 착지 속도만큼 살짝 굽혀 받음(6~20%). 점프 클립(시작·공중·착지)을 구하면 교체 |
| 자세 보정 | (걷기·달리기 전체) | 클립의 거북목을 펴기 위해 움직이는 만큼 윗가슴(12° 넘는 숙임)과 목(5° 넘는 숙임)을 뒤로 젖히고, 얼굴을 수평으로 들어 줌(최대 35°) |

로컬 멀티에서는 내 동작(위 상황)·걸음 종류·쪼그린 정도·출혈 여부를 `NetworkSurvivor`가 보내고, 다른 사람 화면에서도 같은 클립과 핏자국이 보인다.

## 3. 추천 — 2차 (알파 1/1~1/25)

| 시스템 | 클립 |
| --- | --- |
| 짐·동료 옮기기 | `IP_Charged_Idle`, `IP_Walk_Charged_Loop_Front`, `IP_Jog_Charged_Loop_Front`, `IP_walk_charged_trunk_front_loop`, `IP_Pick_Up_Trunk`, `IP_loot_holding_body` |
| 모닥불 추가 | `IP_idle_standing_around_fire`, `IP_Fire_Blow`, `IP_Fire_Revive`, `IP_Fire_Put_Out`, `IP_Fire_Stick_All_In`(마찰 불 붙이기) |
| 앉아서 요리 | `IP_cook_seated_cook_on_stick`, `IP_cook_seated_eat_on_stick` |
| 치료 부위별 | `IP_healing_left_arm`, `IP_healing_right_arm`, `IP_healing_right_leg`, `IP_healing_belly`, `IP_drink_potion` |
| 잔해 뒤지기(화물·가방) | `IP_loot_standing`, `IP_open_drawer_start`, `IP_open_drawer_loop`, `IP_open_drawer_and_pick_up_object_end`, `IP_Break_in_chest`, `IP_search_for_clue` |
| 수상비행기 수리 | `IP_Repair_on_wall_start`, `IP_Repair_on_wall_loop`, `IP_Repair_on_wall_end` |
| 작업대 제작 | `IP_Repair_on_workbench_start`, `IP_Repair_on_workbench_loop`, `IP_Repair_on_workbench_end` |
| 텐트·오두막 | `IP_enter_tent`, `IP_exit_tent`, `IP_sleep_bed_start`, `IP_sleep_bed_loop`, `IP_sleep_bed_end` |
| 지도(M)·관찰 | `IP_idle_read_map_start`, `IP_idle_read_map_loop`, `IP_idle_read_map_end`, `IP_look_through_binoculors_start`, `IP_look_through_binoculors_loop`, `IP_look_through_binoculors_end` |
| (1차로 옮김) 작살 낚시 | 아래 "게임에 연결된 클립" 참고 |
| 채광·땅파기 | `IP_Pick_axe_hit_01`, `IP_Dig` |
| 대기 변형 | `IP_idle_standing_01` ~ `IP_idle_standing_05`, `IP_Cold_Idle_Part_01` ~ `03` |
| 제자리 회전 | `IP_Turn_In_Place_Left_180`, `IP_Turn_In_Place_Right_180` |

## 4. 쓰지 않을 것

- 자동차·오토바이·보트 (`IP_Get_in_car_*`, `IP_Ride_a_motorbike_*`, `Boat/*`): 해당 시스템 없음. 보트 패들은 엔딩 연출이 정해지면 다시 검토합니다.
- 문 (`Door/*`), 손전등 (`Flashlight/*`), 의자 (`*_sit_chair*`), 유리 깨기
- 앉아 걷기 전체 (`Locomotion/Normal/Crouching`)
- 추위·부상·짐 상태의 뒷걸음·옆걸음 (`*_Cold_*_Back*`, `*_Hurt_*_Left` 등): 그 상태로 조준하는 경우는 기본 옆걸음으로 대신합니다
- 원본에 섞여 있는 불필요 파일: `NewAnimMontage`, `RM_push_object_with_shoulder_start_PreviewMesh`, `IP/Boat/RM_Paddle_End`(IP 폴더에 잘못 들어간 RM 클립)

## 5. 전체 목록 (IP 353개)

`†` = 같은 이름의 RM(루트 모션) 버전도 있음.

### Boat (5)

`IP_Paddle_One_Hand_Left_Loop`, `IP_Paddle_One_Hand_Right_Loop`, `IP_Paddle_Two_Hands_Loop`, `IP_Small_Boat_Loop`†, `RM_Paddle_End`†

### Build (6)

`IP_Build_Ground_End`†, `IP_Build_Ground_Loop`, `IP_Build_Ground_Start`†, `IP_Build_Standing_End`†, `IP_Build_Standing_Loop`, `IP_Build_Standing_Start`†

### Butcher (3)

`IP_butcher_end`, `IP_butcher_loop`, `IP_butcher_start`

### Chop (10)

`IP_Chop_End_01`†, `IP_Chop_End_02`†, `IP_Chop_Idle_01`, `IP_Chop_Idle_02`, `IP_Chop_Loop_01`, `IP_Chop_Loop_02`, `IP_Chop_Start_01`†, `IP_Chop_Start_02`†, `IP_Pick_Up_Trunk`†, `IP_Pick_Up_Wood`†

### Dig (1)

`IP_Dig`

### Door (10)

`IP_break_in_door`†, `IP_break_through_door`†, `IP_close_door`, `IP_door_locked`, `IP_door_locked_with_hand_shaking`, `IP_force_in_door_loop`†, `IP_open_door`, `IP_pick_door_end`, `IP_pick_door_loop`, `IP_pick_door_start`

### Drink (3)

`IP_drink_bottle`, `IP_drink_floor`, `IP_fill_bottle`

### Eat_Cook (33)

`IP_cook_ground_cook_on_stick`, `IP_cook_ground_eat_pan_fire`, `IP_cook_ground_mix_food_fire`, `IP_cook_ground_pick_up_pan_fire`, `IP_cook_ground_put_away_pan_fire`, `IP_cook_ground_put_away_stick`, `IP_cook_ground_put_food_on_stick`, `IP_cook_ground_put_food_on_stick_full`, `IP_cook_ground_put_on_fire`, `IP_cook_ground_remove_food_from_stick`, `IP_cook_ground_remove_food_from_stick_full`, `IP_cook_ground_take_out_fire`, `IP_cook_ground_take_out_pan_fire`, `IP_cook_ground_take_out_stick`, `IP_cook_ground_taste_fire`, `IP_cook_seated_cook_on_stick`, `IP_cook_seated_eat_on_stick`, `IP_cook_seated_eat_pan_fire`, `IP_cook_seated_mix_food_fire`, `IP_cook_seated_pick_up_pan_fire`, `IP_cook_seated_put_away_pan_fire`, `IP_cook_seated_put_away_stick`, `IP_cook_seated_put_food_on_fire`, `IP_cook_seated_put_food_on_stick`, `IP_cook_seated_put_pan_on_fire`, `IP_cook_seated_put_pan_on_fire_full`, `IP_cook_seated_remove_food_on_stick`, `IP_cook_seated_take_out_pan_fire`, `IP_cook_seated_take_out_pan_fire_full`, `IP_cook_seated_take_out_stick`, `IP_cook_seated_taste_fire`, `IP_eat_standing_01`, `IP_eat_standing_02`

### Fire (13)

`IP_Fire_Add_Wood`, `IP_Fire_Blow`, `IP_Fire_Light_Flint_All_In`, `IP_Fire_Light_Flint_End`, `IP_Fire_Light_Flint_Loop`, `IP_Fire_Light_Flint_Start`, `IP_Fire_Light_Lighter`, `IP_Fire_Put_Out`, `IP_Fire_Revive`, `IP_Fire_Stick_All_In`, `IP_Fire_Stick_End`, `IP_Fire_Stick_Loop`, `IP_Fire_Stick_Start`

### Fishing (12)

`IP_fishing_cane_end_01`, `IP_fishing_cane_end_02`, `IP_fishing_cane_loop`, `IP_fishing_cane_start`, `IP_fishing_sit_cane_end`, `IP_fishing_sit_cane_loop`, `IP_fishing_sit_cane_start`, `IP_fishing_spear_aim_loop`, `IP_fishing_spear_collect_empty`, `IP_fishing_spear_collect_loaded`, `IP_fishing_spear_start`, `IP_fishing_spear_throw`

### Flashlight (3)

`IP_shake_flashlight`, `IP_tap_flashlight`, `IP_turn_on_flashlight`

### Harvest (6)

`IP_Crouch_Harvest_Down`, `IP_Crouch_Harvest_Mid`, `IP_Crouch_Harvest_Up`, `IP_Standing_Harvest_Down`, `IP_Standing_Harvest_Mid`, `IP_Standing_Harvest_Up`

### Heal (8)

`IP_drink_potion`, `IP_healing_belly`, `IP_healing_left_arm`, `IP_healing_left_leg`, `IP_healing_right_arm`, `IP_healing_right_leg`, `IP_healing_torso`, `IP_vomit`

### Hit (1)

`IP_hit`

### Idle (24)

`IP_idle_crouched`, `IP_idle_flashlight`, `IP_idle_look_at_watch`, `IP_idle_look_at_watch_end`, `IP_idle_look_at_watch_loop`, `IP_idle_look_at_watch_start`, `IP_idle_neutral`, `IP_idle_normal`, `IP_idle_read_map_end`, `IP_idle_read_map_loop`, `IP_idle_read_map_start`, `IP_idle_sculpt`, `IP_idle_sculpt_end`, `IP_idle_sculpt_loop`, `IP_idle_sculpt_start`, `IP_idle_sit_chair`, `IP_idle_sit_ground`, `IP_idle_standing_01`, `IP_idle_standing_02`, `IP_idle_standing_03`, `IP_idle_standing_04`, `IP_idle_standing_05`, `IP_idle_standing_around_fire`, `IP_idle_standing_two_handed`

### Interactions (24)

`IP_Break_Glass`, `IP_Get_in_car_driving_loop`, `IP_look_through_binoculors_end`, `IP_look_through_binoculors_loop`, `IP_look_through_binoculors_start`, `IP_make_a_sign`, `IP_Pull_an_object_with_one_hand_end`†, `IP_Pull_an_object_with_one_hand_loop`†, `IP_Pull_an_object_with_one_hand_start`†, `IP_Pull_an_object_with_two_hands_end`†, `IP_Pull_an_object_with_two_hands_loop`†, `IP_Pull_an_object_with_two_hands_start`†, `IP_Push_an_object_with_two_hands_end`†, `IP_Push_an_object_with_two_hands_loop`†, `IP_Push_an_object_with_two_hands_start`†, `IP_push_object_with_shoulder_end`†, `IP_push_object_with_shoulder_loop`†, `IP_push_object_with_shoulder_start`†, `IP_Ride_a_motorbike_end`†, `IP_Ride_a_motorbike_end_01`†, `IP_Ride_a_motorbike_loop`, `IP_Ride_a_motorbike_start_01`†, `IP_Ride_a_motorbike_start_02`†, `IP_search_for_clue`

### Locomotion/Charged (22) — 짐 들고 이동

`IP_Charged_Idle`, `IP_Charged_Turn_In_Place_180_Left`†, `IP_Charged_Turn_In_Place_180_Right`†, `IP_Charged_Turn_In_Place_90_Left`†, `IP_Charged_Turn_In_Place_90_Right`†, `IP_Jog_Charged_Back_Left`†, `IP_Jog_Charged_Back_Right`†, `IP_Jog_Charged_Front_Left`†, `IP_Jog_Charged_Front_Right`†, `IP_Jog_Charged_Left`†, `IP_Jog_Charged_Loop_Back`†, `IP_Jog_Charged_Loop_Front`†, `IP_Jog_Charged_Right`†, `IP_Walk_Charged_Back_Left`†, `IP_Walk_Charged_Back_Right`†, `IP_Walk_Charged_Front_Left`†, `IP_Walk_Charged_Front_Right`†, `IP_Walk_Charged_Left`†, `IP_Walk_Charged_Loop_Back`†, `IP_Walk_Charged_Loop_Front`†, `IP_Walk_Charged_Right`†, `IP_walk_charged_trunk_front_loop`

### Locomotion/Cold (24) — 추위

`IP_Cold_Idle`, `IP_Cold_Idle_Part_01`, `IP_Cold_Idle_Part_02`, `IP_Cold_Idle_Part_03`, `IP_Cold_Jog_Back_Left`†, `IP_Cold_Jog_Back_Loop`†, `IP_Cold_Jog_Back_Right`†, `IP_Cold_Jog_Front_Left`†, `IP_Cold_Jog_Front_Loop`†, `IP_Cold_Jog_Front_Right`†, `IP_Cold_Jog_Left`†, `IP_Cold_Jog_Right`†, `IP_Cold_Turn_In_Place_180_Left`†, `IP_Cold_Turn_In_Place_180_Right`†, `IP_Cold_Turn_In_Place_90_Left`†, `IP_Cold_Turn_In_Place_90_Right`†, `IP_Cold_Walk_Back_Left`†, `IP_Cold_Walk_Back_Right`†, `IP_Cold_Walk_Front_Left`†, `IP_Cold_Walk_Front_Right`†, `IP_Cold_Walk_Left`†, `IP_Cold_Walk_Loop_Back`†, `IP_Cold_Walk_Loop_Front`†, `IP_Cold_Walk_Right`†

### Locomotion/Hurt (21) — 부상

`IP_Hurt_Idle`, `IP_Hurt_Turn_In_Place_90_Left`†, `IP_Hurt_Turn_In_Place_90_Right`, `IP_Jog_Hurt_Back_Left`†, `IP_Jog_Hurt_Back_Loop`†, `IP_Jog_Hurt_Back_Right`†, `IP_Jog_Hurt_Front_Left`†, `IP_Jog_Hurt_Front_Loop`†, `IP_Jog_Hurt_Front_Right`†, `IP_Jog_Hurt_Left`†, `IP_Jog_Hurt_Right`†, `IP_Turn_In_Place_180_Left`†, `IP_Turn_In_Place_180_Right`†, `IP_Walk_Hurt_Back_Left`†, `IP_Walk_Hurt_Back_Loop`†, `IP_Walk_Hurt_Back_Right`†, `IP_Walk_Hurt_Front_Left`†, `IP_Walk_Hurt_Front_Loop`†, `IP_Walk_Hurt_Front_Right`†, `IP_Walk_Hurt_Left`†, `IP_Walk_Hurt_Right`†

### Locomotion/Normal/Crouching (26) — 앉아 걷기

`IP_Crouch_Idle`, `IP_Crouch_Transition_Idle_Locomotion_to_Idle`, `IP_Crouch_Turn_In_Place_Left`†, `IP_Crouch_Turn_In_Place_Right`†, `IP_Jog_Crouch_Back_Left`†, `IP_Jog_Crouch_Back_Loop`†, `IP_Jog_Crouch_Back_Right`†, `IP_Jog_Crouch_Front_Left`†, `IP_Jog_Crouch_Front_Loop`†, `IP_Jog_Crouch_Front_Right`†, `IP_Jog_Crouch_Left`†, `IP_Jog_Crouch_Right`†, `IP_Walk_Crouch_Back_Left`†, `IP_Walk_Crouch_Back_Loop`†, `IP_Walk_Crouch_Back_Right`†, `IP_Walk_Crouch_End`†, `IP_Walk_Crouch_Front_Left`†, `IP_Walk_Crouch_Front_Loop`†, `IP_Walk_Crouch_Front_Right`†, `IP_Walk_Crouch_Left`†, `IP_Walk_Crouch_Right`†, `IP_Walk_Crouch_Start`†, `IP_Walk_Crouch_Turn_Left_180`†, `IP_Walk_Crouch_Turn_Left_90`†, `IP_Walk_Crouch_Turn_Right_180`†, `IP_Walk_Crouch_Turn_Right_90`†

### Locomotion/Normal/Standing (30) — 기본 이동

`IP_Jog_Back`†, `IP_Jog_Front`†, `IP_Jog_Strafe_Left`†, `IP_Jog_Strafe_Left_Back`†, `IP_Jog_Strafe_Left_Front`†, `IP_Jog_Strafe_Right`†, `IP_Jog_Strafe_Right_Back`†, `IP_Jog_Strafe_Right_Front`†, `IP_Jog_Turn_Left_180`†, `IP_Jog_Turn_Left_90`†, `IP_Jog_Turn_Right_180`†, `IP_Jog_Turn_Right_90`†, `IP_Sprint`†, `IP_Turn_In_Place_Left_180`†, `IP_Turn_In_Place_Right_180`†, `IP_Walk_Back_Loop`†, `IP_Walk_End`†, `IP_Walk_Front_Loop`†, `IP_Walk_Start`†, `IP_Walk_Strafe_Left`†, `IP_Walk_Strafe_Left_Back`†, `IP_Walk_Strafe_Left_Front`†, `IP_Walk_Strafe_Right`†, `IP_Walk_Strafe_Right_Back`†, `IP_Walk_Strafe_Right_Front`†, `IP_Walk_Turn_Left_180`†, `IP_Walk_Turn_Left_90`†, `IP_Walk_Turn_Right_180`†, `IP_Walk_Turn_Right_90`†, `NewAnimMontage`

### Loot (15)

`IP_Break_in_chest`†, `IP_loot_body_looted`, `IP_loot_body_looted_death_pose_01`, `IP_loot_body_looted_death_pose_02`, `IP_loot_holding_body`†, `IP_loot_standing`†, `IP_open_closet_down_and_pick_up_object_end`, `IP_open_closet_down_loop`, `IP_open_closet_down_start`, `IP_open_closet_up_and_take_object_end`, `IP_open_closet_up_loop`, `IP_open_closet_up_start`, `IP_open_drawer_and_pick_up_object_end`, `IP_open_drawer_loop`, `IP_open_drawer_start`

### Pickaxe (1)

`IP_Pick_axe_hit_01`

### Repair (6)

`IP_Repair_on_wall_end`, `IP_Repair_on_wall_loop`, `IP_Repair_on_wall_start`, `IP_Repair_on_workbench_end`, `IP_Repair_on_workbench_loop`, `IP_Repair_on_workbench_start`

### Saw (6)

`IP_idle_saw_crouch_end`, `IP_idle_saw_crouch_loop`, `IP_idle_saw_crouch_start`, `IP_idle_saw_standing_end`, `IP_idle_saw_standing_loop`, `IP_idle_saw_standing_start`

### Sleep (10)

`IP_enter_tent`†, `IP_exit_tent`†, `IP_sleep_bed_end`†, `IP_sleep_bed_loop`, `IP_sleep_bed_start`†, `IP_sleep_ground_end_01`, `IP_sleep_ground_end_02`, `IP_sleep_ground_loop`, `IP_sleep_ground_start_01`, `IP_sleep_ground_start_02`

### Sow (1)

`IP_Sow_01`

### Throw (1)

`IP_throw_01`†

### Torch (5)

`IP_creeped_out_long_torch_01`†, `IP_creeped_out_torch_01`†, `IP_Idle_torch_01`, `IP_Look_around_torch_01`, `IP_turn_on_torch_01`

### Transitions (23)

`IP_crouched_one_hand_handed_down_take_out_crouch_down`, `IP_crouched_to_crouched_one_hand_handed_down`, `IP_crouched_to_crouched_one_hand_handed_down_02`, `IP_crouched_to_crouched_one_hand_handed_up`, `IP_crouched_to_crouched_one_hand_handed_up_reversed`, `IP_crouched_to_crouched_two_hand_handed_down`, `IP_crouched_to_crouched_two_hand_handed_down_2`, `IP_crouched_to_crouched_two_hand_handed_down_reversed`, `IP_crouched_to_crouched_two_hands_handed_up`, `IP_crouched_to_crouched_two_hands_handed_up_reversed`, `IP_sit_chair_to_standed`†, `IP_sitting_on_floor_to_standing`, `IP_standed_crouched_fire`, `IP_standed_to_sit_chair_01`†, `IP_standed_to_sit_chair_02`†, `IP_standed_to_standed_one_hand_handed_down`, `IP_standed_to_standed_one_hand_handed_down_reversed`, `IP_standed_to_standed_one_hand_handed_up`, `IP_standed_to_standed_two_hands_handed_down`, `IP_standed_to_standed_two_hands_handed_down_reversed`, `IP_standed_to_standed_two_hands_handed_up`, `IP_standed_to_standed_two_hands_handed_up_reversed`, `IP_standing_to_sitting_on_floor`

RM 전용(IP 버전 없음): `RM_Get_in_car_start`, `RM_Get_in_car_end`, `RM_Paddle_Start`, `RM_Small_Boat_Start`, `RM_Small_Boat_End`, `RM_Ride_a_motorbike_all_parts`
