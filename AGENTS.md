# AGENTS.md — ProjectCE 작업 규칙

> 사람과 AI 도구 모두 이 문서를 따릅니다.
> AI 도구는 작업을 시작하기 전에 이 파일을 먼저 읽습니다. (Claude는 `CLAUDE.md`가 이 파일을 불러옵니다)

## ⛔ 가장 중요한 규칙

1. **`main`과 `dev`는 직접 수정하거나 푸시하지 않습니다.** 반드시 작업 브랜치에서 작업하고 PR로 합칩니다.
2. AI는 사용자가 요청하지 않은 브랜치 머지, 강제 푸시(`--force`), 브랜치 삭제를 하지 않습니다.
3. 씬(`.unity`), 프리팹(`.prefab`), `.asset`, `.meta` 파일은 **텍스트로 직접 편집하지 않습니다.** GUID와 참조가 깨지기 쉽습니다. Unity 에디터에서 수정하거나, 필요하면 에디터 스크립트를 작성합니다.
4. 에셋과 그 `.meta` 파일은 **항상 같은 커밋**에 넣습니다.

---

## 1. 프로젝트 정보

| 항목 | 값 |
| --- | --- |
| Unity | `6000.3.29f1` (URP 17.3, 3D) |
| 네트워크 / DB | Mirror (`Assets/Plugins/Mirror/`) / 로비 API (HTTP, `ProjectCE.Core.Api`). MariaDB는 서버에만 있음 |
| 서버 | 게임은 방장 PC에서 Mirror Host로 실행 / AWS EC2(Ubuntu)는 로비 API(`Server/`, ASP.NET)와 MariaDB만 실행 |
| 기간 | 2026-12-01 ~ 2027-02-13 |
| 에셋 루트 | `Assets/_Project/` 기능별 구조 (구조와 네이밍은 [Assets/_Project/README.md](Assets/_Project/README.md)) |
| 개인 실험 | `Assets/_Sandbox/<이름>/` (다른 사람 폴더 참조 금지) |
| 문서 | `docs/` (기획서, 로드맵, GitHub 설정) |
| Git LFS | 사용 안 함 → 100MB 넘는 파일은 push 불가, 아트 원본은 `/ArtSource/`(git 제외) 또는 공유 드라이브 |

## 2. 브랜치

```
main      ← 출시·제출용. 안정 버전만. dev에서 PR로만 들어옴
 └ dev    ← 개발 통합 브랜치(기본 브랜치). 모든 작업 브랜치는 여기서 따고 여기로 PR
    ├ feature/<설명>   새 기능, 아트·레벨 작업 등 일반 작업
    ├ fix/<설명>       버그 수정
    ├ preview/<설명>   시연·플레이테스트 빌드 준비, 실험적인 시도 미리보기
    └ docs/<설명>      문서만 수정 (선택, feature/로 해도 됨)
main
 └ hotfix/<설명>       제출·출시한 빌드의 긴급 버그 수정 (main에서 따서 main과 dev 둘 다에 반영)
```

| 접두어 | 언제 | 어디서 따서 → 어디로 | 이름 예시 |
| --- | --- | --- | --- |
| `feature/` | 새 기능, 시스템, 아트·레벨·UI 작업 | `dev` → `dev` | `feature/player-move`, `feature/mirror-lobby`, `feature/login-ui`, `feature/stage01-layout`, `feature/db-account-table` |
| `fix/` | `dev`에서 발견한 버그 수정 | `dev` → `dev` | `fix/wall-jump-stuck`, `fix/sync-position-jitter`, `fix/db-connect-timeout` |
| `preview/` | 시연·플레이테스트용 빌드 준비, 결과를 미리 보여 주는 실험 | `dev` → (필요한 것만) `dev` | `preview/playtest-1`, `preview/midterm-demo`, `preview/new-camera-test` |
| `docs/` | 문서만 수정 | `dev` → `dev` | `docs/branch-rules`, `docs/gdd-combat` |
| `hotfix/` | 제출·출시한 빌드의 긴급 수정 | `main` → `main` + `dev` | `hotfix/crash-on-start`, `hotfix/server-login-fail` |

- `<설명>`은 영어 소문자, 단어는 `-`로 연결합니다. 한글, 공백, 대문자는 쓰지 않습니다.
- 무엇을 하는지 알 수 있게 짓습니다: `feature/test`, `fix/bug` 같은 이름은 피합니다.
- 이슈가 있으면 번호를 붙여도 됩니다: `feature/12-player-move`
- `preview/` 브랜치는 시연이 끝나면 지웁니다. 그 안에서 고친 버그나 쓸 만한 변경은 `fix/`·`feature/` PR로 `dev`에 다시 올립니다. 빌드한 커밋에는 태그를 붙입니다: `git tag playtest-1`
- 작업은 항상 최신 `dev`에서 시작합니다.
  ```bash
  git switch dev
  git pull
  git switch -c feature/player-dash
  # ... 작업 & 커밋 ...
  git push -u origin feature/player-dash   # → GitHub에서 dev 대상 PR 생성
  ```
