"""ABI and read-only regression checks. Run after build.cmd isolated (64-bit Python)."""
import ctypes as ct
from pathlib import Path


ROOT = Path(__file__).resolve().parents[2]
LIB = ROOT.parent / "MistEra_workspace/OcgInspectionBuild/ocgcore.dll"
SCRIPTS = ROOT / "Mods/OcgScripts/OcgScripts"
TEST_CARD = b"""function c40001.initial_effect(c)
    for i=0,1 do
        local e=Effect.CreateEffect(c)
        e:SetType(EFFECT_TYPE_IGNITION)
        e:SetRange(LOCATION_MZONE)
        e:SetCountLimit(1,40001+i)
        e:SetCategory(i==0 and CATEGORY_DRAW or CATEGORY_RECOVER)
        e:SetOperation(i==0 and c40001.draw or c40001.recover)
        c:RegisterEffect(e)
    end
    c:RegisterFlagEffect(0xe0e5,RESET_EVENT+RESETS_STANDARD,0,1)
    local protection=Effect.CreateEffect(c)
    protection:SetType(EFFECT_TYPE_SINGLE)
    protection:SetCode(EFFECT_INDESTRUCTABLE_BATTLE)
    protection:SetValue(1)
    c:RegisterEffect(protection)
    local trigger=Effect.CreateEffect(c)
    trigger:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_TRIGGER_O)
    trigger:SetRange(LOCATION_MZONE)
    trigger:SetCode(EVENT_RECOVER)
    trigger:SetCategory(CATEGORY_DRAW)
    trigger:SetCondition(function(e,tp) return tp==0 and e:GetHandler():GetSequence()==0 end)
    trigger:SetOperation(c40001.draw)
    c:RegisterEffect(trigger)
end
function c40001.draw(e,tp) Duel.Draw(tp,1,REASON_EFFECT) end
function c40001.recover(e,tp)
    local c=e:GetHandler()
    local p=Effect.CreateEffect(c)
    p:SetType(EFFECT_TYPE_SINGLE)
    p:SetCode(EFFECT_UNRELEASABLE_SUM)
    p:SetValue(1)
    p:SetReset(RESET_EVENT+RESETS_STANDARD+RESET_PHASE+PHASE_END)
    c:RegisterEffect(p)
    Duel.Recover(tp,100,REASON_EFFECT)
end
"""


class Effect(ct.Structure):
    _fields_ = [('category', ct.c_uint64), ('flags', ct.c_uint64)] + [
        (field, ct.c_uint32) for field in (
            "source description type code range count_code maximum used reset reset_count "
            "operation target cost condition id script traits value").split()]


@ct.CFUNCTYPE(ct.c_uint32, ct.c_uint32, ct.POINTER(ct.c_uint32))
def card_reader(code, data):
    data[0], data[10], data[11] = code, 0x21, 4
    return 0


buffers = {}


@ct.CFUNCTYPE(ct.c_void_p, ct.c_char_p, ct.POINTER(ct.c_int))
def script_reader(path, size):
    name = Path(path.decode()).name
    if name == "c40001.lua":
        source = TEST_CARD
    elif name in {"constant.lua", "procedure.lua", "utility.lua", "c24079759.lua"}:
        source = (SCRIPTS / name).read_bytes()
    else:
        return None
    buffers[name] = ct.create_string_buffer(source)
    size[0] = len(source)
    return ct.addressof(buffers[name])


def run(lib, handle):
    def snapshot():
        data = ct.create_string_buffer(lib.snapshot_size(handle))
        lib.snapshot_save(handle, data)
        return data.raw

    def inspect(mode=0, player=0, location=4, index=0, viewer=0):
        old = snapshot()
        data = (Effect * 64)()
        count = lib.inspect_effects_v1(handle, mode, player, location, index, viewer, data, len(data))
        assert old == snapshot(), "inspecting an effect changed the duel"
        assert count <= len(data)
        return data[:max(count, 0)]

    def advance(check=False):
        msg = ct.create_string_buffer(65536)
        saw_trigger = saw_link = False
        for _ in range(100):
            result = lib.process(handle)
            n = lib.get_message(handle, msg)
            chain = inspect(mode=2)
            if chain:
                saw_link = True
                assert chain[0].count_code == 40002
            if result & 0x10000000:
                assert n > 0
                if msg.raw[0] == 12:
                    trigger = inspect(mode=1)[0]
                    assert trigger.code == 1112 and trigger.operation == 26
                    saw_trigger = True
                    lib.set_responsei(handle, 0)
                    continue
                if msg.raw[0] == 16:  # No response to the chain.
                    lib.set_responsei(handle, -1)
                    continue
                assert msg.raw[0] == 11, msg.raw[:n]
                if check:
                    assert saw_trigger and saw_link
                return
        raise AssertionError("no idle prompt")

    assert ct.sizeof(Effect) == 88
    for player in (0, 1):
        lib.set_player_info(handle, player, 8000, 0, 1)
        lib.new_card(handle, 40001, player, player, 4, 0, 1)
        lib.new_card(handle, 24079759, player, player, 2, 0, 8)
        lib.new_card(handle, 24079759, player, player, 1, 0, 8)
    lib.new_card(handle, 40001, 0, 0, 4, 1, 1)
    assert not inspect(player=1, location=2)
    assert not inspect(location=1)
    own = inspect(location=2)
    assert sorted((e.count_code, e.operation) for e in own if e.maximum) == [
        (24079759, 33), (24079760, 46), (24079760, 46)]
    assert {42, 0x2000e0e5} <= {e.code for e in inspect()}
    lib.start_duel(handle, 5 << 16)
    advance()
    options = [inspect(mode=1, index=i)[0] for i in range(4)]
    assert not inspect(mode=1, viewer=1)
    assert not inspect(mode=1, index=4)
    assert sorted(e.operation for e in options) == [26, 26, 27, 27]
    assert all(e.script == 40001 and e.description == 0 for e in options)
    choice = next(i for i, e in enumerate(options) if e.count_code == 40002)
    lib.set_responsei(handle, (choice << 16) | 5)
    advance(check=True)
    for index in (0, 1):
        assert {e.count_code: e.used for e in inspect(index=index) if e.maximum} == {40001: 0, 40002: 1}
    assert all(e.used == 0 for e in inspect(player=1))
    restrictions = [e for i in (0, 1) for e in inspect(index=i) if e.code == 43]
    assert len(restrictions) == 1 and restrictions[0].reset & 0x40000200 == 0x40000200
    lib.set_responsei(handle, 7)  # End phase
    advance()
    for i in (0, 1):
        assert all(e.code != 43 and e.used == 0 for e in inspect(index=i))
    print("PASS: visibility, Lua lines, clones, unnamed prompts, usage, expiration and exact snapshots")


if __name__ == "__main__":
    core = ct.CDLL(str(LIB))
    core.create_duel.restype = ct.c_void_p
    core.set_card_reader(card_reader)
    core.set_script_reader(script_reader)
    duel = ct.c_void_p(core.create_duel(125))
    try:
        run(core, duel)
    finally:
        core.end_duel(duel)
