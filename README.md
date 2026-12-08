# ProjectCE

> 3D 멀티플레이 게임 (Unity 6 · URP · Mirror · MariaDB)
>
> 한 줄 소개: _(게임 컨셉이 정해지면 적어 주세요)_

- 기간: 2026-12-01 ~ 2027-02-13 (마감)

- Unity **`6000.3.29f1`** (URP 17.3, 3D) — 팀원 모두 같은 버전을 사용합니다.
- 기본 브랜치는 `dev`입니다. `main`과 `dev`에는 직접 푸시하지 않습니다.

## 시작하기

```bash
git clone https://github.com/jin980809/Project_CE.git
cd Project_CE
git switch dev
```
Unity Hub > Add > 이 폴더 선택 > 위 버전으로 열기

## 문서

| 문서 | 내용 |
| --- | --- |
| [AGENTS.md](AGENTS.md) | **작업 규칙** (브랜치, 커밋, PR, 씬 작업). 사람과 AI 공통 |
| [Assets/_Project/README.md](Assets/_Project/README.md) | 기능별 폴더 구조, asmdef, 네이밍, 에셋 규칙 |
| [docs/GDD.md](docs/GDD.md) | 게임 기획서 |
| [docs/ROADMAP.md](docs/ROADMAP.md) | 마일스톤, 일정 |
| [docs/GITHUB_SETUP.md](docs/GITHUB_SETUP.md) | 저장소 설정, 라벨, 보드, (선택) Smart Merge |
| [docs/ui-ux-spec.md](docs/ui-ux-spec.md) | UI/UX 기획서 |

## 기술 스택

| 항목 | 사용 |
| --- | --- |
| 엔진 | Unity 6000.3.29f1, URP 17.3 |
| 입력 | Input System |
| 네트워크 | Mirror 96.11.6 (`Assets/Plugins/Mirror/`) |
| 서버 | AWS EC2 (Windows Server), Mirror 서버 빌드(Windows) |
| DB | MariaDB (`Assets/Plugins/MySql.Data.dll`로 접속, MariaDB는 MySQL 프로토콜 호환) |
| JSON | LitJson |
| 폰트 | Pretendard (`Assets/_Project/Shared/Art/Fonts/Pretendard/`) |

## 팀원

| 이름 | GitHub | 역할 |
| --- | --- | --- |
| 몰랑 | `@jin980809` | 리드 |
| | | |

_(팀원은 각자 첫 PR에서 이 표에 본인을 추가합니다)_
