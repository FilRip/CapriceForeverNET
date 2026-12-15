# Builds a test RAW (CT Raw, one revolution) from a DSK: python mkraw.py disk.dsk disk.raw
import struct, zlib, sys
import os; exec(open(os.path.join(os.path.dirname(os.path.abspath(__file__)), 'mkipf.py')).read().split('def rec(')[0])
def hdr(ident, size): 
    return bytearray(ident+struct.pack('>II',size,0))
tracks,nt,ns=read_dsk(sys.argv[1])
out=bytearray()
caps=hdr(b'CAPS',12); struct.pack_into('>I',caps,8,zlib.crc32(bytes(caps))&0xffffffff); out+=caps
for tid,(t,s,secs,gap3) in enumerate(tracks,1):
    tb=bytearray([0x4E]*80)
    for chrn,data in secs:
        idam=bytes([0xFE])+chrn; dam=bytes([0xFB])+data
        tb+=bytes(12)+bytes([0xA1]*3)+idam+struct.pack('>H',crc_ccitt(bytes([0xA1]*3)+idam))+bytes([0x4E]*22)
        tb+=bytes(12)+bytes([0xA1]*3)+dam+struct.pack('>H',crc_ccitt(bytes([0xA1]*3)+dam))+bytes([0x4E]*max(gap3,1))
    tb+=bytes([0x4E])*(6250-len(tb)) if len(tb)<6250 else b''
    pulses=mfm(bytes(tb))
    pack=bytearray(b'PACK'+struct.pack('>II',12,0))+struct.pack('>III',0,0,0)+bytes([1])+struct.pack('>H',len(pulses))+pulses
    payload=struct.pack('>6I',8+len(pack),(8+len(pack))*8,0,tid,0,len(pulses))+bytes(pack)
    d=hdr(b'DATA',28)+payload[:16]
    rec=bytearray(b'DATA'+struct.pack('>II',28,0))+payload[:16]
    struct.pack_into('>I',rec,8,zlib.crc32(bytes(rec))&0xffffffff)
    out+=rec+payload[16:]
    tr=bytearray(b'TRCK'+struct.pack('>II',28,0))+struct.pack('>4I',s,t,0,tid)
    struct.pack_into('>I',tr,8,zlib.crc32(bytes(tr))&0xffffffff); out+=tr
open(sys.argv[2],'wb').write(out); print(len(tracks),'pistes',len(out))
