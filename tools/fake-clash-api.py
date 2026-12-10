#!/usr/bin/env python3
"""假的 Clash 控制接口，用来在不碰真实代理的前提下验证 NodeScan 的整条链路。

为什么要它
  真实测试要做到「切节点 → 探测出口 IP → 排序」，每跑一次都要打断用户网络，
  而且得先让用户在 Clash Plus 里打开外部控制器。用这个假接口可以把
  解析、流程、排序、兜底、恢复原节点全部校验一遍。

用法
  python tools/fake-clash-api.py 9999
  set CLASHSWITCH_CLASH_API=http://127.0.0.1:9999
  set CLASHSWITCH_CLASH_SECRET=test
  ClashSwitch.exe --node-scan
"""
import json
import sys
from http.server import BaseHTTPRequestHandler, HTTPServer

PORT = int(sys.argv[1]) if len(sys.argv) > 1 else 9999
SECRET = 'test'

# 组里放：2 个真节点 + 1 个子组 + 1 个机场广告位（应被跳过）
NODES = ['日本-Tokyo-A', '韩国-Seoul-B', '美国-LA-C']
GROUPS = ['proxy', '自动选择']
CURRENT = {'proxy': '日本-Tokyo-A'}

DELAYS = {'日本-Tokyo-A': 90, '韩国-Seoul-B': 230, '美国-LA-C': 180,
          # 故意让一条测不通
          '自动选择': None}
# 让「美国-LA-C」延迟测试失败，验证「测不通也照样试一次」的逻辑
DEAD = {'美国-LA-C'}


class H(BaseHTTPRequestHandler):
    def log_message(self, *a):
        pass

    def _auth(self):
        got = self.headers.get('Authorization', '')
        if got != 'Bearer ' + SECRET:
            self.send_response(401)
            self.end_headers()
            self.wfile.write(b'{"message":"unauthorized"}')
            return False
        return True

    def _json(self, obj, code=200):
        body = json.dumps(obj).encode()
        self.send_response(code)
        self.send_header('Content-Type', 'application/json')
        self.send_header('Content-Length', str(len(body)))
        self.end_headers()
        self.wfile.write(body)

    def do_GET(self):
        if not self._auth():
            return
        p = self.path.split('?')[0]

        if p == '/version':
            return self._json({'version': 'fake-mihomo-1.0'})

        if p == '/configs':
            return self._json({'mode': 'rule', 'mixed-port': 7877})

        if p == '/proxies':
            proxies = {}
            for n in NODES:
                proxies[n] = {'type': 'Shadowsocks', 'name': n}
            proxies['自动选择'] = {'type': 'URLTest', 'now': '日本-Tokyo-A',
                                  'all': ['日本-Tokyo-A', '韩国-Seoul-B', '美国-LA-C']}
            proxies['proxy'] = {'type': 'Selector', 'now': CURRENT['proxy'],
                                'all': NODES + ['自动选择', '节点很少更新软件']}
            return self._json({'proxies': proxies})

        if p.startswith('/group/') and p.endswith('/delay'):
            out = {}
            for n in NODES:
                if n in DEAD:
                    continue          # 内核实测就是「这条不返回」
                out[n] = DELAYS[n]
            return self._json(out)

        if p.startswith('/proxies/'):
            name = p[len('/proxies/'):]
            if name == CURRENT.get('proxy'):
                return self._json({'name': name, 'history': [], 'type': 'Selector'})
            return self._json({'message': 'not found'}, 404)

        self.send_response(404)
        self.end_headers()

    def do_PUT(self):
        if not self._auth():
            return
        n = int(self.headers.get('Content-Length', 0))
        raw = self.rfile.read(n).decode() if n else '{}'
        p = self.path.split('?')[0]
        if p.startswith('/proxies/'):
            try:
                name = json.loads(raw).get('name', '')
            except Exception:
                name = ''
            CURRENT['proxy'] = name
            sys.stderr.write('  [fake] 选中 -> %s\n' % name)
            sys.stderr.flush()
            self.send_response(204)
            self.end_headers()
            return
        self.send_response(404)
        self.end_headers()


if __name__ == '__main__':
    sys.stderr.write('fake clash api on 127.0.0.1:%d  secret=%s\n' % (PORT, SECRET))
    sys.stderr.flush()
    HTTPServer(('127.0.0.1', PORT), H).serve_forever()
