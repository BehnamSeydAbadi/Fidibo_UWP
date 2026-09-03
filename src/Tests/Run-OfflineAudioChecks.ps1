param(
    [Parameter(Mandatory = $true)][string]$ChapterPath,
    [string]$CscPath = 'C:\Program Files (x86)\Microsoft Visual Studio\2017\Enterprise\MSBuild\15.0\Bin\Roslyn\csc.exe'
)
$ErrorActionPreference = 'Stop'
$project = (Resolve-Path (Join-Path $PSScriptRoot '..\Fidibo_UWP')).Path
$sample = (Resolve-Path -LiteralPath $ChapterPath).Path
$scratch = Join-Path ([IO.Path]::GetTempPath()) ('FidiboAudioChecks-' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $scratch | Out-Null
$references = Get-ChildItem -LiteralPath 'C:\Program Files (x86)\Reference Assemblies\Microsoft\Framework\.NETFramework\v4.6.2\Facades' -Filter '*.dll' | ForEach-Object { '/r:' + $_.FullName }
$sources = @(Get-ChildItem -LiteralPath (Join-Path $project 'Models') -Recurse -Filter '*.cs' | ForEach-Object FullName)
$sources += @(Get-ChildItem -LiteralPath (Join-Path $project 'Services\Api') -Filter '*.cs' | ForEach-Object FullName)
$sources += @('Services\Player\FidiboPlayerService.cs', 'Services\Player\IFidiboPlayerService.cs', 'Services\Player\OfflineAudioStore.cs', 'Services\Player\Mp3FileValidator.cs', 'Services\Player\AudiobookTileService.cs') | ForEach-Object { Join-Path $project $_ }
$sources += Join-Path $PSScriptRoot 'OfflineAudioChecks.cs'
& $CscPath /nologo /target:exe "/out:$scratch\Checks.exe" /r:System.Net.Http.dll /r:System.Runtime.Serialization.dll `
    '/r:C:\Windows\Microsoft.NET\Framework\v4.0.30319\System.Runtime.WindowsRuntime.dll' `
    '/r:C:\Program Files (x86)\Windows Kits\10\UnionMetadata\10.0.15063.0\Windows.winmd' @references @sources
if ($LASTEXITCODE -ne 0) { throw 'Offline checks failed to compile.' }
& "$scratch\Checks.exe" $sample $scratch (Join-Path $project 'Assets\StoreLogo.scale-200.png')
if ($LASTEXITCODE -ne 0) { throw "Offline checks failed. Temporary diagnostics: $scratch" }
# The caller's chapter file is never changed. Delete only the generated, validated scratch directory.
$resolvedScratch = [IO.Path]::GetFullPath($scratch)
$tempRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\') + '\'
if (!$resolvedScratch.StartsWith($tempRoot, [StringComparison]::OrdinalIgnoreCase) -or
    !(Split-Path $resolvedScratch -Leaf).StartsWith('FidiboAudioChecks-')) { throw 'Unexpected scratch path.' }
Remove-Item -LiteralPath $resolvedScratch -Recurse -Force
