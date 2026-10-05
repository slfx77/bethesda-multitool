# SPDX-License-Identifier: 0BSD
"""Orthogonal Hop D retention evidence, anchored in the caller's same-read source file.

No writer/importer code is imported. External package members are streamed, and the original
document is ALWAYS supplied separately. Native geometry/material/animation comparison remains
compare_d's responsibility; neither a carrier nor this check can qualify those native rules.
"""

import hashlib
import json
import os
import struct
import zipfile

import package_versions
from gate1a_common import Mismatch, OracleError

CHECK = 'source carrier: external same-read original and exact package members'
MAX_BYTES = 128 * 1024 * 1024
MAX_ENTRIES = 16384
MAX_JSON_BYTES = 4 * 1024 * 1024
CHUNK = 65536
# Raw envelope bounds, enforced before zipfile allocates anything. The central directory is held in memory once;
# nonpayload metadata is the EOCD record and comment, the central directory and every local header. The packed
# file may hold at most the payload bound plus the metadata bound.
MAX_CENTRAL_BYTES = 4 * 1024 * 1024
MAX_METADATA_BYTES = 8 * 1024 * 1024
MAX_PACKED_BYTES = MAX_BYTES + MAX_METADATA_BYTES
MAX_NAME_CHARS = 1024
# Measured on the maintained package writer (seekable FileStream, NoCompression): every member is stored, extract
# version 20, flags 0, no ZIP64 record or extra field, and local entries tile the bytes before the central directory
# with no gap. Only the UTF-8 name flag (bit 11) is additionally understood; every other flag bit, ZIP64, multi-disk
# and data-descriptor envelope is refused as unsupported (not as over budget).
UTF8_NAME_FLAG = 0x0800
MAX_EXTRACT_VERSION = 20
ZIP64_EXTRA_ID = 0x0001
_EOCD = struct.Struct('<IHHHHIIH')
_CENTRAL = struct.Struct('<IHHHHHHIIIHHHHHII')
_LOCAL = struct.Struct('<IHHHHHIIIHH')
_CENTRAL_SIGNATURE = 0x02014B50
_LOCAL_SIGNATURE = 0x04034B50
_ZIP64_LOCATOR = b'PK\x06\x07'


def _require(condition, message):
    if not condition:
        raise OracleError(message)


def _path(path):
    _require(isinstance(path, str) and bool(path), 'expected an explicit file path')
    return os.path.normcase(os.path.abspath(path))


def _digest(stream, maximum=None):
    digest, length = hashlib.sha256(), 0
    for chunk in iter(lambda: stream.read(CHUNK), b''):
        length += len(chunk)
        _require(maximum is None or length <= maximum, 'stream exceeds the declared byte bound')
        digest.update(chunk)
    return {'byteLength': length, 'sha256': digest.hexdigest()}


def _file(path, maximum=None):
    with open(path, 'rb') as stream:
        return _digest(stream, maximum)


def _unsupported(message):
    raise OracleError('unsupported ZIP envelope: ' + message)


def _member_name(raw, flags):
    """Decode and validate the ORIGINAL name bytes; nothing is truncated or normalized first."""
    if flags & UTF8_NAME_FLAG:
        try:
            name = raw.decode('utf-8', 'strict')
        except UnicodeDecodeError:
            raise OracleError('package member name is not valid UTF-8: ' + repr(raw)) from None
    else:
        _require(all(byte < 0x80 for byte in raw), 'non-ASCII package member name without the UTF-8 flag: ' + repr(raw))
        name = raw.decode('ascii')
    _require(0 < len(name) <= MAX_NAME_CHARS and '\x00' not in name and '\\' not in name and ':' not in name
             and not name.endswith('/') and all(part not in ('', '.', '..') for part in name.split('/')),
             'invalid package member path: ' + repr(name))
    return name


def _extra_fields(raw, where):
    at = 0
    while at < len(raw):
        _require(at + 4 <= len(raw), 'truncated extra field in ' + where)
        header, length = struct.unpack_from('<HH', raw, at)
        _require(at + 4 + length <= len(raw), 'truncated extra field in ' + where)
        if header == ZIP64_EXTRA_ID:
            _unsupported('ZIP64 extra field in ' + where + '; the maintained package writer emits none')
        at += 4 + length


