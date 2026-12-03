$ErrorActionPreference = 'Stop'
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (!(Test-Path -LiteralPath $compiler)) {
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe'
}
Push-Location $PSScriptRoot
$stageDir = Join-Path $PSScriptRoot ('.pscreen-build-' + [Guid]::NewGuid().ToString('N'))
$staged = Join-Path $stageDir 'PScreen.exe'
$target = Join-Path $PSScriptRoot 'PScreen.exe'
try {
    [void][IO.Directory]::CreateDirectory($stageDir)
    $sources = Get-ChildItem -LiteralPath 'src' -Filter '*.cs' | ForEach-Object FullName
    $wpf = Join-Path (Split-Path $compiler) 'WPF'
    $references = 'WindowsBase','PresentationCore','PresentationFramework','WindowsFormsIntegration' | ForEach-Object { "/reference:$wpf\$_.dll" }
    & $compiler /nologo /target:winexe /platform:anycpu /optimize+ /codepage:65001 /win32manifest:src\app.manifest /win32icon:src\PScreen.ico "/out:$staged" /reference:System.Drawing.dll /reference:System.Windows.Forms.dll /reference:System.Xml.dll /reference:System.Xaml.dll /resource:src\SettingsView.xaml,PScreen.SettingsView.xaml $references $sources
    if ($LASTEXITCODE -ne 0) { throw 'PScreen compilation failed.' }
    # An antivirus scan can hold the previous PScreen.exe for a moment, so retry the swap briefly.
    for ($attempt = 1; ; $attempt++) {
        try {
            if ([IO.File]::Exists($target)) {
                [IO.File]::Replace($staged, $target, [System.Management.Automation.Language.NullString]::Value)
            } else {
                [IO.File]::Move($staged, $target)
            }
            break
        } catch [IO.IOException] {
            if ($attempt -ge 10) { throw }
            Start-Sleep -Milliseconds 500
        }
    }
    Get-Item -LiteralPath $target | Select-Object FullName,Length
} finally {
    if ([IO.File]::Exists($staged)) { [IO.File]::Delete($staged) }
    if ([IO.Directory]::Exists($stageDir)) { [IO.Directory]::Delete($stageDir) }
    Pop-Location
}

