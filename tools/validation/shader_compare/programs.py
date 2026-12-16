"""The compiled shader programs of an installed Fallout 4 or Fallout 76, read from its shader archive."""
import pathlib
import struct
import zlib

KINDS = ("vs", "hs", "ds", "ps", "cs")


def archive_file(archive, suffix):
    """The one file of a general .ba2 archive whose path ends with suffix."""
    with open(archive, "rb") as stream:
        magic, _, kind, count, names = struct.unpack("<4sI4sIQ", stream.read(24))
        if magic != b"BTDX" or kind != b"GNRL":
            raise ValueError(f"{archive} is not a general .ba2 archive")
        entries = [struct.unpack("<I4sIIQIII", stream.read(36)) for _ in range(count)]
        stream.seek(names)
        for entry in entries:
            length = struct.unpack("<H", stream.read(2))[0]
            name = stream.read(length).decode("latin-1").lower().replace("/", "\\")
            if name.endswith(suffix):
                offset, packed, size = entry[4:7]
                stream.seek(offset)
                data = stream.read(packed or size)
                return zlib.decompress(data) if packed else data
    raise FileNotFoundError(f"{suffix} in {archive}")


class Fallout4Programs:
    """Shaders011.fxp: groups in a fixed order, each program with its technique number."""

    def __init__(self, install):
        self.data = archive_file(pathlib.Path(install) / "Data" / "Fallout4 - Shaders.ba2", "shaders011.fxp")
        self.groups = []
        offset = 0
        while offset + 20 <= len(self.data):
            counts = struct.unpack_from("<5I", self.data, offset)
            offset += 20
            group = {}
            for kind, count in zip(KINDS, counts):
                for _ in range(count):
                    magic, length, technique = struct.unpack_from("<3I", self.data, offset)
                    if magic != 0x11223344:
                        raise ValueError(f"no program at {offset:#x}")
                    offset += 12 + (0 if kind == "ps" else 8) + 36
                    group[kind, technique] = self.data[offset:offset + length]
                    offset += length
            if not group:
                break
            self.groups.append(group)

    def pixel(self, group, technique):
        return self.groups[group]["ps", technique]


class Fallout76Programs:
    """shaders012.fxp: groups by name, each program by its place in the file."""

    def __init__(self, install):
        data = archive_file(pathlib.Path(install) / "Data" / "SeventySix - Shaders.ba2", "shaders012.fxp")
        self.groups = {}
        offset = 0
        while offset < len(data) - 8:
            length = struct.unpack_from("<I", data, offset + 4)[0]
            offset += 4
            if not 0 < length <= 256:
                break
            name = data[offset + 4:offset + 4 + length].rstrip(b"\0").decode("latin-1")
            size = struct.unpack_from("<I", data, offset + 4 + length)[0]
            start = offset + 8 + length
            self.groups[name] = self._containers(data, start, start + size)
            offset = start + size

    @staticmethod
    def _containers(data, start, end):
        found = []
        at = data.find(b"DXBC", start, end)
        while 0 <= at < end:
            size = struct.unpack_from("<I", data, at + 24)[0]
            found.append(data[at:at + size])
            at = data.find(b"DXBC", at + size, end)
        return found

    def pixel(self, group, index):
        return self.groups[group][index]
