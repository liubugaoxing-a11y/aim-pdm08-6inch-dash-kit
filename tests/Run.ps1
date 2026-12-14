$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
$compiler = @('Framework64', 'Framework') | ForEach-Object {
    Join-Path $env:WINDIR "Microsoft.NET\$_\v4.0.30319\csc.exe"
} | Where-Object { Test-Path -LiteralPath $_ } | Select-Object -First 1
if (-not $compiler) { throw 'Requires .NET Framework C# compiler.' }
$work = Join-Path ([IO.Path]::GetTempPath()) ('gear-fixture-' + [Guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory($work)
try {
    $app = Join-Path $work 'GearExample.exe'
    & $compiler '/nologo' '/target:exe' '/main:GearExample' '/codepage:65001' '/r:System.Core.dll' '/r:System.Drawing.dll' '/r:System.Windows.Forms.dll' '/r:System.Xml.Linq.dll' '/r:System.IO.Compression.dll' '/r:System.IO.Compression.FileSystem.dll' "/out:$app" (Join-Path $repo 'tools\gear\AiM-Gear-Mapping-Tool.cs') (Join-Path $PSScriptRoot 'GearExample.cs')
    if ($LASTEXITCODE -ne 0) { throw 'Test compilation failed.' }
    & $app $work
    if ($LASTEXITCODE -ne 0) { throw 'Test failed.' }
} finally {
    foreach ($name in @('GearExample.exe','fixture.zconf2','five.zconf2','six.zconf2','bad.zconf2')) {
        $file = Join-Path $work $name
        if (Test-Path -LiteralPath $file -PathType Leaf) { Remove-Item -LiteralPath $file }
    }
    [IO.Directory]::Delete($work, $false)
}