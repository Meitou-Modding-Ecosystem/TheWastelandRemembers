"""read_save.py reads a helper save: sections, and the History behind a squad member's counters."""
import struct
import unittest

import read_save


def text(value):
    data = value.encode("utf-8")
    size, out = len(data), b""
    while size >= 128:
        out, size = out + bytes([size & 127 | 128]), size >> 7
    return out + bytes([size]) + data


def ints(*values):
    return struct.pack(f"<{len(values)}i", *values)


class ReadSave(unittest.TestCase):
    def test_the_history_is_found_behind_the_members(self):
        member = text("Ruka") + ints(*range(12)) + struct.pack("<4d", 1, 2, 3, 4)
        member += ints(1) + text("Bow") + ints(2) + ints(1) + text("Reavers") + ints(3) + ints(1) + text("Stealth") + struct.pack("<d", 60)
        member += ints(1) + text("Bane") + ints(0) + ints(0, 0) + ints(1) + text("arm") + text("Reavers") + struct.pack("<d", 5)
        member += struct.pack("<3d", 0, 0, 0) + ints(0)
        story = "A long fight. " * 12                                       # long enough for a two-byte length
        deeds = ints(9) + ints(1) + text("Ruka") + ints(0) + ints(1) + member
        deeds += ints(1) + struct.pack("<d", 34 * 24 + 15.5) + text("The Hub") + text(story)
        data = b"MTMD" + ints(1, 2) + text("lw-deeds") + ints(len(deeds)) + deeds + text("lw-news") + ints(4) + b"\0\0\0\0"
        found = read_save.sections(data)
        self.assertEqual(["lw-deeds", "lw-news"], [name for name, _ in found])
        self.assertEqual([("day 34 15:30", "The Hub", story)], read_save.history(found[0][1]))
        self.assertIn(story, [t for _, t in read_save.words(found[0][1])])

    def test_another_file_is_refused(self):
        with self.assertRaises(ValueError):
            read_save.sections(b"PK\3\4")


if __name__ == "__main__":
    unittest.main()
