#!/usr/bin/env python3
"""Launch the packaged GUI and ensure it survives initial Avalonia startup."""
import os
import signal
import subprocess
import sys
import time

if len(sys.argv) != 2:
    print("Usage: smoke-test-gui.py <packaged-executable>", file=sys.stderr)
    raise SystemExit(2)

executable = sys.argv[1]
env = os.environ.copy()
process = subprocess.Popen([executable], env=env)
try:
    deadline = time.monotonic() + 8
    while time.monotonic() < deadline:
        code = process.poll()
        if code is not None:
            raise RuntimeError(f"GUI process exited during startup (exit code {code}).")
        time.sleep(0.25)
    print(f"GUI process remained active for 8 seconds: {executable}")
finally:
    if process.poll() is None:
        if os.name == "nt":
            subprocess.run(
                ["taskkill", "/PID", str(process.pid), "/T", "/F"],
                stdout=subprocess.DEVNULL,
                stderr=subprocess.DEVNULL,
                check=False,
            )
        else:
            process.send_signal(signal.SIGTERM)
        try:
            process.wait(timeout=3)
        except subprocess.TimeoutExpired:
            process.kill()
            process.wait()
