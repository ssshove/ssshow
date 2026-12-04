"""Exercise the native update dialogs and binary replacement on the Windows runner."""
import ctypes as c
from ctypes import wintypes as w
from hashlib import sha256
from pathlib import Path
import os
import subprocess
import tempfile
import time
from urllib.request import urlretrieve

ui = c.WinDLL("user32", use_last_error=True)
enum_callback = c.WINFUNCTYPE(w.BOOL, w.HWND, w.LPARAM)
ui.EnumWindows.argtypes = [enum_callback, w.LPARAM]
ui.EnumChildWindows.argtypes = [w.HWND, enum_callback, w.LPARAM]
ui.GetWindowThreadProcessId.argtypes = [w.HWND, c.POINTER(w.DWORD)]
ui.GetWindowTextW.argtypes = [w.HWND, w.LPWSTR, c.c_int]
ui.SendMessageTimeoutW.argtypes = [w.HWND, w.UINT, w.WPARAM, w.LPARAM, w.UINT, w.UINT, c.POINTER(c.c_size_t)]
ui.GetDlgItem.argtypes = [w.HWND, c.c_int]
ui.GetDlgItem.restype = w.HWND
ui.PostMessageW.argtypes = [w.HWND, w.UINT, w.WPARAM, w.LPARAM]

def handles(parent=None):
    found = []
    def visit(handle, unused):
        found.append(handle)
        return True
    if parent is None:
        ui.EnumWindows(enum_callback(visit), 0)
    else:
        ui.EnumChildWindows(parent, enum_callback(visit), 0)
    return found

def wait_and_accept(app, expected):
    titles = set()
    for _ in range(120):
        if app.poll() is not None:
            raise RuntimeError(f"Application exited with {app.returncode}, before {expected}")
        for handle in handles():
            pid = w.DWORD()
            ui.GetWindowThreadProcessId(handle, c.byref(pid))
            if pid.value != app.pid:
                continue
            title = c.create_unicode_buffer(512)
            ui.GetWindowTextW(handle, title, len(title))
            titles.add(title.value)
            if title.value != "Обновление ssshow":
                continue
            for child in handles(handle):
                value = c.create_unicode_buffer(1024)
                result = c.c_size_t()
                ui.SendMessageTimeoutW(child, 13, len(value), c.addressof(value), 2, 1000, c.byref(result))
                if expected not in value.value:
                    continue
                print("Observed dialog:", value.value, flush=True)
                yes = ui.GetDlgItem(handle, 6)
                if not yes or not ui.PostMessageW(yes, 0x00f5, 0, 0):
                    raise RuntimeError("Could not activate Yes")
                return
        time.sleep(0.5)
    raise RuntimeError(f"Missing dialog {expected}; observed window titles {titles!r}")

folder = Path(tempfile.mkdtemp(dir=os.environ["RUNNER_TEMP"]))
exe = folder / "ssshow.exe"
urlretrieve("https://github.com/ssshove/ssshow/releases/download/v1.0.0/ssshow.exe", exe)
assert sha256(exe.read_bytes()).hexdigest() == "55aa1d60b3ca8ff2cd7c0c9131b0444b0e1bed234b943146bb72f8b975cce331"
app = subprocess.Popen([str(exe)], cwd=folder)
wait_and_accept(app, "Доступна версия 1.0.1. Скачать обновление?")
wait_and_accept(app, "Обновление готово.")
app.wait(timeout=45)
for _ in range(80):
    if sha256(exe.read_bytes()).hexdigest() == "8538b2de3e25c00687485ee71e4650ec69afdde4b47eeec7fb55828738f0608a":
        print("Installed executable matches published 1.0.1", flush=True)
        break
    time.sleep(0.5)
else:
    raise RuntimeError("Installed file did not change to 1.0.1")
subprocess.run(["powershell", "-NoProfile", "-Command", """
$deadline = (Get-Date).AddSeconds(30)
do {
    $app = Get-Process -Name ssshow -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq $env:SSSHOW_TEST_EXE -and $_.MainWindowTitle -like 'ssshow by*' }
    if ($app) { Write-Output "Restarted application window: $($app.MainWindowTitle)"; exit 0 }
    Start-Sleep -Milliseconds 500
} while ((Get-Date) -lt $deadline)
exit 1
"""], env=dict(os.environ, SSSHOW_TEST_EXE=str(exe)), check=True)
