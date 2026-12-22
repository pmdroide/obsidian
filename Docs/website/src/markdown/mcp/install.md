# Install the MCP server

MCP (Model Context Protocol) lets an AI assistant such as Claude Code, Cursor, Codex or VS Code work with the scene open in Anvil, the Obsidian editor. It can inspect objects and assets, and with your permission create and change things, save, and start or stop Play.

There is nothing separate to install for the server: it is part of Anvil. You only need to turn it on and register it with your AI client.

## What you need

- Windows 10 or 11.
- The [.NET 10 SDK](https://dotnet.microsoft.com/en-us/download/dotnet/10.0) and Git.
- An AI client that supports local MCP servers over HTTP.

## 1. Get Anvil running

```powershell
git clone https://github.com/pmdroide/obsidian.git
cd obsidian
.\Tools\Scripts\bootstrap.bat
dotnet run --project Editor\Anvil\Anvil.csproj
```

## 2. Turn MCP on

1. In Anvil, open **Window > MCP**.
2. Tick **Enable MCP**. Change the port only if `47831` is already in use.
3. Press **Apply**.

Leave Anvil running: your assistant talks to the open editor.

## 3. Register it with your AI client

In a second PowerShell window, from the `obsidian` folder:

```powershell
.\Tools\Scripts\install-mcp.ps1
```

Choose Claude Code, Cursor, Codex, VS Code, or several. The installer shows which files it will change before it writes anything, and backs up existing ones. Then restart the client.

To preview without changing anything, or to skip the questions:

```powershell
.\Tools\Scripts\install-mcp.ps1 --harness claudecode --dry-run
.\Tools\Scripts\install-mcp.ps1 --harness claudecode --yes
```

The names are `claudecode`, `cursor`, `codex`, `vscode` and `all`.

If PowerShell blocks the script, run it as `powershell -ExecutionPolicy Bypass -File .\Tools\Scripts\install-mcp.ps1`.

### Without the .NET SDK

A [release](https://github.com/pmdroide/obsidian/releases) can include `anvil-mcp-<version>-win-x64.exe`, the same installer as a single file. Run it, choose your client, and restart the client.

## 4. Check that it works

Ask your assistant:

> Use the anvil MCP to call editor_get_status and list the objects in the current scene.

## Allow changes

MCP starts **read-only**. To let the assistant edit the scene, clear **Read-only** in the MCP panel. Edits work while the scene is stopped, not during Play, and are only saved when you ask for a save.

## Register by hand

The installer is the easy way. To do it yourself, press **Copy token** in the MCP panel, then add a server with these values:

| Setting | Value |
|---|---|
| Type | Streamable HTTP |
| URL | `http://127.0.0.1:47831/mcp` |
| Header | `Authorization: Bearer <your token>` |

The token is a password for your editor. Don't commit it to a repository. Commands for each client are in the [MCP server reference](Editor_MCP.md#use-with-claude-code-and-codex-manually).

## Problems

| Symptom | What to check |
|---|---|
| `Anvil MCP settings were not found` | Turn MCP on in Anvil and press **Apply** first. |
| Connection refused | Anvil is running and the port in the client matches the panel. |
| HTTP 401 | The token was rotated. Run the installer again with `--replace`. |
| Tools are missing | Start a new session in the client. |
| `READ_ONLY` or `WRONG_MODE` | Clear **Read-only**, and stop Play. |

Every tool and its arguments are listed in the [MCP server reference](Editor_MCP.md).
