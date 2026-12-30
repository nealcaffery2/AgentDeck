import errno
import os
from pathlib import Path
import socket

def check(interfaces, pci, probe):
    if set(interfaces) != {"lo"} or any(c.startswith("0x02") for c in pci):
        raise RuntimeError("Unexpected network adapter")
    for family, kind, proto in ((socket.AF_INET, socket.SOCK_STREAM, 0),
                                (socket.AF_INET6, socket.SOCK_DGRAM, 0),
                                (socket.AF_PACKET, socket.SOCK_RAW, 0),
                                (socket.AF_INET, socket.SOCK_RAW, socket.IPPROTO_ICMP),
                                (socket.AF_UNIX, socket.SOCK_STREAM, 0)):
        try:
            with probe(family,kind,proto):
                raise RuntimeError("Socket creation allowed")
        except OSError as exc:
            if exc.errno not in (errno.EPERM,errno.EACCES,errno.EAFNOSUPPORT):
                raise RuntimeError("Socket test inconclusive") from exc

def preflight():
    check(os.listdir("/sys/class/net"),
          [p.read_text() for p in Path("/sys/bus/pci/devices").glob("*/class")],socket.socket)
    status = dict(line.split(":",1) for line in Path("/proc/self/status").read_text().splitlines() if ":" in line)
    if os.getuid()==0 or int(status["CapEff"],16) or int(status["NoNewPrivs"])!=1 or int(status["Seccomp"])!=2:
        raise RuntimeError("Privilege isolation failed")
    if not os.statvfs("/").f_flag & os.ST_RDONLY:
        raise RuntimeError("Writable root")
    if len(Path("/proc/swaps").read_text().splitlines())!=1:
        raise RuntimeError("Guest swap enabled")
    if "ipv6.disable=1" not in Path("/proc/cmdline").read_text().split():
        raise RuntimeError("IPv6 boot guard missing")
    for line in Path("/proc/mounts").read_text().splitlines():
        if line.split()[2] in {"9p","virtiofs","cifs","nfs","drvfs"}:
            raise RuntimeError("Shared mount detected")
