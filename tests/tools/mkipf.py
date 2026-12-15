# Builds a test IPF (CAPS encoder) from a DSK: python mkipf.py disk.dsk disk.ipf
import struct, zlib, sys
def crc_ccitt(data, crc=0xFFFF):
    for b in data:
        crc ^= b << 8
        for _ in range(8):
            crc = ((crc << 1) ^ 0x1021) & 0xFFFF if crc & 0x8000 else (crc << 1) & 0xFFFF
    return crc
def mfm(bs):
    out=bytearray(); prev=0
    for b in bs:
        v=0
        for i in range(7,-1,-1):
            d=(b>>i)&1; c=1 if (prev==0 and d==0) else 0
            v=(v<<2)|(c<<1)|d; prev=d
        out+=struct.pack('>H',v)
    return bytes(out)
def read_dsk(f):
    d=open(f,'rb').read(); ext=d[:8]==b'EXTENDED'
    tracks=d[0x30]; sides=d[0x31]; p=256; res=[]
    for t in range(tracks):
        for s in range(sides):
            if ext: tsize=d[0x34+t*sides+s]*256
            else: tsize=struct.unpack('<H',d[0x32:0x34])[0]
            if tsize==0: continue
            th=d[p:p+tsize]; ns=th[0x15]; gap3=th[0x16]; q=0x100; secs=[]
            for i in range(ns):
                c,h,r,n,st1,st2,sz=struct.unpack('<BBBBBBH',th[0x18+i*8:0x20+i*8])
                if not ext: sz=128<<th[0x14]
                secs.append((bytes([c,h,r,n]),th[q:q+sz])); q+=sz
            res.append((t,s,secs,gap3)); p+=tsize
    return res, tracks, sides
def rec(ident, payload):
    r=bytearray(ident+struct.pack('>II',12+len(payload),0)+payload)
    struct.pack_into('>I',r,8,zlib.crc32(bytes(r))&0xffffffff); return bytes(r)
def elem(typ, data):
    n=len(data); w=1 if n<256 else 2
    return bytes([(w<<5)|typ])+n.to_bytes(w,'big')+data
tracks,nt,ns=read_dsk(sys.argv[1])
imges=b''; datas=b''
for key,(t,s,secs,gap3) in enumerate(tracks,1):
    descs=[]; streams=b''; total=0
    base=len(secs)*32
    for chrn,data in secs:
        idam=bytes([0xFE])+chrn; idcrc=crc_ccitt(bytes([0xA1]*3)+idam)
        dam=bytes([0xFB])+data; dcrc=crc_ccitt(bytes([0xA1]*3)+dam)
        st =elem(1, mfm(bytes(12)+bytes([0xA1]*3)))
        st+=elem(2, idam+struct.pack('>H',idcrc))
        st+=elem(3, bytes([0x4E]*22))
        st+=elem(1, mfm(bytes(12)+bytes([0xA1]*3)))
        st+=elem(2, dam+struct.pack('>H',dcrc))
        st+=elem(3, bytes([0x4E]*max(gap3,1)))
        st+=b'\0'
        nbytes=12+3+7+22+12+3+1+len(data)+2+max(gap3,1)
        descs.append((nbytes*16,0,nbytes,0,1,0,0,base+len(streams)))
        streams+=st; total+=nbytes
    extra=b''.join(struct.pack('>8I',*d) for d in descs)+streams
    imges+=rec(b'IMGE', struct.pack('>14I3I', t,s,1,1,total,0,0,total*16,0,total*16,len(secs),0,0,key,0,0,0))
    datas+=rec(b'DATA', struct.pack('>4I', len(extra),len(extra)*8, zlib.crc32(extra)&0xffffffff, key))[:0]
    hdr=bytearray(b'DATA'+struct.pack('>II',28,0)+struct.pack('>4I',len(extra),len(extra)*8,zlib.crc32(extra)&0xffffffff,key))
    struct.pack_into('>I',hdr,8,zlib.crc32(bytes(hdr))&0xffffffff)
    datas+=bytes(hdr)+extra
info=struct.pack('>12I4I2I3I',1,1,1,1,1,1,0,nt-1,0,ns-1,0,0,4,0,0,0,1,0,0,0,0)
out=rec(b'CAPS',b'')+rec(b'INFO',info)+imges+datas
open(sys.argv[2],'wb').write(out); print(len(tracks),'pistes', len(out),'octets')
