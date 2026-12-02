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

function Invoke-Checked([string]$what, [scriptblock]$cmd) {
    & $cmd
    if ($LASTEXITCODE -ne 0) { throw "$what 실패 (exit $LASTEXITCODE)" }
}

Write-Host '1/3 리눅스용으로 빌드'
if (Test-Path $out) { Remove-Item $out -Recurse -Force }
Invoke-Checked 'publish' { dotnet publish $project -c Release -r linux-x64 --self-contained false -o $out }

Write-Host '2/3 EC2로 업로드'
Invoke-Checked '임시 폴더 준비' { ssh -i $KeyPath $target 'rm -rf /tmp/ce-api' }
Invoke-Checked '업로드' { scp -i $KeyPath -r $out "${target}:/tmp/ce-api" }

Write-Host '3/3 교체 후 재시작'
$remote = 'sudo rsync -a --delete /tmp/ce-api/ /opt/ce/api/ && sudo chown -R ce:ce /opt/ce/api && sudo systemctl restart ce-api && sleep 3 && curl -s http://localhost:5000/health'
Invoke-Checked '재시작' { ssh -i $KeyPath $target $remote }
Write-Host ''
Write-Host '배포 완료'
