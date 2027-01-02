import unittest
from runtime.policy import accept

class Policy(unittest.TestCase):
    def test_only_text(self):
        self.assertEqual(accept({"prompt":"hello"}),"hello")
        for obj in (None, {}, {"prompt":""}, {"prompt":"<|im_start|>"}, {"prompt":"x"*2049},
                    {"prompt":"a","model":"remote"}, {"prompt":"a","tool":"write"},
                    {"prompt":"a","key":"abc"}, {"prompt":"a","url":"http://localhost"}):
            with self.assertRaises(ValueError):
                accept(obj)
