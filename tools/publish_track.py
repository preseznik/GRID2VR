"""Publish a track pack as its own GitHub release, tagged track-<pack>-<version>.

The launcher's catalog (tools/data/track-packs.json) pins each pack's .zip. The launcher lists a
downloadable track only once its release is published with exactly that .zip (Updates.Published).
Track releases are never GitHub's Latest, and their tags never parse as launcher versions (v1.2.3),
so the launcher's update check ignores them. Every later downloadable track uses the same prefix.
"""
import argparse
import hashlib
import json
import re
import zipfile
from pathlib import Path
from publish_release import Github, find_release
from release_assets import REPOSITORY, WEB, read, require, verify_file

ROOT = Path(__file__).resolve().parents[1]
CATALOG = 'tools/data/track-packs.json'
FIELDS = {'id', 'version', 'zipBytes', 'zipSha256', 'manifestSha256'}
TAG_PREFIX = 'track-'
MAX_INSTALLER = 512*1024*1024  # Updates.MaxInstaller: the launcher refuses larger downloads.


def tag(pack):
    return f'{TAG_PREFIX}{pack["id"]}-{pack["version"]}'


def asset_name(pack):
    return f'GRID2VR-Track-{pack["id"]}-{pack["version"]}.zip'


def catalog(path):
    # As the launcher reads it (CustomTracks.ReadDownloads).
    data = read(path)
    require(isinstance(data, dict) and set(data) == {'schema', 'packs'} and data['schema'] == 1 and isinstance(data['packs'], list), 'Invalid track pack catalog.')
    seen = set()
    for pack in data['packs']:
        require(isinstance(pack, dict) and set(pack) == FIELDS and isinstance(pack['id'], str) and re.fullmatch('[a-z0-9_]+', pack['id']) and
                pack['id'] not in seen and isinstance(pack['version'], str) and re.fullmatch(r'\d+\.\d+\.\d+(-preview\.\d+)?', pack['version']) and
                type(pack['zipBytes']) is int and 0 < pack['zipBytes'] <= MAX_INSTALLER and
                all(isinstance(pack[k], str) and re.fullmatch('[a-f0-9]{64}', pack[k]) for k in ('zipSha256', 'manifestSha256')),
                f'Invalid track pack catalog entry: {pack.get("id") if isinstance(pack, dict) else pack!r}')
        seen.add(pack['id'])
    return data


def verify_zip(path, pack):
    # The catalog's .zip: its bytes, only the pack layout, and the manifest (at the root or in one top folder) the launcher checks.
    verify_file(path, dict(size=pack['zipBytes'], sha256=pack['zipSha256']))
    with zipfile.ZipFile(path) as archive:
        names = archive.namelist()
        tops = {n.split('/')[0] for n in names if n}
        prefix = '' if 'track-pack.json' in names else next(iter(tops))+'/' if len(tops) == 1 and next(iter(tops))+'/track-pack.json' in names else None
        require(prefix is not None, f'No track-pack.json in {path.name}.')
        require(all(n.startswith(prefix) and (n.endswith('/') or n[len(prefix):] == 'track-pack.json' or n[len(prefix):].startswith(('files/', 'patches/'))) for n in names),
                f'Unexpected file in {path.name}.')
        require(hashlib.sha256(archive.read(prefix+'track-pack.json')).hexdigest() == pack['manifestSha256'], f'{path.name} is not the pack its catalog entry names.')


def plan(root, pack_id, packs=None):
    entries = {p['id']: p for p in catalog(root/CATALOG)['packs']}
    require(pack_id in entries, f'{pack_id} is not in {CATALOG}.')
    pack = entries[pack_id]
    path = (packs or root/'artifacts/track-packs')/asset_name(pack)
    verify_zip(path, pack)
    item = dict(id=pack_id, version=pack['version'], tag=tag(pack), name=asset_name(pack), size=pack['zipBytes'], sha256=pack['zipSha256'],
                manifestSha256=pack['manifestSha256'], prerelease='-' in pack['version'])
    item.update(url=f'{WEB}/releases/download/{item["tag"]}/{item["name"]}', path=str(path))
    return item


def notes(item):
    return (f'Track pack {item["id"]} {item["version"]} for GRID2VR\'s CUSTOM tracks. This is not a GRID2VR release: install the track from the '
            'GRID2VR launcher (Launcher tab, CUSTOM tracks), which downloads this file, checks it, and makes the track from your own GRID 2 files.\n\n'
            f'SHA-256 {item["name"]}: {item["sha256"]}\n')


def verify_remote(item, remote, complete=False):
    # Returns whether the pack still has to be uploaded. The launcher requires GitHub's SHA-256 digest.
    require(remote['tag_name'] == item['tag'], 'GitHub release tag differs from the pack.')
    require(remote['prerelease'] == item['prerelease'], 'Existing release channel differs from the pack; retained.')
    uploaded = {a['name']: a for a in remote['assets']}
    require(len(uploaded) == len(remote['assets']) and set(uploaded) <= {item['name']}, 'Unexpected or duplicate release assets; retained.')
    if complete:
        require(item['name'] in uploaded, 'Release is missing its track pack.')
    for name, found in uploaded.items():
        require(found['state'] == 'uploaded' and found['size'] == item['size'], f'Incomplete uploaded asset: {name}')
        require(found.get('digest') == 'sha256:'+item['sha256'], f'Uploaded checksum mismatch: {name}; retained.')
        if not remote['draft']:
            require(found['browser_download_url'] == item['url'], f'Published download URL differs: {name}')
    return item['name'] not in uploaded


def publish(root, pack_id, github=None, packs=None):
    item = plan(root, pack_id, packs)  # No network writes if the local .zip is absent or changed.
    github = github or Github()
    remote = find_release(github, item['tag'])
    if remote is not None and not remote['draft']:
        verify_remote(item, remote, complete=True)
        return dict(published=True, already=True, tag=item['tag'], url=f'{WEB}/releases/tag/{item["tag"]}', asset=item['url'])
    if remote is None:
        args = ['create', item['tag'], '--draft', '--title', f'Track pack: {item["id"]} {item["version"]}', '--notes', notes(item), '--latest=false']
        if item['prerelease']:
            args.append('--prerelease')
        github.release(*args)
        remote = find_release(github, item['tag'])
        require(remote is not None, 'Created draft was not returned by GitHub; retry after checking the release.')
    endpoint = f'repos/{REPOSITORY}/releases/{remote["id"]}'
    if verify_remote(item, remote):
        verify_zip(Path(item['path']), dict(zipBytes=item['size'], zipSha256=item['sha256'], manifestSha256=item['manifestSha256']))
        # No --clobber: a retry reuses a matching draft asset, never replaces one.
        github.release('upload', item['tag'], item['path'])
    remote = github.api(endpoint)
    require(remote['draft'], 'Release was published externally before verification.')
    verify_remote(item, remote, complete=True)
    github.release('edit', item['tag'], '--draft=false', '--latest=false')
    remote = github.api(endpoint)
    require(not remote['draft'], 'GitHub did not publish the verified draft.')
    verify_remote(item, remote, complete=True)
    return dict(published=True, already=False, tag=item['tag'], url=f'{WEB}/releases/tag/{item["tag"]}', asset=item['url'])


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__.split('\n')[0])
    parser.add_argument('--pack', required=True)
    parser.add_argument('--check', action='store_true', help='Validate the catalog entry and local .zip without contacting GitHub.')
    args = parser.parse_args()
    print(json.dumps(plan(ROOT, args.pack) if args.check else publish(ROOT, args.pack), indent=2))
