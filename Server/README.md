# Server — CAST EMBER 로비 API

EC2(Ubuntu)에서 실행하는 백엔드입니다. 로그인, 로비, 방 등록, 매칭, 수치표 배포, 섬 클라우드 백업을 맡습니다.
인게임 동기화는 방장 PC(Mirror 호스트)가 맡으므로, 이 서버는 Unity를 실행하지 않습니다.

## 구성

| 경로 | 내용 |
| --- | --- |
| `src/CastEmber.Lobby.Api/` | ASP.NET Core 로비 API (.NET 10) |
| `src/CastEmber.SheetTables/` | Unity와 같이 쓰는 기획 시트 검사 코드 (원본은 `Assets/_Project/Shared/Scripts/Tables`) |
| `tests/CastEmber.Lobby.Api.Tests/` | xUnit 통합 테스트 |
| `CastEmber.Server.slnx` | 솔루션 |

## 로컬 실행

.NET SDK 10이 필요합니다.

로컬 MariaDB에 개발 DB(`cast_ember_dev`)와 테스트 DB(`cast_ember_test`)가 필요합니다. 연결 문자열은 아래 "설정과 비밀 값" 참고.

```bash
cd Server
dotnet run --project src/CastEmber.Lobby.Api -- migrate   # 테이블 생성·변경 (새 마이그레이션이 생길 때마다)
dotnet run --project src/CastEmber.Lobby.Api
# 브라우저에서 http://localhost:5000/scalar → API 문서와 호출 화면
```

```bash
dotnet test   # 테스트 DB를 매번 비우고 시작한다 (이름이 _test로 끝나는 DB만)
```

### DB 테이블 바꾸기

`src/CastEmber.Lobby.Api/Infrastructure/Database/Migrations/`에 `NNNN_설명.sql`을 **새로 추가**합니다.
이미 배포한 파일은 고치지 않습니다. 서버는 적용한 번호를 `schema_migrations`에 기록하고 다시 실행하지 않습니다.

## 설정과 비밀 값

- 공개 설정은 `appsettings.json`에 둡니다. 닉네임 길이처럼 기획이 바꿀 수 있는 값은 `"Account"` 구역 (`AccountOptions.cs` 참고).
- 연결 문자열 이름: `Main`(API), `Migrator`(테이블 생성, 없으면 Main 사용), `Test`(테스트, 로컬만)
- DB 비밀번호 같은 비밀 값은 **저장소에 넣지 않고** `server.secret.json` 파일에 둡니다 (`.gitignore`가 `*.secret.json`을 제외).
  - 로컬: 저장소 루트의 `Config/server.secret.json` (실행 설정 `launchSettings.json`이 `CE_SECRETS_FILE`로 지정)
  - EC2: 배포 폴더 안의 `server.secret.json`, 또는 환경 변수 `CE_SECRETS_FILE`로 경로 지정
- 환경 변수로도 같은 값을 덮어쓸 수 있습니다. 예: `ConnectionStrings__Main`

## EC2 배포

서버 쪽 구성: 실행 파일 `/opt/ce/api`, 서비스 `ce-api`(계정 `ce`), 비밀 파일 `/etc/ce/server.secret.json`, 월드 저장 파일 `/var/lib/ce/saves`.

> `ce-api.service`를 바꾸면(예: 12/04 월드 저장 폴더 추가) 아래 "처음 한 번"의 `scp` → `cp` → `daemon-reload`를 다시 하고 배포합니다. `deploy.ps1`은 서비스 파일을 올리지 않습니다.

처음 한 번 (서버에 서비스 등록):

```powershell
scp -i <pem 경로> Server/deploy/ce-api.service ubuntu@<탄력적 IP>:/tmp/
```

```bash
sudo apt install -y rsync
sudo cp /tmp/ce-api.service /etc/systemd/system/
sudo systemctl daemon-reload
sudo systemctl enable ce-api
```

배포할 때마다 (PC, 저장소 루트에서):

```powershell
powershell -ExecutionPolicy Bypass -File Server/deploy/deploy.ps1 -HostName <탄력적 IP> -KeyPath <pem 경로>
```

