# FMOD (sound)

FMOD's license doesn't let this repository include its DLLs. Without them the engine and Anvil run with no sound.
You need FMOD Engine **2.02.25**, Windows x64. Other versions don't work.

## With the setup program

```powershell
.\obsidian-setup.exe --fmod-only                                  # asks for the checkout folder
.\obsidian-setup.exe --fmod-only --dir C:\Obsidian --fmod C:\Downloads\fmod
dotnet run --project Tools\Setup\Setup.csproj -- --fmod-only      # without the exe, from the repository root
```

It looks for an installed FMOD Engine. If there is none, it opens the download page, waits, and can start the installer it
finds in your Downloads folder. Then it checks the version and copies the DLLs. Downloading from FMOD needs a free account,
so that part stays with you.

## By hand

1. Sign in at [fmod.com/download](https://www.fmod.com/download). Under **FMOD Engine**, choose version **2.02.25** and
   download it for Windows.
2. Install it, keeping the default folder.
3. Copy `fmod.dll` and `fmodL.dll` from
   `C:\Program Files (x86)\FMOD SoundSystem\FMOD Studio API Windows\api\core\lib\x64` to `Engine\thirdparty\fmod\`.
   Create that folder if it is missing.
4. If you use a built editor, copy both to `Builds\Anvil\` too. Otherwise build the engine again.

The log then says `Audio: FMOD initialized. Loaded DLL is FMOD 2.02.25 ... MATCH`.
