# Builds the client package: dist\SoKeToan-<version>.zip, one .exe that needs no .NET installation.
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot; $out = "$root\dist\SoKeToan"
if (Test-Path "$root\dist") { Remove-Item "$root\dist" -Recurse -Force }
dotnet publish "$root\src\SoKeToan.App" -c Release -r win-x64 --self-contained -o $out --nologo -v q -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -p:DebugType=none -p:DebugSymbols=false
if ($LASTEXITCODE -ne 0) { throw 'Publish failed.' }
Copy-Item "$root\docs\DOC TRUOC.txt", "$root\THIRD-PARTY-NOTICES.txt" $out
$version = ([xml](Get-Content "$root\src\SoKeToan.App\SoKeToan.App.csproj")).Project.PropertyGroup.Version
Compress-Archive $out "$root\dist\SoKeToan-$version.zip"
Get-ChildItem $out, "$root\dist\*.zip" -File | Select-Object Name, @{n='MB';e={[math]::Round($_.Length/1MB,1)}}
