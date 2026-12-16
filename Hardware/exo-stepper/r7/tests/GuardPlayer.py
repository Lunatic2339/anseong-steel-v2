"""Test the actual Windows build. No COM port or connected hardware is used."""
import csv
from pathlib import Path
import socket
import subprocess
import time

ROOT = Path('D:/AnseongBuilds')
EXE = ROOT/'R7-Check-v7p2/R7-Guard.exe'
SIM = ROOT/'_R7-Work-v7p2/Tests/GuardRig.exe'
LOG = ROOT/'_R7-Work-v7p2/Tests/Logs'
LOG.mkdir(parents=True,exist_ok=True)
HIDDEN = subprocess.CREATE_NO_WINDOW


def run(mode, fixture=False, quarter=False, station=None, custom=None, right=False):
    rig = None
    extra=[]
    if custom:
        angle,count,power=custom
        if station!='O':
            station='T' if angle==30 else 'C'
        extra=[str(count),str(power)]
    if station:
        assert station in ('S','F','Q','C','T') or (right and station=='O')
        fixture=station in ('S','F')
        quarter=station in ('Q','C')
    name = (f'station-{station}-' if station else 'quarter-' if quarter else 'fixture-' if fixture else '')+mode
    if custom:
        name+=f'-{count}-{power}'
    if right:
        name='right-'+name
    series = mode in ('series', 'legacy-series')
    interrupted = mode in ('focus','release','escape','between')
    out = LOG/f'Guard-{name}.log'
    args = [EXE, '-batchmode', '-screen-width', '1040', '-screen-height', '660',
            '-logFile', out, '-checkHand', 'R' if right else 'L']
    if mode == 'preview':
        args.extend(['-guardPreview', '1'])
    else:
        with socket.socket() as server:
            server.bind(('127.0.0.1', 0))
            port = str(server.getsockname()[1])
        if interrupted or series or mode=='repeat':
            args.extend(['-guardTestStop', 'series' if series else mode])
        if station:
            args.extend(['-guardMode', 'C' if custom and station!='O' else station])
        if custom:
            args.extend(['-testAngle', str(angle), '-testPwm', str(power)])
        profile=station or ('quarter' if quarter else 'fixture' if fixture else 'spool')
        rig = subprocess.Popen([SIM, port, 'interrupt' if interrupted else mode, ('R' if right else '')+profile]+extra,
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
        checks = {'normal': ('STROKE',1,1,1) if fixture or quarter or station=='T' else ('COMPLETE',5,5,5),
                  'legacy': ('STROKE',1,1,1), 'series': ('STROKE' if station else 'COMPLETE',3,3,3),
                  'repeat': ('STROKE',5,5,5),
                  'jam': ('STOP_ERROR',1,1,0), 'preview': ('COMPLETE',5,0,0)}
        if station=='O':
            state, guards, commands, acks = ('STOP' if interrupted else 'OUTPUT_ONLY',0,1,0)
        else:
            state, guards, commands, acks = ('STOP',1,1,0) if interrupted else checks['series' if series else mode]
        entries = [r for r in csv.reader(rows) if len(r)==6 and r[0][:1].isdigit()]
        trial=[r for r in entries if r[1]!='DIRECTION']
        if right and station=='S' and acks:
            assert any(r[1:3]==['DIRECTION','1'] for r in entries), entries
        if rig:
            assert [r[1] for r in entries].count('CONNECT') == 1
            assert [r[1] for r in entries].count('BEGIN') == (5 if mode=='repeat' else 3 if series else 1)
            if station=='O':
                expected='NO_ACK' if mode=='absent' else 'FIELD_WEAK'
                assert any(r[1]=='SENSOR' and r[2].startswith(expected) for r in entries), entries
                assert all(r[1] not in ('HOLD','TURN','STROKE','GUARD','ENCODER','TRACE') for r in entries)
                assert sum(r[1]=='OUTPUT_ONLY' for r in entries)==int(not interrupted)
                expected_steps,expected_power=(count,power) if custom else (8,35)
                assert all(f'PWM={expected_power}% / {expected_steps} half steps' in r[2] for r in entries if r[1]=='COMMAND')
                expected_angle=f'{expected_steps*.9:g}°'
                assert all(r[2]==f'steps={expected_steps} PWM={expected_power} command={expected_angle} unmeasured'
                           for r in entries if r[1]=='OUTPUT_ONLY')
            else:
                assert trial[-1][1]=='USB_READY' and trial[-1][2].startswith('AS5600 '), entries
        assert trial[-2 if rig and station!='O' else -1][1] == state and list(map(int,entries[-1][-3:])) == [guards,commands,acks], entries
        assert sum(r[1:3]==['GUARD','PunchHit' if right else 'GruntBlocked'] for r in entries) == guards
        assert sum(r[1]=='COMMAND' for r in entries) == commands
        assert sum(r[1]=='ENCODER' for r in entries) == acks
        if station=='O':
            assert not any(r[1] in ('PART','CONTINUE','RELEASE') for r in entries)
        elif station=='T':
            assert all(f'30° PWM={power}% HOLD=80% / max 36' in r[2] for r in entries if r[1]=='COMMAND')
            assert all(r[1] not in ('PART','CONTINUE','TRACE') for r in entries)
            for key in ('HOLD','RELEASE','TURN'):
                assert sum(r[1]==key for r in entries)==acks, entries
            assert all(r[2].startswith('PWM=80 steps=33 ') for r in entries if r[1]=='HOLD')
            assert all(abs(int(r[2])-(-338 if right else 338))<=1 for r in entries if r[1]=='ENCODER')
            holds=[float(r[0]) for r in entries if r[1]=='HOLD']
            releases=[float(r[0]) for r in entries if r[1]=='RELEASE']
            assert all(b-a>=1.199 for a,b in zip(holds,releases))
        elif custom:
            assert all(f'PWM={power}% / max {count} half steps' in r[2] for r in entries if r[1]=='COMMAND')
            parts=[r[2] for r in entries if r[1]=='PART']
            assert len(parts)==(1 if mode=='between' else acks*((count+7)//8))
            assert all(abs(int(r[2])+4096*count/400)<1 for r in entries if r[1]=='ENCODER')
            if mode=='repeat':
                done=[float(r[0]) for r in entries if r[1]=='STROKE']
                starts=[float(r[0]) for r in entries if r[1]=='BEGIN']
                assert len(done)==5 and all(b-a>=1.499 for a,b in zip(done,starts[1:]))
        elif quarter:
            parts=[r[2] for r in entries if r[1]=='PART']
            per_turn=[f'part={i} steps={min(8*i,100)} net={-round(4096*min(8*i,100)/400)}' for i in range(1,14)]
            assert parts==(per_turn[:1] if mode=='between' else per_turn*acks), entries
            assert [r[2] for r in entries if r[1]=='CONTINUE']==[f'part={i}' for i in range(2,14)]*acks
            assert [r[2] for r in entries if r[1]=='ENCODER']==['-1024']*acks
            assert all(r[2].startswith('90 deg') for r in entries if r[1]=='COMMAND')
        if mode=='jam':
            assert any('ERR,6' in s for s in out.read_text(encoding='utf-8-sig').splitlines())
        if fixture and not interrupted:
            steps = 8 if station=='S' or mode=='jam' or mode.startswith('legacy') else 10
            delta = 0 if mode=='jam' else -10*steps
            assert [r[2] for r in entries if r[1]=='TRACE']==[f'before_off={delta} after_65ms={delta} steps={steps}']*commands
            if series:
                assert sum(r[1]=='USB_READY' for r in entries)==3
                done=[float(r[0]) for r in entries if r[1]=='STROKE']
                starts=[float(r[0]) for r in entries if r[1]=='BEGIN']
                assert len(done)==(3 if station else 2) and all(b-a>=1.499 for a,b in zip(done,starts[1:]))
        with (LOG/f'Guard-{name}.csv').open('w',encoding='utf-8-sig',newline='') as f:
            writer=csv.writer(f)
            writer.writerow(['time_s','event','detail','blocks','commands','encoder_ok'])
            writer.writerows(entries)
        print('PASS',name,rows[-1].split(',')[-3:],flush=True)
    finally:
        if rig and rig.poll() is None:
            rig.kill()
            rig.wait()


def check_idle_recovery(corrupt):
    # Same handle and session throughout. Do not let idle recovery arm the rig.
    name = 'corruption' if corrupt else 'silence'
    out = LOG/f'Guard-{name}.log'
    frame = b'G8,L,0123ABCD,IDLE,2082\r\n'
    with socket.socket() as server:
        server.bind(('127.0.0.1',0))
        server.listen()
        server.settimeout(15)
        proc = subprocess.Popen([EXE, '-batchmode', '-nographics', '-logFile', out,
                                 '-guardRig', str(server.getsockname()[1]), '-guardTestStop', 'idle'],
                                 cwd=EXE.parent, creationflags=HIDDEN)
        try:
            conn,_ = server.accept()
            with conn:
                conn.settimeout(5)
                for _ in range(6):
                    conn.sendall(frame)
                    time.sleep(.1)
                if corrupt:
                    conn.sendall(b'\x01\xfe\x88garbage\r\n')
                time.sleep(.62)
                conn.sendall(frame)
                assert proc.wait(timeout=10)==3
                # X at application shutdown is allowed. No other command is allowed.
                assert conn.recv(4096) in (b'', b'X\n')
            rows=[line.partition('[GUARD] ')[2] for line in out.read_text(encoding='utf-8-sig').splitlines() if '[GUARD] ' in line]
            entries=list(csv.reader(rows))
            assert [row[1] for row in entries]==['CONNECT','IDLE','RX_TIMEOUT','STOP_ERROR','RX_RECOVERED','USB_READY'], rows
            assert ('invalid=3' if corrupt else 'bytes=0 invalid=0') in entries[2][2], rows
            assert all(row[-3:]==['0','0','0'] for row in entries)
            print('PASS',name,'same-session idle recovery',flush=True)
        finally:
            if proc.poll() is None:
                proc.kill()
                proc.wait()


def check_station_idle():
    """Change sensor states on one open session. Recovery must never request arm or movement."""
    out=LOG/'Guard-station-idle.log'
    packets=[('NO_ACK',2,-1,-1),('READ_ERROR',0,-1,-1),('FIELD_WEAK',0,87,0),
             ('FIELD_STRONG',0,43,100),('NO_MAGNET',0,3,0),('MAG_OK',0,35,2000)]
    with socket.socket() as server:
        server.bind(('127.0.0.1',0))
        server.listen()
        server.settimeout(15)
        proc=subprocess.Popen([EXE,'-batchmode','-nographics','-logFile',out,'-guardRig',
                               str(server.getsockname()[1]),'-guardTestStop','idle'],
                              cwd=EXE.parent,creationflags=HIDDEN)
        try:
            conn,_=server.accept()
            with conn:
                conn.settimeout(3)
                for i,(status,ack,flags,raw) in enumerate(packets+packets[-1:]*7):
                    phase=f'IDLE,{raw}' if status=='MAG_OK' else 'WAIT,-1'
                    packet=(f'ASGT,L,{i},400,1,1,{ack},{flags},{raw},64,1000,{status},1\n'
                            f'GT,L,1234ABCD,{phase}\n')
                    conn.sendall(packet.encode('ascii'))
                    time.sleep(.10)
                time.sleep(.60)
                conn.sendall(b'GT,L,1234ABCD,IDLE,2000\n')
                assert proc.wait(timeout=8)==3
                assert conn.recv(4096)==b''
            rows=[line.partition('[GUARD] ')[2] for line in out.read_text(encoding='utf-8-sig').splitlines() if '[GUARD] ' in line]
            entries=list(csv.reader(rows))
            assert [r[2].split()[0] for r in entries if r[1]=='SENSOR']==[p[0] for p in packets], entries
            assert all(r[-3:]==['0','0','0'] for r in entries) and entries[-1][1]=='USB_READY'
            (LOG/'Guard-station-idle.csv').write_text('time_s,event,detail,blocks,commands,encoder_ok\n'+'\n'.join(rows)+'\n',encoding='utf-8-sig')
            print('PASS station sensor faults, recovery and zero transmissions',flush=True)
        finally:
            if proc.poll() is None:
                proc.kill()
                proc.wait()


def check_hand_mismatch(hand):
    other='R' if hand=='L' else 'L'
    out=LOG/f'Guard-wrong-hand-{hand}.log'
    with socket.socket() as server:
        server.bind(('127.0.0.1',0))
        server.listen()
        server.settimeout(15)
        proc=subprocess.Popen([EXE,'-batchmode','-nographics','-logFile',out,'-guardRig',
                               str(server.getsockname()[1]),'-checkHand',hand,'-guardMode','S'],
                              cwd=EXE.parent,creationflags=HIDDEN)
        try:
            conn,_=server.accept()
            with conn:
                conn.settimeout(3)
                conn.sendall(f'GT,{other},1234ABCD,IDLE,1460\n'.encode('ascii'))
                assert proc.wait(timeout=8)==6
                assert conn.recv(256)==b''
            rows=[line.partition('[GUARD] ')[2] for line in out.read_text(encoding='utf-8-sig').splitlines() if '[GUARD] ' in line]
            assert list(csv.reader(rows))[-1][1:]==['WRONG_HAND',hand,'0','0','0']
            (LOG/f'Guard-wrong-hand-{hand}.csv').write_text('time_s,event,detail,blocks,commands,encoder_ok\n'+'\n'.join(rows)+'\n',encoding='utf-8-sig')
            print('PASS hand mismatch, no transmission',hand,flush=True)
        finally:
            if proc.poll() is None:
                proc.kill()
                proc.wait()


def check_right():
    for case,params in [('normal',(0.9,1,1)),('normal',(30,33,80)),('absent',(90,100,100)),
                        ('normal',(45,50,50)),('release',(90,100,100))]:
        run(case,station='O',right=True,custom=params)
    for case in ('normal','absent','release','focus','escape'):
        run(case,station='O',right=True)
    for hand in ('L','R'):
        check_hand_mismatch(hand)
    for case in ('normal','series','jam'):
        run(case,station='S',right=True)
    for case,params in [('normal',(30,33,100)),('normal',(30,33,35)),('release',(30,33,80)),('normal',(35.1,39,75))]:
        run(case,custom=params,right=True)
    for profile in ('Q','F'):
        run('normal',station=profile,right=True)
    run('preview',right=True)


def check_turn():
    for case,power in [('normal',100),('normal',35),('jam',100),('release',80),('series',80)]:
        run(case,custom=(30,33,power))


def check_custom():
    for case,params in [('normal',(3.6,4,1)), ('normal',(29.7,33,70)), ('normal',(90,100,100)),
                        ('repeat',(7.2,8,100)), ('release',(9,10,80)), ('between',(90,100,100)), ('jam',(90,100,100))]:
        run(case,custom=params)


if __name__ == '__main__':
    check_right()
    check_turn()
    check_custom()
    check_station_idle()
    for profile in ('S','F','Q'):
        for case in ('normal','series','jam','release'):
            run(case,station=profile)
    run('between',station='Q')
    for case in ('normal','between','jam','focus','release','escape','series'):
        run(case, quarter=True)
    for corrupt in (False, True):
        check_idle_recovery(corrupt)
    for case in ('series','legacy-series','normal','legacy','jam','focus','release','escape'):
        run(case, fixture=True)
    for case in ('jam','focus','release','escape','normal','preview'):
        run(case)