def _preflight(package_path):
    """Check the raw EOCD, central directory and local headers within fixed bounds, before zipfile reads them.

    Returns the original member names in central-directory order, so the stdlib's own parse can be compared with
    them exactly. Every allocation is bounded by the check that precedes it.
    """
    with open(package_path, 'rb') as stream:
        size = os.fstat(stream.fileno()).st_size
        _require(_EOCD.size <= size <= MAX_PACKED_BYTES,
                 'package byte length is outside the carrier bound: ' + str(size))
        tail_length = min(size, _EOCD.size + 0xFFFF)
        stream.seek(size - tail_length)
        tail = stream.read(tail_length)
        _require(len(tail) == tail_length, 'truncated package tail')
        found = tail.rfind(b'PK\x05\x06')
        while found >= 0:
            if found + _EOCD.size <= len(tail):
                comment_length = struct.unpack_from('<H', tail, found + 20)[0]
                if found + _EOCD.size + comment_length == len(tail):
                    break
            found = tail.rfind(b'PK\x05\x06', 0, found)
        _require(found >= 0, 'no end-of-central-directory record ends the package')
        (_, disk, central_disk, disk_entries, entries, central_size, central_offset,
         comment_length) = _EOCD.unpack_from(tail, found)
        eocd_offset = size - tail_length + found
        if 0xFFFF in (disk, central_disk, disk_entries, entries) or 0xFFFFFFFF in (central_size, central_offset):
            _unsupported('ZIP64 end-of-central-directory sentinel; the maintained package writer emits none')
        if eocd_offset >= 20:
            stream.seek(eocd_offset - 20)
            if stream.read(4) == _ZIP64_LOCATOR:
                _unsupported('ZIP64 end-of-central-directory locator; the maintained package writer emits none')
        if disk or central_disk or disk_entries != entries:
            _unsupported('multi-disk archive')
        _require(0 < entries <= MAX_ENTRIES, 'package member count is outside the carrier bound: ' + str(entries))
        _require(central_size <= MAX_CENTRAL_BYTES,
                 'package central directory exceeds the carrier bound: ' + str(central_size))
        _require(central_offset + central_size == eocd_offset,
                 'central directory does not end exactly at the end-of-central-directory record')
        metadata = _EOCD.size + comment_length + central_size
        _require(metadata <= MAX_METADATA_BYTES, 'package metadata exceeds the carrier bound')
        stream.seek(central_offset)
        central = stream.read(central_size)
        _require(len(central) == central_size, 'truncated central directory')
        members, names, at = [], set(), 0
        for _ in range(entries):
            _require(at + _CENTRAL.size <= central_size, 'truncated central directory record')
            (signature, _, version, flags, method, _, _, crc, compressed, size_value, name_length, extra_length,
             comment_length, start_disk, _, _, local_offset) = _CENTRAL.unpack_from(central, at)
            _require(signature == _CENTRAL_SIGNATURE, 'invalid central directory record signature')
            end = at + _CENTRAL.size + name_length + extra_length + comment_length
            _require(end <= central_size, 'central directory record exceeds the directory')
            raw_name = central[at + _CENTRAL.size:at + _CENTRAL.size + name_length]
            _extra_fields(central[at + _CENTRAL.size + name_length:end - comment_length], 'the central directory')
            if version > MAX_EXTRACT_VERSION:
                _unsupported('extract version ' + str(version) + ' for ' + repr(raw_name))
            if flags & ~UTF8_NAME_FLAG:
                _unsupported('flag bits 0x%04x for %r (encryption, data descriptor, patched or strong-encryption '
                             'members are never produced)' % (flags & ~UTF8_NAME_FLAG, raw_name))
            _require(method == zipfile.ZIP_STORED and compressed == size_value,
                     'package members must be unencrypted and stored: ' + repr(raw_name))
            _require(start_disk == 0, 'member on another disk: ' + repr(raw_name))
            name = _member_name(raw_name, flags)
            _require(name not in names, 'duplicate package member: ' + name)
            names.add(name)
            members.append((name, raw_name, version, flags, method, crc, compressed, local_offset))
            at = end
        _require(at == central_size, 'central directory holds bytes after its declared records')
        _require(members[0][0] == 'manifest.json', 'package member count or first manifest is invalid')
        extents, total, chunks = [], 0, 0
        for name, raw_name, version, flags, method, crc, compressed, local_offset in members:
            _require(local_offset + _LOCAL.size <= central_offset, 'local header outside the member area: ' + name)
            stream.seek(local_offset)
            header = stream.read(_LOCAL.size)
            _require(len(header) == _LOCAL.size, 'truncated local header: ' + name)
            (signature, local_version, local_flags, local_method, _, _, local_crc, local_compressed, local_size,
             name_length, extra_length) = _LOCAL.unpack(header)
            _require(signature == _LOCAL_SIGNATURE, 'invalid local header signature: ' + name)
            metadata += _LOCAL.size + name_length + extra_length
            _require(metadata <= MAX_METADATA_BYTES, 'package metadata exceeds the carrier bound')
            variable = stream.read(name_length + extra_length)
            _require(len(variable) == name_length + extra_length, 'truncated local header: ' + name)
            _require(variable[:name_length] == raw_name, 'local and central member names differ: ' + name)
            _extra_fields(variable[name_length:], 'a local header')
            _require((local_version, local_flags, local_method, local_crc, local_compressed, local_size)
                     == (version, flags, method, crc, compressed, compressed),
                     'local and central member records differ: ' + name)
            start = local_offset + _LOCAL.size + name_length + extra_length
            total += compressed
            chunks += (compressed + CHUNK - 1) // CHUNK
            _require(total <= MAX_BYTES and chunks <= MAX_ENTRIES, 'package exceeds carrier aggregate/chunk bounds')
            extents.append((local_offset, start + compressed, name))
        extents.sort()
        position = 0
        for begin, finish, name in extents:
            _require(begin == position, 'member extents overlap, leave a gap or do not start the package: ' + name)
            position = finish
        _require(position == central_offset, 'member extents do not end at the central directory')
    return [member[0] for member in members]


