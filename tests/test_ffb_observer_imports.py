"""Pin the game imports the force-feedback observer relies on to the exact PE."""
from pathlib import Path
import struct
import sys

sys.path.insert(0, str(Path(__file__).resolve().parents[1]/'tools'))
from game_executable import validate_avx
from steam_game import game_executable
game = game_executable()
data = game.read_bytes()
# Exact audited bytes, or another Steam install of that build (validate_avx).
assert len(data) == 15703608 and validate_avx(game)
pe = struct.unpack_from('<I', data, 0x3c)[0]
optional = pe + 24
count, size = struct.unpack_from('<H', data, pe + 6)[0], struct.unpack_from('<H', data, pe + 20)[0]
sections = [struct.unpack_from('<8s4I', data, optional + size + i * 40) for i in range(count)]


def offset(rva):
    for _, virtual, address, raw_size, raw in sections:
        if address <= rva < address + max(virtual, raw_size):
            return raw + rva - address
    raise ValueError(hex(rva))


def text(rva):
    start = offset(rva)
    return data[start:data.index(b'\0', start)].decode()


imports = {}
at = offset(struct.unpack_from('<I', data, optional + 104)[0])
while True:
    lookup, _, _, name, first = struct.unpack_from('<5I', data, at)
    if not name:
        break
    entries, thunk = [], offset(lookup or first)
    while value := struct.unpack_from('<I', data, thunk)[0]:
        entries.append(('ordinal', value & 0xffff) if value & 0x80000000 else ('name', text(value + 2)))
        thunk += 4
    imports[text(name).lower()] = entries
    at += 20

# XInputGetState (2) and XInputSetState (3) are ordinal imports from XINPUT1_3.
assert imports['xinput1_3.dll'] == [('ordinal', 3), ('ordinal', 4), ('ordinal', 2)], imports['xinput1_3.dll']
assert imports['dinput8.dll'] == [('name', 'DirectInput8Create')]
# Controller rumble reads the motion telemetry through WS2_32 sendto (ordinal 20).
assert ('ordinal', 20) in imports['ws2_32.dll'] and ('name', 'sendto') not in imports['ws2_32.dll'], imports['ws2_32.dll']
# AttachEarly's fingerprint: SizeOfImage and the DirectInput8Create IAT slot RVA.
image_size = struct.unpack_from('<I', data, optional + 56)[0]
at = offset(struct.unpack_from('<I', data, optional + 104)[0])
slot = None
while True:
    lookup, _, _, name, first = struct.unpack_from('<5I', data, at)
    if not name:
        break
    if text(name).lower() == 'dinput8.dll':
        slot = first
    at += 20
assert (image_size, slot) == (0x100e000, 0xb16070), (hex(image_size), slot and hex(slot))
print('PASS: exact PE imports XINPUT1_3 ordinals 2/3, WS2_32 ordinal 20 and dinput8!DirectInput8Create for the observer; no execution')
