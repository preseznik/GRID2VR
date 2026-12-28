"""Track packs publish as their own release, tagged track-<pack>-<version>, never Latest, and only with the catalog's exact .zip."""
from pathlib import Path
import hashlib
import json
import re
import sys
import tempfile
import zipfile
from unittest.mock import patch

sys.path.insert(0, str(Path(__file__).resolve().parents[1]/'tools'))
import publish_track  # noqa: E402
from release_assets import REPOSITORY, WEB  # noqa: E402


def refused(action, why):
    try:
        action()
    except (ValueError, KeyError, OSError, zipfile.BadZipFile):
        return
    raise SystemExit('accepted ' + why)


class FakeGithub:
    """GitHub's release API as publish_release.Github uses it: by-tag lookups see published releases only."""
    def __init__(self):
        self.releases, self.calls = [], []
        self.late_listings = 0  # Listings that still miss a draft after it was created.

    def api(self, endpoint, missing=False):
        if endpoint.startswith(f'repos/{REPOSITORY}/releases/tags/'):
            found = [r for r in self.releases if r['tag_name'] == endpoint.rsplit('/', 1)[1] and not r['draft']]
            if not found and missing:
                return None
            return json.loads(json.dumps(found[0]))
        if endpoint.startswith(f'repos/{REPOSITORY}/releases?'):
            if self.releases and self.late_listings:
                self.late_listings -= 1
                return []
            return json.loads(json.dumps(self.releases))
        if endpoint.startswith(f'repos/{REPOSITORY}/releases/'):
            return json.loads(json.dumps(next(r for r in self.releases if str(r['id']) == endpoint.rsplit('/', 1)[1])))
        raise AssertionError(endpoint)

    def release(self, *args):
        self.calls.append(args)
        action, name = args[0], args[1]
        if action == 'create':
            self.releases.append(dict(id=len(self.releases)+1, tag_name=name, draft='--draft' in args, prerelease='--prerelease' in args,
                                      latest='--latest=false' not in args, title=args[args.index('--title')+1], assets=[]))
            return
        remote = next(r for r in self.releases if r['tag_name'] == name)
        if action == 'upload':
            path = Path(args[2])
            remote['assets'].append(dict(name=path.name, state='uploaded', size=path.stat().st_size, digest='sha256:'+hashlib.sha256(path.read_bytes()).hexdigest(),
                                         browser_download_url=f'{WEB}/releases/download/untagged-1234/{path.name}'))
        elif action == 'edit':
            assert '--latest=false' in args, args
            remote['draft'] = '--draft=false' not in args
            for item in remote['assets']:
                item['browser_download_url'] = f'{WEB}/releases/download/{name}/{item["name"]}'
        else:
            raise AssertionError(args)


