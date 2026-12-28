# Builds the package for the Microsoft Store. Result: artifacts\store\Rememful-<version>.msix
# Upload it in Partner Center. It is not signed: the Store does that. Needs the Windows SDK.
$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot
function Invoke-Step([scriptblock]$command) {
    & $command
    if ($LASTEXITCODE -ne 0) { throw "Failed with exit code ${LASTEXITCODE}: $command" }
}

$project = 'src\Rememful\Rememful.csproj'
$version = ([xml](Get-Content $project)).SelectSingleNode('//Version').InnerText
$tools = Get-ChildItem "${env:ProgramFiles(x86)}\Windows Kits\10\bin\10.*\x64\makeappx.exe" |
    Sort-Object { [version]$_.Directory.Parent.Name } | Select-Object -Last 1 -ExpandProperty DirectoryName
if (-not $tools) { throw 'The Windows SDK is missing.' }

$app = 'artifacts\store\app'
if (Test-Path $app) { Remove-Item $app -Recurse -Force }
Invoke-Step { dotnet publish $project -c Release -r win-x64 --self-contained -p:DebugType=none -o $app }
Copy-Item store\Assets $app -Recurse
$manifest = (Get-Content store\AppxManifest.xml -Raw).Replace('Version="0.0.0.0"', "Version=`"$version.0`"")
[IO.File]::WriteAllText("$PSScriptRoot\$app\AppxManifest.xml", $manifest)

# The list of the images in all their sizes.
$config = 'artifacts\store\priconfig.xml'
Invoke-Step { & "$tools\makepri.exe" createconfig /cf $config /dq en-US /o }
# Without this part everything stays in one list; separate ones would only work in a bundle.
(Get-Content $config -Raw) -replace '(?s)<packaging>.*?</packaging>', '' | Set-Content $config -Encoding utf8
Invoke-Step { & "$tools\makepri.exe" new /pr $app /cf $config /mn "$app\AppxManifest.xml" /of "$app\resources.pri" /o }
Invoke-Step { & "$tools\makeappx.exe" pack /d $app /p "artifacts\store\Rememful-$version.msix" /o }
