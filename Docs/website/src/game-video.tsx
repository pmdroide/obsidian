import { useEffect, useRef, useState } from 'react';
import { Pause, Play } from 'lucide-react';
import { docHref } from './docs';

const HEADER_HEIGHT = 68;
const reducedMotion = () => window.matchMedia('(prefers-reduced-motion: reduce)').matches;

/** A game made with the engine. The card widens to the edges of the window while it scrolls up to the header. */
export default function GameVideo() {
  const figure = useRef<HTMLElement>(null);
  const video = useRef<HTMLVideoElement>(null);
  const [playing, setPlaying] = useState(false);
  const pausedByVisitor = useRef(false);

  useEffect(() => {
    const element = figure.current!;
    if (reducedMotion()) { element.style.setProperty('--grow', '1'); return; }
    let frame = 0;
    const update = () => {
      frame = 0;
      const top = element.getBoundingClientRect().top + window.scrollY;
      // From where the card is first seen (or the top of the page) until it reaches the header.
      const start = Math.max(0, top - window.innerHeight);
      const end = top - HEADER_HEIGHT;
      const grow = Math.min(1, Math.max(0, (window.scrollY - start) / Math.max(1, end - start)));
      element.style.setProperty('--grow', grow.toFixed(4));
    };
    const schedule = () => { frame ||= requestAnimationFrame(update); };
    update();
    window.addEventListener('scroll', schedule, { passive: true });
    window.addEventListener('resize', schedule);
    return () => {
      cancelAnimationFrame(frame);
      window.removeEventListener('scroll', schedule);
      window.removeEventListener('resize', schedule);
    };
  }, []);

  // Plays only while it can be seen, and never against the visitor's choice.
  useEffect(() => {
    const element = video.current!;
    pausedByVisitor.current = reducedMotion();
    const observer = new IntersectionObserver(([entry]) => {
      if (!entry.isIntersecting) element.pause();
      else if (!pausedByVisitor.current) element.play().catch(() => { /* Autoplay is blocked: the button still works. */ });
    });
    observer.observe(element);
    return () => observer.disconnect();
  }, []);

  const toggle = () => {
    const element = video.current!;
    pausedByVisitor.current = !element.paused;
    if (element.paused) element.play().catch(() => { /* The poster stays. */ });
    else element.pause();
  };

  return (
    <figure className="game-video" ref={figure}>
      <div className="game-stage">
        <div className="game-frame">
          <video ref={video} src={`${import.meta.env.BASE_URL}punch-dungeon.mp4`} poster={`${import.meta.env.BASE_URL}punch-dungeon.jpg`}
            muted loop playsInline preload="metadata" aria-label="Punch Dungeon: a boss fight in a small purple city, seen from above"
            onPlay={() => setPlaying(true)} onPause={() => setPlaying(false)} />
          <button type="button" className="video-toggle" onClick={toggle} aria-label={playing ? 'Pause video' : 'Play video'}>
            {playing ? <Pause size={18} /> : <Play size={18} />}
          </button>
        </div>
      </div>
      <figcaption className="wrap">Recorded in <a href={docHref('physics/punch-dungeon')}>Punch Dungeon</a>, a sample game that comes with the engine.</figcaption>
    </figure>
  );
}