def _object_pairs(pairs):
    result = {}
    for key, value in pairs:
        _require(key not in result, 'duplicate JSON member: ' + key)
        result[key] = value
    return result


def _json(raw):
    return json.loads(raw, object_pairs_hook=_object_pairs,
                      parse_constant=lambda value: (_ for _ in ()).throw(OracleError('nonfinite JSON: ' + value)))


def _producer(sample, package_path, source_path):
    """Bind the maintained producer's actual one-call argument vector; flags alone cannot authorize a pair."""
    _require(isinstance(sample, dict), 'missing same-call producer record')
    pair = sample.get('sourceSnapshotPair') or {}
    _require(pair.get('status') == 'complete' and pair.get('command') == 'package'
             and pair.get('purpose') == 'Conversion' and pair.get('nativeDetail') == 'Metadata'
             and pair.get('packageFilePresent') is True and pair.get('snapshotFilePresent') is True
             and pair.get('hardFailure') is False and pair.get('incompleteAfterPublication') is False,
             'producer did not complete the package/source pair')
    exit_code = (sample.get('exitCodes') or {}).get('package')
    _require(type(exit_code) is int and exit_code == 0, 'package producer did not exit zero')
    _require(_path(sample.get('package')) == _path(package_path)
             and _path(sample.get('sourceSnapshot')) == _path(source_path), 'producer pair paths differ')
    args = ((sample.get('logs') or {}).get('package') or {}).get('arguments')
    _require(isinstance(args, list) and all(isinstance(a, str) for a in args)
             and len(args) >= 6 and args[:2] == ['mesh', 'package'], 'missing actual package command')
    _require(_path(args[3]) == _path(package_path) and args.count('--source-snapshot') == 1,
             'package command does not name this package/source pair')
    at = args.index('--source-snapshot')
    _require(at + 1 < len(args) and _path(args[at + 1]) == _path(source_path), 'wrong source-snapshot argument')
    _require(not sample.get('dump') or _path(sample['dump']) != _path(source_path),
             'the separate inspection dump cannot be the same-call source snapshot')


