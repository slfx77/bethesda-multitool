# SPDX-License-Identifier: 0BSD
"""Import paths of the gate-2 scripts: this directory, gate 1a's (``tools/scripts/gate1a``, imported unchanged) and the
repository's ``tools/scripts/gate2`` (the cover tools and their probes), so a staged copy of these scripts outside the
repository's gate2 directory still finds them. Importing this module sets the paths; nothing else happens."""

import os
import sys

HERE = os.path.dirname(os.path.abspath(__file__))


def repository_scripts():
    """``tools/scripts`` of the repository that holds this file (the directory with Directory.Build.props above it)."""
    directory = HERE
    while True:
        if os.path.isfile(os.path.join(directory, 'Directory.Build.props')):
            return os.path.join(directory, 'tools', 'scripts')
        parent = os.path.dirname(directory)
        if parent == directory:
            return None
        directory = parent


def gate1a_directory():
    beside = os.path.normpath(os.path.join(HERE, os.pardir, 'gate1a'))
    if os.path.isfile(os.path.join(beside, 'run_gate1a.py')):
        return beside
    scripts = repository_scripts()
    candidate = os.path.join(scripts, 'gate1a') if scripts else None
    if candidate and os.path.isfile(os.path.join(candidate, 'run_gate1a.py')):
        return candidate
    raise SystemExit('tools/scripts/gate1a (run_gate1a.py) was not found beside %s or in its repository' % HERE)


SCRIPTS = repository_scripts()
REPOSITORY = os.path.dirname(os.path.dirname(SCRIPTS)) if SCRIPTS else None
GATE1A = gate1a_directory()
GATE2_ORIGINALS = os.path.join(SCRIPTS, 'gate2') if SCRIPTS else HERE
for _path in (GATE2_ORIGINALS, GATE1A, HERE):
    if _path not in sys.path:
        sys.path.insert(0, _path)
