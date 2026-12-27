param([Parameter(Mandatory)][string]$Destination)
$ErrorActionPreference='Stop'
$dest=Join-Path $Destination 'Presets\Skins'
$source=Join-Path $PSScriptRoot 'SkinPresets'
New-Item -ItemType Directory -Force -Path $dest | Out-Null
foreach($file in 'OVR Deck.spp','OVR Deck Substance.fbx'){
    Copy-Item -LiteralPath (Join-Path $source $file) -Destination $dest -Force
}
foreach($item in Get-ChildItem -LiteralPath $source -Directory){
    $dir=Join-Path $dest $item.Name
    New-Item -ItemType Directory -Force -Path "$dir\Textures" | Out-Null
    Copy-Item -LiteralPath "$($item.FullName)\$($item.Name).json" -Destination $dir -Force
    Get-ChildItem -LiteralPath "$($item.FullName)\Textures" -File -Filter *.png | Copy-Item -Destination "$dir\Textures" -Force
}

$hands=Join-Path $Destination 'Presets\Hands'
New-Item -ItemType Directory -Force -Path "$hands\Skeleton" | Out-Null
foreach($file in 'Hand Rig.fbx','Rig.json','ExportHands.py','Skeleton\Skeleton.json','Skeleton\Skeleton.fbx','Skeleton\Skeleton.ovrh','Skeleton\License.txt'){
    Copy-Item -LiteralPath "$PSScriptRoot\HandPresets\$file" -Destination "$hands\$file" -Force
}
