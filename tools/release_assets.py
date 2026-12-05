"""Freeze and validate the optional artwork and track packs shipped alongside each core release."""
import argparse
import hashlib
import json
import re
import shutil
import zipfile
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
REPOSITORY = 'preseznik/GRID2VR'
WEB = 'https://github.com/' + REPOSITORY


def require(condition, message):
    if not condition:
        raise ValueError(message)


def sha(path):
    with path.open('rb') as stream:
        return hashlib.file_digest(stream, 'sha256').hexdigest()


def read(path):
    return json.loads(path.read_text(encoding='utf-8-sig'))


def write(path, value):
    path.write_text(json.dumps(value, indent=2)+'\n', encoding='utf-8')


def identity(version, channel):
    require(re.fullmatch(r'\d+\.\d+\.\d+', version), 'Invalid core release version.')
    require(channel in ('Stable', 'Experimental'), 'Invalid release channel.')
    return 'v'+version


def asset(path, tag):
    require(path.is_file() and not path.is_symlink(), f'Missing or linked release asset: {path.name}')
    return dict(name=path.name, size=path.stat().st_size, sha256=sha(path), url=f'{WEB}/releases/download/{tag}/{path.name}')


def verify_file(path, expected):
    require(path.is_file() and not path.is_symlink(), f'Missing or linked release asset: {path.name}')
    require(path.stat().st_size == expected['size'] and sha(path) == expected['sha256'], f'Changed release asset: {path.name}')


def verify_native_pack(path, catalog):
    require(path.is_file(), 'Build the native renderer before packaging.')
    binary = path.read_bytes()
    pack_path = ('GRID2VR/addons/cockpit-textures/'+catalog['version']).encode('utf-16-le')
    require(pack_path in binary and all(digest.encode('ascii') in binary for name, digest in catalog['files'].items() if name.endswith('.dds')),
            'Native renderer does not contain this texture catalog; rebuild it before packaging.')


NATIVE_LOD_MODE = b'grid2vr_opponent_lod_mode=controlled_activation'


def verify_native_mode(path):
    # Releases must carry the accepted nearby-opponent LOD fix, whatever build
    # folder or cache produced the renderer.
    binary = path.read_bytes()
    require(NATIVE_LOD_MODE in binary and b'grid2vr_opponent_lod_mode=strict_ordinary' not in binary and
            b'grid2vr_opponent_lod_mode=single_attempt_diagnostic' not in binary,
            'Native renderer lacks the nearby-opponent LOD fix; build with GRID2VR_OPPONENT_LOD_CONTROLLED_ACTIVATION=ON.')


REVISION_MARKER = b'grid2vr_source_revision='


def native_revisions(path):
    binary = path.read_bytes()
    found, start = set(), 0
    while (start := binary.find(REVISION_MARKER, start)) >= 0:
        end = binary.find(b'\0', start)
        found.add(binary[start+len(REVISION_MARKER):end if end >= 0 else len(binary)].decode('ascii', 'replace'))
        start += len(REVISION_MARKER)
    return found


def publishable_native(release):
    # Public releases ship the renderer built from the released commit, or a
    # renderer pinned on purpose with explicit approval recorded at packaging.
    if release.get('nativeSource') == 'source':
        require(release.get('nativeRevision') == release['revision'],
                'Native renderer was built from uncommitted or different source; commit and repackage before publishing.')
    else:
        require(release.get('nativeSource') == 'pinned' and release.get('pinnedPublishApproved') is True,
                'Native renderer was not built from the released commit; repackage without -NativeBinary or approve the pinned renderer.')


TRACK_CATALOG = 'tools/data/track-packs.json'
TRACK_FIELDS = {'id', 'version', 'public', 'zipBytes', 'zipSha256', 'manifestSha256'}
MAX_INSTALLER = 512*1024*1024  # Updates.MaxInstaller: the launcher refuses larger downloads.


def track_asset_name(pack, version):
    return f'GRID2VR-Track-{pack}-{version}.zip'


