# SPDX-License-Identifier: 0BSD
"""Gate-1c hop A4x oracle: independent texture slicing and decoding for the XnGine mesh games.

Three containers, each restated from the reference behavior the cut-1c plan cites rather than
from BMT's C# readers:

- Daggerfall (and Redguard 3dart) ``TEXTURE.nnn``: the DaggerfallConnect layout (daggerfall-unity,
  MIT). A 26-byte header (i16 record count + 24-byte set name), 20-byte record headers whose i32
  at +2 is the record position, 28-byte record descriptors (offX i16, offY i16, width i16,
  height i16, compression u16 at +8, dataOffset u32 at +14, frameCount u16 at +20). Three storage
  forms: single-frame uncompressed rows on a fixed 256-byte stride; multi-frame records behind an
  i32 offset table, each frame i16 cx + i16 cy then per row alternating transparent-run and
  literal-run bytes (a skip writes index 0); RLE records (compression 0x1108 or 0x0108) with
  4-byte row headers (i16 row offset FROM THE RECORD POSITION, u16 flag; 0x8000 marks an RLE row:
  u16 row width then signed i16 probes, negative repeats one byte, positive copies that many).
  TEXTURE.000/.001 are generated solid swatches (record N is palette index N or 128 + N);
  TEXTURE.215/.217/.436 are malformed in retail and refused by name.
- Battlespire ``.BSI`` (inside BSI.BSA): the ariscop/battlespire-tools chunk grammar (Unlicense).
  4-byte ASCII tag + BIG-endian u32 length; BSIF's length counts its own header so only 8 bytes
  are skipped; BHDR (26 bytes: xoff i16, yoff i16, width i16 at +4, height i16 at +6, frames i16
  at +14, compression i16 at +24) opens an image and DATA closes it; NAME, CMAP (768-byte 6-bit
  VGA), HICL (128 little-endian words, each an x555 colour shifted left one bit), HTBL (light ramp)
  ride along. Compression 0 is raw; 4 and 6 are a
  line table: one u32 per line (height x frames), top bit = run-length coded line, low 31 bits =
  offset in the data block; a control byte with bit 7 repeats the next byte (count = low 7 bits),
  otherwise it counts literal bytes.
- Texture keys: Daggerfall u16 (archive = bits >> 7, record = bits & 0x7F); Redguard u16 with the
  same split (archive * 128 + record into 3dart TEXTURE.nnn); Battlespire u32, a base-40 encoding
  of the BSI stem (alphabet ``0123456789abcdefghijklmnopqrstuvwxyz~_#%``, first place 40^5, digit
  39 terminates), with keys at or above 0xFFF00000 solid-colour planes, not names.

The A4x rows (cut-1c slice 7) restate, independently of the C# readers, what the XnGine model
readers declare per texture key: the companion a key names and where it is looked for, the
exact Original byte range of a TEXTURE record (the 28-byte descriptor to the end its headers
imply: a single-frame record spans its 256-byte-stride rows, any other record ends at
descriptor + declared size), the decoded frame-0 indices, the palette rule (Daggerfall
ART_PAL.COL; a Redguard ROB's WORLD.INI world palette, then <stem>.COL, then art_pal.col; a
loose Redguard mesh's redguard.col, then art_pal.col (RG-3DC R7); a Battlespire image's own HICL, the table GAME.EXE draws it through, else its own CMAP) and the
palette expansion (a 776-byte .COL copied as 8-bit RGB; an HICL entry t = little-endian word
t >> 1 shifted right one bit, read x555 and widened by bit replication (v << 3) | (v >> 2); a
CMAP widened by bit replication (v << 2) | (v >> 4)), plus the solid colours (sets 000/001 as
palette index r or 128 + r; Battlespire keys at or above 0xFFF00000 as x555). An 8-bit indexed
PNG is decoded here with zlib alone, so the reader's payload is judged without its encoder.
"""

import os
import struct
import zlib

from xngine_probe import ProbeError, lzss_expand, parse_xngine_bsa, sha256_hex

DF_HEADER_LENGTH = 26
DF_RECORD_HEADER_LENGTH = 20
DF_RECORD_DESCRIPTOR_LENGTH = 28
DF_UNCOMPRESSED_ROW_STRIDE = 256
DF_ROW_IS_RLE = 0x8000
DF_COMPRESSION_RECORD_RLE = 0x1108
DF_COMPRESSION_IMAGE_RLE = 0x0108
DF_UNSUPPORTED = ("TEXTURE.215", "TEXTURE.217", "TEXTURE.436")
DF_SOLID_SIZE = 32

BS_ALPHABET = "0123456789abcdefghijklmnopqrstuvwxyz~_#%"
BS_RADIX = 40
BS_MAX_LENGTH = 6
BS_FIRST_PLACE = 40 ** 5
BS_SOLID_THRESHOLD = 0xFFF0_0000

BSI_KNOWN_TAGS = ("IFHD", "NAME", "BHDR", "HICL", "HTBL", "CMAP", "DATA")


# --------------------------------------------------------------------------- texture keys

def daggerfall_key_parts(key):
    """Daggerfall's packed u16: TEXTURE archive in the high 9 bits, record in the low 7."""
    return key >> 7, key & 0x7F


def redguard_key_parts(key):
    """Redguard packs archive * 128 + record, the same arithmetic as Daggerfall's split."""
    return key >> 7, key & 0x7F


def battlespire_is_solid(key):
    return key >= BS_SOLID_THRESHOLD


