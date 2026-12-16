"""Run the built exhibition bot against one or two local, non-actuating R7 peers."""
import argparse
import collections
from contextlib import nullcontext
import csv
import json
from pathlib import Path
import socketserver
import subprocess
import threading

GAME = Path(__file__).resolve().parents[4] / 'Game'
LOG = GAME / 'Logs'
PLAYER = GAME / 'Builds' / 'VRPilot-R7' / 'Anseong.exe'


class Peer(socketserver.StreamRequestHandler):
    def handle(self):
        try:
            for data in self.rfile:
                command = data.strip().decode('ascii')
                self.server.commands[command] += 1
                if command == 'I':
                    self.wfile.write(f'I,{self.server.arm}\n'.encode('ascii'))
                if command == 'H':
                    self.wfile.write(b'S,OFF,0,0,-1,0,0\n')
        except ConnectionError:
            pass


def start(arm):
    server = socketserver.ThreadingTCPServer(('127.0.0.1', 0), Peer)
    server.daemon_threads = True
    server.arm = arm
    server.commands = collections.Counter()
    threading.Thread(target=server.serve_forever, daemon=True).start()
    return server


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument('--left-only', action='store_true')
    solo = parser.parse_args().left_only
    LOG.mkdir(exist_ok=True)
    prefix = 'R7-left' if solo else 'R7-final'
    result = LOG / f'{prefix}-auto.json'
    events = LOG / f'{prefix}-play.csv'
    if solo:
        launcher = (PLAYER.parent / 'R7-Left.bat').read_text(encoding='ascii')
        assert '-mode solo -exoLeft tcp://192.168.7.1:3333 -exoLog' in launcher
        assert '-exoRight' not in launcher and '-exoR7' not in launcher
    with start('L') as left, (nullcontext() if solo else start('R')) as right:
        args = [PLAYER, '-batchmode', '-mode', 'solo', '-port', '19678', '-screen-width', '800',
                '-screen-height', '450', '-autoSkill', '1', '-autoTimeout', '320', '-skirmishAuto', result,
                '-exoLog', events, '-logFile', LOG / f'{prefix}-player.log',
                '-exoLeft', f'tcp://127.0.0.1:{left.server_address[1]}']
        if right:
            args += ['-exoR7', '-exoRight', f'tcp://127.0.0.1:{right.server_address[1]}']
        try:
            subprocess.run(args, cwd=PLAYER.parent, check=True, timeout=360, creationflags=subprocess.CREATE_NO_WINDOW)
        finally:
            left.shutdown()
            if right:
                right.shutdown()
        summary = json.loads(result.read_text(encoding='utf-8-sig'))
        assert summary['phase'] == 'Cleared' and summary['mapLoaded'], summary
        observed = {peer.arm: dict(peer.commands) for peer in (left, right) if peer}
        print(summary)
        print(observed)
        (LOG / f'{prefix}-peers.json').write_text(json.dumps(observed, indent=2))
        for commands in observed.values():
            assert set(commands) == {'I', 'H', 'X'} and commands['H'] > 10, commands
        with events.open(encoding='utf-8-sig', newline='') as file:
            rows = list(csv.DictReader(file))
        if solo:
            assert all(r['link'] == 'Off' for r in rows if r['arm'] == 'Right')
        impulses = [r for r in rows if r['command'].startswith('R,')]
        assert impulses and all(row['link'] == 'Off' for row in impulses)
        assert {row['arm'] for row in impulses if row['event'] == 'FinaleBlow'} == {'Left', 'Right'}
        print(f'PASS: {len(impulses)} impacts logged, zero motor commands on {len(observed)} TCP link(s).')


if __name__ == '__main__':
    main()
