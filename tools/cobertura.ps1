# Pruebas con cobertura (constitucion General 8.6). Uso, desde cualquier carpeta:
#   pwsh tools/cobertura.ps1 [--detalle]
# Compila y pasa el banco (PhoneMirror.Tests: ventanas WPF fuera de la pantalla y sin activar, adb de
# mentira) con coverlet y da la cobertura de toda la app, que cuenta solo codigo ejecutable (General
# 8.6, 2026-11-25) con el script comun Mobile/Shared/cobertura-app.py.
$ErrorActionPreference = 'Stop'
$repo = Split-Path $PSScriptRoot
$tests = Join-Path $repo 'PhoneMirror.Tests'
$results = Join-Path $tests 'TestResults'
if (Test-Path $results) { Remove-Item $results -Recurse -Force }

dotnet build $tests -m:1 -nodeReuse:false -p:UseSharedCompilation=false -v:q -nologo | Out-Host
if ($LASTEXITCODE) { exit $LASTEXITCODE }

$watch = [Diagnostics.Stopwatch]::StartNew()
dotnet test $tests --no-build --settings (Join-Path $tests 'coverage.runsettings') --collect:"XPlat Code Coverage" --results-directory $results -nologo | Out-Host
$code = $LASTEXITCODE
$watch.Stop()
"Tiempo del banco de pruebas (dotnet test --no-build): {0:N1} s" -f $watch.Elapsed.TotalSeconds

$xml = (Get-ChildItem $results -Recurse -Filter coverage.cobertura.xml | Select-Object -First 1).FullName
python (Join-Path $repo '..\..\Mobile\Shared\cobertura-app.py') --app $repo --report $xml --defines '' @args
exit $code
