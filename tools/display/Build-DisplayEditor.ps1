$ErrorActionPreference = 'Stop'
$compiler = @('Framework64', 'Framework') | ForEach-Object {
    Join-Path $env:WINDIR "Microsoft.NET\$_\v4.0.30319\csc.exe"
} | Where-Object { Test-Path -LiteralPath $_ } | Select-Object -First 1
if (-not $compiler) { throw 'Windows .NET Framework C# compiler not found.' }
$files = 'DisplayPackage.cs', 'DisplayArtwork.cs', 'DisplayEditor.cs' | ForEach-Object { Join-Path $PSScriptRoot $_ }
$output = Join-Path $PSScriptRoot 'AiM-Display-Editor.exe'
& $compiler '/nologo' '/target:winexe' '/optimize+' '/codepage:65001' '/r:System.Drawing.dll' '/r:System.Windows.Forms.dll' '/r:System.Xml.Linq.dll' '/r:System.IO.Compression.dll' '/r:System.IO.Compression.FileSystem.dll' "/out:$output" $files
if ($LASTEXITCODE -ne 0) { throw "C# compilation failed ($LASTEXITCODE)." }
Get-Item -LiteralPath $output
