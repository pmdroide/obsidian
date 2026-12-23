# Releasing Anvil and the MCP installer on GitHub

How to build the Windows executables and publish them as a GitHub release. People and AI agents follow the same steps;
agents also follow [Rules for agents](#rules-for-agents).

A release has four files:

| File | What it is | Size |
|---|---|---|
| `Anvil-<version>-win-x64.zip` | The Anvil editor, with the engine and the MCP **server** inside | about 285 MB |
| `anvil-mcp-<version>-win-x64.exe` | The MCP **installer**: connects Claude Code, Cursor, Codex or VS Code to Anvil | about 70 MB |
| `obsidian-setup.exe` | The setup program: downloads the source, installs the editor and adds the user's FMOD files | about 15 MB |
| `SHA256SUMS.txt` | Checksums of all of them | - |

There is no separate MCP server to build. It runs inside Anvil (**Window > MCP**).

## Know before you start

- **Anvil still needs the source.** The exe starts anywhere, but importing assets, saving and **File > Build** need
  `Engine/Content` in a folder above it. Users therefore unzip it into a checkout of the same tag, and need the
  .NET 10 SDK for imports and game builds. `obsidian-setup.exe` does all of it.
- **Keep the file names below.** The setup program looks for `Anvil-<version>-win-x64.zip` and `SHA256SUMS.txt` in the
  latest release. If either is missing it builds the editor on the user's PC instead.
- **Publishing a release updates installed editors.** Anvil offers any release whose tag is above its own version, and
  runs that release's `obsidian-setup.exe` to install it. Without that file, or its checksum, it can't update. The tag
  must be `v<version>` with the version in `README.md`, which is built into the editor.
- **Do not ship FMOD.** `fmod.dll` and `fmodL.dll` are not covered by the MIT license, and this repository's policy is not
  to include them. The build copies them if you have them, so the packaging step leaves them out. Without them Anvil runs
  with no sound. To ship them, first get FMOD's written permission or check their [current terms](https://www.fmod.com/legal).
- The executables are not signed, so Windows SmartScreen may warn users.

## You need

- Windows x64, Git, the [.NET 10 SDK](https://dotnet.microsoft.com/en-us/download/dotnet/10.0), about 5 GB free.
- To publish: write access to the repository, and [GitHub CLI](https://cli.github.com/) signed in (`gh auth login`), or the
  GitHub website.

All commands are PowerShell. Keep one window open: later steps use `$version`.

## 1. Prepare the version

1. In `README.md` > Versions, set the Obsidian and Editor versions. The tag uses the **Obsidian** version.
2. Check that `CHANGELOG.md` covers the changes.
3. Run the checks, in separate windows to save time:

   ```powershell
   dotnet run --project Tests\Components\Components.csproj
   dotnet run --project Tests\McpInstaller\McpInstallerChecks.csproj
   dotnet run --project Tests\Setup\SetupChecks.csproj
   ```

4. Commit, merge to `main`, and make sure `git status` is clean.

## 2. Tag

From the repository root, on `main`:

```powershell
$version = 'X.Y.Z'           # the Obsidian version in README.md
git pull
git tag -a "v$version" -m "Obsidian $version"
git push origin "v$version"
```

## 3. Build from a clean copy

A separate worktree keeps local files and uncommitted changes out of the release:

```powershell
git worktree add ..\obsidian-release "v$version"
cd ..\obsidian-release
dotnet build ContentPipeline\ContentPipeline.csproj -c Release
powershell -ExecutionPolicy Bypass -File .\Tools\Scripts\build-editor.ps1
powershell -ExecutionPolicy Bypass -File .\Tools\Scripts\build-mcp-installer.ps1
powershell -ExecutionPolicy Bypass -File .\Tools\Scripts\build-setup.ps1
```

Don't skip the `ContentPipeline` line: in a fresh copy `build-editor.ps1` alone fails with
`Failed to create processor 'SkinnedModelProcessor'`. The first build compiles all game content and takes a few minutes.
Results:

- `Builds\Anvil\Anvil.exe`
- `Builds\McpInstaller\anvil-mcp.exe`
- `Builds\Setup\obsidian-setup.exe`

Each script ends with `Done:`, `Installer ready:` or `Setup ready:`. Anything else is a failure: stop and fix it.

## 4. Package

Still in `obsidian-release`:

```powershell
$out = "Builds\Release-$version"
New-Item -ItemType Directory -Force $out | Out-Null
$zip = "$out\Anvil-$version-win-x64.zip"

# Leaves out FMOD and debug symbols. The zip holds one folder, Anvil.
& "$env:SystemRoot\System32\tar.exe" -a -c -f $zip --exclude='*.pdb' --exclude='Anvil/fmod.dll' --exclude='Anvil/fmodL.dll' -C Builds Anvil
Copy-Item Builds\McpInstaller\anvil-mcp.exe "$out\anvil-mcp-$version-win-x64.exe"
Copy-Item Builds\Setup\obsidian-setup.exe $out

Get-ChildItem $out -Include *.zip, *.exe -Recurse | Get-FileHash -Algorithm SHA256 |
    ForEach-Object { "$($_.Hash.ToLower())  $(Split-Path $_.Path -Leaf)" } | Set-Content "$out\SHA256SUMS.txt" -Encoding ascii
Get-ChildItem $out
```

GitHub's limit is 2 GiB per file.

## 5. Test the package

Test the zip, not the build folder:

```powershell
# No output = no FMOD files or symbols inside.
& "$env:SystemRoot\System32\tar.exe" -tf $zip | Select-String 'fmodL?\.dll$|\.pdb$'

New-Item -ItemType Directory -Force Builds\ReleaseTest | Out-Null
& "$env:SystemRoot\System32\tar.exe" -xf $zip -C Builds\ReleaseTest
Start-Process Builds\ReleaseTest\Anvil\Anvil.exe
& "$out\anvil-mcp-$version-win-x64.exe" --help
```

- [ ] Anvil opens and the viewport shows the scene. An `FMOD init FAILED` line in the Console is expected.
- [ ] Play and Stop work.
- [ ] **Window > MCP**: tick Enable, press Apply. **Log Status** prints `listener=running`.
- [ ] `anvil-mcp-<version>-win-x64.exe --harness all --dry-run` lists the files it would change. It needs the previous step first.

## 6. Publish

Save this as `Builds\release-notes.md`, with the version and the main changes filled in:

```markdown
## Changes
- ...

## Install the editor
Download and run `obsidian-setup.exe`. It downloads the source, installs the editor and helps you add FMOD for sound.
Windows may warn because the file is not signed.

## Or by hand
1. Install the .NET 10 SDK and Git.
2. `git clone --branch vVERSION https://github.com/pmdroide/obsidian.git`
3. Unzip `Anvil-VERSION-win-x64.zip` into `obsidian\Builds`.
4. In `obsidian\Engine`, run `dotnet tool restore`. In `obsidian`, run
   `dotnet build ContentPipeline\ContentPipeline.csproj -c Release`. Importing assets needs both.
5. Run `obsidian\Builds\Anvil\Anvil.exe`.

Sound needs FMOD Engine 2.02.25 from https://www.fmod.com/download: copy the x64 `fmod.dll` and `fmodL.dll` to
`Builds\Anvil` and to `Engine\thirdparty\fmod`.

## Connect an AI client (optional)
1. In Anvil: Window > MCP > Enable > Apply.
2. Run `anvil-mcp-VERSION-win-x64.exe`, choose your client, then restart that client.
```

Create a **draft**, which only maintainers can see:

```powershell
gh release create "v$version" (Get-ChildItem $out).FullName --draft --verify-tag --title "Obsidian $version" --notes-file Builds\release-notes.md
```

Or on the website: **Releases > Draft a new release**, choose the tag, paste the notes, drop in the four files, **Save draft**.

Look over the draft, then press **Publish release** or run `gh release edit "v$version" --draft=false`.

## 7. Afterwards

1. Download `obsidian-setup.exe` from the release page and run it with an empty folder: it must download the editor, not
   build it.
2. If there was an earlier release, install it in another empty folder, start its Anvil and accept the update. It must
   come back on the new version.
3. Remove the build copy, from the main checkout: `git worktree remove --force ..\obsidian-release`. This also deletes the
   packages in it.

If a release is broken, don't replace its files. Fix it and release a new PATCH version.

## Rules for agents

- **Ask the owner before** pushing a commit or tag, creating the draft, and publishing. Approval of one is not approval of
  the next. Building, packaging and testing locally need no approval.
- Never commit anything in `Builds/`, and never upload `fmod.dll` or `fmodL.dll`, even if asked to "include everything":
  point to the FMOD note above first.
- Don't build a release from a dirty working tree, and don't stash or discard someone's changes to clean it. Tell the owner.
- Don't change an existing tag. If `v<version>` exists, ask for a new version.
- `gh auth login` is interactive: ask the owner to run it. Never ask for or print a token, and don't show
  `%LOCALAPPDATA%\Anvil\Mcp\settings.json`, which holds the MCP token.
- Close only the Anvil process you started. Run `anvil-mcp` with `--dry-run` or `--help` only: a real run changes the
  owner's AI client settings.
- `$version` and `$out` are lost if your shell starts fresh for each command. Set them again every time.
- Report what you ran, each checkbox in step 5 as passed, failed or not tested, file sizes, checksums and the draft's link.

## Problems

| Problem | Fix |
|---|---|
| `Anvil is running; files ... can not be replaced` | Close Anvil and build again. |
| `Failed to create processor 'SkinnedModelProcessor'` | Build `ContentPipeline` first (step 3), then run the script again. |
| Script is blocked | Use `powershell -ExecutionPolicy Bypass -File ...` as above. |
| Removed assets are still in the build | `.\Tools\Scripts\clean.ps1`, then `build-editor.ps1 -Clean`. |
| `Anvil MCP settings were not found` | Enable MCP in Anvil and press Apply first. |
| Imports or saving fail in the released editor | It is not inside a checkout: unzip into `obsidian\Builds`. |
| The log of an older version asks for FMOD `2.02.37` | It means **2.02.25**; the number was printed wrongly. |
