"""Reference pictures and frame times of the fixed scene set.

    python capture.py <out-dir> [--engine <Engine.exe folder>] [--bench]

Pictures use --bench for its fixed 1/60 s clock and seeded script random, so two runs can be compared.
--bench also writes the longer frame-time measurement of every scene (<name>.bench.json).
"""
import argparse, os, subprocess, sys

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), '..', '..', '..', '..'))
SCENES = [  # name, scene, extra arguments
    ('lookdev', 'LookDev', []),                      # lit interior and probes
    ('materials', 'MaterialLab', []),
    ('source2', 'Source2MaterialTest', []),
    ('water', 'WaterTest', []),
    ('weather', 'WeatherTest', []),                  # outdoor, fog, rain
    ('godrays', 'GodRayTest', []),                   # fog volume
    ('particles', 'ParticleTest', ['--play']),
    ('animation', 'AnimationTest', ['--play']),      # skinned characters
    ('glass', 'CollisionTest', ['--play']),
    ('foliage', 'FoliageTest', []),
    ('menu', 'MainMenu', ['--play']),                # Vista
    ('uishowcase', 'UIShowcase', ['--play']),        # Vista
]

def main():
    p = argparse.ArgumentParser()
    p.add_argument('out')
    p.add_argument('--engine', default=os.path.join(ROOT, 'Engine', 'bin', 'Debug', 'net10.0-windows'))
    p.add_argument('--bench', action='store_true')
    p.add_argument('--only', nargs='*')
    a = p.parse_args()
    out = os.path.abspath(a.out)
    os.makedirs(out, exist_ok=True)
    failed = []
    for name, scene, extra in SCENES:
        if a.only and name not in a.only:
            continue
        base = [os.path.join(a.engine, 'Engine.exe'), '--scene', f'Scenes/{scene}.obsc', '--size', '1280x720'] + extra
        runs = [('shot', ['--bench', os.path.join(out, name + '.shot.json'), '--bench-warmup', '150',
                          '--bench-frames', '30', '--shot', os.path.join(out, name + '.png')])]
        if a.bench:
            runs.append(('bench', ['--bench', os.path.join(out, name + '.bench.json')]))
        for kind, args in runs:
            try:
                code = subprocess.run(base + args, cwd=a.engine, timeout=240).returncode
            except subprocess.TimeoutExpired:
                code = 'timeout'
            print(name, kind, code, flush=True)
            if code != 0:
                failed.append((name, kind, code))
    print('failed:', failed)
    sys.exit(1 if failed else 0)

main()