def battlespire_stem(key):
    """Decodes a Battlespire plane key into its BSI stem, or None for a solid-colour key or a
    leading digit outside the alphabet."""
    if battlespire_is_solid(key):
        return None
    name = []
    remaining = key
    place = BS_FIRST_PLACE
    for _ in range(BS_MAX_LENGTH):
        digit = remaining // place
        if digit == BS_RADIX - 1:
            break
        if digit > BS_RADIX - 1:
            return None
        name.append(BS_ALPHABET[digit])
        remaining %= place
        place //= BS_RADIX
    return "".join(name) or None


# --------------------------------------------------------------------------- TEXTURE.nnn

def df_texture_parse(b, name, decode_pixels=True, refuse_malformed=True):
    """Parses one TEXTURE.nnn. Returns the set name and per-record dicts: descriptor fields, the
    consumed source byte range, and (when decode_pixels) the decoded index frames, each exactly
    width * height bytes. Solid files (.000/.001) synthesize their swatches. Raises ProbeError on
    a refused name or a malformed record.

    ``refuse_malformed`` mirrors the reference's by-name refusal of TEXTURE.215/.217/.436, which
    are malformed in DAGGERFALL's retail data. Redguard's 3dart sets reuse the numbering, and its
    meshes reference sets 215 and 217, so a Redguard caller passes False and judges the parse on
    its own acceptance checks instead."""
    upper = name.upper()
    if refuse_malformed and upper in DF_UNSUPPORTED:
        raise ProbeError(f"{name} is one of the three malformed retail archives")
    if len(b) < DF_HEADER_LENGTH:
        raise ProbeError(f"{name} is too small for a TEXTURE header")
    record_count = struct.unpack_from("<h", b, 0)[0]
    if record_count <= 0:
        raise ProbeError(f"{name} declares {record_count} records")
    set_name = b[2:DF_HEADER_LENGTH].split(b"\0", 1)[0].decode("latin-1")
    solid_base = {"TEXTURE.000": 0, "TEXTURE.001": 128}.get(upper, -1)
    records = []
    for r in range(record_count):
        header_offset = DF_HEADER_LENGTH + r * DF_RECORD_HEADER_LENGTH
        if header_offset + DF_RECORD_HEADER_LENGTH > len(b):
            raise ProbeError(f"{name} ends inside record header {r}")
        position = struct.unpack_from("<i", b, header_offset + 2)[0]
        if position < 0 or position + DF_RECORD_DESCRIPTOR_LENGTH > len(b):
            raise ProbeError(f"{name} record {r} points outside the file")
        offset_x, offset_y, width, height = struct.unpack_from("<hhhh", b, position)
        compression = struct.unpack_from("<H", b, position + 8)[0]
        declared_size = struct.unpack_from("<I", b, position + 10)[0]
        data_offset = struct.unpack_from("<I", b, position + 14)[0]
        frame_count = struct.unpack_from("<H", b, position + 20)[0]
        record = {"record": r, "position": position, "offset_x": offset_x, "offset_y": offset_y,
                  "width": width, "height": height, "compression": compression,
                  "declared_size": declared_size,
                  "data_offset": data_offset, "frame_count": frame_count, "frames": None,
                  "consumed": None, "solid_index": None}
        if solid_base >= 0:
            record["solid_index"] = solid_base + r
            if decode_pixels:
                record["frames"] = [bytes([solid_base + r]) * (DF_SOLID_SIZE * DF_SOLID_SIZE)]
        elif frame_count > 0 and decode_pixels:
            if width <= 0 or height <= 0:
                raise ProbeError(f"{name} record {r} declares frames with {width}x{height}")
            data_start = position + data_offset
            if data_start >= len(b):
                raise ProbeError(f"{name} record {r} data offset outside the file")
            if compression in (DF_COMPRESSION_RECORD_RLE, DF_COMPRESSION_IMAGE_RLE):
                frames, consumed = _df_decode_rle(b, name, r, position, data_start, width, height,
                                                  frame_count)
            else:
                frames, consumed = _df_decode_uncompressed(b, name, r, data_start, width, height,
                                                           frame_count)
            record["frames"] = frames
            record["consumed"] = consumed
        records.append(record)
    return {"name": name, "set_name": set_name, "record_count": record_count, "records": records,
            "solid": solid_base >= 0}


def _df_decode_uncompressed(b, name, r, data_start, width, height, frame_count):
    frames = []
    low = data_start
    high = data_start
    if frame_count == 1:
        pixels = bytearray(width * height)
        source = data_start
        for y in range(height):
            if source + width > len(b):
                raise ProbeError(f"{name} record {r} row {y} runs past the end")
            pixels[y * width:(y + 1) * width] = b[source:source + width]
            high = max(high, source + width)
            source += DF_UNCOMPRESSED_ROW_STRIDE
        return [bytes(pixels)], (low, high)
    for frame in range(frame_count):
        table = data_start + frame * 4
        if table + 4 > len(b):
            raise ProbeError(f"{name} record {r} frame table is truncated")
        frame_start = data_start + struct.unpack_from("<i", b, table)[0]
        if frame_start < 0 or frame_start + 4 > len(b):
            raise ProbeError(f"{name} record {r} frame {frame} points outside the file")
        cx, cy = struct.unpack_from("<hh", b, frame_start)
        if cx <= 0 or cy <= 0 or cx > width or cy > height:
            raise ProbeError(f"{name} record {r} frame {frame} declares {cx}x{cy} in {width}x{height}")
        pixels = bytearray(width * height)
        source = frame_start + 4
        destination = 0
        for _ in range(cy):
            x = 0
            while x < cx:
                if source + 2 > len(b):
                    raise ProbeError(f"{name} record {r} frame {frame} ends mid-row")
                skip = b[source]
                literal = b[source + 1]
                source += 2
                for _ in range(min(skip, cx - x)):
                    pixels[destination] = 0
                    destination += 1
                    x += 1
                if source + literal > len(b):
                    raise ProbeError(f"{name} record {r} literal run is truncated")
                take = min(literal, cx - x)
                pixels[destination:destination + take] = b[source:source + take]
                destination += take
                x += take
                source += literal
        high = max(high, source)
        frames.append(bytes(pixels))
    return frames, (low, high)


