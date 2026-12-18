param([switch] $Test)
$ErrorActionPreference = 'Stop'
Push-Location $PSScriptRoot
try {
    $framework = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
    if (!(Test-Path -LiteralPath $framework)) { $framework = "$env:WINDIR\Microsoft.NET\Framework\v4.0.30319" }
    $compiler = Join-Path $framework "csc.exe"
    $references = @("/nologo","/optimize+","/codepage:65001","/r:$framework\WPF\PresentationCore.dll","/r:$framework\WPF\PresentationFramework.dll","/r:$framework\WPF\WindowsBase.dll","/r:$framework\System.Xaml.dll")
    New-Item -Type Directory -Force -Path '发布' | Out-Null
    $app = '发布\代码合并.exe'
    $sources = @("src\App.cs","src\FolderPicker.cs","src\Core.cs","src\ProjectSettings.cs","/resource:src\Window.xaml,Window.xaml")
    & $compiler @references /target:winexe "/out:$app" /win32manifest:src\App.manifest /win32icon:src\CodePack.ico @sources
    if ($LASTEXITCODE) { throw 'Failed to compile' }
    Write-Output (Resolve-Path $app).Path
    if ($Test) {
        & $compiler @references /target:exe /main:Tests /out:tests\tests.exe @sources tests\Tests.cs
        if ($LASTEXITCODE) { throw 'Failed to compile tests' }
        & ".\tests\tests.exe"
        if ($LASTEXITCODE) { throw 'Tests failed' }
    }
}
finally { Pop-Location }
