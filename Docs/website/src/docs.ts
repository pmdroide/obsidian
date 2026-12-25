import {
  Atom, Bot, Boxes, Code2, Image, Joystick, Monitor, PackageOpen, Pencil,
  PersonStanding, Rocket, Volume2, BookOpen,
} from 'lucide-react';

export const GITHUB_URL = 'https://github.com/pmdroide/obsidian';

export const RELEASES_URL = `${GITHUB_URL}/releases/latest`;
export const REPO_API_URL = 'https://api.github.com/repos/pmdroide/obsidian';

export const TOPICS = [
  { id: 'getting-started', label: 'Getting Started', icon: Rocket },
  { id: 'mcp', label: 'AI & MCP', icon: Bot },
  { id: 'scene', label: 'Scene', icon: Boxes },
  { id: 'code', label: 'Code', icon: Code2 },
  { id: 'editor', label: 'Editor', icon: Pencil },
  { id: 'assets', label: 'Assets', icon: PackageOpen },
  { id: 'rendering', label: 'Rendering', icon: Image },
  { id: 'gameplay', label: 'Gameplay & Input', icon: Joystick },
  { id: 'physics', label: 'Physics & Destruction', icon: Atom },
  { id: 'animation', label: 'Animation', icon: PersonStanding },
  { id: 'ui', label: 'UI', icon: Monitor },
  { id: 'sound', label: 'Sound', icon: Volume2 },
  { id: 'exporting-standalone', label: 'Building & Exporting', icon: PackageOpen },
  { id: 'reference', label: 'Reference', icon: BookOpen },
];

// The engine's Markdown folder is the source of truth: no copies to keep in sync.
const ENGINE_MARKDOWN = import.meta.glob('../../markdown/**/*.md', {
  query: '?raw', import: 'default', eager: true,
}) as Record<string, string>;

const STARTER_MARKDOWN = import.meta.glob('./markdown/getting-started/*.md', {
  query: '?raw', import: 'default', eager: true,
}) as Record<string, string>;

type PageMetadata = { topic: string; slug: string; title: string };

