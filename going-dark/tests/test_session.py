import io,sys,unittest
from pathlib import Path
from unittest.mock import patch
sys.path.insert(0,str(Path(__file__).resolve().parents[1]/"agentdeck"))
from session import Session

class SessionTest(unittest.TestCase):
    def test_no_input_before_ready(self):
        s=Session()
        with self.assertRaises(RuntimeError):s.ask("hello")
    @patch("session.command",return_value=["fixture"])
    @patch("session.subprocess.Popen")
    def test_fail_closed(self,popen,cmd):
        p=popen.return_value
        p.stdout=io.BytesIO(b'{"error":"Socket creation allowed"}\n')
        s=Session()
        with self.assertRaisesRegex(RuntimeError,"Socket creation allowed"):s.start()
        p.stdin.write.assert_not_called()
        p.stdin.close.assert_called()
        self.assertFalse(s.ready)
    @patch("session.command",return_value=["fixture"])
    @patch("session.subprocess.Popen")
    def test_close(self,popen,cmd):
        p=popen.return_value
        p.stdout=io.BytesIO(b'{"ready":true}\n{"answer":"ok"}\n')
        s=Session()
        s.start()
        self.assertEqual(s.ask("hello"),"ok")
        s.close()
        with self.assertRaises(RuntimeError):s.ask("again")
        p.stdin.write.assert_called_once()
        p.stdin.close.assert_called()
