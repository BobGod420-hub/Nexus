$ErrorActionPreference='Stop'
Set-Location $PSScriptRoot
dotnet publish Nexus.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:UseSharedCompilation=false -o out
if ($LASTEXITCODE) {throw 'Publish failed'}
Push-Location out
try {
    & .\Nexus.exe --test | Out-Host
    Get-Content test-result.txt
    if ($LASTEXITCODE -or (Get-Content test-result.txt) -notmatch '^\d+ passed$') {throw 'Tests failed'}
    Copy-Item Nexus.exe NexusSetup.exe -Force
} finally {Pop-Location}
