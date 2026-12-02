# Project_CE

Unity **6000.2.8f1**, 내장 렌더 파이프라인, 예전 Input Manager.

## 들어 있는 것 (RabbitIsland 테스트베드에서 이식, 2026-12-02)

사냥·요리 시스템 1차 버전입니다. 자세한 조작, 수치, 실행 순서는 [AGENTS.md](AGENTS.md)를 보세요.

| 시스템 | 파일 |
|---|---|
| 게임 흐름(이동, 화살, 줍기, 손질 순서) | `Assets/Scripts/IslandField.cs` |
| 활·화살, 상체·팔 IK, 활 메기(Q) | `Assets/Scripts/Archer.cs` |
| 허리띠(매달기) | `Assets/Scripts/Belt.cs` |
| 토끼·쥐 랙돌 | `Assets/Scripts/Ragdoll.cs`, `RatRagdoll.cs` |
| 쥐 / 다람쥐·새 | `Assets/Scripts/FieldRat.cs`, `TreeCritters.cs`, `CritterTree.cs` |
| 손질·인벤토리·모닥불 | `Assets/Scripts/Camp.cs` |
| 카메라(교체 가능하게 분리) | `Assets/Scripts/FollowCamera.cs` |
| 지면·장애물 판정, 위치 표시 | `Assets/Scripts/HuntWorld.cs`, `HuntSpot.cs` |
| 무릎 꿇기 다리 IK, 애니메이션 믹서 | `Assets/Scripts/Legs.cs`, `FieldMotion.cs` |
| 생존자(A_male_nobag 기반), 토끼, 쥐 모델 | `Assets/Resources/Models`, `Assets/Resources/Textures` |

## 테스트용 섬

`Assets/Scenes/Island.unity`와 `Assets/Resources/Models/Island.fbx`는 **시스템을 바로 확인하기 위한 테스트 레벨**입니다.
실제 레벨을 만들면 지워도 됩니다. 새 레벨로 옮기는 방법은 AGENTS.md 4장 "다른 레벨로 옮기기"에 있습니다.

## 주의

- 코드가 `Resources.Load`로 이름을 찾습니다. `Assets/Resources` 안의 파일 이름과 경로를 바꾸지 마세요.
- 물리 레이어 28(지면), 29(장애물), 30(허리띠)을 코드가 씁니다. 다른 용도로 쓰지 마세요.
- AGENTS.md의 `../../work` 경로(Blender 생성 스크립트, 백업)는 원작업자 PC에만 있습니다.
