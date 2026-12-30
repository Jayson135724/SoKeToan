# Builds the client installer: dist\CaiDat-SoKeToan.exe, one file that needs no .NET installation.
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot; $out = "$root\dist"
if (Test-Path $out) { Remove-Item $out -Recurse -Force }
dotnet publish "$root\src\SoKeToan.App" -c Release -r win-x64 --self-contained -o $out --nologo -v q -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -p:DebugType=none -p:DebugSymbols=false
if ($LASTEXITCODE -ne 0) { throw 'Publish failed.' }
# The app installs itself when its file name starts with "CaiDat" (see Installer.cs).
Rename-Item "$out\SoKeToan.exe" 'CaiDat-SoKeToan.exe'
Get-ChildItem $out -File | Select-Object Name, @{n='MB';e={[math]::Round($_.Length/1MB,1)}}
