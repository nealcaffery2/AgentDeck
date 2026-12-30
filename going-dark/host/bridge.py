#!/usr/bin/python3 -I
"""Foreground transport. The guest gets only one JSON line at a time."""
import fcntl
import os
import selectors
import signal
import subprocess
import sys
import time

def main():
    with open("/opt/agentdeck-vm/launch","rb") as lock:
        try:
            fcntl.flock(lock,fcntl.LOCK_EX | fcntl.LOCK_NB)
        except BlockingIOError:
            return 25
        child=subprocess.Popen(["/opt/agentdeck-vm/launch"],stdin=subprocess.PIPE,
                               stdout=subprocess.PIPE,stderr=subprocess.DEVNULL,
                               env={"PATH":"/usr/bin:/bin","HOME":"/nonexistent"})
        try:
            def stop(*args):
                raise SystemExit(0)
            signal.signal(signal.SIGTERM,stop)
            signal.signal(signal.SIGHUP,stop)
            with selectors.DefaultSelector() as poll:
                poll.register(0,selectors.EVENT_READ)
                poll.register(child.stdout,selectors.EVENT_READ)
                deadline=time.monotonic()+3600
                while time.monotonic()<deadline:
                    for key,_ in poll.select(2):
                        data=os.read(key.fd,8192)
                        if not data:
                            return 0
                        dest=child.stdin if key.fd==0 else sys.stdout.buffer
                        dest.write(data)
                        dest.flush()
        finally:
            if child.poll() is None:
                child.terminate()
                try:
                    child.wait(8)
                except subprocess.TimeoutExpired:
                    child.kill()
                    child.wait()
    return 0

if __name__=="__main__":
    sys.exit(main())
