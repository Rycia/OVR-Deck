param([Parameter(Mandatory)][string]$Build)
# Use the guide and control names emitted by this build, never a user preset.
$ErrorActionPreference = 'Stop'
$guide = Join-Path $Build 'Documentation\Guides\MIDI guide.txt'
$docs = Join-Path $PSScriptRoot '..\docs'
$maps = [ordered]@{}
foreach($line in Get-Content -LiteralPath $guide -Encoding UTF8){
    if($line -in @('Mixxx','Ableton Live','rekordbox','djay Pro','Resolume')){
        $hostName = $line
        $maps[$hostName] = @()
    }elseif($line -match '^(Deck [12]|Master)\s+/\s+(.+?)\s{2,}(Ch \d+\s+(?:Note|CC) \d+|Disabled)\s+(.+)$'){
        $maps[$hostName] += ,@($Matches[1],($Matches[2] -replace '^A\s+B$','Crossfader'),($Matches[3] -replace '\s+',' '),($Matches[4] -replace '\s+',' '))
    }
}
if($maps.Count -ne 5 -or ($maps.Values | Where-Object {$_.Count -ne 42})){throw 'Expected five profiles with 42 controls each.'}
$js = 'window.mappings = ' + ($maps | ConvertTo-Json -Depth 4 -Compress) + ';'
[IO.File]::WriteAllText((Join-Path $docs 'mappings.js'),$js,[Text.UTF8Encoding]::new($false))
Copy-Item -LiteralPath $guide -Destination (Join-Path $docs 'MIDI-guide.txt') -Force
