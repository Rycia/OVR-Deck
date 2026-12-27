# OVR Deck maintenance

Keep Source, the public manual in docs and the packaged Source/Guide.md aligned. Update instructions and safe, current app captures alongside feature or UI changes. Keep release history on GitHub Releases, outside the manual. Keep builds and release artifacts beside the source checkout.

## Every public app update

1. Use the clean publication worktree for Rycia/OVR-Deck. Check its remote, branch and staged diff. Keep unrelated Unity projects, local experiments, credentials, user music, logs, settings and test data out of Git.
2. Run Source/build.ps1 from the source checkout. Verify the new numbered build with the packaged executable and --offline --package-test. Check affected offline fixtures, controller mappings and screenshots. Use only cleared sample data for public captures.
3. Run Source/Update-Manual.ps1 -Build <numbered-folder> to refresh the five MIDI tables. Check all changed instructions, navigation and images in docs. Pages serves main /docs with .nojekyll.
4. Run Source/Release.ps1 -Build <fresh-numbered-folder> to make the portable ZIP. Inspect the archive contents before publishing. Never package a folder used for normal playback.
5. Commit and push the reviewed source, README and manual to main. Publish a GitHub release for that exact commit tagged vYYYY.MM.DD.N. Upload the ZIP to the draft before making it latest. Use the GitHub Releases API or the GitHub CLI. A source-only push does not ship the build.
6. Verify the public Pages URL, release commit and downloaded ZIP checksum. Report any blocked steps and distinguish offline checks from tests in a live headset or host.
