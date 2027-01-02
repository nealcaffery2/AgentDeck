"""Single guest, no fallback and no disk-based history."""
import ctypes
import json
import os
import subprocess
import threading
from pathlib import Path

def command():
    if os.name != "nt":
        return ["/opt/agentdeck-vm/bridge.py"]
    mem=(ctypes.c_ulonglong*8)()
    mem[0]=ctypes.sizeof(mem)
    if not ctypes.windll.kernel32.GlobalMemoryStatusEx(ctypes.byref(mem)):
        raise RuntimeError("Could not check memory")
    if min(mem[2],mem[4]) < 9*1024**3:
        raise RuntimeError("Need 9 GiB of available memory and Windows commit")
    return [str(Path(os.environ["SystemRoot"])/"System32"/"wsl.exe"),
            "-d","Ubuntu-24.04","-u","agentdeckvm","--exec","/opt/agentdeck-vm/bridge.py"]

class Session:
    def __init__(self):
        self.closed=threading.Event()
        self.ready=False
        self.proc=None

    def start(self):
        if self.closed.is_set() or self.proc is not None:
            raise RuntimeError("Session cannot restart")
        self.proc=subprocess.Popen(command(),stdin=subprocess.PIPE,stdout=subprocess.PIPE,
                                   stderr=subprocess.DEVNULL,creationflags=getattr(subprocess,"CREATE_NO_WINDOW",0))
        if self.closed.is_set():
            self.close()
            raise RuntimeError("Cancelled")
        if self.read()!= {"ready":True}:
            self.close()
            raise RuntimeError("Invalid readiness response")
        self.ready=True

    def read(self):
        timer=threading.Timer(270,self.close)
        timer.daemon=True
        timer.start()
        try:
            line=self.proc.stdout.readline(32768)
            if self.closed.is_set():
                raise RuntimeError("Session closed or timed out")
            if not line:
                code=self.proc.wait(timeout=5)
                raise RuntimeError({20:"Wrong guest account",21:"KVM unavailable",22:"Missing image",
                                    25:"Another session is active"}.get(code,"Guest unavailable. Check installation."))
            obj=json.loads(line)
            if not isinstance(obj,dict):
                raise RuntimeError("Invalid guest response")
            if "error" in obj:
                raise RuntimeError(str(obj["error"])[:150])
            return obj
        except Exception:
            self.close()
            raise
        finally:
            timer.cancel()

    def ask(self,text):
        if not self.ready or self.closed.is_set():
            raise RuntimeError("No verified guest")
        if not text.strip() or len(text.encode())>2048 or "<|" in text or chr(0) in text:
            raise ValueError("Use 1 to 2048 bytes without control tokens")
        try:
            self.proc.stdin.write((json.dumps({"prompt":text})+"\n").encode())
            self.proc.stdin.flush()
            result=self.read()
            if set(result)!={"answer"} or type(result["answer"]) is not str:
                raise RuntimeError("Invalid model response")
            return result["answer"]
        except Exception:
            self.close()
            raise

    def close(self):
        self.closed.set()
        self.ready=False
        if self.proc is not None:
            try:
                self.proc.stdin.close()
            except OSError:
                pass
