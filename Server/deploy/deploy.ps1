# CAST EMBER 로비 API를 EC2에 배포한다 (PC의 PowerShell에서 실행).
# 사용: .\Server\deploy\deploy.ps1 -HostName <탄력적 IP> -KeyPath <ce-backend-key.pem 경로>
# IP와 키 경로는 공개 저장소에 적지 않기 위해 매번 인자로 받는다.
param(
    [Parameter(Mandatory)] [string]$HostName,
    [Parameter(Mandatory)] [string]$KeyPath
)
$ErrorActionPreference = 'Stop'

$serverDir = Split-Path $PSScriptRoot -Parent
$project = Join-Path $serverDir 'src/CastEmber.Lobby.Api'
$out = Join-Path $serverDir 'publish'
$target = "ubuntu@$HostName"
# -n: 키보드 입력을 읽지 않는다. 없으면 스크립트에서 부른 ssh가 원격 명령이 끝난 뒤에도 입력을 기다리며 멈출 수 있다.
# BatchMode: 비밀번호·확인 질문이 필요하면 기다리지 말고 바로 실패한다.
$sshOpts = @('-i', $KeyPath, '-o', 'BatchMode=yes', '-o', 'ConnectTimeout=15')

function Invoke-Checked([string]$what, [scriptblock]$cmd) {
    & $cmd
    if ($LASTEXITCODE -ne 0) { throw "$what 실패 (exit $LASTEXITCODE)" }
}

Write-Host '1/4 리눅스용으로 빌드'
if (Test-Path $out) { Remove-Item $out -Recurse -Force }
Invoke-Checked 'publish' { dotnet publish $project -c Release -r linux-x64 --self-contained false -o $out }

Write-Host '2/4 EC2로 업로드'
Invoke-Checked '임시 폴더 준비' { ssh -n @sshOpts $target 'rm -rf /tmp/ce-api' }
Invoke-Checked '업로드' { scp @sshOpts -r $out "${target}:/tmp/ce-api" }

Write-Host '3/4 DB 마이그레이션'
# API 계정(ce_app)에는 테이블을 만들 권한이 없다. 마이그레이션만 MariaDB root로 한다.
# Ubuntu의 MariaDB root는 unix_socket 인증이라, sudo로 실행하면 비밀번호 없이 접속된다. (연결 문자열에 비밀 값 없음)
# 새 파일은 /tmp에서 바로 실행해서, 마이그레이션이 실패하면 기존 서버를 건드리지 않고 멈춘다.
$migrator = 'Server=/run/mysqld/mysqld.sock;Protocol=Unix;User ID=root;Database=cast_ember'
$migrate = "cd /tmp/ce-api && sudo env ConnectionStrings__Migrator='$migrator' dotnet CastEmber.Lobby.Api.dll migrate"
Invoke-Checked '마이그레이션' { ssh -n @sshOpts $target $migrate }

Write-Host '4/4 교체 후 재시작'
$remote = 'sudo rsync -a --delete /tmp/ce-api/ /opt/ce/api/ && sudo chown -R ce:ce /opt/ce/api && sudo systemctl restart ce-api && sleep 3 && curl -s http://localhost:5000/health'
Invoke-Checked '재시작' { ssh -n @sshOpts $target $remote }
Write-Host ''
Write-Host '배포 완료'
