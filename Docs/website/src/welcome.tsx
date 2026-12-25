import { useEffect, useState } from 'react';
import { ArrowRight, Check, Copy } from 'lucide-react';
import { DownloadButton } from './header-actions';
import { docHref } from './docs';
import GameVideo from './game-video';

const CLIENTS = [
  { id: 'installer', label: 'Installer', code: '.\\Tools\\Scripts\\install-mcp.ps1' },
  { id: 'claude', label: 'Claude Code', code: '.\\Tools\\Scripts\\install-mcp.ps1 --harness claudecode' },
  { id: 'cursor', label: 'Cursor', code: '.\\Tools\\Scripts\\install-mcp.ps1 --harness cursor' },
  { id: 'codex', label: 'Codex', code: '.\\Tools\\Scripts\\install-mcp.ps1 --harness codex' },
  { id: 'vscode', label: 'VS Code', code: '.\\Tools\\Scripts\\install-mcp.ps1 --harness vscode' },
];

const GUIDES = [
  { tone: 'lilac', title: 'Build a world', description: 'Scenes, GameObjects, components, and how a game moves between them.', slug: 'scene/game-flow' },
  { tone: 'mint', title: 'Write behaviour', description: 'C# scripts for input, animation, audio and gameplay.', slug: 'code/script-behaviours' },
  { tone: 'butter', title: 'Light a scene', description: 'The sun, skybox, fog, probes and the settings that keep a frame clean.', slug: 'rendering/lighting-and-fog' },
];

const MORE_GUIDES = [
  { topic: 'Editor', title: 'Map Editor', slug: 'editor/map-editor' },
  { topic: 'Editor', title: 'Model Editor & Texture Painting', slug: 'editor/model-editor' },
  { topic: 'Physics', title: 'Destructible Structures', slug: 'physics/destructible' },
  { topic: 'Gameplay', title: 'NPCs & Navigation', slug: 'gameplay/npcs' },
  { topic: 'UI', title: 'UI Components', slug: 'ui/components' },
];

function McpInstall() {
  const [client, setClient] = useState(CLIENTS[0]);
  const [copied, setCopied] = useState('');
  const copy = () => navigator.clipboard?.writeText(client.code).then(() => setCopied(client.id), () => { /* The command stays selectable. */ });
  return (
    <div className="panel">
      <div className="panel-tabs" role="group" aria-label="Choose your AI client">
        {CLIENTS.map((item) => <button key={item.id} type="button" aria-pressed={item.id === client.id} onClick={() => setClient(item)}>{item.label}</button>)}
      </div>
      <div className="panel-code">
        <code>{client.code}</code>
        <button type="button" className="icon-button" onClick={copy} aria-label="Copy command">{copied === client.id ? <Check size={16} /> : <Copy size={16} />}</button>
      </div>
      <p className="panel-note">Run it in PowerShell from the repository folder, after turning MCP on in Anvil. Restart your AI client afterwards.</p>
    </div>
  );
}

export default function WelcomePage() {
  useEffect(() => { document.title = 'Obsidian · An open source C# game engine'; }, []);
  return (
    <main id="main-content" className="welcome-main" tabIndex={-1}>
      <section className="hero wrap">
        <h1>A <a href={docHref('code/script-behaviours')}>C# game engine</a> with <a href={docHref('editor/architecture')}>its own editor</a></h1>
        <div className="hero-copy">
          <p>Obsidian runs on MonoGame and .NET. Build scenes in Anvil, write behaviour in C#, and ship a Windows game. Free and open source under the MIT license.</p>
          <div className="hero-actions">
            <DownloadButton large />
            <a className="button button-secondary" href={docHref()}>Read the docs</a>
          </div>
          <p className="hero-note">Windows 10 or 11, with the .NET 10 SDK. Each release explains how to set up the editor.</p>
        </div>
      </section>
      <GameVideo />
      <section className="editor-section wrap" aria-labelledby="editor-title">
        <div className="section-head">
          <h2 id="editor-title">Build the scene, then press Play</h2>
          <p>Anvil runs the engine in its viewport, next to the hierarchy, inspector, console and assets. The scene you edit is the scene you play.</p>
        </div>
        <figure className="editor-shot">
          <img src={`${import.meta.env.BASE_URL}anvil-editor.jpg`} width={1439} height={900} loading="lazy"
            alt="The Anvil editor playing a test scene: a row of plastic and metal spheres in the viewport, the hierarchy on the right, console and assets below." />
        </figure>
      </section>
      <section className="wrap" aria-labelledby="mcp-title">
        <div className="mcp-section">
          <div>
            <h2 id="mcp-title">Let your AI assistant work in the editor</h2>
            <p>Anvil has a built-in MCP server. Your assistant can look at the open scene, and, if you allow it, create objects, add components, save and press Play. It starts read-only and only listens on your own computer.</p>
            <ol>
              <li>Open Anvil, then <strong>Window &gt; MCP</strong>.</li>
              <li>Tick <strong>Enable MCP</strong> and press <strong>Apply</strong>.</li>
              <li>Run the installer and pick your client.</li>
            </ol>
            <a className="text-link" href={docHref('mcp/install')}>Full setup guide</a>
          </div>
          <McpInstall />
        </div>
      </section>
      <section className="guides wrap" aria-labelledby="guides-title">
        <h2 id="guides-title">Start with a guide</h2>
        <div className="guide-grid">
          {GUIDES.map(({ tone, title, description, slug }) => (
            <a key={slug} className={`guide guide-${tone}`} href={docHref(slug)}>
              <h3>{title}</h3><p>{description}</p><ArrowRight size={22} strokeWidth={1.6} />
            </a>
          ))}
        </div>
        <ul className="guide-list">
          {MORE_GUIDES.map(({ topic, title, slug }) => (
            <li key={slug}><a href={docHref(slug)}><span>{topic}</span><strong>{title}</strong><ArrowRight size={18} strokeWidth={1.6} /></a></li>
          ))}
        </ul>
      </section>
    </main>
  );
}
