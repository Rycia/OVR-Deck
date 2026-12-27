param([Parameter(Mandatory)][string]$Build)
# Only package a pristine, freshly tested build. Never include shared user data.
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.IO.Compression.FileSystem
$folder = Get-Item -LiteralPath $Build
$version = $folder.Name
$exe = Join-Path $folder.FullName 'OVR Deck.exe'
if($version -notmatch '^\d{4}\.\d{2}\.\d{2}\.\d+$' -or (Get-Item -LiteralPath $exe).VersionInfo.FileVersion -ne $version){
    throw 'Select the matching numbered build folder.'
}
$zip = Join-Path $folder.Parent.FullName "OVR-Deck-Windows-x64-$version.zip"
$items = Get-ChildItem -LiteralPath $folder.FullName -Recurse -Force
if($items | Where-Object { $_.Attributes -band [IO.FileAttributes]::ReparsePoint }){throw 'Unexpected link in package'}
$files = foreach($f in $items | Where-Object { !$_.PSIsContainer }){
    $path = $f.FullName.Substring($folder.FullName.Length+1).Replace('\','/')
    if($path -notmatch '^(Presets/Hands/(Hand Rig\.fbx|Rig\.json|ExportHands\.py|Skeleton/(Skeleton\.(json|ovrh|fbx)|License\.txt))|Presets/Skins/(OVR Deck Substance\.fbx|OVR Deck\.spp|[^/]+/([^/]+\.json|Textures/[^/]+\.png))|OVR Deck\.exe|Low Graphics\.cmd|Assets/.+\.(pbr|mesh|ttf|jpg|png)|Config/[^/]+\.json|Config/Mixxx/(OVRDeckTiming\.js|OVR Deck\.midi\.xml)|Documentation/(Guides|Licensing|Credits)/[^/]+|Library/(DeckRenderer|TagLibSharp|openvr_api)\.dll|Music/We Drove All Night/[^/]+\.mp3)$'){
        throw "Unexpected release file $path"
    }
    if($path.StartsWith('Music/')){
        $tracks = Get-Content "$PSScriptRoot/Album.manifest" -Raw | ConvertFrom-Json
        $approved = for($i=0;$i -lt $tracks.Count;$i++){'{0:00} - {1}.mp3' -f ($i+1),$tracks[$i].Title}
        if($f.Name -notin $approved){throw "Unexpected recording $path"}
    }
    [pscustomobject]@{file=$f.FullName;name="Build/$version/$path"}
}
$archive = [IO.Compression.ZipFile]::Open($zip,[IO.Compression.ZipArchiveMode]::Create)
try {
    foreach($entry in $files){
        [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($archive,$entry.file,$entry.name)
    }
} finally { $archive.Dispose() }
Get-FileHash -LiteralPath $zip -Algorithm SHA256 | Format-List
