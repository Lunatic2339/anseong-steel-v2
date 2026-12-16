# Offline only. Run from PowerShell after the usual game compilation.
param([string]$OutDir = 'D:\AnseongBuilds\R8-Draft',
      [string]$UnityRoot = 'C:\Program Files\Unity\Hub\Editor')
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path "$PSScriptRoot\..\..\..").Path
$version = ((Get-Content "$root\Game\ProjectSettings\ProjectVersion.txt")[0] -split ' ')[1]
$engine = "$UnityRoot\$version\Editor\Data\Managed\UnityEngine\UnityEngine.CoreModule.dll"
$game = "$root\Game\Library\ScriptAssemblies\Anseong.Runtime.dll"
foreach ($file in @($engine, $game)) {
    if (!(Test-Path -LiteralPath $file)) { throw "Missing reference $file" }
}
New-Item -ItemType Directory -Force -Path $OutDir | Out-Null
$OutDir = (Resolve-Path $OutDir).Path
$oldTemp = $env:TEMP
$oldTmp = $env:TMP
Push-Location $OutDir
try {
    $env:TEMP = $env:TMP = $OutDir
    $sdk = [int](((dotnet --version) -split '\.')[0])
    @"
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <OutputType>Exe</OutputType>
    <TargetFramework>net$sdk.0</TargetFramework>
    <EnableDefaultCompileItems>false</EnableDefaultCompileItems>
    <NuGetAudit>false</NuGetAudit>
  </PropertyGroup>
  <ItemGroup>
    <Compile Include="$PSScriptRoot\GamePreview.cs" />
    <Compile Include="$PSScriptRoot\CheckGame.cs" />
    <Reference Include="Anseong.Runtime"><HintPath>$game</HintPath></Reference>
    <Reference Include="UnityEngine.CoreModule"><HintPath>$engine</HintPath></Reference>
  </ItemGroup>
</Project>
"@ | Set-Content -Encoding UTF8 GameCheck.csproj
    dotnet build GameCheck.csproj --nologo -c Release -v:q --disable-build-servers
    if ($LASTEXITCODE) { throw 'C# build failed' }
    dotnet ".\bin\Release\net$sdk.0\GameCheck.dll" | Set-Content -Encoding ASCII contacts.txt
    if ($LASTEXITCODE) { throw 'Game verification failed' }

    $findVS = Join-Path ([Environment]::GetFolderPath('ProgramFilesX86')) 'Microsoft Visual Studio\Installer\vswhere.exe'
    $vs = & $findVS -latest -products * -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath
    if (!$vs) { throw 'Visual C++ tools required' }
    $bat = @"
@echo off
call "$vs\VC\Auxiliary\Build\vcvars64.bat" >nul || exit /b 1
cl /nologo /EHsc /std:c++17 /O2 /W4 /WX /utf-8 "$PSScriptRoot\CheckModel.cpp" /Fe:CheckModel.exe || exit /b 1
CheckModel.exe
"@
    Set-Content -Encoding ASCII RunNative.cmd $bat
    & .\RunNative.cmd
    if ($LASTEXITCODE) { throw 'Native verification failed' }
    $template = Get-Content "$PSScriptRoot\Review.template.html" -Raw -Encoding UTF8
    $data = (Get-Content preview.csv -Encoding ASCII) -join '\n'
    $template.Replace('PREVIEW_CSV', $data) | Set-Content -Encoding UTF8 Review.html
    Write-Output "Offline review: $OutDir\Review.html"
    $xtensa = Get-ChildItem "$env:LOCALAPPDATA\Arduino15\packages\esp32\tools\esp-x32\*\bin\xtensa-esp32-elf-g++.exe" -ErrorAction SilentlyContinue |
        Sort-Object LastWriteTime -Descending | Select-Object -First 1
    if ($xtensa) {
        @'
#include "Preview.h"
r8::Estimate preview(r8::Arm& a, const r8::Sample& s) { return a.update(s); }
'@ | Set-Content -Encoding ASCII ObjectCheck.cpp
        & $xtensa.FullName -std=c++17 -Os -Wall -Wextra -Werror -I $PSScriptRoot -c ObjectCheck.cpp -o Preview.esp32.o
        if ($LASTEXITCODE) { throw 'Xtensa compile failed' }
        Write-Output 'ESP32 object compiled (no flash image).'
    }
} finally {
    $env:TEMP = $oldTemp
    $env:TMP = $oldTmp
    Pop-Location
}
