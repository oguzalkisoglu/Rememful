# Tests, builds and packs the installer. Result: artifacts\releases\RememfulApp-win-Setup.exe
# The version comes from src\Rememful\Rememful.csproj.
$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot
function Invoke-Step([scriptblock]$command) {
    & $command
    if ($LASTEXITCODE -ne 0) { throw "Failed with exit code ${LASTEXITCODE}: $command" }
}

$project = 'src\Rememful\Rememful.csproj'
$version = ([xml](Get-Content $project)).SelectSingleNode('//Version').InnerText

Invoke-Step { dotnet tool restore }
Invoke-Step { dotnet test tests\Rememful.Tests -c Release }

if (Test-Path artifacts\publish) { Remove-Item artifacts\publish -Recurse -Force }
Invoke-Step { dotnet publish $project -c Release -r win-x64 --self-contained -o artifacts\publish }

# The program goes to %LOCALAPPDATA%\RememfulApp. It must differ from the data folder
# (%LOCALAPPDATA%\Rememful), because uninstalling deletes the whole program folder.
Invoke-Step {
    dotnet vpk pack --packId RememfulApp --packTitle Rememful --packAuthors Rememful --packVersion $version `
        --packDir artifacts\publish --mainExe Rememful.exe --icon src\Rememful\app.ico `
        --runtime win-x64 --shortcuts StartMenuRoot --outputDir artifacts\releases
}
Get-ChildItem artifacts\releases | Select-Object Name, @{ n = 'MB'; e = { [math]::Round($_.Length / 1MB, 1) } } | Format-Table