def _df_decode_rle(b, name, r, position, data_start, width, height, frame_count):
    frames = []
    low = data_start
    high = data_start
    for frame in range(frame_count):
        headers = data_start + height * frame * 4
        if headers + height * 4 > len(b):
            raise ProbeError(f"{name} record {r} frame {frame} row headers are truncated")
        high = max(high, headers + height * 4)
        pixels = bytearray(width * height)
        destination = 0
        for y in range(height):
            row_offset = struct.unpack_from("<h", b, headers + y * 4)[0]
            encoding = struct.unpack_from("<H", b, headers + y * 4 + 2)[0]
            source = position + row_offset
            if source < 0 or source >= len(b):
                raise ProbeError(f"{name} record {r} row {y} points outside the file")
            if encoding == DF_ROW_IS_RLE:
                row_width = struct.unpack_from("<H", b, source)[0]
                source += 2
                written = 0
                while written < row_width:
                    if source + 2 > len(b):
                        raise ProbeError(f"{name} record {r} row {y} RLE stream is truncated")
                    probe = struct.unpack_from("<h", b, source)[0]
                    source += 2
                    if probe < 0:
                        value = b[source]
                        source += 1
                        pixels[destination:destination - probe] = bytes([value]) * -probe
                        destination += -probe
                        written += -probe
                    elif probe > 0:
                        if source + probe > len(b):
                            raise ProbeError(f"{name} record {r} row {y} literal run is truncated")
                        pixels[destination:destination + probe] = b[source:source + probe]
                        source += probe
                        destination += probe
                        written += probe
                    else:
                        raise ProbeError(f"{name} record {r} row {y} has a zero-length probe")
            else:
                if source + width > len(b):
                    raise ProbeError(f"{name} record {r} raw row {y} runs past the file")
                pixels[destination:destination + width] = b[source:source + width]
                destination += width
            high = max(high, source if encoding == DF_ROW_IS_RLE else source + width)
        frames.append(bytes(pixels))
    return frames, (low, high)


# --------------------------------------------------------------------------- BSI

def bsi_parse(b, name, decode_pixels=True):
    """Walks one .BSI chunk stream. Returns the images (header fields, chunk presence, decoded
    frames of exactly width * height bytes each) or raises ProbeError for a non-BSI payload."""
    images = []
    pending_name = None
    header = None
    palette_chunks = {"CMAP": False, "HICL": False, "HTBL": False}
    saw_chunk = False
    position = 0
    while position + 8 <= len(b):
        tag = b[position:position + 4]
        length = struct.unpack_from(">I", b, position + 4)[0]
        try:
            tag_text = tag.decode("ascii")
        except UnicodeDecodeError:
            tag_text = None
        if tag_text == "BSIF":
            position += 8
            saw_chunk = True
            continue
        if tag_text == "END ":
            saw_chunk = True
            break
        if tag_text not in BSI_KNOWN_TAGS:
            if not saw_chunk:
                raise ProbeError(f"{name} does not open with a BSI chunk")
            raise ProbeError(f"{name}: unknown chunk at {position}")
        if position + 8 + length > len(b):
            raise ProbeError(f"{name}: chunk {tag_text} overruns the file")
        payload = b[position + 8: position + 8 + length]
        position += 8 + length
        saw_chunk = True
        if tag_text == "NAME":
            pending_name = payload.split(b"\0", 1)[0].decode("latin-1")
        elif tag_text == "BHDR":
            if len(payload) < 26:
                raise ProbeError(f"{name}: BHDR is {len(payload)} bytes")
            header = {"x_offset": struct.unpack_from("<h", payload, 0)[0],
                      "y_offset": struct.unpack_from("<h", payload, 2)[0],
                      "width": struct.unpack_from("<h", payload, 4)[0],
                      "height": struct.unpack_from("<h", payload, 6)[0],
                      "frame_count": struct.unpack_from("<h", payload, 14)[0],
                      "compression": struct.unpack_from("<h", payload, 24)[0]}
            if header["width"] <= 0 or header["height"] <= 0 or header["frame_count"] <= 0:
                raise ProbeError(f"{name}: implausible BHDR geometry")
        elif tag_text in palette_chunks:
            palette_chunks[tag_text] = True
        elif tag_text == "DATA":
            if header is None:
                raise ProbeError(f"{name}: DATA before any BHDR")
            image = dict(header)
            image["name"] = pending_name
            image["chunks"] = dict(palette_chunks)
            if decode_pixels:
                pixels = payload if header["compression"] == 0 else _bsi_decompress(payload, header, name)
                expected = header["width"] * header["height"] * header["frame_count"]
                if len(pixels) != expected:
                    raise ProbeError(f"{name}: {len(pixels)} decoded bytes, {expected} declared")
                frame_length = header["width"] * header["height"]
                image["frames"] = [bytes(pixels[i * frame_length:(i + 1) * frame_length])
                                   for i in range(header["frame_count"])]
            images.append(image)
            header = None
            pending_name = None
    if not saw_chunk:
        raise ProbeError(f"{name} holds no BSI chunks")
    return {"name": name, "images": images}


