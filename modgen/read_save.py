"""What a save keeps for the helper: History, titles, rivals and the rest, from `LivingWastelandMeitou.dat`.

Meitou's Feedback button can attach the save (`save.zip` beside `log.txt` in the issue); ours is
`<save>/meitou-mods/LivingWastelandMeitou.dat` in it. A log shows two or three days of play, the save the whole game: the History, who is
hunting the squad, every town's memory. Read it with every player log (REVIEW_METHOD.md, "Reading a player's log").

Usage: python3 -I modgen/read_save.py <the .dat file>            the sections it holds, then the History
       python3 -I modgen/read_save.py <the .dat file> <section>  every piece of text in that section, with its place
The file is someone else's: run it with -I, and never put a save or its text in Git.
"""
import struct
import sys

MEMBER_INTS = 12                            # SquadRecord's per-member counters (Deeds.cs), then four doubles


class Reader:
    """Reads what .NET's BinaryWriter wrote."""

    def __init__(self, data):
        self.data, self.at = data, 0

    def _take(self, fmt):
        value, = struct.unpack_from(fmt, self.data, self.at)
        self.at += struct.calcsize(fmt)
        return value

    def int(self):
        return self._take("<i")

    def double(self):
        return self._take("<d")

    def text(self):
        size = shift = 0
        while True:
            byte = self.data[self.at]
            self.at += 1
            size |= (byte & 127) << shift
            shift += 7
            if byte < 128:
                break
        value = self.data[self.at:self.at + size].decode("utf-8")
        self.at += size
        return value

    def texts(self):
        return [self.text() for _ in range(self.int())]


def sections(data):
    """[(name, bytes)] of the file: "MTMD", a version, a count, then a name, a size and the bytes for each."""
    if data[:4] != b"MTMD":
        raise ValueError("not a Meitou mod save")
    r = Reader(data)
    r.at = 8
    out = []
    for _ in range(r.int()):
        name, size = r.text(), r.int()
        out.append((name, data[r.at:r.at + size]))
        r.at += size
    return out


def day(hours):
    return f"day {int(hours // 24)} {int(hours % 24):02d}:{int(hours * 60 % 60):02d}"


def history(deeds):
    """[(when, place, text)] from the squad record's section (`Deeds.cs`, `Write`): the members come first and are read past."""
    r = Reader(deeds)
    r.int()
    r.texts(), r.texts()                    # the crew, the dead
    for _ in range(r.int()):
        r.text()
        r.at += MEMBER_INTS * 4 + 4 * 8
        for _ in range(r.int()):            # what they crafted
            r.text(), r.int()
        for _ in range(r.int()):            # kills by faction
            r.text(), r.int()
        for _ in range(r.int()):            # hours in each skill
            r.text(), r.double()
        r.texts(), r.texts(), r.int(), r.int()
        for _ in range(r.int()):            # scars
            r.text(), r.text(), r.double()
        r.at += 3 * 8 + 4
    return [(day(r.double()), r.text(), r.text()) for _ in range(r.int())]


def words(data):
    """[(place, text)] of everything in a section that reads as text."""
    out, at = [], 0
    while at < len(data):
        size, skip = data[at], 1
        if size & 128 and at + 1 < len(data):
            size, skip = size & 127 | data[at + 1] << 7, 2
        piece = data[at + skip:at + skip + size]
        if 3 <= size < 1500 and len(piece) == size:
            try:
                text = piece.decode("utf-8")
            except UnicodeDecodeError:
                text = ""
            if text and all(c.isprintable() or c == "\n" for c in text):
                out.append((at, text))
                at += skip + size
                continue
        at += 1
    return out


def main(argv):
    if len(argv) < 2:
        print(__doc__)
        return 2
    with open(argv[1], "rb") as f:
        found = sections(f.read())
    if len(argv) > 2:
        for name, data in found:
            if name in argv[2:]:
                print(f"## {name} ({len(data)} bytes)")
                for at, text in words(data):
                    print(at, text[:300])
        return 0
    for name, data in found:
        print(f"{name}: {len(data)} bytes, {len(words(data))} pieces of text")
    for name, data in found:
        if "deeds" in name:
            try:
                lines = history(data)
            except (struct.error, IndexError, UnicodeDecodeError) as e:     # the record's shape changed since (Deeds.cs)
                print(f"{name}: History not read ({e}); see {name} as text instead")
                continue
            print(f"\nHistory ({len(lines)} lines)")
            for when, place, text in lines:
                print(f"{when}  {text}" + (f"  [{place}]" if place else ""))
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv))