def track_catalog(path):
    # The launcher embeds this catalog and downloads each public pack from its own release.
    catalog = read(path)
    require(set(catalog) == {'schema', 'packs'} and catalog['schema'] == 1 and isinstance(catalog['packs'], list), 'Invalid track pack catalog.')
    seen = set()
    for pack in catalog['packs']:
        require(isinstance(pack, dict) and set(pack) == TRACK_FIELDS and isinstance(pack['id'], str) and re.fullmatch('[a-z0-9_]+', pack['id']) and
                pack['id'] not in seen and isinstance(pack['version'], str) and re.fullmatch(r'\d+\.\d+\.\d+(-preview\.\d+)?', pack['version']) and
                type(pack['public']) is bool and type(pack['zipBytes']) is int and 0 < pack['zipBytes'] <= MAX_INSTALLER and
                all(isinstance(pack[k], str) and re.fullmatch('[a-f0-9]{64}', pack[k]) for k in ('zipSha256', 'manifestSha256')),
                f'Invalid track pack catalog entry: {pack.get("id") if isinstance(pack, dict) else pack!r}')
        seen.add(pack['id'])
    return catalog


def verify_track_pack(path, pack):
    # The catalog's .zip: its bytes, and the pack manifest (at the root or in one top folder) the launcher checks.
    verify_file(path, dict(size=pack['zipBytes'], sha256=pack['zipSha256']))
    with zipfile.ZipFile(path) as archive:
        names = [n.replace('\\', '/') for n in archive.namelist()]
        tops = {n.split('/')[0] for n in names if n}
        prefix = '' if 'track-pack.json' in names else next(iter(tops))+'/' if len(tops) == 1 and next(iter(tops))+'/track-pack.json' in names else None
        require(prefix is not None, f'No track-pack.json in {path.name}.')
        require(all(n.endswith('/') or n[len(prefix):] == 'track-pack.json' or n[len(prefix):].startswith(('files/', 'patches/')) for n in names if n.startswith(prefix)) and
                all(n.startswith(prefix) for n in names), f'Unexpected file in {path.name}.')
        require(hashlib.sha256(archive.read(prefix+'track-pack.json')).hexdigest() == pack['manifestSha256'], f'{path.name} is not the pack its catalog entry names.')


def native_path(root, native=None):
    return native if native is not None else root/'build/win32/bin/RelWithDebInfo/d3d11.dll'


