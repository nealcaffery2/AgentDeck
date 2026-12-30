"""Run in Windows. The withdrawn Tk window exercises actual buttons and a real VM."""
import sys,runpy,time,tkinter as tk
from pathlib import Path
sys.path.insert(0,str(Path(__file__).resolve().parents[1]/"agentdeck"))
Window=runpy.run_path(str(Path(sys.path[0])/"Offline.pyw"))["Window"]
root=tk.Tk()
root.withdraw()
w=Window(root)
def wait():
    start=time.monotonic()
    while w.busy and time.monotonic()-start<280:
        root.update()
        time.sleep(.05)
    if not w.session or not w.session.ready or w.busy:
        raise RuntimeError(w.status["text"])
    print("PASS",w.status["text"],round(time.monotonic()-start,1),flush=True)
try:
    assert str(w.send["state"])=="disabled"
    w.toggle.invoke()
    wait()
    proc=w.session.proc
    w.entry.insert(0,"Which month follows April? Answer in one word.")
    w.send.invoke()
    wait()
    assert w.output.get("1.0","end").strip().strip(".").lower()=="may"
    w.toggle.invoke()
    proc.wait(timeout=20)
    assert not w.entry.get() and not w.output.get("1.0","end").strip()
    assert str(w.send["state"])=="disabled"
    print("PASS calendar, disconnect and clear")
finally:
    w.close()
