param([Parameter(Mandatory)][string]$Build)
# Exercise dependency failures on isolated copies. Never edit the release.
$ErrorActionPreference='Stop'
$root=Join-Path ([IO.Path]::GetFullPath("$PSScriptRoot\..\..\.build-work")) ("test-"+[guid]::NewGuid())
$test=New-Item -ItemType Directory -Path "$root\Library" -Force
$music=New-Item -ItemType Directory -Path "$root\Tracks" -Force
Copy-Item -LiteralPath "$Build\OVR Deck.exe" -Destination $root
$exe="$root\OVR Deck.exe"
function Invoke-ScanFixture([string]$folder,[int]$code,[string[]]$expected){
    $output=(& $exe --offline --scan-test $folder 2>&1 | Out-String)
    if($LASTEXITCODE -ne $code){throw $output}
    foreach($pattern in $expected){if($output -notmatch $pattern){throw "Missing $pattern in $output"}}
    Write-Host ($output -split "\r?\n" | Where-Object {$_ -match 'Library scan:|DLL load failed'} | Out-String)
}
# One-byte files exercise enumeration and indexing only, never playback.
foreach($i in 1..94){[IO.File]::WriteAllBytes("$music\$i.mp3",[byte[]]@(0))}
Invoke-ScanFixture $music.FullName 1 @('DLL load failed .*openvr_api.dll','DLL load failed .*DeckRenderer.dll','DLL load failed .*TagLibSharp.dll')
foreach($file in 'DeckRenderer.dll','openvr_api.dll'){Copy-Item -LiteralPath "$Build\Library\$file" -Destination $test.FullName}
Invoke-ScanFixture $music.FullName 0 @('DLL load failed .*TagLibSharp.dll','94 tracks')
[IO.File]::WriteAllText("$test\TagLibSharp.dll",'invalid assembly fixture')
[IO.File]::WriteAllText("$music\bad.flac",'broken metadata')
[IO.File]::WriteAllText("$music\notes.txt",'not music')
Invoke-ScanFixture $music.FullName 0 @('DLL load failed .*TagLibSharp.dll','95 tracks / 1 filenames only / 1 unsupported')
Copy-Item -LiteralPath "$Build\Library\TagLibSharp.dll" -Destination $test.FullName -Force
Invoke-ScanFixture $music.FullName 0 @('Library metadata unavailable: .*bad.flac','95 tracks / 1 filenames only / 1 unsupported')
[IO.File]::WriteAllBytes("$music\empty.wav",[byte[]]@())
Invoke-ScanFixture $music.FullName 0 @('96 tracks / 1 unavailable / 1 filenames only / 1 unsupported')
Invoke-ScanFixture "$root\absent" 1 @('Library folder: .*absent','(Directory|File)NotFoundException','1 folder errors')
Write-Host "Library fixtures passed in $root"