def _bsi_decompress(data, header, name):
    lines = header["height"] * header["frame_count"]
    width = header["width"]
    if lines * 4 > len(data):
        raise ProbeError(f"{name}: the {lines}-line offset table does not fit")
    out = bytearray(width * lines)
    written = 0
    for line in range(lines):
        entry = struct.unpack_from("<I", data, line * 4)[0]
        compressed = bool(entry & 0x8000_0000)
        offset = entry & 0x7FFF_FFFF
        if offset > len(data):
            raise ProbeError(f"{name}: line {line} starts outside the data block")
        if not compressed:
            if offset + width > len(data):
                raise ProbeError(f"{name}: raw line {line} runs past the data block")
            out[written:written + width] = data[offset:offset + width]
            written += width
            continue
        read = offset
        produced = 0
        while produced < width:
            if read >= len(data):
                raise ProbeError(f"{name}: line {line} ran out of input")
            control = data[read]
            read += 1
            count = control & 0x7F
            if control & 0x80:
                if read >= len(data) or produced + count > width:
                    raise ProbeError(f"{name}: line {line} run overruns its width")
                out[written + produced:written + produced + count] = bytes([data[read]]) * count
                read += 1
            else:
                if read + count > len(data) or produced + count > width:
                    raise ProbeError(f"{name}: line {line} literal overruns its width")
                out[written + produced:written + produced + count] = data[read:read + count]
                read += count
            produced += count
        written += width
    return bytes(out)


# --------------------------------------------------------------------------- BSI.BSA access

def bsi_archive_entries(archive_bytes):
    """Lists BSI.BSA (a name-record XnGine BSA) and returns {upper stem: entry dict}."""
    rtype, entries = parse_xngine_bsa(archive_bytes)
    if rtype != 0x0100:
        raise ProbeError("BSI.BSA is not a name-record archive")
    by_stem = {}
    for entry in entries:
        stem = entry["name"].upper()
        if stem.endswith(".BSI"):
            stem = stem[:-4]
        by_stem[stem] = entry
    return entries, by_stem


def bsi_entry_bytes(archive_bytes, entry):
    raw = archive_bytes[entry["offset"]: entry["offset"] + entry["size"]]
    return lzss_expand(raw) if entry["compressed"] else raw


def record_slice_sha(record_bytes_range, source_bytes):
    """SHA-256 of a consumed source range, the A4x Original comparison hook."""
    low, high = record_bytes_range
    return sha256_hex(source_bytes[low:high])


# --------------------------------------------------------------------------- A4x rows (slice 7)

DF_SOLID_SETS = (0, 1)
COL_LENGTH = 776
COL_MAGIC = 0xB123
RG_DEFAULT_PALETTE = "art_pal.col"
RG_STARTUP_PALETTE = "redguard.col"
RG_WORLD_INI = "WORLD.INI"
DF_PALETTE = "ART_PAL.COL"
BSI_ARCHIVE = "BSI.BSA"
PNG_SIGNATURE = b"\x89PNG\r\n\x1a\n"


def expand_vga6(rgb768):
    """Widens 6-bit VGA components by bit replication, (v << 2) | (v >> 4): 0 -> 0, 63 -> 255 (RE-10,
    Assumed). A plain << 2 would stop at 252, which is what the control in the C# tests swaps in."""
    return bytes(((v << 2) | (v >> 4)) & 0xFF for v in rgb768)


def expand_x555(color15):
    """A 15-bit colour read x555 (red in bits 10-14), each 5-bit channel widened by bit replication."""
    def widen(v):
        return ((v << 3) | (v >> 2)) & 0xFF
    return widen((color15 >> 10) & 0x1F), widen((color15 >> 5) & 0x1F), widen(color15 & 0x1F)


def expand_hicl(hicl256):
    """A Battlespire HICL as GAME.EXE draws it (2026-10-08 reverse engineering: the 3D renderer reads HTBL row 31 =
    HICL >> 1 at word t / 2, the 2D blitter the HICL at byte offset t shifted right one): entry t is little-endian
    word t >> 1, shifted right one bit and read x555, each channel widened by bit replication (Assumed). Entry 2k + 1
    repeats entry 2k; no retail texel is odd."""
    out = bytearray()
    for t in range(256):
        word = hicl256[2 * (t >> 1)] | (hicl256[2 * (t >> 1) + 1] << 8)
        out += bytes(expand_x555(word >> 1))
    return bytes(out)


def battlespire_solid_rgb(key):
    """The low word of a solid key is a 15-bit colour shifted left one bit."""
    return expand_x555((key & 0xFFFF) >> 1)


