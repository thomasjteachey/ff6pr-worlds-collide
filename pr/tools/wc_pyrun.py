"""Run another Python script and capture its output: a new process, or inside the game.

    p = wc_pyrun.run(["script.py", "arg", ...], cwd=..., env=...)   # p.returncode, p.stdout, p.stderr

On a PC with Python it's `subprocess.run([sys.executable, script, ...])`. Inside the game (the plugin's
PrKit EmbeddedPython, 2026-11-29: the player zip has no python.exe, so there is no process to start)
the script runs in this interpreter through sys._prkit_sandbox: fresh modules (none of the caller's
WC or porter modules are visible to it, and its own are dropped afterwards), its own argv, path,
working folder and environment, everything put back when it ends. Its stdout and stderr are captured
here. A seed made that way is the same as one made by a new process (tools/wc_seed.py's wc_run.py).
"""
import io
import os
import subprocess
import sys


def embedded():
    return getattr(sys, "_prkit_embedded", False)


def run(argv, cwd=None, env=None):
    """argv = [script, args...]; env: the full environment (as subprocess's env=)."""
    if not embedded():
        return subprocess.run([sys.executable] + list(argv), cwd=cwd, capture_output=True, text=True,
                              encoding="utf-8", errors="replace", env=env)
    out, err = io.StringIO(), io.StringIO()
    saved = sys.stdout, sys.stderr
    sys.stdout, sys.stderr = out, err
    try:
        code = sys._prkit_sandbox(argv[0], list(argv[1:]), dict(env) if env is not None else None, cwd)
    finally:
        sys.stdout, sys.stderr = saved
    return subprocess.CompletedProcess([sys.executable] + list(argv), code, out.getvalue(), err.getvalue())