- PR 전에 최신 `dev`를 반영합니다: `git fetch origin` 후 `git merge origin/dev` (혼자 쓰는 브랜치면 `git rebase origin/dev`도 가능)
- 브랜치는 작고 짧게 유지하고, 머지 후 삭제합니다.
- 플레이테스트·시연 빌드는 `dev`(또는 `main`)에서 뽑고, 빌드한 커밋에 태그를 붙입니다: `git tag playtest-1`
- `dev` → `main` 머지는 마일스톤·출시 시점에 팀이 합의해서 PR로 진행합니다.

## 3. 커밋 메시지

형식: **`태그: 한국어 설명`** (태그는 영어 소문자, 콜론 뒤 한 칸)

| 태그 | 언제 | 예시 |
| --- | --- | --- |
| `add` | 새 기능·에셋·파일 추가 | `add: 플레이어 대시 추가` |
| `fix` | 버그 수정 | `fix: 벽 점프 시 끼이는 문제 수정` |
| `update` | 기존 기능·에셋·수치 변경 | `update: 슬라임 이동 속도 조정` |
| `remove` | 삭제 | `remove: 사용하지 않는 테스트 씬 삭제` |
| `refactor` | 동작 변화 없는 코드 정리 | `refactor: 입력 처리 InputManager로 분리` |
| `docs` | 문서 | `docs: 브랜치 규칙 수정` |
| `chore` | 설정, 패키지, 빌드 | `chore: URP 패키지 업데이트` |

- 한 커밋에는 한 가지 의도만 담습니다.
- 관련 이슈가 있으면 본문에 `#12` 또는 `Closes #12`를 적습니다.

## 4. Pull Request

- 모든 변경은 PR로 `dev`에 들어갑니다. **`dev` 대상 PR은 승인 없이 작업자가 직접 머지**합니다. 리뷰가 필요하면 리뷰어를 지정해 요청해도 됩니다.
- 머지 전에 작업자가 직접 PR 템플릿(`.github/pull_request_template.md`) 체크리스트를 채우고, **Unity에서 열고 플레이**해서 Console 에러, Missing Reference, `.meta` 누락이 없는지 확인합니다. 씬·프리팹·UI 변경은 스크린샷이나 영상을 첨부합니다.
- 다른 담당자의 씬·기능 폴더를 수정했다면 머지 전에 그 담당자에게 알립니다.
- `main` 대상 PR(`dev` → `main`, `hotfix/`)은 지금처럼 팀이 합의한 뒤 머지합니다.
- AI 도구로 만든 PR도 반드시 사람이 리뷰하고 사람이 머지합니다.
- 머지 방식은 Squash and merge를 권장합니다.

> 공개 저장소라서 보호 규칙(Ruleset)과 CODEOWNERS 자동 리뷰어 지정을 쓸 수 있습니다. 설정 방법은 [docs/GITHUB_SETUP.md](docs/GITHUB_SETUP.md).
> ⚠️ **공개 저장소이므로 DB 비밀번호, 서버 IP, API 키 같은 비밀 정보를 절대 커밋하지 않습니다.** 접속 정보는 프로젝트 루트의 `Config/`(git 제외)나 환경 변수로 관리합니다. 서버용은 `Config/server.secret.json`, 클라이언트용(로비 API 주소)은 `Config/client.secret.json`이며, 클라이언트용 파일이 없으면 로비 API는 목업으로 동작합니다. `Assets/` 안(특히 `StreamingAssets/`, `Resources/`)에 두면 **빌드에 그대로 포함**되므로 절대 넣지 않습니다. 서버 빌드를 배포할 때는 이 파일을 빌드 폴더 옆에 따로 복사합니다.

## 5. 씬 · 프리팹 작업

- **씬마다 담당자 1명.** 다른 사람이 씬을 수정해야 하면 담당자에게 요청하거나, 팀 채팅에 "○○ 씬 작업 중"을 알린 뒤 작업하고 끝나면 알립니다.
- 씬에는 프리팹을 배치만 하고, 실제 구성과 수치는 **프리팹 안에서** 수정합니다.
- 큰 프리팹은 중첩 프리팹으로 나눕니다.
- 충돌이 나면 텍스트로 고치지 말고 한쪽 버전을 고른 뒤(`git checkout --ours <파일>` 또는 `--theirs`) Unity에서 다시 작업합니다.
- `ProjectSettings/`, `Packages/manifest.json` 변경과 Unity 버전 업그레이드는 팀 합의 후 별도 PR로 진행합니다.

| 씬 | 담당자 |
| --- | --- |
| _(미정)_ | |

기능 폴더(`Assets/_Project/Features/<기능>/`)도 담당자를 1명씩 정합니다.

