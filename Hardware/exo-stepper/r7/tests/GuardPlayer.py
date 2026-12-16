"""Test the actual Windows build. No COM port or connected hardware is used."""
import csv
from pathlib import Path
import socket
import subprocess
import time

ROOT = Path(__file__).resolve().parents[4]
EXE = ROOT/'Game/Builds/R7-Guard-USB-v5/R7-Guard.exe'
SIM = Path(__file__).resolve().parents[1]/'private/GuardRig.exe'
LOG = ROOT/'Game/Logs'
HIDDEN = subprocess.CREATE_NO_WINDOW


def run(mode, fixture=False):
    rig = None
    name = ('fixture-' if fixture else '')+mode
    interrupted = mode in ('focus','release','escape')
    out = LOG/f'Guard-{name}.log'
    args = [EXE, '-batchmode', '-screen-width', '1040', '-screen-height', '660',
            '-logFile', out]
    if mode == 'preview':
        args.extend(['-guardPreview', '1'])
    else:
        with socket.socket() as server:
            server.bind(('127.0.0.1', 0))
            port = str(server.getsockname()[1])
        if interrupted:
            args.extend(['-guardTestStop', mode])
        rig = subprocess.Popen([SIM, port, 'interrupt' if interrupted else mode, 'fixture' if fixture else 'spool'],
                               creationflags=HIDDEN, stdout=subprocess.PIPE)
        args.extend(['-guardRig', port])
        time.sleep(0.2)
    try:
        result = subprocess.run(args, cwd=EXE.parent, timeout=60, creationflags=HIDDEN)
        if rig:
            print(name, rig.communicate(timeout=4)[0].decode().strip(), flush=True)
            assert rig.returncode == 0
        rows = [line.partition('[GUARD] ')[2] for line in out.read_text(encoding='utf-8-sig').splitlines() if '[GUARD] ' in line]
        assert rows and result.returncode == (3 if mode == 'jam' or interrupted else 0), (result.returncode,rows)
        limit = 1 if fixture else 5
        checks = {'normal': ('COMPLETE',limit,limit,limit), 'jam': ('STOP_ERROR',1,1,0), 'preview': ('COMPLETE',5,0,0)}
        state, guards, commands, acks = ('STOP',1,1,0) if interrupted else checks[mode]
        entries = [r for r in csv.reader(rows) if len(r)==6 and r[0][:1].isdigit()]
        if rig:
            assert [r[1] for r in entries].count('CONNECT') == 1
            assert [r[1] for r in entries].count('BEGIN') == 1
            assert entries[-1][1]=='USB_READY' and entries[-1][2].startswith('AS5600 '), entries
        assert entries[-2 if rig else -1][1] == state and list(map(int,entries[-1][-3:])) == [guards,commands,acks], entries
        assert sum(r[1:3]==['GUARD','GruntBlocked'] for r in entries) == guards
        assert sum(r[1]=='COMMAND' for r in entries) == commands
        assert sum(r[1]=='ENCODER' for r in entries) == acks
        if mode=='jam':
            assert any('ERR,6' in s for s in out.read_text(encoding='utf-8-sig').splitlines())
        if fixture and not interrupted:
            delta = -80 if mode=='normal' else 0
            assert [r[2] for r in entries if r[1]=='TRACE']==[f'before_off={delta} after_65ms={delta}']
        with (LOG/f'Guard-{name}.csv').open('w',encoding='utf-8-sig',newline='') as f:
            writer=csv.writer(f)
            writer.writerow(['time_s','event','detail','blocks','commands','encoder_ok'])
            writer.writerows(entries)
        print('PASS',name,rows[-1].split(',')[-3:],flush=True)
    finally:
        if rig and rig.poll() is None:
            rig.kill()
            rig.wait()


if __name__ == '__main__':
    for case in ('normal','jam','focus','release','escape'):
        run(case, fixture=True)
    for case in ('jam','focus','release','escape','normal','preview'):
        run(case)
