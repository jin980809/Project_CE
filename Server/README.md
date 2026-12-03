# Server — CAST EMBER 로비 API

EC2(Ubuntu)에서 실행하는 백엔드입니다. 로그인, 로비, 방 등록, 매칭, 수치표 배포, 섬 클라우드 백업을 맡습니다.
인게임 동기화는 방장 PC(Mirror 호스트)가 맡으므로, 이 서버는 Unity를 실행하지 않습니다.

## 구성

| 경로 | 내용 |
| --- | --- |
| `src/CastEmber.Lobby.Api/` | ASP.NET Core 로비 API (.NET 10) |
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

서버 쪽 구성: 실행 파일 `/opt/ce/api`, 서비스 `ce-api`(계정 `ce`), 비밀 파일 `/etc/ce/server.secret.json`.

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
| GET 🔒 | `/api/v1/rooms` | 열린 방 목록 (인원, 버틴 일수, 잠금 여부, 방장 닉네임) |
| POST 🔒 | `/api/v1/rooms` | 방 만들기 (방장, Mirror `StartHost` 뒤). 닉네임 필요 |
| POST 🔒 | `/api/v1/rooms/{roomId}/join` | 참가. 비밀번호가 맞으면 방장 주소·포트를 받음 → `StartClient` |
| POST 🔒 | `/api/v1/rooms/{roomId}/heartbeat` | 방장이 주기적으로 인원·버틴 일수 갱신. 끊기면 목록에서 빠짐 |
| POST 🔒 | `/api/v1/rooms/{roomId}/close` | 방 닫기 (방장) |

방 설정(최대 인원 4, 하트비트 주기 10초, 끊김 판단 30초 등)은 `appsettings.json`의 `"Room"` 구역에서 바꿉니다 (`Rooms/RoomOptions.cs`).