const PAGE_METADATA: Record<string, PageMetadata> = {
  'Scenes_and_Game_Flow.md': { topic: 'scene', slug: 'game-flow', title: 'Scenes & Game Flow' },
  'Gameobject_Components.md': { topic: 'scene', slug: 'gameobject-components', title: 'GameObject Components' },
  'Persistent_GameObjects.md': { topic: 'scene', slug: 'persistent-gameobjects', title: 'Persistent GameObjects' },
  'Script_Behaviours.md': { topic: 'code', slug: 'script-behaviours', title: 'Script Behaviours' },
  'Editor_Architecture.md': { topic: 'editor', slug: 'architecture', title: 'Anvil Editor Architecture' },
  'Editor_MCP.md': { topic: 'mcp', slug: 'reference', title: 'MCP Server Reference' },
  'Importing Structure.md': { topic: 'assets', slug: 'importing', title: 'Importing Assets' },
  'Material_Component.md': { topic: 'rendering', slug: 'materials', title: 'Materials & Water' },
  'Scene_Lighting_and_Fog.md': { topic: 'rendering', slug: 'lighting-and-fog', title: 'Scene Lighting & Fog' },
  'Input Architecture.md': { topic: 'gameplay', slug: 'input', title: 'Input Architecture' },
  'Steam_Multiplayer.md': { topic: 'gameplay', slug: 'steam-multiplayer', title: 'Steam Multiplayer' },
  'Networking_Scripting.md': { topic: 'gameplay', slug: 'networking', title: 'Networking from Scripts' },
  'Releasing.md': { topic: 'exporting-standalone', slug: 'releasing', title: 'Releasing Anvil' },
  'Model_Editor.md': { topic: 'editor', slug: 'model-editor', title: 'Model Editor & Texture Painting' },
  'Map_Editor.md': { topic: 'editor', slug: 'map-editor', title: 'Map Editor' },
  'Cutscenes.md': { topic: 'editor', slug: 'cutscenes', title: 'Cutscenes' },
  'Generated_Materials.md': { topic: 'assets', slug: 'generated-materials', title: 'Generated Materials' },
  'Prefabs.md': { topic: 'scene', slug: 'prefabs', title: 'Prefabs' },
  'Layers_Tags_and_Roles.md': { topic: 'scene', slug: 'layers-tags-roles', title: 'Layers, Tags & Roles' },
  'Voxel_World.md': { topic: 'scene', slug: 'voxel-world', title: 'Voxel World' },
  'Water.md': { topic: 'rendering', slug: 'water', title: 'Water' },
  'Weather.md': { topic: 'rendering', slug: 'weather', title: 'Weather' },
  'Foliage_Wind.md': { topic: 'rendering', slug: 'foliage', title: 'Foliage & Wind' },
  'Particle_Systems.md': { topic: 'rendering', slug: 'particles', title: 'Particle Systems' },
  'Lightmaps.md': { topic: 'rendering', slug: 'lightmaps', title: 'Lightmaps' },
  'Level_of_Detail.md': { topic: 'rendering', slug: 'lod', title: 'Level of Detail' },
  'Source2_Look.md': { topic: 'rendering', slug: 'source2-look', title: 'Source 2 Look' },
  'Render_Features.md': { topic: 'rendering', slug: 'render-features', title: 'Render Features' },
  'Performance.md': { topic: 'rendering', slug: 'performance', title: 'Performance' },
  'Command_Line.md': { topic: 'gameplay', slug: 'command-line', title: 'Command Line' },
  'Input_Actions.md': { topic: 'gameplay', slug: 'input-actions', title: 'Input Actions' },
  'NPC_Navigation.md': { topic: 'gameplay', slug: 'npcs', title: 'NPCs & Navigation' },
  'Save_Data.md': { topic: 'gameplay', slug: 'save-data', title: 'Save Data' },
  'Breakables.md': { topic: 'physics', slug: 'breakables', title: 'Breakables' },
  'Breakable_Glass.md': { topic: 'physics', slug: 'glass', title: 'Breakable Glass' },
  'Destructible_Structures.md': { topic: 'physics', slug: 'destructible', title: 'Destructible Structures' },
  'Dismemberment.md': { topic: 'physics', slug: 'dismemberment', title: 'Dismemberment' },
  'Punch_Dungeon.md': { topic: 'physics', slug: 'punch-dungeon', title: 'Punch Dungeon' },
  'Cloth.md': { topic: 'physics', slug: 'cloth', title: 'Cloth' },
  'Bottle_Liquid.md': { topic: 'physics', slug: 'liquid', title: 'Bottle Liquid' },
  'UI_Components.md': { topic: 'ui', slug: 'components', title: 'UI Components' },
  'Audio_Spatial_and_Reverb.md': { topic: 'sound', slug: 'spatial-and-reverb', title: 'Spatial Audio & Reverb' },
  'Audio_Volume.md': { topic: 'sound', slug: 'volume', title: 'Audio Volume' },
  'Collisions_and_Interaction.md': { topic: 'gameplay', slug: 'collisions-and-interaction', title: 'Collisions & Interaction' },
  'Skeletal_Animation.md': { topic: 'animation', slug: 'skeletal-animation', title: 'Skeletal Animation' },
  'Ragdoll_Physics.md': { topic: 'animation', slug: 'ragdolls', title: 'Ragdoll Physics' },
  'VistaUI_Architecture.md': { topic: 'ui', slug: 'vista', title: 'Vista UI' },
  'Audio_Architecture.md': { topic: 'sound', slug: 'architecture', title: 'Audio Architecture' },
  'setup_fmod.md': { topic: 'sound', slug: 'setup-fmod', title: 'Setting Up FMOD' },
  'Exporting Shaders to Unity URP.md': { topic: 'exporting-standalone', slug: 'unity-urp', title: 'Exporting Shaders to Unity URP' },
};

export type DocPage = {
  slug: string;
  title: string;
  topic: string;
  content: string;
  source: string;
  filename: string;
};

export function headingId(text: string): string {
  return text.toLowerCase().replace(/[^\p{L}\p{N}_\s-]/gu, '').trim().replace(/\s/g, '-');
}

