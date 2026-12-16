import hashlib
from pathlib import Path
import sys
import tempfile
import unittest
from unittest.mock import patch

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
import migration as m


class Recovery(unittest.TestCase):
    def setUp(self):
        temp = tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.root = Path(temp.name)
        for f in ["worlds/Vale.db","worlds/Vale.fwl","chars/A.fch","chars/B.fch",
                  "be/core/test.dll","be/plugins/mod.dll","be/config/KT/Lifecycle/birth.receipt",
                  "be/config/Zephyrfit/escrow/save.json","extra/info"]:
            p = self.root/f
            p.parent.mkdir(parents=True,exist_ok=True)
            p.write_bytes(f.encode())
        self.bundle = self.root/"backup"
        self.chars = [self.root/"chars/A.fch",self.root/"chars/B.fch"]

    def backup(self):
        # Only these temporary fixtures stand in for a stopped host.
        with patch.object(m,"stopped"):
            return m.create(self.root/"worlds/Vale.db",self.chars,self.root/"be",[self.root/"extra"],self.bundle)

    def test_recovery(self):
        original = m.tree(self.root)
        saved = self.backup()
        self.assertEqual(len(saved),9)
        out = self.root/"isolated"
        self.assertEqual(saved,m.restore(self.bundle,out))
        self.assertEqual(saved,m.tree(out))
        for key, digest in original.items():
            self.assertEqual(digest,m.sha(self.root/key))
        with self.assertRaises(FileExistsError): m.restore(self.bundle,out)
        with self.assertRaises(FileExistsError): self.backup()
        with self.assertRaises(ValueError): m.restore(self.bundle,self.bundle/"nested")

    def test_interrupted_restore(self):
        self.backup()
        out = self.root/"partial"
        with patch.object(m,"copy",side_effect=OSError("disk full")), self.assertRaises(OSError):
            m.restore(self.bundle,out)
        self.assertTrue((out/"RESTORE_INCOMPLETE").exists())
        self.assertEqual(m.restore(self.bundle,self.root/"retry"),m.verify(self.bundle))

    def test_corrupt(self):
        self.backup()
        (self.bundle/"payload/worlds_local/Vale.db").write_bytes(b"other")
        with self.assertRaises(ValueError): m.restore(self.bundle,self.root/"restore")
        self.assertFalse((self.root/"restore").exists())

    def test_manifest(self):
        self.backup()
        (self.bundle/"manifest.json").write_text("{}")
        with self.assertRaises(ValueError): m.verify(self.bundle)

    def test_extra(self):
        self.backup()
        (self.bundle/"payload/extra.dll").write_bytes(b"")
        with self.assertRaises(ValueError): m.verify(self.bundle)

    def test_incomplete(self):
        (self.root/"worlds/Vale.fwl").unlink()
        with self.assertRaises(FileNotFoundError): self.backup()
        self.assertFalse(self.bundle.exists())

    def test_duplicate_character(self):
        self.chars.append(self.chars[0])
        with self.assertRaises(ValueError): self.backup()

    def test_changed_source(self):
        real = m.copy
        def changing(src,dst):
            real(src,dst)
            if src.suffix==".db": src.write_bytes(b"changed")
        with patch.object(m,"copy",changing), self.assertRaises(ValueError): self.backup()
        self.assertFalse((self.bundle/"manifest.sha256").exists())

    def test_stopped(self):
        with patch.object(m,"stopped",side_effect=ValueError("running")), self.assertRaises(ValueError):
            m.create(None,None,None,None,None)

    def report(self,name,rows,world="42",player="x",scope="world"):
        path=self.root/name
        count=sum(r.startswith("review\t") for r in rows)
        data=("\r\n".join([f"KT migration preview\t2\t{scope}\t{world}\t{player}",*rows,
            f"summary\treview flags\t{count}","coverage\ttest"])+"\r\n").encode()
        path.write_bytes(data+b"sha256\t"+hashlib.sha256(data).hexdigest().upper().encode()+b"\n")
        return path

    def test_compare(self):
        a="object\t1:1\tWolf\tname\tSkoll\tKC owner\t7"
        b="object\t1:2\tBoar\tlevel\t4"
        cargo="equipped cargo\t1:1\tkey\t2\tdigest"
        risk="review\tlegacy pregnancy\t1:2"
        before=self.report("a",[a,b,cargo,cargo,risk])
        repeat=self.report("b",[risk,cargo,b,cargo,a])
        self.assertEqual(m.compare(before,repeat)["changes"],[])
        after=self.report("c",[a[:-1]+"8",cargo,risk])
        diff=m.compare(before,after)
        self.assertIn(("changed","1:1","KC owner","7","8"),diff["changes"])
        self.assertIn(("removed","1:2","Boar"),diff["changes"])
        self.assertIn(("removed",1,*cargo.split("\t")),diff["changes"])
        self.assertEqual(diff["after_flags"],{"legacy pregnancy":1})

    def test_accepted_eggs_are_narrow(self):
        before = self.report("before",[
            "object\tegg\tNeckEgg_LMTY\ttamed\tFalse",
            "review\tlegacy prefab\tegg",
            "dropped stack\tegg\tNeckEgg_LMTY\t4\t1\t0\t0\thash",
            "review\tlegacy or missing item\tbox",
            "inventory stack\tbox\tNeckEgg_LMTY\t65\t1\t0\t0\thash",
            "review\tlegacy or missing item\tbox",
            "inventory stack\tbox\tOtherEgg_LMTY\t7\t1\t0\t0\thash",
            "review\tunread inventory\tbox",
            "inventory digest\tbox\tChest\toriginal"])
        after = self.report("after",["inventory digest\tbox\tChest\tchanged"])
        self.assertEqual(m.compare(before,after)["accepted_baseline_egg_flags"],0)
        diff=m.compare(before,after,True)
        self.assertEqual(diff["before_flags"],{"legacy or missing item":1,"unread inventory":1})
        self.assertEqual(sum(diff["neck_eggs_before"].values()),69)
        self.assertEqual(diff["accepted_baseline_egg_flags"],2)
        self.assertIn(("removed",1,"inventory digest","box","Chest","original"),diff["changes"])
        self.assertIn(("removed","egg","NeckEgg_LMTY"),diff["changes"])
        self.assertEqual(m.compare(before,before,True)["after_flags"]["legacy prefab"],1)

    def test_invalid_reports(self):
        before=self.report("a",[])
        for args in [{"world":"4"},{"player":"y"},{"scope":"character"}]:
            with self.assertRaises(ValueError): m.compare(before,self.report("b",[],**args))
        other=self.report("b",["object\t1\tWolf\tname\tOne"]*2)
        with self.assertRaises(ValueError): m.compare(before,other)
        other.write_bytes(other.read_bytes()[:-5])
        with self.assertRaises(ValueError): m.compare(before,other)


if __name__=="__main__":
    unittest.main()
