"""tools/wc_add_options.py: Extra Options in Worlds Collide's player zip. No game files needed."""
import os
import sys
import tempfile
import unittest
import zipfile

sys.path.insert(0, os.path.join(os.path.dirname(os.path.dirname(os.path.abspath(__file__))), "tools"))
import wc_add_options as A  # noqa: E402
import wc_options  # noqa: E402

SETTINGS = "\0".join(wc_options.SETTINGS).encode("utf-16-le")
ART = A.PLACES[1] + "snes_art/art.json"


class AddOptions(unittest.TestCase):
    def setUp(self):
        self.dir = tempfile.TemporaryDirectory()
        self.addCleanup(self.dir.cleanup)

    def zip(self, name, files):
        path = os.path.join(self.dir.name, name)
        with zipfile.ZipFile(path, "w") as z:
            for f, data in files.items():
                z.writestr(f, data)
        return path

    def wc(self, **more):
        return self.zip("wc.zip", {A.OURS: b"wc", "WorldsCollide-README.txt": b"read me", **more})

    def options(self, dll=b"MZ" + A.FOLLOWS + SETTINGS, **more):
        return self.zip("eo.zip", {A.DLL: dll, ART: b"{}", A.README: b"options", **more})

    def test_both_in_one(self):
        out = os.path.join(self.dir.name, "out.zip")
        self.assertEqual(A.add(self.wc(), self.options(), out), 3)
        with zipfile.ZipFile(out) as z:
            self.assertEqual({n.split("/")[0] for n in z.namelist()}, {"BepInEx", "WorldsCollide-README.txt"})
            self.assertEqual((z.read(A.OURS), z.read(ART)), (b"wc", b"{}"))
            self.assertEqual(z.read(A.PLACES[1] + A.README), b"options")

    def test_a_second_time_replaces_the_first(self):
        wc = self.wc()
        A.add(wc, self.options(**{A.PLACES[1] + "old.png": b"old"}), wc)
        A.add(wc, self.options(), wc)
        with zipfile.ZipFile(wc) as z:
            names = z.namelist()
        self.assertEqual(len(names), len(set(names)))
        self.assertNotIn(A.PLACES[1] + "old.png", names)

    def test_refused(self):
        wc = self.wc()
        for options in (self.options(dll=b"MZ"), self.options(dll=b"MZ" + A.FOLLOWS), self.options(**{"BepInEx/core/x.dll": b""}), self.options(**{A.PLACES[1] + "x.exe": b""}), wc):
            before = open(wc, "rb").read()
            self.assertRaises(ValueError, A.add, wc, options, wc)
            self.assertEqual(open(wc, "rb").read(), before)


if __name__ == "__main__":
    unittest.main()