빌드 → 업로드 → DB 마이그레이션 → 교체 → 재시작 → `/health` 확인까지 한 번에 합니다. 로그는 서버에서 `journalctl -u ce-api -f`.
마이그레이션은 MariaDB root(unix_socket 인증, `sudo`)로 실행하므로 API 계정 `ce_app`에는 읽기·쓰기 권한만 둡니다.

## API

자세한 요청·응답 형식은 서버의 `/scalar` (OpenAPI 원본: `/openapi/v1.json`).
실패 응답은 모두 `{ "code": "...", "message": "..." }`이고, 클라이언트는 `code`로 분기합니다 (`Infrastructure/Errors/ErrorCodes.cs`).
🔒 표시는 `Authorization: Bearer <로그인 토큰>` 헤더가 필요합니다.

| 메서드 | 경로 | 설명 |
| --- | --- | --- |
| GET | `/health` | 서버 상태, 버전, 서버 시각 |
| POST | `/api/v1/auth/register` | 가입. 복구 코드는 이때 한 번만 받음 |
| POST | `/api/v1/auth/login` | 로그인. 같은 계정의 이전 로그인은 끊김 (`SESSION_REPLACED`) |
| POST | `/api/v1/auth/reset-password` | 아이디 + 복구 코드로 비밀번호 재설정. 새 복구 코드 발급 |
| GET 🔒 | `/api/v1/me` | 내 정보 (`nickname`이 null이면 닉네임 설정 필요) |
| GET 🔒 | `/api/v1/me/nickname/check?nickname=` | 닉네임 사용 가능 여부. 쓸 수 없어도 200 + `available: false`, `reason` |
| PUT 🔒 | `/api/v1/me/nickname` | 닉네임 설정·변경 (2글자 이상, 너비 16 이하: 한글 2, 영문·숫자 1) |
| PUT 🔒 | `/api/v1/me/appearance` | 외형 JSON 저장 |
| POST 🔒 | `/api/v1/me/logout` | 로그아웃 |
| POST 🔒 | `/api/v1/me/delete` | 계정 삭제 (비밀번호 재확인) |
| GET 🔒 | `/api/v1/rooms` | 열린 방 목록 (인원, 버틴 일수, 잠금 여부, 방장 닉네임, 진행 중 여부). 인원이 다 찬 방은 빠짐 |
| POST 🔒 | `/api/v1/rooms` | 방 만들기 (방장, Mirror `StartHost` 뒤). 닉네임 필요. 같은 공유기 IP(`address`)와 인터넷 주소(`onlineAddress`, 선택)를 같이 올림 |
| POST 🔒 | `/api/v1/rooms/{roomId}/join` | 참가. 비밀번호가 맞으면 방장 IP(`address`)·인터넷 주소(`onlineAddress`, `eos:`+EOS ID, 없으면 null)·포트·참가표(30분)·섬 시드(`seed`, 월드 없는 방은 0)를 받음. 내 PC가 EOS를 쓸 수 있으면 인터넷 주소로 접속 → `StartClient`, 접속할 때 참가표를 방장에게 냄 |
| POST 🔒 | `/api/v1/rooms/{roomId}/return` | 섬에서 끊긴 참가자가 돌아가기. `state`가 `closed`(방장이 닫음)·`host_lost`(방장 소식 끊김)·`waiting`(방장이 다시 열었지만 출발 전)·`ready`(주소와 참가표를 같이 받음). 그 방에서 놀던 사람만 쓸 수 있고 비밀번호는 다시 묻지 않음. 방장이 게임을 다시 켜서 만든 새 방까지 이어 줌 |
| POST 🔒 | `/api/v1/rooms/{roomId}/tickets/verify` | 참가표 확인 (방장). 주인의 계정 번호·닉네임을 받고 월드 참여 기록을 남김. 참가표는 서버 메모리에만 있어 재시작하면 다시 참가해야 함 |
| POST 🔒 | `/api/v1/rooms/{roomId}/heartbeat` | 방장이 주기적으로 인원·버틴 일수·출발 여부 갱신. 끊기면 목록에서 빠짐 |
| POST 🔒 | `/api/v1/rooms/{roomId}/close` | 방 닫기 (방장) |
| GET 🔒 | `/api/v1/worlds` | 내 월드 목록 (최대 3개). 섬 시드·생성기 버전, 탈출 여부(`escaped`), 칸별 저장 번호·크기·SHA-256·버틴 일수 |
| POST 🔒 | `/api/v1/worlds` | 월드 만들기 (섬 시드는 서버가 정함) |
| DELETE 🔒 | `/api/v1/worlds/{worldId}` | 월드 삭제 (클라우드 저장본도 삭제, 열린 방은 닫힘) |
| PUT 🔒 | `/api/v1/worlds/{worldId}/saves/{slot}` | 저장본 올리기 (`slot` = `latest` 또는 `morning`). 본문 = gzip 파일, 헤더 `X-Save-Index`, `X-Days-Survived`, `X-Gen-Version`(섬 생성기 버전), 탈출한 섬이면 `X-Escaped: true` |
| GET 🔒 | `/api/v1/worlds/{worldId}/saves/{slot}` | 저장본 받기. 헤더 `X-Save-Index`, `X-Days-Survived`, `X-Save-Sha256` |
| GET | `/tables` | 기획 수치표 업로드 페이지 (브라우저) |
| POST | `/api/v1/tables/current` | 이 빌드가 읽을 수 있는 가장 새 표. 없으면 204 |
| GET | `/api/v1/tables/versions/{version}` | 번호로 표 받기 (참가자가 방장과 같은 표를 쓸 때) |
| 🔒 기획자 | `/api/v1/tables/admin/...` | 엑셀 올리기·검사, 비교, 배포·되돌리기, 원본 받기 |

