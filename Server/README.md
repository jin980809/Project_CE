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

```bash
cd Server
dotnet run --project src/CastEmber.Lobby.Api
# 다른 창에서
curl http://localhost:5000/health
```

```bash
dotnet test
```

## 설정과 비밀 값

- 공개 설정은 `appsettings.json`에 둡니다.
- DB 비밀번호 같은 비밀 값은 **저장소에 넣지 않고** `server.secret.json` 파일에 둡니다 (`.gitignore`가 `*.secret.json`을 제외).
  - 로컬: 저장소 루트의 `Config/server.secret.json` (실행 설정 `launchSettings.json`이 `CE_SECRETS_FILE`로 지정)
  - EC2: 배포 폴더 안의 `server.secret.json`, 또는 환경 변수 `CE_SECRETS_FILE`로 경로 지정
- 환경 변수로도 같은 값을 덮어쓸 수 있습니다. 예: `ConnectionStrings__Main`

## API

| 메서드 | 경로 | 설명 |
| --- | --- | --- |
| GET | `/health` | 서버 상태, 버전, 서버 시각 |
