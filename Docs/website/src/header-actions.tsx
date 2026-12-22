import { useEffect, useState } from 'react';
import { Download, Star } from 'lucide-react';
import Github from './github-icon';
import { GITHUB_URL, RELEASES_URL, REPO_API_URL } from './docs';

const CACHE_KEY = 'stars';

// Live star count; the button still works without it (offline, or GitHub's rate limit).
function useStars(): number | null {
  const [stars, setStars] = useState<number | null>(() => {
    try {
      const cached = sessionStorage.getItem(CACHE_KEY);
      return cached === null ? null : Number(cached);
    } catch { return null; }
  });
  useEffect(() => {
    if (stars !== null) return;
    const abort = new AbortController();
    fetch(REPO_API_URL, { signal: abort.signal })
      .then((response) => response.ok ? response.json() : null)
      .then((repo) => {
        if (typeof repo?.stargazers_count !== 'number') return;
        setStars(repo.stargazers_count);
        try { sessionStorage.setItem(CACHE_KEY, String(repo.stargazers_count)); } catch { /* Storage can be unavailable. */ }
      })
      .catch(() => { /* Keep the button without a count. */ });
    return () => abort.abort();
  }, [stars]);
  return stars;
}

export function GitHubButton() {
  const stars = useStars();
  return (
    <a className="github-button" href={GITHUB_URL} target="_blank" rel="noreferrer"
      aria-label={stars === null ? 'GitHub repository' : `GitHub repository, ${stars} ${stars === 1 ? 'star' : 'stars'}`}>
      <span className="github-name"><Github size={15} /><span>GitHub</span></span>
      {stars !== null && <span className="github-stars"><Star size={13} />{new Intl.NumberFormat('en', { notation: 'compact' }).format(stars)}</span>}
    </a>
  );
}

export function DownloadButton({ large = false }: { large?: boolean }) {
  return (
    <a className={large ? 'button button-primary' : 'download-button'} href={RELEASES_URL} target="_blank" rel="noreferrer">
      <Download size={large ? 18 : 15} /><span>{large ? 'Download for Windows' : 'Download'}</span>
    </a>
  );
}