const enginePages: DocPage[] = Object.entries(ENGINE_MARKDOWN).map(([path, content]) => {
  const filename = path.replace('../../markdown/', '');
  const metadata = PAGE_METADATA[filename];
  const title = metadata?.title ?? content.match(/^#\s+(.+)$/m)?.[1] ?? filename.replace(/\.md$/, '').replace(/_/g, ' ');
  const topic = metadata?.topic ?? 'reference';
  return {
    slug: `${topic}/${metadata?.slug ?? headingId(filename.replace(/\.md$/, ''))}`,
    topic, title, content, filename, source: `Docs/markdown/${filename}`,
  };
});

const starterPages: DocPage[] = Object.entries(STARTER_MARKDOWN).map(([path, content]) => {
  const filename = path.replace('./markdown/', '');
  return {
    slug: filename.replace(/\.md$/, ''), topic: 'getting-started',
    title: content.match(/^#\s+(.+)$/m)?.[1] ?? filename,
    content, filename, source: `Docs/website/src/markdown/${filename}`,
  };
});

const mcpInstall = import.meta.glob('./markdown/mcp/install.md', {
  query: '?raw', import: 'default', eager: true,
}) as Record<string, string>;

const mcpPages: DocPage[] = Object.values(mcpInstall).map((content) => ({
  slug: 'mcp/install', topic: 'mcp', title: 'Install the MCP server',
  content, filename: 'mcp/install.md', source: 'Docs/website/src/markdown/mcp/install.md',
}));

/** Addresses that moved, so old bookmarks keep working. */
export const DOC_ALIASES: Record<string, string> = { 'editor/mcp': 'mcp/reference' };

const STARTER_ORDER = ['getting-started/introduction', 'getting-started/first-steps', 'getting-started/reporting-issues'];

export const DOC_PAGES = [...starterPages, ...mcpPages, ...enginePages].sort((a, b) => {
  const topicOrder = TOPICS.findIndex((topic) => topic.id === a.topic) - TOPICS.findIndex((topic) => topic.id === b.topic);
  if (topicOrder) return topicOrder;
  if (a.topic === 'getting-started') return STARTER_ORDER.indexOf(a.slug) - STARTER_ORDER.indexOf(b.slug);
  if (a.topic === 'mcp') return Number(b.slug === 'mcp/install') - Number(a.slug === 'mcp/install');
  return a.title.localeCompare(b.title);
});

export const DOC_SECTIONS = TOPICS.map((topic) => ({
  ...topic, pages: DOC_PAGES.filter((page) => page.topic === topic.id),
})).filter((topic) => topic.pages.length > 0);

export const DEFAULT_DOC = 'getting-started/introduction';

export function docHref(slug = DEFAULT_DOC, heading?: string): string {
  return `#/docs/${slug}${heading ? `?heading=${encodeURIComponent(heading)}` : ''}`;
}

export function sourceHref(source: string): string {
  return `${GITHUB_URL}/blob/HEAD/${source.split('/').map(encodeURIComponent).join('/')}`;
}

export function resolveMarkdownHref(href: string, page: DocPage): string {
  if (href.startsWith('#/')) return href;
  if (href.startsWith('#')) return docHref(page.slug, href.slice(1));
  if (/^(https?:|mailto:)/i.test(href)) return href;
  if (/^[a-z][a-z\d+.-]*:/i.test(href) && !/^[a-z]:[/\\]/i.test(href)) return '';

  const [path, fragment] = href.split('#');
  let decodedPath: string;
  try { decodedPath = decodeURIComponent(path); } catch { decodedPath = path; }
  const linkedPage = DOC_PAGES.find((doc) =>
    doc.filename === decodedPath || doc.filename === decodedPath.replace(/^\.\//, ''),
  );
  if (linkedPage) return docHref(linkedPage.slug, fragment);

  // Older guides use local Windows paths and ../Engine paths; make those useful on the web.
  const localPath = decodedPath.replace(/\\/g, '/').replace(/^.*\/obsidian\//i, '');
  const line = localPath.match(/:(\d+)$/)?.[1];
  const cleanPath = localPath.replace(/:\d+$/, '');
  const rootPath = cleanPath.replace(/^(?:\.\.\/)+(Engine|Editor|Vista|HelperSuite|ContentPipeline)\//, '$1/');
  if (/^(Engine|Editor|Vista|HelperSuite|ContentPipeline)\//.test(rootPath)) {
    return `${sourceHref(rootPath)}${line ? `#L${line}` : fragment ? `#${fragment}` : ''}`;
  }
  if (cleanPath.endsWith('.excalidraw')) return sourceHref(`Docs/excalidraw/${cleanPath.split('/').pop()}`);
  const url = new URL(cleanPath, `https://repository.local/${page.source}`);
  return `${sourceHref(url.pathname.slice(1))}${fragment ? `#${fragment}` : ''}`;
}
