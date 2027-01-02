#!/usr/bin/env python3
"""Offline tests of UPM Git trees using fake archive contents and a disposable repo."""
import hashlib
import io
import json
from pathlib import Path
import subprocess
import shutil
import sys
import tarfile
import tempfile

helper = Path(__file__).with_name('upm-git-tree.py').resolve()
# Keep this in sync with the actual package contract via the helper's constants.
import runpy
required = runpy.run_path(str(helper))['REQUIRED']
with tempfile.TemporaryDirectory() as temp:
    repo = Path(temp)
    def git(*args):
        return subprocess.check_output(['git', *args], cwd=repo)
    git('init', '-q'); git('config', 'user.name', 'UPM test'); git('config', 'user.email', 'test@example.invalid')
    files = {name: ('fake ' + name).encode() for name in required}
    files['Runtime/Plugins/System.Runtime.CompilerServices.Unsafe.dll'] = b'legacy unsafe'
    files['package.json'] = json.dumps({'name':'jp.takago.gaussiansplat', 'version':'0.2.8', 'samples':[{'path':'Samples~/Examples'}]}).encode()
    files['Runtime/Plugins/GaussianSplat.Unity.Core.dll'] = b'\x00\xff\x0d\x0a'
    arc = repo / 'package.tgz'
    def archive(extra=(), mutate=None):
        entries = list(files.items()) + list(extra)
        if mutate:
            entries = mutate(entries)
        with tarfile.open(arc, 'w:gz') as tf:
            for name, value in entries:
                t = tarfile.TarInfo('package/' + name)
                if value is None:
                    t.type = tarfile.SYMTYPE; t.linkname = '/etc/passwd'; tf.addfile(t)
                else:
                    t.size = len(value); tf.addfile(t, io.BytesIO(value))
    def run(*args, ok=True):
        r = subprocess.run([sys.executable,str(helper),str(arc),'v0.2.8','1'*40,*args], cwd=repo, capture_output=True, text=True)
        assert (r.returncode == 0) == ok, r.stdout+r.stderr
        return r.stdout.strip()
    archive(); first = run()
    paths = git('ls-tree','-r','--name-only','-z',first).decode().rstrip('\0').split('\0')
    assert set(paths) == set(files)
    for path, data in files.items():
        assert git('show',first+':'+path) == data
    assert hashlib.sha256(arc.read_bytes()).hexdigest().encode() in git('show','-s','--format=%B',first)
    second = run('--parent',first)
    assert git('rev-parse',second+'^').decode().strip() == first
    assert git('rev-parse',second+'^{tree}') == git('rev-parse',first+'^{tree}')
    assert not git('for-each-ref')  # no refs changed
    remote = repo / 'remote.git'
    git('init', '--bare', '-q', str(remote))
    git('push', '--atomic', str(remote), first+':refs/heads/upm', first+':refs/tags/upm-v0.2.8')
    clone = repo / 'clone'
    git('clone', '--quiet', '--branch', 'upm-v0.2.8', remote.as_uri(), str(clone))
    for path, data in files.items():
        assert (clone/path).read_bytes() == data
    git('push', '--atomic', str(remote), second+':refs/heads/upm', second+':refs/tags/upm-v0.2.9')
    assert git('ls-remote', str(remote), 'refs/heads/upm').split()[0].decode() == second
    assert git('ls-remote', str(remote), 'refs/tags/upm-v0.2.8').split()[0].decode() == first
    failed = subprocess.run(['git','push','--atomic',str(remote),first+':refs/heads/upm',first+':refs/tags/should-not-exist'], cwd=repo, capture_output=True)
    assert failed.returncode != 0
    assert not git('ls-remote', str(remote), 'refs/tags/should-not-exist')
    # Exercise the actual release helper against the disposable bare origin.
    (repo/'tools').mkdir(); shutil.copy2(helper, repo/'tools/upm-git-tree.py')
    shutil.copy2(helper.with_name('publish-upm.sh'), repo/'tools/publish-upm.sh')
    git('remote','add','origin',str(remote))
    (repo/'README.md').write_text('source tree, not UPM')
    git('add','README.md'); git('commit','-qm','source'); source=git('rev-parse','HEAD').decode().strip()
    def prepare_remote(tag, ok=True):
        command = r'''set -Eeuo pipefail
fail(){ echo "$*" >&2; exit 1; }
tag=$1; upm_tag=upm-$tag; upm=$2; head=$3; push_url=$4
source tools/publish-upm.sh
prepare_upm_commit >&2
printf '%s\n' "$upm_commit"
'''
        r=subprocess.run(['bash','-c',command,'test',tag,str(arc),source,str(remote)], cwd=repo, capture_output=True,text=True)
        assert (r.returncode==0)==ok, r.stdout+r.stderr
        return r.stdout.strip()
    prepare_remote('v0.2.8', ok=False)  # refuse existing UPM tag
    archive(mutate=lambda es:[(n,v.replace(b'0.2.8',b'0.2.10') if n=='package.json' else v) for n,v in es])
    third=prepare_remote('v0.2.10')
    assert git('rev-parse',third+'^').decode().strip()==second
    git('push','--atomic',str(remote),source+':refs/heads/main',source+':refs/tags/v0.2.10',third+':refs/heads/upm',third+':refs/tags/upm-v0.2.10')
    assert git('ls-remote',str(remote),'refs/tags/v0.2.10').split()[0].decode()==source
    assert git('ls-remote',str(remote),'refs/tags/upm-v0.2.10').split()[0].decode()==third
    assert b'package.json' not in git('ls-tree','--name-only',source)
    assert b'README.md' in git('ls-tree','--name-only',third)
    assert git('show',third+':README.md')==files['README.md']
    # Preview publication only creates two tags, not stable main/upm branch updates.
    archive(mutate=lambda es:[(n,v.replace(b'0.2.8',b'0.3.0-preview1') if n=='package.json' else v) for n,v in es])
    preview=subprocess.check_output([sys.executable,str(helper),str(arc),'v0.3.0-preview1',source],cwd=repo,text=True).strip()
    before=git('ls-remote',str(remote),'refs/heads/main','refs/heads/upm')
    git('push','--atomic',str(remote),source+':refs/tags/v0.3.0-preview1',preview+':refs/tags/upm-v0.3.0-preview1')
    assert git('ls-remote',str(remote),'refs/heads/main','refs/heads/upm')==before
    assert git('ls-remote',str(remote),'refs/tags/upm-v0.3.0-preview1').split()[0].decode()==preview
    # New single package: reject duplicate DLLs and require the actual voice runtime.
    load=runpy.run_path(str(helper))['load']
    voice_files=['Runtime/Voice/GaussianSplat.Unity.Voice.asmdef','Runtime/Voice/GaussianVoiceDialogue.cs','Runtime/Voice/GaussianVoiceTools.cs','Runtime/Plugins/GaussianAIWorld.Shared.dll','Runtime/Plugins/GaussianAIWorld.Hub.Unity.dll']
    def unified(entries, version='0.3.2'):
        out=[(n,v) for n,v in entries if not n.endswith('/System.Runtime.CompilerServices.Unsafe.dll')]
        return [(n,json.dumps({'name':'jp.takago.gaussiansplat','version':version,'dependencies':{'jp.takago.voiceengine':'0.4.1'},'samples':[{'path':'Samples~/Examples'}]}).encode() if n=='package.json' else v) for n,v in out]
    added=[(n,b'fake') for n in voice_files]
    archive(added,mutate=lambda es:unified(es,'0.3.1')); load(arc,'0.3.1')
    archive(added,mutate=unified); load(arc,'0.3.2')
    editor=[('Editor/World/'+n,b'fake') for n in ('GaussianWorldSettingsWindow.cs','GaussianWorldSceneMenu.cs','GaussianSplat.Unity.World.Editor.asmdef')]
    archive(added+editor,mutate=lambda es:unified(es,'0.3.3')); load(arc,'0.3.3')
    archive(added,mutate=lambda es:unified(es,'0.3.3'))
    try: load(arc,'0.3.3')
    except ValueError: pass
    else: raise AssertionError('Missing World Editor setup accepted')
    new_voice=[(n.replace('/GaussianVoiceDialogue.cs','/Voice.cs').replace('/GaussianVoiceTools.cs','/VoiceTools.cs'),v) for n,v in added]
    new_editor=[(n.replace('/GaussianWorldSettingsWindow.cs','/ConnectionSettingsWindow.cs').replace('/GaussianWorldSceneMenu.cs','/WorldSceneMenu.cs'),v) for n,v in editor]
    new_runtime=[(n,b'fake') for n in ('Runtime/Player.cs','Runtime/World/World.cs','Runtime/World/Panel.cs')]
    archive(new_voice+new_editor+new_runtime,mutate=lambda es:unified(es,'0.3.4')); load(arc,'0.3.4')
    archive(added+editor,mutate=lambda es:unified(es,'0.3.4'))
    try: load(arc,'0.3.4')
    except ValueError: pass
    else: raise AssertionError('Old component names accepted for 0.3.4')
    content_voice=[(n.replace('/Voice.cs','/VoiceDialogue.cs'),v) for n,v in new_voice]
    content_editor=[(n.replace('Editor/World/','Editor/Content/').replace('/WorldSceneMenu.cs','/ContentSceneMenu.cs'),v) for n,v in new_editor]
    content_runtime=[(n,b'fake') for n in ('Runtime/Player.cs','Runtime/Content/ContentManager.cs','Runtime/Content/ContentPanel.cs')]
    archive(content_voice+content_editor+content_runtime,mutate=lambda es:unified(es,'0.3.5')); load(arc,'0.3.5')
    archive(new_voice+new_editor+new_runtime,mutate=lambda es:unified(es,'0.3.5'))
    try: load(arc,'0.3.5')
    except ValueError: pass
    else: raise AssertionError('Old World component paths accepted for 0.3.5')
    for extra in ([('Runtime/Plugins/VoiceEngine.Core.dll',b'bad')], [('Runtime/Plugins/System.Runtime.CompilerServices.Unsafe.dll',b'bad')]):
        if 'Unsafe' in extra[0][0]:
            archive(added,mutate=lambda es:unified(es)+extra)
        else:
            archive(added+extra,mutate=unified)
        try: load(arc,'0.3.2')
        except ValueError: pass
        else: raise AssertionError('Duplicate voice dependency accepted')
    archive(added[:-1],mutate=unified)
    try: load(arc,'0.3.2')
    except ValueError: pass
    else: raise AssertionError('Missing World/voice file accepted')
    archive()
    for bad in ('../escape', '.git/config', 'servers.json', '.env', 'PACKAGE.JSON', 'package.json'):
        archive([(bad,b'bad')]); run(ok=False)
    archive([('link',None)]); run(ok=False)
    archive(mutate=lambda es:[(n,v) for n,v in es if n!='LICENSE.md']); run(ok=False)
    archive(mutate=lambda es:[(n,v.replace(b'0.2.8',b'0.2.7') if n=='package.json' else v) for n,v in es]); run(ok=False)
print('PASS: exact archive bytes, Git tree/parent, no ref writes, clone/atomic push, invalid archive rejection')
