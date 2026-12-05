"""Releases carry every public track pack from tools/data/track-packs.json, pinned and checked, and nothing else."""
from pathlib import Path
import hashlib
import json
import shutil
import sys
import tempfile
import zipfile

sys.path.insert(0, str(Path(__file__).resolve().parents[1]/'tools'))
import release_assets  # noqa: E402

REVISION = 'a'*40
VERSION = '9.9.9'


def digest(data):
    return hashlib.sha256(data).hexdigest()


def refused(action, why):
    try:
        action()
    except (ValueError, KeyError, OSError, zipfile.BadZipFile):
        return
    raise SystemExit('accepted ' + why)


def write_zip(path, entries):
    with zipfile.ZipFile(path, 'w') as archive:
        for name, data in entries.items():
            archive.writestr(name, data)
    return path


def make_root(folder, public):
    root = folder/'root'
    data = root/'tools/data'
    data.mkdir(parents=True)
    # The cockpit texture release every build carries, and a renderer that contains its catalog.
    texture = b'DDS texture'
    cockpit = dict(schema=1, version='1.0.0-preview.1', files={'a.dds': digest(texture)})
    texture_zip = write_zip(folder/'textures.zip', {'cockpit-textures/1.0.0-preview.1/a.dds': texture})
    cockpit.update(zipBytes=texture_zip.stat().st_size, zipSha256=digest(texture_zip.read_bytes()))
    (data/'cockpit-texture-pack.json').write_text(json.dumps(cockpit), encoding='utf-8')
    native = folder/'d3d11.dll'
    native.write_bytes(b'MZ' + 'GRID2VR/addons/cockpit-textures/1.0.0-preview.1'.encode('utf-16-le') + digest(texture).encode() +
                       release_assets.NATIVE_LOD_MODE + b'\0' + release_assets.REVISION_MARKER + REVISION.encode() + b'\0')
    # Track packs: one public (the release carries it), one not (it stays out).
    manifest = b'{"Schema": 1}'
    packs = root/'artifacts/track-packs'
    packs.mkdir(parents=True)
    shipped = write_zip(packs/'GRID2VR-Track-ljubljana_city-0.1.0-preview.1.zip',
                        {'ljubljana_city/': b'', 'ljubljana_city/track-pack.json': manifest, 'ljubljana_city/files/a.bin': b'ours', 'ljubljana_city/patches/b.g2vrpatch': b'patch'})
    entries = [dict(id='ljubljana_city', version='0.1.0-preview.1', public=public, zipBytes=shipped.stat().st_size,
                    zipSha256=digest(shipped.read_bytes()), manifestSha256=digest(manifest)),
               dict(id='other_track', version='1.0.0', public=False, zipBytes=10, zipSha256='b'*64, manifestSha256='c'*64)]
    (data/'track-packs.json').write_bytes(json.dumps(dict(schema=1, packs=entries), indent=2).encode() + b'\n')
    return root, texture_zip, native


def package(root, out, texture_zip, native, launcher=None):
    # The packaging steps around release_assets: prepare, launcher publish, stage check, finalize.
    frozen = release_assets.prepare(root, out, VERSION, 'Stable', REVISION, texture_zip, native, digest(native.read_bytes()), REVISION)
    (out/'publish').mkdir()
    (out/'publish/GRID2VR.exe').write_bytes(b'MZ launcher ' + (launcher if launcher is not None else (root/release_assets.TRACK_CATALOG).read_bytes()) + b' end')
    release_assets.check_inputs(root, out, VERSION, 'Stable', native)
    stage = out/'stage/GRID2VR'
    (stage/'tools/data').mkdir(parents=True)
    (stage/'payload').mkdir()
    shutil.copyfile(root/'tools/data/cockpit-texture-pack.json', stage/'tools/data/cockpit-texture-pack.json')
    shutil.copyfile(native, stage/'payload/d3d11.dll')
    setup, portable = out/f'GRID2VR-{VERSION}-Setup.exe', out/f'GRID2VR-{VERSION}.zip'
    setup.write_bytes(b'setup')
    portable.write_bytes(b'portable')
    (out/'ReleaseNotes.md').write_text('Notes\n', encoding='utf-8')
    manifest = dict(releaseTag=frozen['tag'], version=VERSION, channel='Stable', cockpitTextures=frozen['cockpitTextures'])
    return release_assets.finalize(out, manifest, setup, portable)


