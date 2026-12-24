"""Compares two capture folders: per-pixel difference of the pictures and frame times of the benchmarks.

    python compare.py <reference-dir> <new-dir>
"""
import glob, json, os, sys
import numpy as np
from PIL import Image

ref, new = sys.argv[1], sys.argv[2]
print(f"{'picture':14}{'mean':>8}{'p99':>6}{'max':>5}{'% > 8':>8}")
for path in sorted(glob.glob(os.path.join(ref, '*.png'))):
    other = os.path.join(new, os.path.basename(path))
    name = os.path.basename(path)[:-4]
    if not os.path.exists(other):
        print(f'{name:14} missing'); continue
    a = np.asarray(Image.open(path).convert('RGB'), np.int16)
    b = np.asarray(Image.open(other).convert('RGB'), np.int16)
    if a.shape != b.shape:
        print(f'{name:14} size {a.shape} / {b.shape}'); continue
    d = np.abs(a - b).max(axis=2)
    print(f'{name:14}{d.mean():8.3f}{np.percentile(d, 99):6.0f}{d.max():5}{(d > 8).mean() * 100:8.3f}')

benches = sorted(glob.glob(os.path.join(ref, '*.bench.json')))
if benches:
    print(f"\n{'frame ms (p50)':14}{'wall':>8}{'->':>8}{'change':>9}{'gpu':>8}{'->':>8}")
for path in benches:
    other = os.path.join(new, os.path.basename(path))
    if not os.path.exists(other):
        continue
    a, b = json.load(open(path)), json.load(open(other))
    wa, wb = a['wall']['p50'], b['wall']['p50']
    ga = a['gpu']['p50'] if a.get('gpu') else float('nan')
    gb = b['gpu']['p50'] if b.get('gpu') else float('nan')
    print(f"{os.path.basename(path)[:-11]:14}{wa:8.2f}{wb:8.2f}{(wb / wa - 1) * 100:+8.1f}%{ga:8.2f}{gb:8.2f}")
