"""Run the built exhibition bot against two local, non-actuating R7 peers."""
import collections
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
    LOG.mkdir(exist_ok=True)
    result = LOG / 'R7-final-auto.json'
    events = LOG / 'R7-final-play.csv'
    with start('L') as left, start('R') as right:
        args = [PLAYER, '-batchmode', '-mode', 'solo', '-port', '19678', '-screen-width', '800',
                '-screen-height', '450', '-autoSkill', '1', '-autoTimeout', '270', '-skirmishAuto', result,
                '-exoLog', events, '-logFile', LOG / 'R7-final-player.log', '-exoR7',
                '-exoLeft', f'tcp://127.0.0.1:{left.server_address[1]}',
                '-exoRight', f'tcp://127.0.0.1:{right.server_address[1]}']
        try:
            subprocess.run(args, cwd=PLAYER.parent, check=True, timeout=360, creationflags=subprocess.CREATE_NO_WINDOW)
        finally:
            left.shutdown()
            right.shutdown()
        summary = json.loads(result.read_text(encoding='utf-8-sig'))
        assert summary['phase'] == 'Cleared' and summary['mapLoaded'], summary
        observed = {peer.arm: dict(peer.commands) for peer in (left, right)}
        print(summary)
        print(observed)
        (LOG / 'R7-final-peers.json').write_text(json.dumps(observed, indent=2))
        for commands in observed.values():
            assert set(commands) == {'I', 'H', 'X'} and commands['H'] > 10, commands
        with events.open(encoding='utf-8-sig', newline='') as file:
            impulses = [r for r in csv.DictReader(file) if r['command'].startswith('R,')]
        assert impulses and all(row['link'] == 'Off' for row in impulses)
        assert {row['arm'] for row in impulses if row['event'] == 'FinaleBlow'} == {'Left', 'Right'}
        print(f'PASS: {len(impulses)} impacts logged, zero motor commands on either TCP link.')


if __name__ == '__main__':
    main()