def col_parse(b, name):
    """A 776-byte .COL: u32 776, u16 0xB123, u16 version, then 768 full-range 8-bit RGB bytes kept as they
    are (every retail .COL of both games reaches a component above 63, so they are not VGA values)."""
    if len(b) != COL_LENGTH or struct.unpack_from("<I", b, 0)[0] != COL_LENGTH \
            or struct.unpack_from("<H", b, 4)[0] != COL_MAGIC:
        raise ProbeError(f"{name} is not a 776-byte COL palette")
    rgb = bytes(b[8:8 + 768])
    return {"name": name, "version": struct.unpack_from("<H", b, 6)[0], "rgb": rgb, "sha256": sha256_hex(b),
            "plte_sha256": sha256_hex(rgb), "encoding": "rgb8"}


def df_record_form(record, solid):
    """The storage form the record's headers declare, in the order the reference branches on them."""
    if solid:
        return "solid"
    if record["frame_count"] <= 0:
        return "empty"
    if record["compression"] in (DF_COMPRESSION_RECORD_RLE, DF_COMPRESSION_IMAGE_RLE):
        return "rle"
    return "single" if record["frame_count"] == 1 else "multi"


def df_record_range(record, solid):
    """The Original byte range [descriptor, end) of a TEXTURE record as the headers alone imply it: a
    single-frame record spans its 256-byte-stride rows (data start + (height - 1) x 256 + width), every
    other stored record ends at descriptor + declared size (measured equal to the decode-consumed end on
    6,454 of 6,454 decodable Daggerfall records, slice 4). None for a generated swatch."""
    form = df_record_form(record, solid)
    if form == "solid":
        return None
    start = record["position"]
    if form == "single":
        end = start + record["data_offset"] + (record["height"] - 1) * DF_UNCOMPRESSED_ROW_STRIDE + record["width"]
    else:
        end = start + record["declared_size"]
    return start, end


def find_file(directory, name):
    """A file by name in one directory, matched without regard to case (retail Redguard mixes TEXTURE.302
    and texture.005); None when the directory or the file is absent."""
    if not directory or not os.path.isdir(directory):
        return None
    direct = os.path.join(directory, name)
    if os.path.isfile(direct):
        return direct
    lower = name.lower()
    for entry in os.listdir(directory):
        if entry.lower() == lower and os.path.isfile(os.path.join(directory, entry)):
            return os.path.join(directory, entry)
    return None


def find_child(directory, name):
    """A child directory by name without regard to case, or None."""
    if not directory or not os.path.isdir(directory):
        return None
    direct = os.path.join(directory, name)
    if os.path.isdir(direct):
        return direct
    lower = name.lower()
    for entry in os.listdir(directory):
        if entry.lower() == lower and os.path.isdir(os.path.join(directory, entry)):
            return os.path.join(directory, entry)
    return None


def companion_locations(root, name):
    """Where the readers' companion source looks for a name under one data root, in order: TEXTURE.nnn
    and *.COL in the root, then ARENA2, then 3dart; WORLD.INI in the root, then the parent of a 3dart
    root; TEXBSI.nnn in fxart, the parent's fxart, then the root; anything else in the root."""
    upper = name.upper()
    is_art = os.path.basename(os.path.normpath(root)).lower() == "3dart"
    parent = os.path.dirname(os.path.normpath(root))
    if (upper.startswith("TEXTURE.") and len(upper) == 11 and upper[8:].isdigit()) or upper.endswith(".COL"):
        return [root, find_child(root, "ARENA2"), find_child(root, "3dart")]
    if upper == RG_WORLD_INI:
        return [root, parent if is_art else None]
    if upper.startswith("TEXBSI.") and len(upper) == 10 and upper[7:].isdigit():
        return [find_child(root, "fxart"), find_child(parent, "fxart") if is_art else None, root]
    return [root]


def resolve_companion(roots, name):
    """The first data root, and inside it the first location, holding a file of that name; None if none."""
    for root in roots:
        for location in companion_locations(root, name):
            found = find_file(location, name)
            if found is not None:
                return found
    return None


def bsi_archive_paths(roots):
    """Every BSI.BSA the companion source would open, in order: <root>/BSI.BSA then <root>/GAMEDATA/BSI.BSA."""
    paths = []
    for root in roots:
        for directory in (root, find_child(root, "GAMEDATA")):
            found = find_file(directory, BSI_ARCHIVE)
            if found is not None and found not in paths:
                paths.append(found)
    return paths


def parse_world_ini(text):
    """The indexed key[n]=value pairs of WORLD.INI as {index: {key: value}}; comments and blanks skipped,
    the first writer of a key winning, as the engine reads a registry top-down."""
    worlds = {}
    for raw in text.splitlines():
        line = raw.split(";", 1)[0].strip()
        if not line or line.startswith("["):
            continue
        key, separator, value = line.partition("=")
        if not separator or "[" not in key or not key.rstrip().endswith("]"):
            continue
        base, _, index_text = key.partition("[")
        index_text = index_text.rstrip()[:-1].strip()
        if not index_text.lstrip("-").isdigit():
            continue
        slot = worlds.setdefault(int(index_text), {})
        slot.setdefault(base.strip().lower(), value.strip())
    return worlds


