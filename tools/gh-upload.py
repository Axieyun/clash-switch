#!/usr/bin/env python3
"""通过 GitHub REST API 上传文件，绕过 git push（SSH/HTTPS 经常卡住）。

用法：
  python gh-upload.py                 # 用 FILES 列表
  python gh-upload.py 路径1 路径2     # 指定文件
"""
import base64
import json
import os
import subprocess
import sys
import time
import urllib.error
import urllib.request

REPO = 'Axieyun/clash-switch'
BRANCH = 'main'
GH = r'C:\Program Files\GitHub CLI\gh.exe'
ROOT = r'E:\ai_agent\clash-switch'

DEFAULT_FILES = [
    'README.md',
    'TUTORIAL.md',
    'build.ps1',
    'src/ClashSwitch.cs',
    'src/MainForm.Layout.cs',
    'src/Tutorial.cs',
]


def get_token():
    out = subprocess.run([GH, 'auth', 'token'], capture_output=True, text=True, timeout=30)
    tok = out.stdout.strip()
    if not tok:
        print('拿不到 token:', out.stderr[:200])
        sys.exit(1)
    return tok


def api(method, path, token, body=None, retries=4):
    """调 GitHub API，带指数退避重试。

    为什么要重试：
      实测推 7 个文件时 README.md 和 TUTORIAL.md 各失败一次，
      错误是 `Remote end closed connection without response` 和 `HTTP 400`。
      隔几秒重试就成功了 —— GitHub 侧偶发不稳定，不是我们的问题。

    哪些情况重试：
      · 网络层错误（断连、超时）       → 重试
      · HTTP 5xx（GitHub 服务端问题）  → 重试
      · HTTP 429 / 403（限流）         → 重试，等更久
      · HTTP 4xx（除上面两种）         → 不重试，是我们的请求有问题
    """
    url = 'https://api.github.com' + path
    data = json.dumps(body).encode('utf-8') if body else None
    last_err = None

    for attempt in range(retries):
        req = urllib.request.Request(url, data=data, method=method, headers={
            'Authorization': 'Bearer ' + token,
            'Accept': 'application/vnd.github+json',
            'Content-Type': 'application/json',
            'User-Agent': 'ClashSwitch-Uploader',
        })
        try:
            with urllib.request.urlopen(req, timeout=90) as r:
                return json.loads(r.read().decode('utf-8'))

        except urllib.error.HTTPError as e:
            body_txt = e.read().decode('utf-8', 'replace')[:300]
            last_err = f'HTTP {e.code}: {body_txt}'

            # 4xx 里只有限流值得重试，其它是我们请求错了
            retryable = e.code >= 500 or e.code in (403, 429)
            if not retryable:
                return {'_error': last_err}

            # 限流看 Retry-After，没有就按退避算
            wait = 2 ** attempt
            ra = e.headers.get('Retry-After') if e.headers else None
            if ra and ra.isdigit():
                wait = min(int(ra), 30)

        except Exception as e:
            last_err = str(e)[:200]
            wait = 2 ** attempt

        if attempt < retries - 1:
            print(f'      重试 {attempt + 1}/{retries - 1}，等 {wait}s（{last_err[:60]}）')
            time.sleep(wait)

    return {'_error': last_err or 'unknown'}


def get_file_sha(path, token):
    r = api('GET', f'/repos/{REPO}/contents/{path}?ref={BRANCH}', token)
    if isinstance(r, dict) and 'sha' in r:
        return r['sha']
    return None


def upload(path, token):
    full = os.path.join(ROOT, path.replace('/', os.sep))
    if not os.path.exists(full):
        return f'  跳过 {path}（本地不存在）'

    with open(full, 'rb') as f:
        content = f.read()

    b64 = base64.b64encode(content).decode('ascii')
    sha = get_file_sha(path, token)

    body = {
        'message': f'update: {path}',
        'content': b64,
        'branch': BRANCH,
    }
    if sha:
        body['sha'] = sha

    r = api('PUT', f'/repos/{REPO}/contents/{path}', token, body)

    if isinstance(r, dict) and '_error' in r:
        return f'  X {path}  {r["_error"]}'

    commit_sha = (r.get('commit') or {}).get('sha', '')[:8]
    return f'  OK {path}  -> {commit_sha}  ({len(content)} bytes)'


def main():
    files = sys.argv[1:] if len(sys.argv) > 1 else DEFAULT_FILES
    token = get_token()
    print(f'  token len: {len(token)}')
    print()

    ok = 0
    failed = []

    for f in files:
        msg = upload(f, token)
        print(msg)
        if 'OK' in msg:
            ok += 1
        elif 'X ' in msg:
            failed.append(f)

    # 单文件内部已重试 4 次；还有失败就整批补推一轮
    # （GitHub 偶发断连，隔一会儿往往就好了）
    if failed:
        print()
        print(f'  有 {len(failed)} 个失败，等 5s 后补推一轮…')
        time.sleep(5)
        still = []
        for f in failed:
            msg = upload(f, token)
            print(msg)
            if 'OK' in msg:
                ok += 1
            else:
                still.append(f)
        failed = still

    print()
    print(f'  ok={ok} fail={len(failed)}')
    if failed:
        print(f'  仍失败: {", ".join(failed)}')
        sys.exit(1)


if __name__ == '__main__':
    main()
