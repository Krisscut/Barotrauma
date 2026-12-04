#!/usr/bin/env python3
# MODIFIED: "two worlds" fork. Marks the world statics owned by a task as moved in the inventory.
# Usage: scripts/two-worlds/mark-moved.py T10 [T11 ...]
import sys, pathlib
root = pathlib.Path(__file__).resolve().parents[2]
path = root / "docs/two-worlds/static-inventory.csv"
lines = path.read_text().splitlines()
h = lines[0].split(';'); i = {n: j for j, n in enumerate(h)}
tasks = set(sys.argv[1:]); n = 0
for k in range(1, len(lines)):
    c = lines[k].split(';')
    if c[i['category']] == 'world' and c[i['owner']] in tasks:
        c[i['status']] = 'moved'; lines[k] = ';'.join(c); n += 1
path.write_text('\n'.join(lines) + '\n')
print(f"{n} lines marked moved for {', '.join(sorted(tasks))}")
