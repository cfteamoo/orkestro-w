# A made-up SSH server for the check: "flood" writes without a pause until Ctrl+C, "big N" writes N MB, "echo" writes back
# what comes until Ctrl+D. What it saw goes to C:\ssh.log.
import asyncio, asyncssh, sys, time
LOG = open(sys.argv[2], 'a', buffering=1)
T0 = time.time()
def log(s): LOG.write(f'{time.time()-T0:8.2f} {s}\n')
LINE = b'0123456789012345678901234567890123456789012345678901234567890123456789\r\n' * 200
async def room(p):
    # asyncssh keeps whatever isn't sent yet; a real sshd waits.
    tr = p.channel.get_connection()._transport
    await p.stdout.drain()
    while tr.get_write_buffer_size() > 1048576: await asyncio.sleep(0.002)
async def session(p):
    p.stdout.write(b'READY> ')
    buf = b''
    while True:
        try: d = await p.stdin.read(65536)
        except asyncssh.misc.TerminalSizeChanged: continue
        except (asyncssh.misc.BreakReceived, asyncssh.misc.SignalReceived): continue
        if not d: break
        p.stdout.write(d.replace(b'\r', b'\r\n')); buf += d
        if b'\r' not in buf: continue
        cmd, buf = buf.split(b'\r', 1)[0].strip().decode('ascii', 'replace'), b''
        log(f'command {cmd!r}')
        if cmd == 'flood':
            stop = asyncio.Event()
            async def keys():
                while True:
                    try: k = await p.stdin.read(65536)
                    except asyncssh.misc.TerminalSizeChanged: continue
                    if not k or b'\x03' in k: stop.set(); return
            t = asyncio.create_task(keys()); n = 0
            while not stop.is_set():
                p.stdout.write(LINE); n += len(LINE); await room(p); await asyncio.sleep(0)
            log(f'ctrl+c after {n/1048576:.1f} MB'); await t
            p.stdout.write(b'^C\r\nSTOPPED\r\n')
        elif cmd.startswith('big'):
            mb = int(cmd.split()[1]); t = time.time(); n = 0
            while n < mb*1048576:
                p.stdout.write(LINE); n += len(LINE); await room(p)
            log(f'{mb} MB written in {time.time()-t:.1f} s'); p.stdout.write(b'BIG DONE\r\n')
        elif cmd == 'echo':
            n = 0; t = time.time()
            while True:
                try: k = await p.stdin.read(65536)
                except asyncssh.misc.TerminalSizeChanged: continue
                if not k: break
                n += len(k); p.stdout.write(k.replace(b'\r', b'\r\n')); await p.stdout.drain()
                if b'\x04' in k: break
            log(f'{n} bytes came back in {time.time()-t:.1f} s'); p.stdout.write(b'\r\nECHO DONE\r\n')
        p.stdout.write(b'READY> ')
    p.exit(0)
class S(asyncssh.SSHServer):
    def password_auth_supported(self): return True
    def validate_password(self, u, pw): return u == 'tester' and pw == 'Made-Up-1x'
async def main():
    key = asyncssh.generate_private_key('ssh-ed25519')
    await asyncssh.create_server(S, '127.0.0.1', int(sys.argv[1]), server_host_keys=[key], process_factory=session, encoding=None, line_editor=False)
    log('listening'); await asyncio.Event().wait()
asyncio.run(main())
