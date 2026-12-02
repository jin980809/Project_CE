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

빌드 → 업로드 → 교체 → 재시작 → `/health` 확인까지 한 번에 합니다. 로그는 서버에서 `journalctl -u ce-api -f`.

## API

| 메서드 | 경로 | 설명 |
| --- | --- | --- |
| GET | `/health` | 서버 상태, 버전, 서버 시각 |