def redguard_palette_file(roots, stem):
    """The Redguard palette rule of BMT's level loader, restated: for a ROB stem, the world_palette of
    the first WORLD.INI world whose world_map leaf has that stem, then <stem>.COL, then art_pal.col; a
    loose mesh (stem None) takes redguard.col, the palette RG.EXE's SysStart loads before any world (RG-3DC
    C8; drawing a mesh outside a world through it is BMT's stated choice, owner call 7.4), else art_pal.col
    (Assumed). Returns (rule, file name, path or None)."""
    if stem is None:
        path = resolve_companion(roots, RG_STARTUP_PALETTE)
        if path is not None:
            return "Redguard startup palette", RG_STARTUP_PALETTE, path
        path = resolve_companion(roots, RG_DEFAULT_PALETTE)
        return "Redguard default palette", RG_DEFAULT_PALETTE, path
    ini = resolve_companion(roots, RG_WORLD_INI)
    if ini is not None:
        with open(ini, "rb") as handle:
            worlds = parse_world_ini(handle.read().decode("latin-1"))
        for index in sorted(worlds):
            world = worlds[index]
            leaf = world.get("world_map", "").replace("\\", "/").split("/")[-1]
            if os.path.splitext(leaf)[0].lower() == stem.lower() and world.get("world_palette"):
                palette = world["world_palette"].replace("\\", "/").split("/")[-1]
                path = resolve_companion(roots, palette)
                if path is not None:
                    return f"Redguard world palette (WORLD.INI world {index})", palette, path
                break
    path = resolve_companion(roots, stem + ".COL")
    if path is not None:
        return "Redguard map palette (<stem>.COL)", stem + ".COL", path
    return "Redguard default palette", RG_DEFAULT_PALETTE, resolve_companion(roots, RG_DEFAULT_PALETTE)


def redguard_loose_palette_control(roots):
    """The control on the loose rule: when redguard.col and art_pal.col both resolve, how many of the 256
    entries differ between them (the near miss is the former loose rule, art_pal.col). None when either is
    absent, so the rule cannot be told from its near miss on these roots. A reader taking art_pal.col for
    a loose mesh fails the palette comparison only where this count is above zero."""
    startup = resolve_companion(roots, RG_STARTUP_PALETTE)
    rival = resolve_companion(roots, RG_DEFAULT_PALETTE)
    if startup is None or rival is None:
        return None
    with open(startup, "rb") as handle:
        chosen = col_parse(handle.read(), os.path.basename(startup))["rgb"]
    with open(rival, "rb") as handle:
        other = col_parse(handle.read(), os.path.basename(rival))["rgb"]
    differing = sum(1 for i in range(256) if chosen[i * 3:i * 3 + 3] != other[i * 3:i * 3 + 3])
    return {"chosen": os.path.basename(startup), "rival": os.path.basename(rival), "differing_entries": differing}


def png_indexed_decode(png):
    """Decodes an 8-bit colour-type-3 PNG with zlib alone (no image library): the IHDR fields, the PLTE
    bytes, whether a tRNS chunk exists, and the row-major indices after dropping each row's filter byte
    (filter 0 only; another filter is a probe error). Chunk CRCs are checked."""
    if png[:8] != PNG_SIGNATURE:
        raise ProbeError("not a PNG")
    position = 8
    chunks = []
    while position + 8 <= len(png):
        length = struct.unpack_from(">I", png, position)[0]
        tag = png[position + 4:position + 8]
        data = png[position + 8:position + 8 + length]
        if position + 12 + length > len(png):
            raise ProbeError("PNG chunk is truncated")
        crc = struct.unpack_from(">I", png, position + 8 + length)[0]
        if zlib.crc32(tag + data) & 0xFFFFFFFF != crc:
            raise ProbeError(f"PNG chunk {tag!r} fails its CRC")
        chunks.append((tag, data))
        position += 12 + length
        if tag == b"IEND":
            break
    if position != len(png):
        raise ProbeError("PNG has bytes after IEND or a truncated chunk")
    if not chunks or chunks[0][0] != b"IHDR" or len(chunks[0][1]) != 13:
        raise ProbeError("PNG does not open with IHDR")
    ihdr = chunks[0][1]
    width, height = struct.unpack_from(">II", ihdr, 0)
    depth, colour_type, compression, filter_method, interlace = ihdr[8], ihdr[9], ihdr[10], ihdr[11], ihdr[12]
    if depth != 8 or colour_type != 3 or compression != 0 or filter_method != 0 or interlace != 0:
        raise ProbeError(f"PNG is not 8-bit colour type 3 ({depth}, {colour_type}, {interlace})")
    plte = b"".join(data for tag, data in chunks if tag == b"PLTE")
    trns = [data for tag, data in chunks if tag == b"tRNS"]
    idat = b"".join(data for tag, data in chunks if tag == b"IDAT")
    rows = zlib.decompress(idat)
    if len(rows) != (width + 1) * height:
        raise ProbeError(f"PNG inflates to {len(rows)} bytes, not {(width + 1) * height}")
    indices = bytearray(width * height)
    for y in range(height):
        if rows[y * (width + 1)] != 0:
            raise ProbeError(f"PNG row {y} uses filter {rows[y * (width + 1)]}, not 0")
        indices[y * width:(y + 1) * width] = rows[y * (width + 1) + 1:(y + 1) * (width + 1)]
    if plte and max(indices, default=0) >= len(plte) // 3:
        raise ProbeError("a PNG index names no PLTE entry")
    return {"width": width, "height": height, "plte": plte, "plte_sha256": sha256_hex(plte), "trns": bool(trns),
            "indices": bytes(indices), "indices_sha256": sha256_hex(bytes(indices))}


