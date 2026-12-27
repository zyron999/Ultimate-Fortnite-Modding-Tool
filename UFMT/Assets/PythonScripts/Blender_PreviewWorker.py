"""Persistent background Blender process for UFMT preview renders."""
import base64
import json
import os
from pathlib import Path
import runpy
import sys
import traceback
import time

import bpy

SCRIPTS = {
    "Ch1": Path(__file__).resolve().with_name("Blender_RenderPreviewCh1.py"),
    "Ch2": Path(__file__).resolve().with_name("Blender_RenderPreviewCh2.py"),
}


def write_status(path, content):
    temp = path.with_suffix(path.suffix + ".tmp")
    temp.write_text(content, encoding="utf-8")
    os.replace(temp, path)


def render_preview(baseline, request_id, chapter, encoded_data):
    job_start = time.perf_counter()
    data = json.loads(base64.b64decode(encoded_data))
    output_path = Path(data["RenderPath"]).resolve()
    staging_path = output_path.with_name(
        f".{output_path.stem}.ufmt-{request_id}.png"
    )

    # startup scene (without changing user preferences or disabling addons)
    reset_start = time.perf_counter()
    if "FINISHED" not in bpy.ops.wm.open_mainfile(
        filepath=str(baseline), load_ui=False, use_scripts=False
    ):
        raise RuntimeError("Could not reset Blender to its startup scene.")
    reset_elapsed = time.perf_counter() - reset_start

    # Don't let a failed render overwrite the previous successful preview
    data["RenderPath"] = str(staging_path)
    payload = base64.b64encode(json.dumps(data).encode("utf-8")).decode("ascii")

    original_argv = sys.argv
    try:
        script = str(SCRIPTS[chapter])
        sys.argv = [script, "--", payload]
        script_start = time.perf_counter()
        script_globals = runpy.run_path(script, run_name="__main__")
        script_elapsed = time.perf_counter() - script_start

        if not staging_path.is_file() or staging_path.stat().st_size == 0:
            raise RuntimeError("Blender did not produce the preview PNG.")

        os.replace(staging_path, output_path)
    finally:
        sys.argv = original_argv
        staging_path.unlink(missing_ok=True)

    job_elapsed = time.perf_counter() - job_start
    stages = {"Scene reset": reset_elapsed}
    script_timings = script_globals.get("profile_timings")
    if script_timings:
        stages.update(script_timings)
    else:
        stages["Render script (not instrumented)"] = script_elapsed

    stages["Other worker overhead"] = max(0.0, job_elapsed - sum(stages.values()))
    lines = ["OK"]
    for name, duration in stages.items():
        lines.append(f"[Profile] {name:<30} {duration:.3f}s")
    lines.append(f"[Profile] {'Blender job total':<30} {job_elapsed:.3f}s")
    return "\n".join(lines)


def main():
    directory = Path(sys.argv[-2])
    parent_pid = int(sys.argv[-1])
    baseline = directory / "startup.blend"
    request_file = directory / "request.txt"

    # if UFMT crashes while idle
    parent_handle = None
    if os.name == "nt":
        import ctypes
        from ctypes import wintypes

        kernel32 = ctypes.WinDLL("kernel32", use_last_error=True)
        kernel32.OpenProcess.argtypes = [wintypes.DWORD, wintypes.BOOL, wintypes.DWORD]
        kernel32.OpenProcess.restype = wintypes.HANDLE
        kernel32.WaitForSingleObject.argtypes = [wintypes.HANDLE, wintypes.DWORD]
        kernel32.WaitForSingleObject.restype = wintypes.DWORD
        kernel32.CloseHandle.argtypes = [wintypes.HANDLE]
        kernel32.CloseHandle.restype = wintypes.BOOL
        parent_handle = kernel32.OpenProcess(0x00100000, False, parent_pid)
        if not parent_handle:
            raise OSError("Could not open UFMT's process handle.")

    def parent_is_alive():
        if os.name == "nt":
            return kernel32.WaitForSingleObject(parent_handle, 0) == 0x102
        return os.getppid() == parent_pid

    try:
        try:
            for script in SCRIPTS.values():
                if not script.is_file():
                    raise FileNotFoundError(script)

            if "FINISHED" not in bpy.ops.wm.save_as_mainfile(filepath=str(baseline), copy=True):
                raise RuntimeError("Could not save the temporary Blender startup scene.")

            write_status(directory / "ready.txt", str(os.getpid()))
        except Exception:
            write_status(directory / "startup-error.txt", traceback.format_exc())
            raise

        # No stdin, networking, or Blender API calls on a secondary thread
        while parent_is_alive() and directory.is_dir():
            if not request_file.is_file():
                time.sleep(0.05)
                continue

            request_id, chapter, encoded_data = request_file.read_text(
                encoding="utf-8"
            ).split(" ", 2)
            request_file.unlink()
            result_path = directory / f"result-{request_id}.txt"
            write_status(directory / f"accepted-{request_id}.txt", "OK")

            try:
                result = render_preview(baseline, request_id, chapter, encoded_data)
            except Exception:
                write_status(result_path, "ERROR\n" + traceback.format_exc())
            else:
                write_status(result_path, result)
    finally:
        if parent_handle:
            kernel32.CloseHandle(parent_handle)


if __name__ == "__main__":
    try:
        main()
    except Exception:
        # Catch failures even before the scene has been saved
        directory = Path(sys.argv[-2])
        if directory.is_dir():
            try:
                write_status(directory / "startup-error.txt", traceback.format_exc())
            except OSError:
                pass
        raise
