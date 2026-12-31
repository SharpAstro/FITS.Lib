"""Times several ReleasedSpeed programs against each other, in turns part by part, so that whatever else the machine does falls on all of them alike.

usage: python compare.py <folder of make-files.py> <name>=<program> <name>=<program> ... [--seconds S] [--rounds R] [--only words]

The first program is what the others are compared with. The table has the time of each part's quickest run in ms, and says where a program's result is not the first one's.
"""
import os
import re
import subprocess
import sys

options = {'--seconds': '0.15', '--rounds': '5', '--only': ''}
rest = sys.argv[1:]
for name in options:
    if name in rest:
        at = rest.index(name)
        options[name] = rest[at + 1]
        del rest[at:at + 2]
if len(rest) < 2 or any('=' not in p for p in rest[1:]):
    sys.exit(__doc__)
assets = rest[0]
# Windows starts no program by a relative path with forward slashes in it.
programs = [(name, os.path.abspath(program)) for name, program in (p.split('=', 1) for p in rest[1:])]


def run(program, *more):
    start = ['dotnet', program] if program.endswith('.dll') else [program]
    done = subprocess.run([*start, assets, *more], capture_output=True, text=True, encoding='utf-8')
    if done.returncode != 0:
        sys.exit(f'{program} ended with {done.returncode}: {done.stderr[-800:]}')
    return done.stdout


parts = run(programs[0][1], '--list', '--only', options['--only']).splitlines()
names = [name for name, _ in programs]
print('| time of the quickest run, ms | ' + ' | '.join(names) + ' |')
print('| --- |' + ' ---: |' * len(names))
sums = dict.fromkeys(names, 0.0)
for part in parts:
    quickest = {}
    results = {}
    for _ in range(int(options['--rounds'])):
        for name, program in programs:
            for line in run(program, '--only', part, '--seconds', options['--seconds'], '--rounds', '1').splitlines():
                found = re.match(r'^(.+?)\s+([\d.]+)\s+([\d.]+)\s+([0-9a-f]{16})$', line)
                if found and found.group(1) == part:
                    quickest[name] = min(quickest.get(name, 1e18), float(found.group(3)))
                    results.setdefault(name, set()).add(found.group(4))
    first = quickest[names[0]]
    cells = [f'{first:.2f}']
    for name in names[1:]:
        other = '' if results[name] == results[names[0]] else ', another result'
        cells.append(f'{quickest[name]:.2f} ({100 * (quickest[name] / first - 1):+.0f}%{other})')
    for name in names:
        sums[name] += quickest[name] / first
    print(f'| {part} | ' + ' | '.join(cells) + ' |', flush=True)
print('| all parts, each counted alike | ' + ' | '.join(f'{100 * sums[name] / len(parts):.0f}%' for name in names) + ' |')