def _package(package_path, source_path):
    _require(_path(package_path) != _path(source_path), 'package and independent source dump alias')
    # Snapshot first: no package member ever supplies the expected source.
    expected_source = _file(source_path, MAX_BYTES)
    _require(expected_source['byteLength'] > 0, 'empty external original source dump')
    # Bounded raw checks first: zipfile reads and lists the whole central directory before any check below can run.
    raw_names = _preflight(package_path)
    with zipfile.ZipFile(package_path) as archive:
        infos = archive.infolist()
        _require([info.orig_filename for info in infos] == raw_names,
                 'zipfile member names differ from the raw central directory')
        _require(0 < len(infos) <= MAX_ENTRIES and infos[0].filename == 'manifest.json',
                 'package member count or first manifest is invalid')
        names, total, chunks = set(), 0, 0
        for info in infos:
            path = info.filename
            _require(isinstance(path, str) and 0 < len(path) <= 1024 and not info.is_dir()
                     and '\\' not in path and ':' not in path and '\x00' not in path
                     and all(part not in ('', '.', '..') for part in path.split('/')),
                     'invalid package member path: ' + repr(path))
            _require(path not in names, 'duplicate package member: ' + path)
            names.add(path)
            _require(info.compress_type == zipfile.ZIP_STORED and not info.flag_bits & 1,
                     'package members must be unencrypted and stored: ' + path)
            total += info.file_size
            chunks += (info.file_size + CHUNK - 1) // CHUNK
        _require(total <= MAX_BYTES and chunks <= MAX_ENTRIES, 'package exceeds carrier aggregate/chunk bounds')
        # Admission contract for the version-1 index: escaped path plus fixed row/chunk-name bounds.
        # It limits retained index allocation; it is not evidence that any saved bytes match.
        index_bound = sum(len(json.dumps(path, ensure_ascii=True)) + 180 for path in names) + chunks * 48 + 128
        _require(index_bound <= MAX_JSON_BYTES, 'package exceeds carrier index bound')
        _require(archive.getinfo('manifest.json').file_size <= MAX_JSON_BYTES, 'manifest exceeds JSON bound')
        manifest = _json(archive.read('manifest.json'))
        package_versions.admit(manifest)
        source_member = package_versions.snapshot_declaration(manifest, required=True)
        _require(source_member in names, 'package original source member is missing')
        entries = {}
        for info in infos:
            with archive.open(info) as stream:
                value = _digest(stream, info.file_size)
            _require(value['byteLength'] == info.file_size, 'truncated package member: ' + info.filename)
            entries[info.filename] = value
        _require(entries[source_member] == expected_source, 'package source bytes differ from external original')
    # Large originals still receive full byte comparison; expanded JSON inspection has its existing 4 MiB bound.
    if expected_source['byteLength'] <= MAX_JSON_BYTES:
        with open(source_path, 'rb') as stream:
            source = _json(stream.read(MAX_JSON_BYTES + 1))
        _require(isinstance(source, dict) and type(source.get('schemaVersion')) is int
                 and source['schemaVersion'] == 1 and isinstance(source.get('document'), dict),
                 'unknown external source JSON schema')
        for name in ('sourceIdentity', 'sourceFormat'):
            _require(source['document'].get(name) == manifest.get(name), 'original/package ' + name + ' differs')
    return manifest, entries, expected_source


def _launch(receipt, package_path, source_path, readback_path, blend_path, script_path):
    _require(isinstance(receipt, dict) and receipt.get('schema') == 'gate1a-blender-launch/1'
             and receipt.get('complete') is True and receipt.get('hop') == 'd'
             and receipt.get('name') == 'readback', 'missing complete Hop D readback receipt')
    run = receipt.get('run') or {}
    _require(run.get('outcome') == 'ok' and type(run.get('exitCode')) is int and run['exitCode'] == 0,
             'source readback did not exit zero')
    command = receipt.get('command')
    _require(isinstance(command, list) and all(isinstance(a, str) for a in command)
             and command.count('--') == 1 and command.count('--python') == 1, 'invalid actual readback command')
    args = command[command.index('--') + 1:]
    _require(len(args) == 9 and args[0] == '--blend', 'missing exact source expectation arguments')
    expected = ['--blend', os.path.abspath(blend_path), '--out', os.path.abspath(readback_path), '--include-values',
                '--expect-source-package', os.path.abspath(package_path), '--expect-source-dump', os.path.abspath(source_path)]
    _require(args == expected, 'wrong actual source expectation arguments')
    script_at = command.index('--python')
    _require(script_at + 2 == command.index('--'), 'unexpected readback Python invocation')
    _require(_path(command[script_at + 1]) == _path(script_path), 'wrong actual readback script')
    fingerprint = receipt.get('fingerprintDocument')
    _require(isinstance(fingerprint, dict) and fingerprint.get('command') == command, 'stale command fingerprint')
    _require(receipt.get('fingerprint') == hashlib.sha256(json.dumps(fingerprint, sort_keys=True).encode('utf-8')).hexdigest(),
             'invalid launch fingerprint')
    inputs = {'blend': _file(args[1])['sha256'], 'sourcePackage': _file(package_path)['sha256'],
              'sourceDump': _file(source_path, MAX_BYTES)['sha256']}
    _require(fingerprint.get('inputs') == inputs, 'stale or missing expected input hashes')
    _require(fingerprint.get('scripts') == {'readback': _file(script_path)['sha256']}, 'stale readback script hash')
    output = (receipt.get('outputs') or {}).get('dump') or {}
    current = _file(readback_path)
    _require(output.get('exists') is True and _path(output.get('path')) == _path(readback_path)
             and output.get('sha256') == current['sha256'] and type(output.get('bytes')) is int
             and output['bytes'] == current['byteLength'], 'stale or missing readback output hash')


