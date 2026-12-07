# GitHub 저장소 설정 가이드

> 저장소를 만드는 사람(리드)이 한 번 따라 하는 문서입니다.
> 요금제·한도는 자주 바뀌니 실제 적용 전 [GitHub 요금제 페이지](https://github.com/pricing)와 Billing 설정에서 다시 확인하세요. _(문서 작성: 2026-12)_

## 1. 플랜별 제한 사항 (꼭 읽기)

| 기능 | 공개 저장소 (Free) | 비공개 저장소 (Free) | 비공개 (Pro / Team 등 유료) |
| --- | :---: | :---: | :---: |
| Issues, PR, Projects 보드, 라벨, 템플릿 | ✅ | ✅ | ✅ |
| **Branch protection / Rulesets** (main·dev 직접 push 금지, 승인 필수 등) | ✅ | ❌ **강제 불가** | ✅ |
| **CODEOWNERS** (자동 리뷰어 지정 / 필수 리뷰) | ✅ | ❌ **동작 안 함** | ✅ |
| Draft PR | ✅ | ❌ | ✅ |

**비공개 + 무료 플랜이었다면** _(참고용, 우리는 공개 저장소)_:
- `main`·`dev` 보호와 "승인 1명 필수"는 **기술적으로 막을 수 없고 팀 약속으로만** 지켜집니다.
- CODEOWNERS 파일은 담당자 문서 역할만 합니다. 리뷰어는 PR에서 직접 지정하세요.
- Draft PR 대신 PR 제목 앞에 `[WIP]`를 붙여 "아직 리뷰하지 마세요"를 표시합니다.
- 대안: 저장소를 공개로 두기, 저장소 소유자 계정만 GitHub Pro로 올리기(개인 저장소), 또는 Organization + Team 플랜.

**용량 주의 (LFS 미사용):** GitHub는 100MB를 넘는 파일의 push를 거부하고, 50MB 이상이면 경고합니다. 이미지·사운드를 수정할 때마다 전체 파일이 히스토리에 쌓이므로 저장소가 점점 커집니다.
원본 작업 파일(.psd, .blend)은 저장소 밖(공유 드라이브)에 두고, 저장소가 너무 커지면 그때 Git LFS 도입을 다시 검토하세요.

> - **결정: 공개 저장소 + Free** (`jin980809/Project_CE`). Branch protection(Ruleset), CODEOWNERS, Draft PR 모두 사용할 수 있습니다.
> - ⚠️ 공개 저장소는 누구나 코드를 볼 수 있습니다. DB 비밀번호·서버 주소·키는 절대 커밋하지 마세요. 실수로 올렸다면 커밋을 지우는 것으로는 부족하고 **비밀번호 자체를 바꿔야** 합니다.

## 2. 저장소 생성 순서

1. GitHub에서 새 저장소 생성 (README, .gitignore 자동 생성은 **체크하지 않기** — 이 템플릿 파일을 사용)
2. 로컬에서 이 템플릿 파일들을 Unity 프로젝트 루트에 복사
3. 첫 커밋 (`.gitattributes`, `.gitignore`를 가장 먼저 커밋)
   ```bash
   git init -b main
   git add .gitattributes .gitignore
   git commit -m "chore: git 설정 추가"
   git add .
   git commit -m "chore: Unity 프로젝트 초기 세팅"
   git remote add origin https://github.com/jin980809/Project_CE.git
   git push -u origin main
   git switch -c dev
   git push -u origin dev
   ```
4. `git status`로 `Library/` 등이 올라가지 않았는지 확인
5. Settings > General > **Default branch를 `dev`로 변경** (PR 기본 대상이 dev가 되도록)
6. Settings > Collaborators (또는 Organization 팀)에서 팀원 초대

## 3. 라벨

`.github/labels.yml`에 제안 목록이 있습니다. 구성은 다음과 같습니다.

| 그룹 | 라벨 | 사용법 |
| --- | --- | --- |
| 종류 | `type: bug` `feature` `art` `level` `refactor` `docs` `chore` | 이슈마다 1개 (템플릿이 자동으로 붙임) |
| 영역 | `area: gameplay` `ui` `audio` `level` `system` | 여러 개 가능 |
| 우선순위 | `P0` `P1` `P2` | 주간 회의에서 지정 |
| 상태 | `status: triage` `blocked` `needs-design` | 보드 컬럼으로 표현 안 되는 상태만 |
| 기타 | `scene-conflict` `good first issue` `wontfix` `duplicate` | |

일괄 생성 예시 (gh CLI, 저장소 폴더에서):
```bash
gh label create "type: bug" --color d73a4a --description "잘못된 동작" --force
# ... labels.yml 의 항목마다 반복
```

## 4. Projects 보드 (제안)

Projects > New project > **Board** 템플릿

| 컬럼 | 의미 |
| --- | --- |
| 📥 Backlog | 등록됐지만 아직 일정 미정 |
| 📋 Todo | 이번 스프린트에 할 일 |
| 🔨 In Progress | 작업 중 (담당자 지정 필수) |
| 👀 Review | PR 열림, 리뷰 대기 |
| ✅ Done | 머지 완료 |

추천 설정:
- 커스텀 필드: `Milestone`, `Priority`(P0~P2), `Estimate`(1/2/3/5)
- Workflows: "Item added → Backlog", "PR merged → Done", "Issue closed → Done" 켜기
- 저장소 Settings에서 이슈 생성 시 자동으로 프로젝트에 추가되게 설정(Auto-add)

## 5. 저장소 설정 체크리스트

Settings > General
- [ ] Pull Requests: **Allow squash merging만** 켜기 (merge commit, rebase merge 끄기)
- [ ] **Automatically delete head branches** 켜기
- [ ] Always suggest updating pull request branches 켜기

Settings > Rules > Rulesets (공개 저장소라 사용 가능)
- [ ] `main`, `dev` 대상 Ruleset 생성
  - Restrict deletions, Block force pushes
  - Require a pull request before merging → Required approvals: **0** (`dev`는 작업자가 승인 없이 직접 머지)
  - (선택) `main`에만 Required approvals 1 이상
  - (선택) Require conversation resolution before merging

Settings > General > Features
- [ ] Issues 켜기, Wiki는 끄기 (문서는 `docs/`에서 관리)

## 6. 팀원 온보딩 체크리스트

새 팀원이 들어오면 아래를 순서대로:
- [ ] Unity Hub에서 README에 적힌 **정확한 버전** 설치
- [ ] Git 설치
- [ ] `dev` 브랜치로 전환 후 [AGENTS.md](../AGENTS.md) 읽기
- [ ] README의 팀원 표, AGENTS.md의 씬 담당 표, CODEOWNERS에 본인 추가 (첫 PR로!)

## 7. (선택) Smart Merge 드라이버 등록

`.gitattributes`에는 씬·프리팹 등에 `merge=unityyamlmerge` 속성만 붙어 있습니다.
**등록하지 않아도 아무 문제 없이 일반 Git 병합으로 동작**하고, 원하는 사람만 자기 PC에 등록하면 Unity가 제공하는 UnityYAMLMerge로 병합합니다.

등록하려면 저장소 폴더에서 (Windows, Unity Hub 기본 설치 경로 기준):
```bash
git config merge.unityyamlmerge.name "Unity SmartMerge"
git config merge.unityyamlmerge.driver "'C:/Program Files/Unity/Hub/Editor/6000.3.29f1/Editor/Data/Tools/UnityYAMLMerge.exe' merge -h -p --force %O %B %A %A"
git config merge.unityyamlmerge.recursive binary
```
macOS 경로: `/Applications/Unity/Hub/Editor/6000.3.29f1/Unity.app/Contents/Tools/UnityYAMLMerge`

등록해도 같은 오브젝트를 둘이 고치면 충돌은 여전히 납니다. 씬 담당자 규칙(AGENTS.md 5장)은 그대로 지켜 주세요.
