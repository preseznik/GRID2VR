"""Prepare a private hardware profile; never deploy it or change installed settings."""
import argparse
import hashlib
import json
import os
from pathlib import Path
import xml.etree.ElementTree as ET

from session_config import plain_path
from graphics_catalog import decode_quality, load_catalog

BASELINE_SHA256 = '8597ff39855c5a18e721c932ebe170c21ecd283d2d40462fff9e4c94275d2747'
RENDER_SCALES = range(50, 301)
MSAA = ('off', '2xmsaa', '4xmsaa', '8xmsaa')
DETAIL = {'medium': '1.0', 'high': '1.25', 'ultra': '1.5'}
CROWD = {'off': '0', 'low': '0', 'medium': '1', 'high': '2', 'ultra': '3'}
FILTERING = {'off': ('1', '1'), 'low': ('1', '2'), 'high': ('1', '8'), 'ultra': ('4', '16')}
MAX_RECEIPT_BYTES = 32768
# Controller rumble's engine and braking come from GRID 2's motion telemetry (<motion extradata="3">,
# one UDP packet per frame). The session port is kept on this PC by the renderer; 20777 is the
# usual SimHub/D-BOX port, so it is never used for the session.
MOTION_ATTRIBUTES = ('enabled', 'ip', 'port', 'delay', 'extradata')
SESSION_MOTION_PORT = 20799
SESSION_MOTION = dict(enabled='true', ip='127.0.0.1', port=str(SESSION_MOTION_PORT), delay='1', extradata='3')
MAX_PLAYER_SETTINGS_BYTES = 65536
# ip="dbox" is not an address: grid2_avx.exe then loads D-BOX's LiveMotion plug-in from
# <Program Files>\D-BOX\Gaming\LiveMotion\dbox_grid\ and drives a D-BOX motion rig through it,
# without UDP. 0.2.31 replaced it with the session's UDP target, which would stop a player's rig
# (reported for GRID Autosport and DiRT 3 on 4 Dec 2026; GRID 2 loads the same plug-in).
DBOX_NOTE = "the game's motion output goes to D-BOX (ip=\"dbox\" with D-BOX's software on this PC), and is left as it is"


def dbox_installed():
    r"""D-BOX's software on this PC: a D-BOX folder under either Program Files, or HKLM\SOFTWARE\D-BOX
    in the 32- or 64-bit registry view."""
    for variable in ('ProgramFiles(x86)', 'ProgramW6432', 'ProgramFiles'):
        root = os.environ.get(variable, '').strip()
        if root and Path(root, 'D-BOX').is_dir():
            return True
    try:
        import winreg
    except ImportError:
        return False
    for view in (winreg.KEY_WOW64_32KEY, winreg.KEY_WOW64_64KEY):
        try:
            with winreg.OpenKey(winreg.HKEY_LOCAL_MACHINE, r'SOFTWARE\D-BOX', 0, winreg.KEY_READ | view):
                return True
        except OSError:
            pass
    return False


def motion_plan(player, dbox=False):
    """Choose the session's <motion> from the player's own hardware settings bytes (None: no file).

    Enabled with ip="dbox" while D-BOX's software is installed (dbox): the player's <motion> is kept
    as it is, and there is no engine or braking rumble ("dbox"). Off, missing, the D-BOX default
    without D-BOX's software, unreadable, or a copy left by an earlier session: the session sends
    extradata 3 to 127.0.0.1:20799 ("session"). The player's own UDP telemetry is kept as it is:
    with extradata 3 the renderer reads it on its way out ("own"); below 3 there is no engine or
    braking rumble ("none")."""
    def session(reason):
        return dict(mode='session', port=SESSION_MOTION_PORT, attributes=dict(SESSION_MOTION), reason=reason)
    if player is None:
        return session('no hardware settings file')
    try:
        if len(player) > MAX_PLAYER_SETTINGS_BYTES:
            raise ValueError('oversized')
        node = ET.fromstring(player).find('motion')
    except (ValueError, ET.ParseError):
        return session('hardware settings unreadable')
    if node is None:
        return session('no motion setting')
    values = {key: node.get(key, '').strip() for key in MOTION_ATTRIBUTES}
    if values['enabled'].lower() != 'true':
        return session('motion telemetry off')
    attributes = {key: node.get(key) for key in MOTION_ATTRIBUTES if node.get(key) is not None}
    if values['ip'].lower() == 'dbox' and dbox:
        return dict(mode='dbox', port=0, attributes=attributes, reason=DBOX_NOTE)
    if values['ip'].lower() in ('', 'dbox'):
        return session('motion telemetry set to D-BOX (the game default)')
    if values == SESSION_MOTION:
        return session('left from an earlier session')
    port = int(values['port']) if values['port'].isdigit() and len(values['port']) <= 5 else 0
    extradata = int(values['extradata']) if values['extradata'].isdigit() and len(values['extradata']) <= 3 else 0
    if not 1 <= port <= 65535:
        return dict(mode='none', port=0, attributes=attributes, reason='your motion telemetry has no valid port')
    if extradata < 3:
        return dict(mode='none', port=port, attributes=attributes,
                    reason='your motion telemetry sends extradata %d; engine and braking rumble need extradata 3' % extradata)
    return dict(mode='own', port=port, attributes=attributes, reason='your motion telemetry, read and still sent')


