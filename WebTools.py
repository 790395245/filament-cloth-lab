"""Build the local Unity Web player, check its files, and serve only that directory."""
import argparse
import functools
import gzip
import zipfile
import http.server
import os
from pathlib import Path
import re
import shutil
import subprocess
import sys
import tempfile
import threading
import webbrowser

ROOT=Path(__file__).resolve().parent
PROJECT=ROOT/'Filament'
WEB=ROOT/'Web'
version_file=PROJECT/'ProjectSettings/ProjectVersion.txt'
VERSION=version_file.read_text().splitlines()[0].split(': ',1)[1] if version_file.is_file() else '6000.3.12f1'
DEFAULT=Path('/Applications/Unity/Hub/Editor')/VERSION/'Unity.app/Contents/MacOS/Unity'
EDITOR=Path(os.environ.get('UNITY_EDITOR',DEFAULT))

def validate(folder):
    folder=Path(folder)
    if not (folder/'index.html').is_file():
        raise RuntimeError('未找到 Unity Web 输出，请先完成构建。')
    index=(folder/'index.html').read_text()
    if '{{{' in index or 'Filament' not in index or 'WebGLTemplates' in index:
        raise RuntimeError('网页模板没有正确展开。')
    names=re.findall(r'"(Build/[^"]+)"',index)
    if len(names)!=4 or any('..' in name for name in names):
        raise RuntimeError('网页缺少 Unity 构建资源。')
    for name in names+['studio.js','pose3.jpg','pose5.jpg','pose7.jpg']:
        p=folder/name
        if not p.is_file() or p.stat().st_size<8:
            raise RuntimeError('缺少或损坏的构建资源 '+name)
    wasm=next((folder/name for name in names if name.endswith(('.wasm','.wasm.unityweb'))),None)
    if not wasm: raise RuntimeError('未找到 WebAssembly 模块。')
    opener=gzip.open if wasm.name.endswith('.unityweb') else open
    with opener(wasm,'rb') as f:
        if f.read(4)!=b'\0asm': raise RuntimeError('WebAssembly 文件头无效。')
    print('已检查 Unity Web 的入口、加载器、Wasm、数据和面料面板资源。')

def pack():
    # Include just the files used by the public page, never the project or logs.
    validate(WEB)
    files=['index.html','studio.js','pose3.jpg','pose5.jpg','pose7.jpg',
           'Build/Web.loader.js','Build/Web.framework.js.unityweb',
           'Build/Web.data.unityweb','Build/Web.wasm.unityweb']
    dest=ROOT/'Filament-Web.zip'
    with tempfile.TemporaryDirectory(prefix='FilamentBuild-',dir=ROOT) as tmp:
        result=Path(tmp)/dest.name
        with zipfile.ZipFile(result,'w',compression=zipfile.ZIP_DEFLATED) as archive:
            for name in files:
                path=WEB/name
                if path.resolve()!=path or not path.is_file() or path.stat().st_size>25_000_000:
                    raise RuntimeError('网页文件缺失、为链接或超过 25 MB，请重新构建。'+name)
                if name.endswith('.unityweb'):
                    with gzip.open(path,'rb') as stream:
                        while stream.read(1024*1024):
                            pass
                archive.write(path,name)
        with zipfile.ZipFile(result) as archive:
            if archive.testzip() is not None:
                raise RuntimeError('部署包校验失败。')
        result.replace(dest)
    print('已生成可直接上传的 EdgeOne Pages 部署包',dest)

