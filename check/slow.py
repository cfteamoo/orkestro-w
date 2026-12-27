# A slow line to the made-up RDP servers: 25 ms each way, and argv[1] Mbit/s to the client. UDP does not pass (as through many VPNs).
import sys, time, threading, collections, pydivert
rate = float(sys.argv[1]) * 125000
q = collections.deque(); ready = threading.Condition()
w = pydivert.WinDivert('(tcp or udp) and (localPort == 3389 or remotePort == 3389)'); w.open()
def out():
    while True:
        with ready:
            while not q: ready.wait()
            at, p = q[0]
            rest = at - time.perf_counter()
            if rest > 0: ready.wait(rest); continue
            q.popleft()
        w.send(p, recalculate_checksum=False)
threading.Thread(target=out, daemon=True).start()
free = 0.0; open('C:\\line.ready', 'w').close()
for p in w:
    if p.udp: continue
    now = time.perf_counter(); at = now + 0.025
    if p.src_port == 3389:
        free = max(free, now) + len(p.raw) / rate; at += free - now
    with ready:
        q.append((at, p))
        if len(q) > 1 and q[-2][0] > at: s = sorted(q, key=lambda x: x[0]); q.clear(); q.extend(s)
        ready.notify()