방 설정(최대 인원 6, 하트비트 주기 10초, 끊김 판단 30초, 지난 방 기록 보관 7일 등)은 `appsettings.json`의 `"Room"` 구역에서 바꿉니다 (`Rooms/RoomOptions.cs`).
닫히거나 방장이 사라진 지 7일이 지난 방 기록은 서버가 하루에 한 번 지웁니다 (`Infrastructure/DailyCleanup.cs`). 월드와 저장본은 지우지 않습니다.
같은 때에 끝난 지 7일이 지난 로그인 기록(`Account:SessionKeepDays`)과 24시간이 지난 올리다 만 저장 파일(`World:AbandonedUploadHours`)도 지웁니다.
방을 만들 때 `worldId`를 넣으면 그 월드의 참여 기록이 남고, 방 목록의 `joined`·`lastPlayedAt`이 채워집니다. (지금은 비워도 됨: 임시 로비용)

기획 수치표 배포:

- 기획자는 브라우저에서 `/tables`를 열어 게임 계정으로 로그인하고 엑셀(.xlsx, 또는 드라이브에서 받은 .zip)을 올립니다. 검사 → 비교 → 배포 순서이고, 배포 전에는 게임에 나가지 않습니다.
- 올릴 수 있는 계정은 `server.secret.json`에 **계정 번호**로 적고 서버를 재시작합니다. 번호는 그 계정으로 `/tables`에 로그인하면 보입니다.
  `"Tables": { "EditorAccountIds": [12] }`
- 게임은 자기 빌드의 구조(표·열·GlobalConfig Key)를 모두 갖춘 가장 새 표를 받습니다. 열이 지워진 표는 예전 빌드에 나가지 않습니다.
- 예전 버전을 배포하면 되돌리기입니다. 그보다 새 버전들은 내려갑니다.

월드 저장 규칙:

- 저장 파일은 방장 클라이언트가 gzip으로 압축해서 올립니다. 서버는 내용을 열지 않고 `{SaveRoot}/{worldId}/latest.gz`, `morning.gz`로 보관하고, DB에는 번호·크기·SHA-256만 둡니다.
- 저장 번호는 올라가기만 합니다. 서버의 latest 번호보다 큰 번호만 받습니다 (아니면 `409 SAVE_INDEX_STALE`). 전원 기절로 롤백할 때도 아침 내용을 **새 번호**로 latest에 올립니다.
- `morning` 칸에 올리면 latest도 같은 파일로 바뀝니다 (아침 저장 = 그 시점의 최신).
- 저장본은 월드 주인만 올리고 받습니다. 받은 파일은 `X-Save-Sha256`과 비교하고, 압축을 풀 때 최대 크기를 제한합니다.
- 월드 설정(계정당 3개, 저장본 최대 50MB, 저장 폴더 등)은 `"World"` 구역 (`Worlds/WorldOptions.cs`). 개발 PC는 `SaveRoot`를 비우면 실행 폴더의 `saves/`를 씁니다.
