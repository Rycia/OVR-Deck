param([switch]$CheckOnly,[switch]$NoMusic)
$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath("$PSScriptRoot\..\..")
$work = "$root\.build-work"
$build = "$root\Build"
$day = (Get-Date).ToString('yyyy.MM.dd',[Globalization.CultureInfo]::InvariantCulture)
New-Item -ItemType Directory -Force $work,$build | Out-Null
$lock = [IO.File]::Open("$work\build.lock",'OpenOrCreate','ReadWrite','None')
try {
    $last = 0
    foreach ($folder in (Get-ChildItem $build -Directory -Filter "$day.*")) {
        if ($folder.Name -match ('^'+[regex]::Escape($day)+'\.(\d+)$')) {
            $last = [Math]::Max($last,[int]$Matches[1])
        }
    }
    $counter = "$work\$day.txt"
    if (Test-Path $counter) { $last = [Math]::Max($last,[int](Get-Content $counter)) }
    $number = $last + 1
    $version = "$day.$number"
    $out = "$work\stage"
    New-Item -ItemType Directory -Force $out | Out-Null
    $packageFile = "$work\TagLibSharp.nupkg"
    if (!(Test-Path -LiteralPath $packageFile)) {
        Invoke-WebRequest -UseBasicParsing -Uri "https://api.nuget.org/v3-flatcontainer/taglibsharp/2.3.0/taglibsharp.2.3.0.nupkg" -OutFile $packageFile
    }
    if ((Get-FileHash $packageFile).Hash -ne "3C3F5B55988F69E0BC84DC760FEB8351FEF4D5C09A322D88462E683D334DFBFC") { throw 'Invalid TagLibSharp package' }
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $zip = [IO.Compression.ZipFile]::OpenRead($packageFile)
    try { [IO.Compression.ZipFileExtensions]::ExtractToFile($zip.GetEntry("lib/net462/TagLibSharp.dll"),"$out\TagLibSharp.dll",$true) }
    finally { $zip.Dispose() }
    $runtime = (Get-Content "$env:USERPROFILE\AppData\Local\openvr\openvrpaths.vrpath" -Raw | ConvertFrom-Json).runtime[0]
    Copy-Item "$runtime\bin\win64\openvr_api.dll" $out
    Copy-Item "$PSScriptRoot\*.json","$PSScriptRoot\Wood*.jpg","$PSScriptRoot\*.pbr","$PSScriptRoot\Fonts\*.ttf","$PSScriptRoot\Credits.txt" $out
    Copy-Item "$PSScriptRoot\Finishes\*.pbr","$PSScriptRoot\Finishes\*.jpg","$PSScriptRoot\Finishes\*.png" $out
    Copy-Item "$PSScriptRoot\*.uv" $out
    & "$PSScriptRoot\Copy-Skins.ps1" -Destination $out
    $vs = & "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe" -latest -products '*' -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath
    if (!$vs) { throw 'Install the Visual Studio x64 C++ build tools and Windows SDK.' }
    & "$vs\Common7\Tools\Launch-VsDevShell.ps1" -Arch amd64 -HostArch amd64 -SkipAutomaticLocation | Out-Null
    Push-Location $work
    try {
        $fxc = (Get-ChildItem "${env:ProgramFiles(x86)}\Windows Kits\10\bin\*\x64\fxc.exe" | Sort-Object FullName -Descending | Select-Object -First 1).FullName
        foreach ($entry in 'screenVS','edgesPS','weightsPS','blendPS','fastPS') {
            $profile = if ($entry -eq 'screenVS') { 'vs_5_0' } else { 'ps_5_0' }
            & $fxc /nologo /O3 /T $profile /E $entry /Vn $entry /Fh "$work\$entry.h" "$PSScriptRoot\Post.hlsl"
            if ($LASTEXITCODE) { throw "Shader compilation failed for $entry" }
        }
        Copy-Item "$PSScriptRoot\SMAA\LICENSE.txt" "$out\SMAA license.txt"
        & cl.exe /I "$work" /nologo /std:c++17 /O2 /EHsc /MT /LD "$PSScriptRoot\Renderer.cpp" "$PSScriptRoot\LocalAudio.cpp" /link d3d11.lib d3dcompiler.lib "/out:$out\DeckRenderer.dll" /implib:DeckRenderer.lib
        if ($LASTEXITCODE) {throw 'Renderer compilation failed'}
    } finally { Pop-Location }
    "[assembly:System.Reflection.AssemblyFileVersion(""$version"")]" | Set-Content "$work\Version.cs" -Encoding ascii
    Copy-Item "$PSScriptRoot\OVRDeckTiming.js","$PSScriptRoot\Tempo API.md" $out
& "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /target:winexe "/win32icon:$PSScriptRoot\Deck.ico" "/r:$out\TagLibSharp.dll" /platform:x64 /optimize+ "/out:$out\OVR Deck.exe" /r:System.Web.Extensions.dll /r:System.Windows.Forms.dll /r:System.Xml.Linq.dll "$PSScriptRoot\HandSkins.cs" "$PSScriptRoot\Skins.cs" "$PSScriptRoot\DeckDisplay.cs" "$PSScriptRoot\Player.cs" "$PSScriptRoot\Transport.cs" "$PSScriptRoot\GridEditor.cs" "$PSScriptRoot\Routing.cs" "$PSScriptRoot\Catalog.cs" "$PSScriptRoot\TrackSearch.cs" "$PSScriptRoot\Keys.cs" "$PSScriptRoot\Cues.cs" "$PSScriptRoot\Library.cs" "$PSScriptRoot\Preparation.cs" "$PSScriptRoot\Scanner.cs" "$PSScriptRoot\Package.cs" "$PSScriptRoot\Formats.cs" /r:System.Drawing.dll /r:System.Numerics.dll "$work\Version.cs" "$PSScriptRoot\Dashboard.cs" "$PSScriptRoot\Layout.cs" "$PSScriptRoot\Performance.cs" "$PSScriptRoot\Visibility.cs" "$PSScriptRoot\Metrics.cs" "$PSScriptRoot\FrameClock.cs" "$PSScriptRoot\HandPreview.cs" "$PSScriptRoot\Deck.cs" "$PSScriptRoot\Hands.cs" "$PSScriptRoot\Stereo.cs" "$PSScriptRoot\Modules.cs" "$PSScriptRoot\Rack.cs" "$PSScriptRoot\RackPanel.cs" "$PSScriptRoot\RackRender.cs" "$PSScriptRoot\RackTests.cs" "$PSScriptRoot\Midi.cs" "$PSScriptRoot\Profiles.cs" "$PSScriptRoot\PresetFiles.cs" "$PSScriptRoot\BoothMesh.cs" "$PSScriptRoot\BoothTest.cs" "$PSScriptRoot\Texture.cs" "$PSScriptRoot\MaterialMemory.cs" "$PSScriptRoot\EyeScale.cs" "$PSScriptRoot\openvr_api.cs" "$PSScriptRoot\TempoFeed.cs"
    if ($LASTEXITCODE) {throw 'Compilation failed'}
    & "$out\OVR Deck.exe" --offline --player-test --resize-test --mapping --materials --render-test | Out-Host
    if ($LASTEXITCODE) {throw 'Self-test failed'}
    & "$out\OVR Deck.exe" --offline --player-test --rack-test | Out-Host
    if ($LASTEXITCODE) {throw 'Module tests failed'}
    & "$out\OVR Deck.exe" --offline --skin-test | Out-Host
    if ($LASTEXITCODE) {throw 'Skin tests failed'}
    & "$out\OVR Deck.exe" --panel-test | Out-Host
    if ($LASTEXITCODE) {throw 'Dashboard test failed'}
    if (!$CheckOnly) {
        $presets = New-Item -ItemType Directory -Path "$root\Presets\Midi" -Force
        if (!(Test-Path "$presets\Template.ini.txt")) { Copy-Item "$out\Template.ini.txt" $presets.FullName }
        foreach ($presetName in @('Mixxx','Ableton Live','rekordbox','djay Pro','Resolume')) {
            $presetFile = Join-Path $presets.FullName "$presetName.ini"
            if (!(Test-Path -LiteralPath $presetFile)) { [IO.File]::Copy("$out\$presetName.ini",$presetFile,$false) }
        }
        $dest = "$build\$version"
        if (Test-Path $dest) { throw "Build already exists: $dest" }
        $package = New-Item -ItemType Directory -Path "$work\$([guid]::NewGuid())"
        & "$out\OVR Deck.exe" --offline --models | Out-Host
        if ($LASTEXITCODE) {throw 'Model export failed'}
        & "$PSScriptRoot\Package.ps1" -Stage $out -Target $package.FullName -Work $work -NoMusic:$NoMusic
        & "$($package.FullName)\OVR Deck.exe" --offline --package-test | Out-Host
        if ($LASTEXITCODE) {throw 'Packaged build test failed'}
        [IO.Directory]::Move($package.FullName,$dest)
        @('@echo off','start "" "%~dp0OVR Deck.exe" --safe') | Set-Content "$dest\Low Graphics.cmd" -Encoding ascii
        $number | Set-Content $counter
        Write-Host "Built $dest"
    }
} finally { $lock.Dispose() }
