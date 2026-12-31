#!/usr/bin/env python3
"""Generate an explicit per-server profile. Never automatically trust a downloaded key."""
import argparse, getpass, json, os, pathlib, tempfile
p=argparse.ArgumentParser();p.add_argument('url');p.add_argument('--name',default='Server');p.add_argument('--output',default='servers.json');p.add_argument('--public-key',type=pathlib.Path);p.add_argument('--signature',choices=['optional','required','disabled'],default='optional');p.add_argument('--ask-key',action='store_true');p.add_argument('--insecure-http',action='store_true');p.add_argument('--ignore-tls',action='store_true');p.add_argument('--append',action='store_true');a=p.parse_args()
from urllib.parse import urlsplit
u=urlsplit(a.url)
if u.scheme not in ('http','https') or not u.hostname or u.username or u.password or u.query or u.fragment:p.error('Expected HTTP(S) base URL without credentials/query/fragment')
if u.scheme=='http' and not a.insecure_http:p.error('HTTP requires --insecure-http (development only)')
if a.signature=='required' and not a.public_key:p.error('Required signature needs --public-key (trusted PEM)')
key=a.public_key.read_text() if a.public_key else ''
if key and (not key.strip().startswith('-----BEGIN PUBLIC KEY-----') or not key.strip().endswith('-----END PUBLIC KEY-----')):p.error('Expected SPKI public key, never private key')
api=getpass.getpass('API key (not echoed): ') if a.ask_key else ''
if u.scheme=='http' or a.ignore_tls:
    print('WARNING: API keys and requests may be intercepted on unverified transport.')
    if a.signature!='required':print('WARNING: Content source is not guaranteed.')
out=pathlib.Path(a.output);out.parent.mkdir(parents=True,exist_ok=True)
items=json.loads(out.read_text()) if a.append and out.exists() else []
if not isinstance(items,list) or len(items)>=20:p.error('Invalid existing profile list or too many profiles')
items.append(dict(name=a.name,url=a.url,apiKey=api,verifyTls=not a.ignore_tls,allowInsecureHttp=a.insecure_http,signature=a.signature,publicKeyPem=key))
fd,tmp=tempfile.mkstemp(prefix='.servers-',dir=out.parent)
try:
    with os.fdopen(fd,'w') as f:json.dump(items,f,indent=2,ensure_ascii=False);f.write('\n')
    os.replace(tmp,out)
finally:
    if os.path.exists(tmp):os.unlink(tmp)
print('Saved',out,'(keep private; do not commit)')
