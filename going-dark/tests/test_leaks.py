import unittest, errno, socket
from runtime.preflight import check

class Network(unittest.TestCase):
    def test_leak(self):
        with self.assertRaisesRegex(RuntimeError,"Socket creation allowed"):
            check(["lo"],[],socket.socket)
    def test_adapter(self):
        for interfaces,pci in [(["lo","eth0"],[]),(["lo"],["0x020000"])]:
            with self.assertRaisesRegex(RuntimeError,"adapter"):
                check(interfaces,pci,socket.socket)
    def test_denied(self):
        def deny(*args):
            raise PermissionError(errno.EPERM,"blocked")
        check(["lo"],[],deny)
