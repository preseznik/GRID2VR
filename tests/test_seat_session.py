import hashlib
import json
from pathlib import Path
import sys
import tempfile
import unittest
sys.path.insert(0,str(Path(__file__).resolve().parents[1]/'tools'))
from seat_session import prepare, panel_input, request, apply, apply_hud

def fixture():
    return tempfile.TemporaryDirectory(prefix='seat-session-',dir=Path(__file__).resolve().parents[1]/'build')


class SeatSessionTests(unittest.TestCase):
    def test_roundtrip_preserves_vr_offsets_unrelated_cars_and_preferences(self):
        with fixture() as folder:
            path=Path(folder)/'seats.json'
            initial=dict(Version=1,ApplyToDesktop=False,InGameSeat=True,DesktopFov=10,Cars=dict(s20=dict(Height=10,Forward=2,Right=3),pag=dict(Height=4)),FutureSetting='retain')
            path.write_text(json.dumps(initial))
            raw=prepare(path,['s20','pag'],True,True,10,False).encode()
            self.assertEqual(request(raw)['cars']['s20'],(10,2,3))
            def commit(rows='',fov=20):return f'grid2vr-seat-commit-v1 {hashlib.sha256(raw).hexdigest()} {fov}\n{rows}'.encode()
            result=apply(path,raw,commit('s20 -12 5 -3\n'))
            saved=json.loads(path.read_text())
            self.assertTrue(result['changed']);self.assertEqual(saved['Cars']['s20'],dict(Height=-12,Forward=5,Right=-3))
            self.assertEqual(saved['Cars']['pag'],initial['Cars']['pag']);self.assertFalse(saved['ApplyToDesktop']);self.assertEqual(saved['FutureSetting'],'retain');self.assertEqual(saved['DesktopFov'],20)
            self.assertEqual(list(Path(folder).glob('*.tmp')),[])
            before=path.read_bytes();self.assertFalse(apply(path,raw,commit('s20 -12 5 -3\n'))['changed']);self.assertEqual(path.read_bytes(),before)

    def test_conflicts_and_invalid_commits_never_overwrite_settings(self):
        with fixture() as folder:
            path=Path(folder)/'seats.json';path.write_text('{"Version":1,"Cars":{}}')
            raw=prepare(path,['s20'],True,True,0,False).encode();prefix=f'grid2vr-seat-commit-v1 {hashlib.sha256(raw).hexdigest()}'
            for text in [f'{prefix} 31\n',f'{prefix} 1.5\n',f'{prefix} 0\ns20 51 0 0\n',f'{prefix} 0\npag 1 0 0\n',f'{prefix} 0\ns20 1 0 0\ns20 2 0 0\n','grid2vr-seat-commit-v1 wrong 0\n']:
                before=path.read_bytes()
                with self.assertRaises(ValueError):apply(path,raw,text.encode())
                self.assertEqual(path.read_bytes(),before)
            path.write_text('{"Version":1,"Cars":{"s20":{"Height":7}}}')
            before=path.read_bytes()
            with self.assertRaises(ValueError):apply(path,raw,(prefix+' 0\ns20 2 0 0\n').encode())
            self.assertEqual(path.read_bytes(),before)

    def test_fov_only_and_vr_commits_keep_the_other_modes_settings(self):
        with fixture() as folder:
            path=Path(folder)/'seats.json';path.write_text('{"Version":1,"DesktopFov":10,"Cars":{"s20":{"Height":12}}}')
            raw=prepare(path,['s20'],True,False,10,False).encode()
            commit=lambda raw,fov,rows='':f'grid2vr-seat-commit-v1 {hashlib.sha256(raw).hexdigest()} {fov}\n{rows}'.encode()
            apply(path,raw,commit(raw,-5));self.assertEqual(json.loads(path.read_text())['Cars']['s20']['Height'],12)
            with self.assertRaises(ValueError):apply(path,raw,commit(raw,0,'s20 0 0 0\n'))
            raw=prepare(path,['s20'],False,True,0,False).encode()
            apply(path,raw,commit(raw,0,'s20 0 0 0\n'))
            self.assertEqual(json.loads(path.read_text())['DesktopFov'],-5);self.assertEqual(json.loads(path.read_text())['Cars'],{})
            before=path.read_bytes();self.assertFalse(apply(path,raw,commit(raw,0))['changed']);self.assertEqual(path.read_bytes(),before)
            with self.assertRaises(ValueError):apply(path,raw,commit(raw,1))

    def test_panel_input_passes_the_players_key_and_buttons(self):
        wheel='{01234567-0000-0000-0000-504944564944}';family='{C24F046D-0000-0000-0000-504944564944}'
        row=lambda family,device,control:dict(Action='Seat and HUD panel',Device='A name',DeviceType=family,DeviceId=device,Input=control,DeadZone=0)
        key=lambda code:row('keyboard','keyboard',f'vk_code_0x{code:02X}')
        for nothing in [{},dict(PanelInputs=None),dict(PanelInputs=[])]:self.assertIsNone(panel_input(nothing))
        button=row(family,wheel,'di_button_11');pad=row('xinput_pad','xinput:0','xinput_button_left_stick')
        self.assertEqual(panel_input(dict(PanelInputs=[button])),f'grid2vr-seat-panel-input-v1 9\n{family} {wheel} di_button_11\n')
        self.assertEqual(panel_input(dict(PanelInputs=[pad,key(0x77)])),'grid2vr-seat-panel-input-v1 119\nxinput_pad xinput:0 xinput_button_left_stick\n')
        self.assertEqual(panel_input(dict(PanelInputs=[row(family,wheel,'di_dpad_3_left')])),f'grid2vr-seat-panel-input-v1 9\n{family} {wheel} di_dpad_3_left\n')
        for code in [0x07,0x08,0x0D,0x10,0x12,0x1B,0x21,0x22,0x25,0x28,0x48,0x5B,0x5D,0x6B,0x6D,0xA0,0xA5,0xBB,0xBD,0xFF]:
            with self.assertRaises(ValueError,msg=hex(code)):panel_input(dict(PanelInputs=[key(code)]))
        for bad in ['x',[1],[button,button],[key(0x77),key(0x78)],[{}],[row('xinput_pad','xinput:0','xinput_button_a')],[row('xinput_pad','xinput:4','xinput_button_back')],[row('xinput_pad','xinput:0','xinput_left_trigger')],
                    [row(family,wheel,'di_x_axis')],[row(family,wheel,'di_button_128')],[row(family,wheel,'di_button_1\nx')],[row(family,'wheel','di_button_1')],[row('keyboard','other','vk_code_0x77')],
                    [row(family,wheel[:-3]+f'{n:02X}}}','di_button_1') for n in range(17)]]:
            with self.assertRaises(ValueError,msg=str(bad)):panel_input(dict(PanelInputs=bad))

    def test_hud_commit_updates_only_the_launchers_hud(self):
        with fixture() as folder:
            path=Path(folder)/'launcher-settings.json';raw=b'1 0 1'
            commit=lambda text,digest=hashlib.sha256(raw).hexdigest():f'grid2vr-hud-commit-v1 {digest} {text}\n'.encode()
            self.assertEqual(apply_hud(path,raw,commit('3 85 -6 4')),dict(changed=False,reason='no_launcher_settings'));self.assertFalse(path.exists())
            initial=dict(Car='s20',Graphics=dict(HudDistance=1.0,HudFollowView=True,Shadows='high'),Future='ohranjeno š')
            path.write_text(json.dumps(initial,ensure_ascii=False),encoding='utf-8');before=path.read_bytes()
            for text in ['1 100 0 0','41 100 0 0','2 101 0 0','2 45 0 0','2 205 0 0','2 100 31 0','2 100 0 -31','2 100 0','2 100 0 0 0','2.5 100 0 0']:
                with self.assertRaises(ValueError):apply_hud(path,raw,commit(text))
            with self.assertRaises(ValueError):apply_hud(path,b'2 0 1',commit('3 85 -6 4'))
            self.assertFalse(apply_hud(path,raw,commit('2 100 0 0'))['changed']);self.assertEqual(path.read_bytes(),before)
            self.assertTrue(apply_hud(path,raw,commit('3 85 -6 4'))['changed'])
            expected=json.loads(before);expected['Graphics'].update(HudDistance=1.5,HudSize=85,HudHeight=-6,HudRight=4)
            self.assertEqual(json.loads(path.read_text(encoding='utf-8')),expected);self.assertEqual(list(Path(folder).glob('*.tmp')),[])
            self.assertFalse(apply_hud(path,raw,commit('3 85 -6 4'))['changed'])


if __name__=='__main__':unittest.main()
