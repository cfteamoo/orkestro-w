# Cuts the line to the made-up RDP server: swallows every packet while C:\cut exists. UDP never passes (as through many VPNs).
import os, time, collections, pydivert
seen = collections.Counter(); at = time.time(); log = open('C:\\line.txt', 'w', buffering=1)
with pydivert.WinDivert('(tcp or udp) and (localPort == 3389 or remotePort == 3389)') as w:
    open('C:\\line.ready', 'w').close()
    for p in w:
        cut = os.path.exists('C:\\cut')
        if p.udp: continue
        side = 'to server' if p.dst_port == 3389 else 'to client'
        seen[side + (' data' if len(p.payload) else ' empty')] += 1
        if time.time() - at > 10: log.write(f"{time.strftime('%H:%M:%S')} {'CUT ' if cut else ''}{dict(seen)}\n"); seen.clear(); at = time.time()
        if not cut: w.send(p, recalculate_checksum=False)
