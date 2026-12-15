param(
    # 参照に使う YMM4 のバージョンです。プラグインの対象フレームワーク（.NET 10）と合う版を指定します。
    [string] $Version = '4.56.1.0',

    # 参照用 DLL を置くフォルダーです。
    [Parameter(Mandatory = $true)]
    [string] $Destination
)

$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'

# ビルドに必要な YMM4 の DLL です。プラグインが参照する DLL と、その公開 API に現れる DLL を取り出します。
$patterns = @(
    'YukkuriMovieMaker*.dll',
    'SharpGen.Runtime*.dll',
    'Vortice.*.dll',
    'ReactiveProperty*.dll',
    'Newtonsoft.Json.dll'
)

$url = "https://github.com/manju-summoner/YukkuriMovieMaker4/releases/download/v$Version/YukkuriMovieMaker_v${Version}_Lite.zip"
$zipPath = Join-Path ([System.IO.Path]::GetTempPath()) "YukkuriMovieMaker_v${Version}_Lite.zip"

Write-Host "ダウンロードしています: $url"
Invoke-WebRequest -Uri $url -OutFile $zipPath

Add-Type -AssemblyName System.IO.Compression.FileSystem
$archive = [System.IO.Compression.ZipFile]::OpenRead($zipPath)
try {
    $marker = $archive.Entries |
        Where-Object { $_.Name -eq 'YukkuriMovieMaker.Plugin.dll' } |
        Sort-Object { $_.FullName.Length } |
        Select-Object -First 1
    if ($null -eq $marker) {
        throw 'アーカイブに YukkuriMovieMaker.Plugin.dll が見つかりません。'
    }

    # YMM4 本体と同じフォルダーにある DLL だけを対象にします。
    $root = $marker.FullName.Substring(0, $marker.FullName.Length - $marker.Name.Length)
    New-Item -ItemType Directory -Path $Destination -Force | Out-Null

    $count = 0
    foreach ($entry in $archive.Entries) {
        if (-not $entry.FullName.StartsWith($root) -or $entry.FullName.Substring($root.Length).Contains('/')) {
            continue
        }

        if (-not ($patterns | Where-Object { $entry.Name -like $_ })) {
            continue
        }

        [System.IO.Compression.ZipFileExtensions]::ExtractToFile($entry, (Join-Path $Destination $entry.Name), $true)
        $count++
    }

    Write-Host "$count 個の DLL を取り出しました: $Destination"
}
finally {
    $archive.Dispose()
    Remove-Item -LiteralPath $zipPath -Force
}
