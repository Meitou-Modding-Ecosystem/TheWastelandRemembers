"""Fit the game-position -> map-coordinate transform from position samples the plugin sent.

Needs the context patch (plugin/context_extras.patch). After a play session, server/logs/position_samples.json holds
{town: [x, z]}. Towns also listed in config/geography.json anchors give pairs; this fits map = A * game + b
(per axis, with an optional axis swap) by least squares and prints the residual per town, so a wrong match shows up.
  python fit_map.py [position_samples.json]
Pure Python.
"""
import json
import os
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
SERVER = os.path.dirname(HERE)


def _line(xs, ys):
    n = len(xs)
    mx, my = sum(xs) / n, sum(ys) / n
    sxx = sum((x - mx) ** 2 for x in xs)
    if sxx == 0:
        return None
    a = sum((x - mx) * (y - my) for x, y in zip(xs, ys)) / sxx
    return a, my - a * mx


def _err(pairs, fx, fy):
    return sum((fx[0] * p[0] + fx[1] - m[0]) ** 2 + (fy[0] * p[1] + fy[1] - m[1]) ** 2 for p, m in pairs)


def fit(samples, anchors):
    pairs = [(tuple(samples[k]), tuple(anchors[k])) for k in samples if k in anchors]
    if len(pairs) < 4:
        return None, pairs
    best = None
    for swap in (False, True):
        pp = [((p[1], p[0]) if swap else p, m) for p, m in pairs]
        fx = _line([p[0] for p, _ in pp], [m[0] for _, m in pp])
        fy = _line([p[1] for p, _ in pp], [m[1] for _, m in pp])
        if not fx or not fy:
            continue
        e = _err(pp, fx, fy)
        if best is None or e < best[0]:
            best = (e, swap, fx, fy, pp)
    return best, pairs


def main():
    path = sys.argv[1] if len(sys.argv) > 1 else os.path.join(SERVER, "logs", "position_samples.json")
    samples = json.load(open(path, encoding="utf-8"))
    anchors = json.load(open(os.path.join(SERVER, "config", "geography.json"), encoding="utf-8"))["anchors"]
    best, pairs = fit(samples, anchors)
    print(f"{len(samples)} samples, {len(pairs)} match map anchors")
    if not best:
        print("Need at least 4 matching towns (walk through several towns, then run again).")
        return
    e, swap, fx, fy, pp = best
    print(f"swap axes: {swap}; map_lat = {fx[0]:.5f} * g + {fx[1]:.2f}; map_lng = {fy[0]:.5f} * g + {fy[1]:.2f}")
    for k in sorted(samples):
        if k in anchors:
            p = samples[k]
            q = (p[1], p[0]) if swap else p
            m = (fx[0] * q[0] + fx[1], fy[0] * q[1] + fy[1])
            print(f"  {k:30s} off by {((m[0]-anchors[k][0])**2 + (m[1]-anchors[k][1])**2) ** .5:6.1f} map units")


if __name__ == "__main__":
    main()