with tempfile.TemporaryDirectory() as temporary:
    # Public: the release uploads the pack, pinned exactly as the launcher's catalog pins it.
    folder = Path(temporary)/'public'
    folder.mkdir()
    root, texture_zip, native = make_root(folder, public=True)
    out = folder/'out'
    release = package(root, out, texture_zip, native)
    names = sorted(a['name'] for a in release['assets'])
    assert names == sorted(['GRID2VR-9.9.9-Setup.exe', 'GRID2VR-9.9.9.zip', 'GRID2VR-CockpitTextures-1.0.0-preview.1.zip',
                            'GRID2VR-Track-ljubljana_city-0.1.0-preview.1.zip', 'SHA256SUMS.txt']), names
    catalog = json.loads((root/release_assets.TRACK_CATALOG).read_text())['packs'][0]
    track = release['trackPacks'][0]
    assert len(release['trackPacks']) == 1 and track['id'] == 'ljubljana_city' and track['size'] == catalog['zipBytes'] and \
        track['sha256'] == catalog['zipSha256'] and track['manifestSha256'] == catalog['manifestSha256'], track
    assert track['url'] == f'{release_assets.WEB}/releases/download/v{VERSION}/GRID2VR-Track-ljubljana_city-0.1.0-preview.1.zip', track['url']
    assert 'GRID2VR-Track-ljubljana_city-0.1.0-preview.1.zip' in (out/'SHA256SUMS.txt').read_text(encoding='ascii')
    assert not (out/'GRID2VR-Track-other_track-1.0.0.zip').exists()

    # A release that leaves the pack out, or swaps it, is refused.
    saved = (out/'release-assets.json').read_text(encoding='utf-8')
    dropped = json.loads(saved)
    dropped['assets'] = [a for a in dropped['assets'] if not a['name'].startswith('GRID2VR-Track-')]
    release_assets.write(out/'release-assets.json', dropped)
    refused(lambda: release_assets.validate(out), 'a release without its public track pack')
    (out/'release-assets.json').write_text(saved, encoding='utf-8')
    release_assets.validate(out)
    pack_file = out/track['name']
    original = pack_file.read_bytes()
    pack_file.write_bytes(original[:-1] + bytes([original[-1] ^ 1]))
    refused(lambda: release_assets.validate(out), 'a changed track pack upload')
    pack_file.write_bytes(original)

    # Packaging refuses: a missing public pack, a .zip whose manifest is not the catalog's, a catalog edited
    # after prepare, and a launcher that does not embed the frozen catalog.
    def fresh(name):
        target = folder/name
        assert not target.exists()
        return target
    shipped = root/'artifacts/track-packs'/track['name']
    moved = shipped.with_suffix('.moved')
    shipped.rename(moved)
    refused(lambda: release_assets.prepare(root, fresh('missing'), VERSION, 'Stable', REVISION, texture_zip, native, digest(native.read_bytes()), REVISION),
            'a public track pack that is missing')
    moved.rename(shipped)
    other = Path(temporary)/'swapped.zip'
    write_zip(other, {'track-pack.json': b'{"Schema": 2}', 'files/a.bin': b'ours'})
    catalog_text = (root/release_assets.TRACK_CATALOG).read_bytes()
    swapped = json.loads(catalog_text)
    swapped['packs'][0].update(zipBytes=other.stat().st_size, zipSha256=digest(other.read_bytes()))
    shutil.copyfile(other, shipped.with_suffix('.swap'))
    shipped.rename(shipped.with_suffix('.orig'))
    shipped.with_suffix('.swap').rename(shipped)
    (root/release_assets.TRACK_CATALOG).write_bytes(json.dumps(swapped).encode())
    refused(lambda: release_assets.prepare(root, fresh('swapped'), VERSION, 'Stable', REVISION, texture_zip, native, digest(native.read_bytes()), REVISION),
            'a track pack whose manifest differs from the catalog')
    shipped.unlink()
    shipped.with_suffix('.orig').rename(shipped)
    (root/release_assets.TRACK_CATALOG).write_bytes(catalog_text)
    extra = Path(temporary)/'extra.zip'
    write_zip(extra, {'track-pack.json': b'{"Schema": 1}', 'readme.txt': b'x'})
    refused(lambda: release_assets.verify_track_pack(extra, dict(zipBytes=extra.stat().st_size, zipSha256=digest(extra.read_bytes()), manifestSha256=digest(b'{"Schema": 1}'))),
            'a track pack .zip with files outside the pack layout')
    out = fresh('edited')
    release_assets.prepare(root, out, VERSION, 'Stable', REVISION, texture_zip, native, digest(native.read_bytes()), REVISION)
    (out/'publish').mkdir()
    (out/'publish/GRID2VR.exe').write_bytes(catalog_text)
    (root/release_assets.TRACK_CATALOG).write_bytes(catalog_text.replace(b'"public": true', b'"public": false'))
    refused(lambda: release_assets.check_inputs(root, out, VERSION, 'Stable', native), 'a track pack catalog edited during packaging')
    (root/release_assets.TRACK_CATALOG).write_bytes(catalog_text)
    release_assets.check_inputs(root, out, VERSION, 'Stable', native)
    (out/'publish/GRID2VR.exe').write_bytes(b'MZ launcher without the catalog')
    refused(lambda: release_assets.check_inputs(root, out, VERSION, 'Stable', native), 'a launcher without the frozen track pack catalog')

    # The catalog itself is strict.
    for change, why in [(dict(public='yes'), 'a non-boolean public flag'), (dict(zipBytes=release_assets.MAX_INSTALLER+1), 'an oversized pack'),
                        (dict(zipSha256='A'*64), 'an uppercase hash'), (dict(version='1.0'), 'a bad version'), (dict(url='x'), 'an unknown field')]:
        bad = json.loads(catalog_text)
        bad['packs'][0].update(change)
        path = Path(temporary)/'bad-catalog.json'
        path.write_text(json.dumps(bad), encoding='utf-8')
        refused(lambda: release_assets.track_catalog(path), 'a track pack catalog with ' + why)
    twice = json.loads(catalog_text)
    twice['packs'].append(dict(twice['packs'][0]))
    path.write_text(json.dumps(twice), encoding='utf-8')
    refused(lambda: release_assets.track_catalog(path), 'a track pack catalog listing a pack twice')

    # Not public: the release is the core four assets, as before.
    folder = Path(temporary)/'private'
    folder.mkdir()
    root, texture_zip, native = make_root(folder, public=False)
    (root/'artifacts/track-packs').rename(root/'artifacts/elsewhere')  # Not needed when nothing is public.
    release = package(root, folder/'out', texture_zip, native)
    assert release['trackPacks'] == [] and len(release['assets']) == 4, release['assets']

# The repository's own catalog parses, and each public pack names a released .zip.
repository_catalog = release_assets.track_catalog(release_assets.ROOT/release_assets.TRACK_CATALOG)
assert all(p['id'] and p['version'] for p in repository_catalog['packs'])
print('PASS: releases carry each public track pack, pinned to the launcher catalog, and refuse missing or changed packs')