def prepare(root, out, version, channel, revision, pack=None, native=None, native_sha256=None,
            native_revision=None, allow_pinned_publish=False, track_packs=None):
    tag = identity(version, channel)
    require(re.fullmatch('[a-f0-9]{40}', revision), 'A full source commit is required.')
    require((native is None) == (native_sha256 is None), 'Native path and SHA-256 must be supplied together.')
    if native_revision is not None:
        require(native is not None and native_revision in (revision, revision+'-dirty'),
                'A source-built renderer must be supplied with the packaged commit.')
        require(not allow_pinned_publish, 'Pinned-renderer approval does not apply to a source-built renderer.')
    selected_native = native_path(root, native)
    if native is not None:
        require(re.fullmatch('[a-f0-9]{64}', native_sha256), 'Invalid native SHA-256.')
        require(selected_native.is_file() and not selected_native.is_symlink(), 'Missing or linked native renderer.')
        require(sha(selected_native) == native_sha256, 'Native renderer does not match the requested SHA-256.')
    catalog_path = root/'tools/data/cockpit-texture-pack.json'
    catalog = read(catalog_path)
    require(catalog['schema'] == 1 and re.fullmatch(r'\d+\.\d+\.\d+-preview\.\d+', catalog['version']), 'Invalid texture pack catalog.')
    name = f'GRID2VR-CockpitTextures-{catalog["version"]}.zip'
    pack = pack or root/'artifacts/cockpit-packs/all-cars'/name
    expected = dict(size=catalog['zipBytes'], sha256=catalog['zipSha256'])
    verify_file(pack, expected)  # Fail before the launcher build, never omit artwork.
    with zipfile.ZipFile(pack) as archive:
        prefix = f'cockpit-textures/{catalog["version"]}/'
        require(len(archive.infolist()) == len(catalog['files']) and set(archive.namelist()) == {prefix+n for n in catalog['files']}, 'Texture ZIP contents differ from the catalog.')
        for entry, digest in catalog['files'].items():
            require(hashlib.sha256(archive.read(prefix+entry)).hexdigest() == digest, f'Changed texture ZIP entry: {entry}')
    track_catalog_path = root/TRACK_CATALOG
    public = [p for p in track_catalog(track_catalog_path)['packs'] if p['public']]
    track_packs = track_packs or root/'artifacts/track-packs'
    for item in public:
        verify_track_pack(track_packs/track_asset_name(item['id'], item['version']), item)  # A public pack is never omitted.
    native = selected_native
    verify_native_pack(native, catalog)
    verify_native_mode(native)
    if native_revision is not None:
        require(native_revisions(native) == {native_revision}, 'Native renderer was not built from the packaged source revision.')
    out.mkdir(parents=True, exist_ok=True)
    track_names = [track_asset_name(p['id'], p['version']) for p in public]
    require(not any((out/n).exists() for n in [name, *track_names]) and not (out/'release-inputs.json').exists(), 'Release inputs already exist; choose a new package folder.')
    shutil.copyfile(pack, out/name)
    verify_file(out/name, expected)
    frozen_packs = []
    for item, track_name in zip(public, track_names):
        shutil.copyfile(track_packs/track_name, out/track_name)
        verify_track_pack(out/track_name, item)
        frozen_packs.append(dict(id=item['id'], version=item['version'], manifestSha256=item['manifestSha256'], **asset(out/track_name, tag)))
    frozen = dict(schema=1, repository=REPOSITORY, tag=tag, version=version, channel=channel, revision=revision,
                  catalogSha256=sha(catalog_path), nativeSha256=sha(native), cockpitTextures=dict(version=catalog['version'], **asset(out/name, tag)),
                  trackPackCatalogSha256=sha(track_catalog_path), trackPacks=frozen_packs)
    if native_revision is not None:
        frozen.update(nativeSource='source', nativeRevision=native_revision)
    else:
        frozen.update(nativeSource='pinned', pinnedPublishApproved=bool(allow_pinned_publish))
    write(out/'release-inputs.json', frozen)
    return frozen


def check_inputs(root, out, version, channel, native=None):
    frozen = read(out/'release-inputs.json')
    require(frozen['tag'] == identity(version, channel) and frozen['version'] == version and frozen['channel'] == channel, 'Release inputs belong to another build.')
    require(sha(root/'tools/data/cockpit-texture-pack.json') == frozen['catalogSha256'], 'Texture catalog changed during packaging; rebuild the package.')
    require(sha(native_path(root, native)) == frozen['nativeSha256'], 'Native renderer changed during packaging; rebuild the package.')
    verify_file(out/frozen['cockpitTextures']['name'], frozen['cockpitTextures'])
    track_catalog_path = root/TRACK_CATALOG
    require(sha(track_catalog_path) == frozen['trackPackCatalogSha256'], 'Track pack catalog changed during packaging; rebuild the package.')
    # The published launcher embeds the catalog verbatim (GRID2VR.TrackPacks.json): it downloads exactly the frozen packs.
    launcher = out/'publish/GRID2VR.exe'
    require(launcher.is_file() and track_catalog_path.read_bytes() in launcher.read_bytes(), 'The published launcher does not contain this track pack catalog; rebuild the package.')
    for item in frozen['trackPacks']:
        verify_file(out/item['name'], item)
    return frozen


def finalize(out, package, setup, portable):
    frozen = read(out/'release-inputs.json')
    require(package.get('releaseTag') == frozen['tag'] and package['version'] == frozen['version'] and package['channel'] == frozen['channel'] and
            package.get('cockpitTextures') == frozen['cockpitTextures'], 'Packaged core does not match its frozen texture release.')
    require(sha(out/'stage/GRID2VR/tools/data/cockpit-texture-pack.json') == frozen['catalogSha256'], 'Packaged texture catalog differs from the build input.')
    require(sha(out/'stage/GRID2VR/payload/d3d11.dll') == frozen['nativeSha256'], 'Packaged native renderer differs from the build input.')
    texture = out/frozen['cockpitTextures']['name']
    verify_file(texture, frozen['cockpitTextures'])
    tracks = [out/item['name'] for item in frozen['trackPacks']]
    for path, item in zip(tracks, frozen['trackPacks']):
        verify_file(path, item)
    files = [asset(p, frozen['tag']) for p in (setup, portable, texture, *tracks)]
    checksums = out/'SHA256SUMS.txt'
    checksums.write_text(''.join(f'{f["sha256"]}  {f["name"]}\n' for f in files), encoding='ascii')
    files.append(asset(checksums, frozen['tag']))
    notes = out/'ReleaseNotes.md'
    require(notes.is_file(), 'Release notes are missing.')
    release = dict(frozen, assets=files, notesSha256=sha(notes))
    write(out/'release-assets.json', release)
    return validate(out)