def compare(result, package_path, source_path, readback_path, receipt, producer=None, required=False,
            blend_path=None, script_path=None):
    """Add a distinct retention check; legacy native-only calls remain visibly unqualified."""
    check = result.check(CHECK)
    check.data.update(retentionOnly=True, sourceQualified=False)
    if not required and source_path is None:
        check.skip('source retention unqualified: legacy native-only call has no independent same-read original')
        return
    try:
        _producer(producer, package_path, source_path)
        manifest, entries, original = _package(package_path, source_path)
        _require(blend_path is not None and script_path is not None, 'missing trusted saved-file/script paths')
        _launch(receipt, package_path, source_path, readback_path, blend_path, script_path)
        with open(readback_path, 'r', encoding='utf-8') as stream:
            readback = json.load(stream, object_pairs_hook=_object_pairs)
        _require(readback.get('schema') == 'multitool.blender-readback/1' and readback.get('mode') == 'blend'
                 and readback.get('include_values') is True, 'wrong saved-file readback mode/schema')
        expectations = readback.get('expectations') or {}
        _require(expectations.get('checked') is True and expectations.get('failures') == [],
                 'readback expectations were absent, false or failed')
        carrier = readback.get('source_carrier') or {}
        _require(carrier.get('present') is True and carrier.get('schema') == 'multitool.blender-source-carrier/1'
                 and carrier.get('failures') == [], 'saved carrier absent, unknown or failed')
        rows = carrier.get('entries')
        _require(isinstance(rows, list) and len(rows) == len(entries), 'saved member count differs')
        observed = {}
        for row in rows:
            _require(isinstance(row, dict) and isinstance(row.get('path'), str)
                     and row['path'] not in observed and type(row.get('byteLength')) is int,
                     'invalid or duplicate saved member identity')
            observed[row['path']] = {'byteLength': row['byteLength'], 'sha256': row.get('sha256')}
        _require(observed == entries, 'saved member identities/lengths/bytes differ from actual package')
        for name in ('sourceIdentity', 'sourceFormat'):
            _require(carrier.get(name) == manifest.get(name), 'saved source ' + name + ' differs')
        snapshot = carrier.get('sourceSnapshot') or {}
        _require(snapshot.get('present') is True and type(snapshot.get('schemaVersion')) is int
                 and snapshot['schemaVersion'] == 1 and snapshot.get('path') == 'source/model-document.json'
                 and snapshot.get('originalCompared') is True, 'original snapshot was not compared with external file')
        _require(type(snapshot.get('byteLength')) is int and snapshot['byteLength'] == original['byteLength']
                 and snapshot.get('sha256') == original['sha256'], 'saved original snapshot bytes differ')
        check.data.update(sourceQualified=True, packageMembers=len(entries), original=original,
                          packageSha256=_file(package_path)['sha256'], sourceSnapshotPath=os.path.abspath(source_path))
        check.ok('exact saved carrier retention; native comparison remains independent')
    except (OracleError, OSError, ValueError, KeyError, TypeError, IndexError, AttributeError, NotImplementedError,
            struct.error, zipfile.BadZipFile) as failure:
        check.fail(Mismatch('source-carrier', 'retention', str(failure)))
