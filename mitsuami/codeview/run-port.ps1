# Builds the code view's library and runs the port on it, with its arguments.
$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot
cargo build --lib
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
$target = (cargo metadata --format-version 1 --no-deps | ConvertFrom-Json).target_directory
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
$env:MITSUAMI_FFI = Join-Path $target 'debug\sourcegit_codeview.dll'
dotnet run --project ..\SourceGit.Mitsuami.csproj -- @args
exit $LASTEXITCODE