def validate(out):
    release = read(out/'release-assets.json')
    tag = identity(release['version'], release['channel'])
    require(release['schema'] == 1 and release['repository'] == REPOSITORY and release['tag'] == tag, 'Invalid release identity.')
    require(re.fullmatch('[a-f0-9]{40}', release['revision']), 'Invalid release commit.')
    texture = release['cockpitTextures']
    require(re.fullmatch(r'\d+\.\d+\.\d+-preview\.\d+', texture['version']), 'Invalid texture version.')
    require(texture['name'] == f'GRID2VR-CockpitTextures-{texture["version"]}.zip', 'Invalid texture asset name.')
    tracks = release['trackPacks']
    require(re.fullmatch('[a-f0-9]{64}', release['trackPackCatalogSha256']) and len({t['id'] for t in tracks}) == len(tracks), 'Invalid track pack release.')
    for track in tracks:
        require(re.fullmatch('[a-z0-9_]+', track['id']) and re.fullmatch(r'\d+\.\d+\.\d+(-preview\.\d+)?', track['version']) and
                re.fullmatch('[a-f0-9]{64}', track['manifestSha256']) and track['name'] == track_asset_name(track['id'], track['version']), 'Invalid track pack asset.')
    names = {f'GRID2VR-{release["version"]}-Setup.exe', f'GRID2VR-{release["version"]}.zip', texture['name'], 'SHA256SUMS.txt', *(t['name'] for t in tracks)}
    require(len(release['assets']) == 4+len(tracks) and {a['name'] for a in release['assets']} == names,
            'Release must include installer, portable ZIP, textures, public track packs and checksums.')
    for item in release['assets']:
        require(re.fullmatch('[a-f0-9]{64}', item['sha256']) and item['size'] > 0, 'Invalid asset checksum/size.')
        require(item['url'] == f'{WEB}/releases/download/{tag}/{item["name"]}', 'Release asset points at another build.')
        verify_file(out/item['name'], item)
    expected = next(a for a in release['assets'] if a['name'] == texture['name'])
    require({k:texture[k] for k in expected} == expected, 'Texture download pin differs from uploaded artwork.')
    for track in tracks:
        expected = next(a for a in release['assets'] if a['name'] == track['name'])
        require({k:track[k] for k in expected} == expected, 'Track pack download pin differs from its uploaded pack.')
    require(sha(out/'ReleaseNotes.md') == release['notesSha256'], 'Release notes changed after packaging.')
    sums = ''.join(f'{a["sha256"]}  {a["name"]}\n' for a in release['assets'] if a['name'] != 'SHA256SUMS.txt')
    require((out/'SHA256SUMS.txt').read_text(encoding='ascii') == sums, 'Release checksums omit or differ from an asset.')
    return release


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--output', type=Path, required=True)
    parser.add_argument('--version', required=True)
    parser.add_argument('--channel', required=True)
    parser.add_argument('--revision', required=True)
    parser.add_argument('--pack', type=Path)
    parser.add_argument('--native', type=Path)
    parser.add_argument('--native-sha256')
    parser.add_argument('--native-revision')
    parser.add_argument('--allow-pinned-publish', action='store_true')
    parser.add_argument('--track-packs', type=Path)
    args = parser.parse_args()
    print(json.dumps(prepare(ROOT, args.output.resolve(), args.version, args.channel, args.revision, args.pack, args.native,
                             args.native_sha256, args.native_revision, args.allow_pinned_publish, args.track_packs), indent=2))
