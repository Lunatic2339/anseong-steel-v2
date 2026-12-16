"""Test the actual Windows build. No COM port or connected hardware is used."""
import csv
from pathlib import Path
import socket
import subprocess
import time

ROOT = Path(__file__).resolve().parents[4]
EXE = ROOT/'Game/Builds/R7-Guard-USB-v3/R7-Guard.exe'
SIM = Path(__file__).resolve().parents[1]/'private/GuardRig.exe'
LOG = ROOT/'Game/Logs'
HIDDEN = subprocess.CREATE_NO_WINDOW


def run(mode):
    rig = None
    out = LOG/f'Guard-{mode}.log'
    args = [EXE, '-batchmode', '-screen-width', '1040', '-screen-height', '660',
            '-logFile', out, '-guardCapture', LOG/f'Guard-{mode}.png']
    if mode == 'preview':
        args.extend(['-guardPreview', '1'])
    else:
        with socket.socket() as server:
            server.bind(('127.0.0.1', 0))
            port = str(server.getsockname()[1])
        rig = subprocess.Popen([SIM, port] + (['jam'] if mode == 'jam' else []),
                               creationflags=HIDDEN, stdout=subprocess.PIPE)
        args.extend(['-guardRig', port])
        time.sleep(0.2)
    try:
        result = subprocess.run(args, cwd=EXE.parent, timeout=60, creationflags=HIDDEN)
        if rig:
            print(mode, rig.communicate(timeout=4)[0].decode().strip(), flush=True)
            assert rig.returncode == 0
        rows = [line.partition('[GUARD] ')[2] for line in out.read_text(encoding='utf-8-sig').splitlines() if '[GUARD] ' in line]
        assert rows and result.returncode == (3 if mode == 'jam' else 0), (result.returncode,rows)
        checks = {'normal': ('COMPLETE',5,5,5), 'jam': ('STOP_ERROR',1,1,0), 'preview': ('COMPLETE',5,0,0)}
        state, guards, commands, acks = checks[mode]
        entries = list(csv.reader(rows))
        assert entries[-1][1] == state and list(map(int,entries[-1][-3:])) == [guards,commands,acks], entries
        assert sum(r[1:3]==['GUARD','GruntBlocked'] for r in entries) == guards
        assert sum(r[1]=='COMMAND' for r in entries) == commands
        assert sum(r[1]=='ENCODER' for r in entries) == acks
        if mode=='jam':
            assert any('ERR,6' in s for s in out.read_text(encoding='utf-8-sig').splitlines())
        (LOG/f'Guard-{mode}.csv').write_text('time_s,event,detail,blocks,commands,encoder_ok\n'+'\n'.join(rows)+'\n',encoding='utf-8-sig')
        print('PASS',mode,rows[-1].split(',')[-3:],flush=True)
    finally:
        if rig and rig.poll() is None:
            rig.kill()
            rig.wait()


if __name__ == '__main__':
    for case in ('normal','jam','preview'):
        run(case)
