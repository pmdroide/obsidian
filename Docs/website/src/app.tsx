import { lazy, Suspense, useEffect, useState } from 'react';
import { BookOpen, Bot, Moon, Sun } from 'lucide-react';
import { DownloadButton, GitHubButton } from './header-actions';
import WelcomePage from './welcome';
import { docHref, GITHUB_URL, RELEASES_URL } from './docs';

const DocsPage = lazy(() => import('./devdocs'));

export default function App() {
  const [route, setRoute] = useState(() => window.location.hash.slice(1) || '/');
  const [theme, setTheme] = useState(() => document.documentElement.dataset.theme === 'light' ? 'light' : 'dark');

  useEffect(() => {
    const onHashChange = () => setRoute(window.location.hash.slice(1) || '/');
    window.addEventListener('hashchange', onHashChange);
    return () => window.removeEventListener('hashchange', onHashChange);
  }, []);

  useEffect(() => {
    document.documentElement.dataset.theme = theme;
    try { localStorage.setItem('theme', theme); } catch { /* Storage can be unavailable. */ }
  }, [theme]);

  useEffect(() => {
    window.scrollTo(0, 0);
  }, [route]);

  const isWelcome = route === '/';
  const isMcp = route.startsWith('/docs/mcp/');

  return (
    <div className={isWelcome ? 'site welcome-site' : 'site docs-site'}>
      <a className="skip-link" href="#main-content" onClick={(event) => {
        event.preventDefault();
        document.getElementById('main-content')?.focus();
      }}>Skip to content</a>
      <header className="site-header">
        <div className="header-inner">
          <a href="#/" className="brand" aria-label="Obsidian home">
            <img src={`${import.meta.env.BASE_URL}logo.png`} alt="" className="brand-logo" />
            <span>Obsidian</span>
          </a>
          <nav className="header-nav" aria-label="Main navigation">
            <a href={docHref()} className={!isWelcome && !isMcp ? 'nav-link nav-active' : 'nav-link'}><BookOpen size={16} /><span>Docs</span></a>
            <a href={docHref('mcp/install')} className={isMcp ? 'nav-link nav-active' : 'nav-link'}><Bot size={16} /><span>MCP</span></a>
          </nav>
          <div className="header-actions">
            <GitHubButton />
            <DownloadButton />
            <button className="icon-button" onClick={() => setTheme(theme === 'dark' ? 'light' : 'dark')}
              aria-label={`Switch to ${theme === 'dark' ? 'light' : 'dark'} theme`}>
              {theme === 'dark' ? <Sun size={16} /> : <Moon size={16} />}
            </button>
          </div>
        </div>
      </header>
      {isWelcome ? <WelcomePage /> : <Suspense fallback={<main id="main-content" className="docs-loading" tabIndex={-1} role="status">Loading documentation…</main>}><DocsPage key={route.split('?')[0]} route={route} /></Suspense>}
      <footer className="site-footer">
        <a className="footer-brand" href="#/">Obsidian</a>
        <p>An open source C# game engine.</p>
        <a href={RELEASES_URL} target="_blank" rel="noreferrer">Releases</a>
        <a href={`${GITHUB_URL}/blob/HEAD/LICENSE`} target="_blank" rel="noreferrer">MIT license</a>
      </footer>
    </div>
  );
}