| 기능 폴더 | 담당자 |
| --- | --- |
| _(미정)_ | |

### 폴더에 파일 넣기

- 파일을 넣을 때 그 폴더에 **같은 종류(역할)의 하위 폴더가 없으면 새 폴더를 만들어** 넣습니다. 폴더 루트에 파일을 흩어 두지 않습니다.
  - 예: `Inventory/Scripts/`에 가방 창 UI 스크립트를 추가 → `Inventory/Scripts/UI/`에, 새 역할(예: 상점)이면 `Inventory/Scripts/Shop/`을 만들어서
  - 예: 새 기능이면 `Features/<기능>/`, 새 데이터 종류면 `Data/<기능>/`, 새 에디터 도구면 `Editor/<기능>/`
- 폴더 이름은 영어 PascalCase, 역할이 드러나게 짓습니다 (`Misc/`, `Etc/`, `New Folder/` 금지).
- 새 폴더의 `.meta`는 Unity가 만든 것을 파일과 **같은 커밋**에 넣습니다.
- 하위 폴더를 나눠도 네임스페이스는 기능 단위(`ProjectCE.Features.Inventory`)로 유지합니다.

## 6. 코드 스타일 (요약)

- 네임스페이스는 기능 폴더를 따라감 (예: `ProjectCE.Core`, `ProjectCE.Features.Player`). `Scripts/` 아래 하위 폴더는 네임스페이스에 넣지 않음
- 기능(`Features/` 하위)끼리 직접 참조하지 말고 Core·Shared의 이벤트·인터페이스로 연결
- asmdef 의존 방향: Shared ← Core ← Features. 에디터 스크립트는 `Assets/_Project/Editor/`에만
- 파일 1개 = public 클래스 1개, **파일명 = 클래스명**
- 인스펙터 노출은 `[SerializeField] private` + `_camelCase`, 프로퍼티·메서드는 PascalCase
- `Update`에서 `GetComponent`, `Find`, 매 프레임 할당 지양
- 주석은 "왜"를 한국어로

## 7. AI 작업 시 추가 규칙

- 사람과 같은 브랜치 규칙(2장의 접두어)을 따르고, `dev`, `main`에서 직접 작업하지 않습니다.
- `.meta` 파일은 직접 만들지 않습니다. Unity가 생성합니다.
- `Library/`, `Temp/`, `Logs/`, `UserSettings/`, `Builds/`는 읽거나 수정하지 않습니다.
- `ProjectSettings/`, `Packages/`, `Assets/Plugins/`, 다른 사람의 `Assets/_Sandbox/` 폴더는 사용자 확인 없이 수정하지 않습니다.
- Unity 에디터 없이 확인할 수 없는 부분은 PR에 "Unity에서 확인 필요"라고 적습니다.
- 문서·커밋 설명은 한국어로 씁니다.
- DB 접속 정보, 비밀번호, 토큰을 코드나 문서에 쓰지 않습니다. (공개 저장소)
- `Server/`의 DB 마이그레이션·배포 설정(`Server/deploy/`)은 사용자 확인 없이 수정하지 않습니다.

## 8. 네트워크 · 서버 메모

- 네트워크 동기화 코드는 `NetworkBehaviour`를 상속하고, 서버 전용 로직은 `[Server]`, 클라이언트 전용은 `[Client]`로 구분합니다.
- 네트워크로 생성하는 프리팹은 `NetworkIdentity`를 붙이고 NetworkManager의 Registered Spawnable Prefabs에 등록합니다.
- Mirror 자체 코드(`Assets/Plugins/Mirror/`)는 수정하지 않습니다. 버전 업데이트는 팀 합의 후 별도 PR로 합니다.
- 게임(인게임)은 방장 PC가 Mirror Host로 실행합니다. EC2에서는 Unity 서버를 돌리지 않습니다.
- Unity에서 서버(로그인, 방 목록, 월드, 클라우드 저장 등)를 부를 때는 `LobbyApi.Current`(`Assets/_Project/Core/Scripts/Api/`)만 사용합니다. `UnityWebRequest`로 서버 주소를 직접 부르지 않습니다.
- Unity 코드는 DB에 직접 접속하지 않습니다. DB는 로비 API(`Server/`)만 접근하며, 클라이언트 빌드에 DB 접속 정보가 들어가지 않게 합니다.
- EC2와 `Server/` 폴더는 백엔드 담당이 관리합니다. 새 API가 필요하면 백엔드 담당에게 요청합니다. 자세한 내용은 [Server/README.md](Server/README.md).
- EC2 보안 그룹은 SSH(22, 관리자 IP만)와 로비 API(5000)만 엽니다. MariaDB 포트(3306)는 외부에 열지 않습니다.
- EC2 접속 정보(IP, 키 파일 .pem)와 `Config/*.secret.json`은 저장소에 올리지 않습니다.