def bsi_palette_chunks(entry_bytes):
    """The payload bytes of the first image's CMAP (768 bytes, else None), HICL (256 bytes, else None) and
    HTBL chunks in a BSI entry, as the chunk walk meets them before the first DATA."""
    chunks = {"CMAP": None, "HICL": None, "HTBL": None}
    position = 0
    while position + 8 <= len(entry_bytes):
        tag = entry_bytes[position:position + 4]
        length = struct.unpack_from(">I", entry_bytes, position + 4)[0]
        if tag == b"BSIF":
            position += 8
            continue
        if tag == b"END " or tag == b"DATA":
            break
        payload = entry_bytes[position + 8:position + 8 + length]
        position += 8 + length
        if tag == b"CMAP":
            chunks["CMAP"] = bytes(payload) if len(payload) == 768 else None
        elif tag == b"HICL":
            chunks["HICL"] = bytes(payload) if len(payload) == 256 else None
        elif tag == b"HTBL":
            chunks["HTBL"] = bytes(payload)
    return chunks


def a4x_rows(payload, plane_header, game, roots, rob_stem=None, *, primitive_keys=None):
    """The A4x extraction for one mesh: per primitive key (first use over the planes, keys with no drawn
    plane omitted, as the reader's primitives are), how the key resolves against the data roots: a solid
    colour (its palette index or x555 colour), an image (the companion, the record or image, the Original
    range and its SHA-256, the frame-0 indices' SHA-256, the frame and image counts) or nothing, with the
    palette each binds; plus the distinct images and palettes in first-use order.
    ``primitive_keys`` supplies an independently parsed stack's pose-union key order;
    when absent, the existing static mesh parse is unchanged."""
    if primitive_keys is None:
        from xngine_probe import probe_mesh
        probe = probe_mesh(payload, plane_header)
        kept = probe["per_key_kept"]
        keys = [k for k in probe["texture_keys_first_use"] if kept.get(k, 0) > 0]
    else:
        # A frame stack supplies its independently computed pose-union key order;
        # its header's static point offsets must never be used as a static mesh.
        keys = list(primitive_keys)
        if len(keys) != len(set(keys)):
            raise ProbeError('primitive keys must be distinct and in first-use order')
    resolutions = []
    images = []
    palettes = []
    image_ids = {}
    palette_ids = {}
    texture_cache = {}
    palette_cache = {}
    state = {"game_palette": None}

    def add_palette(identity, entry):
        if identity not in palette_ids:
            palette_ids[identity] = len(palettes)
            palettes.append(entry)
        return palette_ids[identity]

    def add_image(identity, entry):
        if identity not in image_ids:
            image_ids[identity] = len(images)
            images.append(entry)
        return image_ids[identity]

    def col_palette(rule, file_name, path):
        if path is None:
            return None, f"the palette {file_name} is unavailable"
        if path not in palette_cache:
            with open(path, "rb") as handle:
                data = handle.read()
            try:
                parsed = col_parse(data, os.path.basename(path))
            except ProbeError as error:
                palette_cache[path] = (None, str(error))
            else:
                palette_cache[path] = (add_palette("COL:" + parsed["sha256"], {
                    "container": "COL", "file": os.path.basename(path), "path": path, "rule": rule,
                    "sha256": parsed["sha256"], "plte_sha256": parsed["plte_sha256"], "plte": parsed["rgb"],
                    "encoding": "rgb8", "entries": 256, "tables": []}), None)
        return palette_cache[path]

    def archive_palette():
        if state["game_palette"] is None:
            if game == "daggerfall":
                state["game_palette"] = col_palette("Daggerfall texture palette", DF_PALETTE,
                                                    resolve_companion(roots, DF_PALETTE))
            else:
                rule, file_name, path = redguard_palette_file(roots, rob_stem)
                state["game_palette"] = col_palette(rule, file_name, path)
        return state["game_palette"]

    def missing(row, reason):
        row.update({"kind": "missing", "reason": reason})
        resolutions.append(row)

    for key in keys:
        row = {"key": key}
        if game in ("daggerfall", "redguard"):
            archive, record = daggerfall_key_parts(key)
            row.update({"archive": archive, "record": record, "material": f"TEXTURE.{archive:03d}#{record}"})
            if archive in DF_SOLID_SETS:
                palette, reason = archive_palette()
                if palette is None:
                    missing(row, reason)
                    continue
                index = record if archive == 0 else 128 + record
                plte = palettes[palette]["plte"]
                row.update({"kind": "solid", "palette": palette, "paletteIndex": index,
                            "rgb8": list(plte[index * 3:index * 3 + 3])})
                resolutions.append(row)
                continue
            name = f"TEXTURE.{archive:03d}"
            if game == "daggerfall" and name in DF_UNSUPPORTED:
                missing(row, f"{name} refused by name (Daggerfall)")
                continue
            if name not in texture_cache:
                path = resolve_companion(roots, name)
                if path is None:
                    texture_cache[name] = (None, None, f"{name} was not found")
                else:
                    with open(path, "rb") as handle:
                        data = handle.read()
                    try:
                        parsed = df_texture_parse(data, os.path.basename(path), decode_pixels=False,
                                                  refuse_malformed=False)
                    except ProbeError as error:
                        texture_cache[name] = (None, None, f"{name} does not read: {error}")
                    else:
                        texture_cache[name] = (path, (data, parsed), None)
            path, loaded, reason = texture_cache[name]
            if loaded is None:
                missing(row, reason)
                continue
            data, parsed = loaded
            if record >= parsed["record_count"]:
                missing(row, f"{name} holds {parsed['record_count']} records")
                continue
            header = parsed["records"][record]
            form = df_record_form(header, parsed["solid"])
            byte_range = df_record_range(header, parsed["solid"])
            if form in ("solid", "empty") or byte_range is None or byte_range[1] > len(data) \
                    or header["width"] <= 0 or header["height"] <= 0:
                missing(row, f"{name} record {record} holds no drawable image ({form})")
                continue
            palette, reason = archive_palette()
            if palette is None:
                missing(row, reason)
                continue
            try:
                decoded = df_texture_parse(data, os.path.basename(path), decode_pixels=True, refuse_malformed=False)
            except ProbeError as error:
                missing(row, f"{name} record {record} does not decode: {error}")
                continue
            frames = decoded["records"][record]["frames"]
            image = add_image(f"{path}#record:{record}", {
                "container": "TEXTURE.nnn", "companion": os.path.basename(path), "path": path, "record": record,
                "form": form, "width": header["width"], "height": header["height"], "frames": header["frame_count"],
                "images": 1, "original": {"offset": byte_range[0], "length": byte_range[1] - byte_range[0],
                                          "sha256": sha256_hex(data[byte_range[0]:byte_range[1]])},
                "frame0_sha256": sha256_hex(frames[0]), "frame0_derivation": header["frame_count"] > 1,
                "palette": palette, "material": row["material"]})
            row.update({"kind": "image", "image": image, "palette": palette, "width": header["width"],
                        "height": header["height"]})
            resolutions.append(row)
            continue
        # Battlespire
        row["material"] = f"TEXTURE.{key >> 16:03d}#{key & 0xFFFF}"
        if battlespire_is_solid(key):
            r, g, b = battlespire_solid_rgb(key)
            row.update({"kind": "solid", "color15": (key & 0xFFFF) >> 1, "rgb8": [r, g, b],
                        "material": f"color_{(key & 0xFFFF) >> 1:04x}"})
            resolutions.append(row)
            continue
        stem = battlespire_stem(key)
        if stem is None:
            missing(row, "the key decodes to no BSI name")
            continue
        row["stem"] = stem
        entry_name = stem.upper() + ".BSI"
        if entry_name not in texture_cache:
            texture_cache[entry_name] = (None, None, f"{entry_name} was not found")
            for archive_path in bsi_archive_paths(roots):
                with open(archive_path, "rb") as handle:
                    archive_bytes = handle.read()
                try:
                    _, by_stem = bsi_archive_entries(archive_bytes)
                except ProbeError:
                    continue
                if stem.upper() in by_stem:
                    entry_bytes = bsi_entry_bytes(archive_bytes, by_stem[stem.upper()])
                    try:
                        parsed = bsi_parse(entry_bytes, entry_name, decode_pixels=True)
                    except ProbeError as error:
                        texture_cache[entry_name] = (None, None, f"{entry_name} does not read: {error}")
                    else:
                        texture_cache[entry_name] = (archive_path, (entry_bytes, parsed), None)
                    break
        archive_path, loaded, reason = texture_cache[entry_name]
        if loaded is None:
            missing(row, reason)
            continue
        entry_bytes, parsed = loaded
        if not parsed["images"]:
            missing(row, f"{entry_name} holds no image")
            continue
        image0 = parsed["images"][0]
        chunks = bsi_palette_chunks(entry_bytes)
        if chunks["HICL"] is not None:
            source, original, encoding, table_tags = "HICL", chunks["HICL"], "x555", ("CMAP", "HTBL")
            expanded = expand_hicl(original)
            rule = "the image's own HICL"
        elif chunks["CMAP"] is not None:
            source, original, encoding, table_tags = "CMAP", chunks["CMAP"], "vga6", ("HTBL",)
            expanded = expand_vga6(original)
            rule = "the image's own CMAP (it carries no HICL)"
        else:
            missing(row, f"{entry_name} image 0 carries neither a 256-byte HICL nor a 768-byte CMAP")
            continue
        identity = "BSI:" + source + "".join(
            f":{tag}=" + (sha256_hex(chunks[tag]) if chunks[tag] is not None else "-") for tag in ("CMAP", "HICL", "HTBL"))
        tables = [{"name": tag, "sha256": sha256_hex(chunks[tag]), "length": len(chunks[tag])}
                  for tag in table_tags if chunks[tag] is not None]
        palette = add_palette(identity, {
            "container": "BSI", "file": entry_name, "path": archive_path, "rule": rule, "source": source,
            "sha256": sha256_hex(original), "plte_sha256": sha256_hex(expanded), "plte": expanded, "encoding": encoding,
            "entries": 256, "tables": tables})
        image = add_image(f"{archive_path}|{entry_name}#image:0", {
            "container": "BSI", "companion": entry_name, "path": archive_path, "image_index": 0,
            "form": "raw" if image0["compression"] == 0 else "line-table", "width": image0["width"],
            "height": image0["height"], "frames": image0["frame_count"], "images": len(parsed["images"]),
            "original": {"offset": 0, "length": len(entry_bytes), "sha256": sha256_hex(entry_bytes)},
            "frame0_sha256": sha256_hex(image0["frames"][0]),
            "frame0_derivation": len(parsed["images"]) > 1 or image0["frame_count"] > 1,
            "palette": palette, "material": stem})
        row.update({"kind": "image", "image": image, "palette": palette, "material": stem,
                    "width": image0["width"], "height": image0["height"]})
        resolutions.append(row)
    control = redguard_loose_palette_control(roots) if game == "redguard" and rob_stem is None else None
    return {"keys": keys, "resolutions": resolutions, "images": images, "palettes": palettes,
            "palette_control": control}