with tempfile.TemporaryDirectory() as temporary:
    root = Path(temporary)
    (root/'tools/data').mkdir(parents=True)
    packs = root/'artifacts/track-packs'
    packs.mkdir(parents=True)
    manifest = b'{"Schema": 1}'
    zip_path = packs/'GRID2VR-Track-ljubljana_city-0.1.0-preview.1.zip'
    with zipfile.ZipFile(zip_path, 'w') as archive:
        archive.writestr('ljubljana_city/', b'')
        archive.writestr('ljubljana_city/track-pack.json', manifest)
        archive.writestr('ljubljana_city/files/a.bin', b'ours')
    entry = dict(id='ljubljana_city', version='0.1.0-preview.1', zipBytes=zip_path.stat().st_size, zipSha256=hashlib.sha256(zip_path.read_bytes()).hexdigest(),
                 manifestSha256=hashlib.sha256(manifest).hexdigest())
    catalog = root/publish_track.CATALOG
    catalog.write_text(json.dumps(dict(schema=1, packs=[entry])), encoding='utf-8')

    item = publish_track.plan(root, 'ljubljana_city')
    assert item['tag'] == 'track-ljubljana_city-0.1.0-preview.1' and item['prerelease'] and \
        item['url'] == f'{WEB}/releases/download/track-ljubljana_city-0.1.0-preview.1/GRID2VR-Track-ljubljana_city-0.1.0-preview.1.zip', item

    # From nothing: a draft prerelease (never Latest), the .zip uploaded and its digest checked, then published.
    github = FakeGithub()
    receipt = publish_track.publish(root, 'ljubljana_city', github)
    remote = github.releases[0]
    assert receipt == dict(published=True, already=False, tag=item['tag'], url=f'{WEB}/releases/tag/{item["tag"]}', asset=item['url']), receipt
    assert not remote['draft'] and remote['prerelease'] and not remote['latest'] and [a['name'] for a in remote['assets']] == [item['name']], remote
    assert [c[0] for c in github.calls] == ['create', 'upload', 'edit'] and '--draft' in github.calls[0], github.calls
    # A draft GitHub lists late is waited for, not created again.
    late = FakeGithub()
    late.late_listings = 2
    with patch('time.sleep') as sleep:
        publish_track.publish(root, 'ljubljana_city', late)
    assert sleep.call_count == 2 and [c[0] for c in late.calls] == ['create', 'upload', 'edit'] and not late.releases[0]['draft'], late.calls
    # Again: the published release is checked, nothing is written.
    assert publish_track.publish(root, 'ljubljana_city', github)['already'] and len(github.calls) == 3
    # A published release whose upload differs from the catalog is refused and kept as it is.
    remote['assets'][0]['digest'] = 'sha256:' + 'd'*64
    refused(lambda: publish_track.publish(root, 'ljubljana_city', github), 'a published release with another .zip')
    assert len(github.calls) == 3
    # An interrupted run (draft with the .zip already uploaded) resumes without uploading again.
    github = FakeGithub()
    github.release('create', item['tag'], '--draft', '--title', 'x', '--latest=false', '--prerelease')
    github.release('upload', item['tag'], item['path'])
    publish_track.publish(root, 'ljubljana_city', github)
    assert [c[0] for c in github.calls] == ['create', 'upload', 'edit'] and not github.releases[0]['draft'], github.calls
    # A draft holding another file is refused before anything is uploaded or published.
    github = FakeGithub()
    github.release('create', item['tag'], '--draft', '--title', 'x', '--latest=false', '--prerelease')
    stray = root/'other.zip'
    stray.write_bytes(b'x')
    github.release('upload', item['tag'], str(stray))
    refused(lambda: publish_track.publish(root, 'ljubljana_city', github), 'a draft with an unexpected asset')
    assert github.releases[0]['draft'] and [c[0] for c in github.calls] == ['create', 'upload']

    # Local refusals, before any GitHub call: a changed or missing .zip, an unknown pack, and strict catalog entries.
    original = zip_path.read_bytes()
    zip_path.write_bytes(original[:-1] + bytes([original[-1] ^ 1]))
    github = FakeGithub()
    refused(lambda: publish_track.publish(root, 'ljubljana_city', github), 'a .zip that differs from the catalog')
    zip_path.write_bytes(original)
    refused(lambda: publish_track.plan(root, 'misty_loch'), 'a pack the catalog does not list')
    assert github.calls == []
    for change, why in [(dict(public=True), 'an unknown field'), (dict(zipBytes=publish_track.MAX_INSTALLER+1), 'an oversized pack'),
                        (dict(zipSha256='A'*64), 'an uppercase hash'), (dict(version='1.0'), 'a bad version')]:
        catalog.write_text(json.dumps(dict(schema=1, packs=[dict(entry, **change)])), encoding='utf-8')
        refused(lambda: publish_track.plan(root, 'ljubljana_city'), 'a catalog entry with ' + why)
    catalog.write_text(json.dumps(dict(schema=1, packs=[entry, entry])), encoding='utf-8')
    refused(lambda: publish_track.plan(root, 'ljubljana_city'), 'a pack listed twice')

# The repository's catalog parses, and no track tag reads as a launcher version (Updates.ReleaseVersion).
for pack in publish_track.catalog(publish_track.ROOT/publish_track.CATALOG)['packs']:
    assert not re.fullmatch(r'v?\d+\.\d+\.\d+(-[0-9A-Za-z.-]+)?', publish_track.tag(pack)), pack
print('PASS: track packs publish as their own track-<pack>-<version> release, never Latest, only with the pinned .zip')
