param([string]$Stage,[string]$Target,[string]$Work,[switch]$NoMusic)
$ErrorActionPreference='Stop'
foreach($folder in 'Library','Music','Config','Config\Mixxx','Documentation\Licensing','Documentation\Guides','Documentation\Credits'){
    New-Item -Path (Join-Path $Target $folder) -ItemType Directory -Force | Out-Null
}
& "$PSScriptRoot\Copy-Skins.ps1" -Destination $Target
Copy-Item "$Stage\OVR Deck.exe" $Target
Copy-Item "$Stage\openvr_api.dll","$Stage\DeckRenderer.dll","$Stage\TagLibSharp.dll" "$Target\Library"
Copy-Item "$PSScriptRoot\*.json" "$Target\Config"
Copy-Item "$Stage\OVR Deck.midi.xml","$Stage\OVRDeckTiming.js" "$Target\Config\Mixxx"
foreach($module in 'Deck A','Deck B','Mixer','Table'){
    New-Item -ItemType Directory -Force -Path "$Target\Assets\$module" | Out-Null
    Copy-Item "$Stage\Models\$module\Full.mesh","$Stage\Models\$module\Low.mesh" "$Target\Assets\$module"
}
New-Item -ItemType Directory -Force -Path "$Target\Assets\Interface" | Out-Null
Copy-Item "$Stage\Models\Interface\Labels.png" "$Target\Assets\Interface"
Copy-Item "$Stage\Deck.png" "$Target\Assets\Interface"
New-Item -ItemType Directory -Path "$Target\Assets\Materials" -Force | Out-Null
Copy-Item "$Stage\Cardboard.jpg","$Stage\Gold.jpg" "$Target\Assets\Materials"
Copy-Item "$PSScriptRoot\*.pbr","$PSScriptRoot\Finishes\*.pbr" "$Target\Assets\Materials"
New-Item -ItemType Directory -Path "$Target\Assets\Fonts" -Force | Out-Null
Copy-Item "$PSScriptRoot\Fonts\*.ttf" "$Target\Assets\Fonts"
Copy-Item "$PSScriptRoot\Fonts\*-OFL.txt" "$Target\Documentation\Licensing"
Copy-Item "$Stage\Wood*.jpg" "$Target\Assets\Table"
Copy-Item "$PSScriptRoot\..\LICENSE","$PSScriptRoot\OpenVR License.md","$PSScriptRoot\LGPL-2.1.txt","$Stage\SMAA license.txt" "$Target\Documentation\Licensing"
Copy-Item "$Stage\MIDI guide.txt","$Stage\Tempo API.md","$PSScriptRoot\Guide.md" "$Target\Documentation\Guides"
Copy-Item "$Stage\Credits.txt" "$Target\Documentation\Credits"
if($NoMusic){return}
$album="We Drove All Night"
$music=New-Item -Path "$Target\Music\$album" -ItemType Directory -Force
$cache=New-Item -Path "$Work\PublicDomain" -ItemType Directory -Force
$index=0
function Write-TagSize([IO.BinaryWriter]$writer,[int]$size) {
    foreach($shift in 21,14,7,0){$writer.Write([byte](($size -shr $shift) -band 127))}
}
foreach($song in Get-Content "$PSScriptRoot\Album.manifest" -Raw | ConvertFrom-Json){
    $index++
    $path=Join-Path $cache.FullName ($song.Handle+'.mp3')
    if(!(Test-Path -LiteralPath $path)){
        Invoke-WebRequest -Uri $song.Url -UseBasicParsing -OutFile $path
    }
    if((Get-FileHash -LiteralPath $path).Hash -ne $song.Hash){throw "Unexpected album file $path"}
    # These public-domain originals have no ID3v2 tag. Prefix metadata without re-encoding audio.
    $tag=New-Object IO.MemoryStream
    $fields=New-Object IO.BinaryWriter($tag)
    $tags=[ordered]@{TIT2=$song.Title;TPE1='HoliznaCC0';TALB=$album;TRCK=[string]$index;TBPM=[string]$song.BPM;TCON='Electronic';TDRC='2022';TCOP='CC0 1.0 Universal'}
    foreach($key in $tags.Keys){
        $text=[Text.Encoding]::UTF8.GetBytes($tags[$key])
        $fields.Write([Text.Encoding]::ASCII.GetBytes($key))
        Write-TagSize $fields ($text.Length+1)
        $fields.Write([byte[]](0,0,3))
        $fields.Write($text)
    }
    $dest=Join-Path $music.FullName ('{0:00} - {1}.mp3' -f $index,$song.Title)
    $writer=New-Object IO.BinaryWriter([IO.File]::Create($dest))
    try{
        $writer.Write([byte[]](73,68,51,4,0,0))
        Write-TagSize $writer $tag.Length
        $writer.Write($tag.ToArray())
        $source=[IO.File]::OpenRead($path)
        try{$source.CopyTo($writer.BaseStream)}finally{$source.Dispose()}
    }finally{$writer.Dispose();$fields.Dispose()}
}
Copy-Item "$PSScriptRoot\Album.manifest" "$Target\Documentation\Credits\Track sources.txt"
"We Drove All Night by HoliznaCC0, 2022. CC0 1.0 Universal. Six distinct recordings. Album metadata added, audio unchanged.
https://freemusicarchive.org/music/holiznacc0/we-drove-all-night/
https://creativecommons.org/publicdomain/zero/1.0/" | Set-Content "$Target\Documentation\Licensing\Music.txt" -Encoding utf8