def prepare(output, mode='VR', render_scale=100, desktop_vsync=1, desktop_msaa='off',
            tree_detail='ultra', object_detail='ultra', crowd_detail='ultra', texture_filtering='ultra',
            source=Path(__file__).with_name('practice-settings.xml'),
            game_root=None, vr_msaa='off', scene_width=0, scene_height=0,
            quality_base64='', rumble_telemetry_from=None, dbox=None):
    if any(type(value) is not str for value in (mode, desktop_msaa, vr_msaa, tree_detail, object_detail,
                                               crowd_detail, texture_filtering)):
        raise ValueError('Unsupported graphics choice')
    if (mode not in ('VR', 'Desktop') or type(render_scale) is not int or render_scale not in RENDER_SCALES or
            type(desktop_vsync) is not int or desktop_vsync not in (0, 1) or desktop_msaa not in MSAA or vr_msaa not in MSAA or
            tree_detail not in DETAIL or object_detail not in DETAIL or crowd_detail not in CROWD or texture_filtering not in FILTERING):
        raise ValueError('Unsupported graphics choice')
    if type(scene_width) is not int or type(scene_height) is not int:
        raise ValueError('Unsupported headset-relative scene size')
    if scene_width or scene_height:
        if (mode != 'VR' or type(scene_width) is not int or type(scene_height) is not int or
                not 320 <= scene_width <= 8192 or not 180 <= scene_height <= 8192 or scene_width * scene_height > 64 * 1024 * 1024):
            raise ValueError('Unsupported headset-relative scene size')
    else:
        scene_width, scene_height = 1280 * render_scale // 100, 720 * render_scale // 100
    catalog, catalog_sha256 = load_catalog()
    choices = {category['field']: category['default'] for category in catalog['categories']}
    choices.update(decode_quality(quality_base64, catalog))
    # Existing flags are the sole authority for the original four fields.
    choices.update(TreeDetail=tree_detail, ObjectDetail=object_detail, CrowdDetail=crowd_detail,
                   TextureFiltering=texture_filtering)
    if game_root is None:
        from steam_game import game_root as installed_game
        game_root = installed_game()
    source, output, game_root = map(plain_path, (source, output, game_root))
    if output.is_relative_to(game_root) or output == source:
        raise ValueError('Graphics output must be outside the game and baseline profile')
    if source.stat().st_size > 16384:
        raise ValueError('Oversized baseline profile')
    original = source.read_bytes()
    if hashlib.sha256(original).hexdigest() != BASELINE_SHA256:
        raise ValueError('Baseline graphics profile changed; review it before preparing a session')
    root = ET.fromstring(original)
    for category in catalog['categories']:
        default = next(choice for choice in category['choices'] if choice['id'] == category['default'])
        for target, value in default['attributes'].items():
            path, attribute = target.split('@')
            node = root.find(path)
            if node is None or node.get(attribute) != value:
                raise ValueError('Graphics catalog defaults differ from the accepted baseline')
    changes = []

    def change(path, **attributes):
        node = root.find(path)
        if node is None:
            raise ValueError('Baseline is missing ' + path)
        for key, value in attributes.items():
            if key not in node.attrib:
                raise ValueError('Baseline is missing graphics attribute')
            if node.get(key) != value:
                changes.append(dict(path=path, attribute=key, before=node.get(key), after=value))
                node.set(key, value)

    change('graphics_card/resolution', width=str(scene_width), height=str(scene_height))
    # Each mode owns its AA choice. VR never waits for the desktop monitor: with
    # VSync on, a 60 Hz monitor capped the headset at 60 FPS. xrWaitFrame on the
    # render thread paces every frame to the headset instead.
    if mode == 'Desktop':
        change('graphics_card/resolution', vsync=str(desktop_vsync), multisampling=desktop_msaa)
    else:
        change('graphics_card/resolution', vsync='0', multisampling=vr_msaa)
    for category in catalog['categories']:
        choice = next((item for item in category['choices'] if item['id'] == choices[category['field']]), None)
        if choice is None:
            raise ValueError('Unsupported graphics quality choice')
        for target, value in choice['attributes'].items():
            path, attribute = target.split('@')
            change(path, **{attribute: value})
    telemetry = None
    if rumble_telemetry_from is not None:
        # The player's own file, read only, before the session replaces it.
        player_path = plain_path(rumble_telemetry_from)
        try:
            with player_path.open('rb') as stream:
                player = stream.read(MAX_PLAYER_SETTINGS_BYTES + 1)
        except FileNotFoundError:
            player = None
        # dbox: for tests; None looks for D-BOX's software on this PC.
        plan = motion_plan(player, dbox_installed() if dbox is None else dbox)
        node = root.find('motion')
        if node is None or any(key not in node.attrib for key in MOTION_ATTRIBUTES):
            raise ValueError('Baseline is missing motion')
        for key, value in plan['attributes'].items():
            if node.get(key) != value:
                # The player's own address stays out of receipts and logs.
                shown = value if key != 'ip' or plan['mode'] in ('session', 'dbox') else 'yours'
                changes.append(dict(path='motion', attribute=key, before=node.get(key), after=shown))
                node.set(key, value)
        telemetry = dict(mode=plan['mode'], port=plan['port'], reason=plan['reason'])
    # Preserve the exact accepted profile bytes when all effective settings match.
    payload = ET.tostring(root, encoding='utf-8', xml_declaration=True) + b'\n' if changes else original
    receipt = dict(schema=1, configuration=str(output), sha256=hashlib.sha256(payload).hexdigest(),
                baselineSha256=BASELINE_SHA256, isBaseline=not changes, mode=mode, changes=changes,
                catalogSha256=catalog_sha256, qualityChoices=choices,
                resolution=dict(root.find('graphics_card/resolution').attrib),
                installed=False, limits='Configuration preparation only; non-default graphics require game/headset acceptance.')
    if telemetry is not None:
        receipt['rumbleTelemetry'] = telemetry
    if len(json.dumps(receipt, indent=2).encode('utf-8')) > MAX_RECEIPT_BYTES:
        raise ValueError('Oversized graphics receipt')
    with output.open('xb') as stream:
        stream.write(payload)
    return receipt


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--game-root', type=Path)
    parser.add_argument('--output', type=Path, required=True)
    parser.add_argument('--mode', choices=('VR', 'Desktop'), default='VR')
    parser.add_argument('--render-scale', type=int, choices=RENDER_SCALES, default=100)
    parser.add_argument('--scene-width', type=int, default=0)
    parser.add_argument('--scene-height', type=int, default=0)
    parser.add_argument('--desktop-vsync', type=int, choices=(0, 1), default=1)
    parser.add_argument('--desktop-msaa', choices=MSAA, default='off')
    parser.add_argument('--vr-msaa', choices=MSAA, default='off')
    parser.add_argument('--tree-detail', choices=DETAIL, default='ultra')
    parser.add_argument('--object-detail', choices=DETAIL, default='ultra')
    parser.add_argument('--crowd-detail', choices=CROWD, default='ultra')
    parser.add_argument('--texture-filtering', choices=FILTERING, default='ultra')
    parser.add_argument('--quality-base64', default='')
    parser.add_argument('--rumble-telemetry-from', type=Path,
                        help="the player's hardware_settings_config.xml: stage <motion> for engine and braking rumble")
    try:
        result = prepare(**vars(parser.parse_args()))
    except (ValueError, OSError, ET.ParseError) as error:
        parser.exit(1, f'{error}\n')
    print(json.dumps(result, indent=2))


if __name__ == '__main__':
    main()