def build():
    if not version_file.is_file():
        raise RuntimeError('缺少 Filament Unity 工程，已构建的网站可直接使用 serve 命令预览。')
    if not EDITOR.is_file():
        raise RuntimeError('未找到 Unity '+VERSION+'。可设置 UNITY_EDITOR 指向编辑器可执行文件。')
    if not (EDITOR.parents[3]/'PlaybackEngines/WebGLSupport/UnityEditor.WebGL.Extensions.dll').is_file():
        raise RuntimeError('请在 Unity Hub 中为这个编辑器安装 Web Build Support。')
    # A failed license check can leave an unlocked UnityLockfile behind.
    # Let Unity test the actual lock instead of inferring it from file existence.
    log=PROJECT/'Logs/Filament-Web.log'
    log.parent.mkdir(parents=True,exist_ok=True)
    with tempfile.TemporaryDirectory(prefix='FilamentBuild-',dir=ROOT) as tmp:
        output=Path(tmp)/'Web'
        print('正在构建 Unity Web，首次导入可能需要数分钟。日志位于',log,flush=True)
        res=subprocess.run([str(EDITOR),'-batchmode','-nographics','-quit',
            '-projectPath',str(PROJECT),'-buildTarget','WebGL','-executeMethod',
            'Filament.EditorTools.WebBuild.Build','-logFile',str(log)],
            env=dict(os.environ,FILAMENT_WEB_OUTPUT=str(output)))
        if res.returncode:
            logtext=log.read_text(errors='replace') if log.exists() else ''
            if res.returncode==198 or 'No valid Unity Editor license' in logtext:
                if sys.platform=='darwin' and sys.stdout.isatty():
                    subprocess.run(['open','-a','Unity Hub'],check=False)
                raise RuntimeError('请在 Unity Hub 登录并激活适用的许可证，首次启动时确认编辑器条款，然后重试。')
            if 'another Unity instance' in logtext or 'already open in another' in logtext:
                raise RuntimeError('请先关闭已打开的工程，或直接使用 Unity 的 Filament → Build Web 菜单。')
            if 'terms' in logtext.lower():
                print('若首次启动提示有待确认的条款，请在 Unity 中阅读并确认。')
            raise RuntimeError(f'构建未完成，退出码 {res.returncode}。请查看 {log}')
        validate(output)
        previous=None
        if WEB.exists():
            if WEB.is_symlink() or not WEB.is_dir():
                raise RuntimeError('Web 路径已被占用。')
            validate(WEB)
            backups=PROJECT/'Library/FilamentBackups'
            backups.mkdir(parents=True,exist_ok=True)
            previous=backups/'Web'
            if previous.exists(): shutil.rmtree(previous)
            WEB.rename(previous)
        try:
            output.rename(WEB)
        except OSError:
            if not WEB.exists() and previous is not None and previous.exists():
                previous.rename(WEB)
            raise
    print('Web 构建完成',WEB)

class Handler(http.server.SimpleHTTPRequestHandler):
    extensions_map={**http.server.SimpleHTTPRequestHandler.extensions_map,
                    '.wasm':'application/wasm','.data':'application/octet-stream',
                    '.js':'application/javascript','.unityweb':'application/octet-stream'}
    def end_headers(self):
        self.send_header('Cache-Control','no-store')
        super().end_headers()

def serve(port):
    validate(WEB)
    with http.server.ThreadingHTTPServer(('127.0.0.1',port),functools.partial(Handler,directory=str(WEB))) as server:
        url='http://127.0.0.1:%d/'%server.server_port
        print('本机浏览器预览',url,'按 Control+C 停止。',flush=True)
        threading.Timer(.3,lambda:webbrowser.open(url)).start()
        try: server.serve_forever()
        except KeyboardInterrupt: pass

if __name__=='__main__':
    parser=argparse.ArgumentParser()
    parser.add_argument('action',choices=('build','serve','preview','check','pack'),default='preview',nargs='?')
    parser.add_argument('--port',type=int,default=0)
    opt=parser.parse_args()
    try:
        if opt.action in ('build','preview'): build()
        if opt.action in ('pack','build','preview'):pack()
        if opt.action=='check':validate(WEB)
        if opt.action in ('serve','preview'):serve(opt.port)
    except (OSError,RuntimeError,EOFError,zipfile.BadZipFile) as exc:
        sys.exit(str(exc))
