#!/usr/bin/env python3
"""复刻 ip.net.coffee/dns 的检测逻辑，用 curl 触发并读结果。

原理（逆向自页面 JS）：
  1. 生成随机 token
  2. 请求 https://{token}-{i}.d.ip.net.coffee/pixel.gif（8 轮）
     —— 只要域名被解析，自建权威 DNS 就会记录下「哪个递归解析器来问的」
  3. 轮询 /api/dns/result/{token} 拿解析器 IP 列表
  4. 对每个 IP 查 /api/geoip/{ip} 得归属地
  5. 判定：出口在境外 且 有中国解析器 → 泄露

用法：
  python dns-leak-test.py            # 5 轮（对应「快速测试」）
  python dns-leak-test.py -e         # 8 轮（对应「深度测试」）
"""
import argparse
import json
import random
import string
import sys
import time
import urllib.request

UA = 'Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36'
TIMEOUT = 12


def http_get(url, timeout=TIMEOUT):
    req = urllib.request.Request(url, headers={'User-Agent': UA})
    with urllib.request.urlopen(req, timeout=timeout) as r:
        return r.read()


def get_user_ip():
    """出口 IP，用 Cloudflare trace（和页面一致）"""
    try:
        txt = http_get('https://1.1.1.1/cdn-cgi/trace', timeout=8).decode('utf-8', 'replace')
        for line in txt.splitlines():
            if line.startswith('ip='):
                return line[3:].strip()
    except Exception:
        pass
    # 回退
    for u in ('https://api.ipify.org', 'https://icanhazip.com'):
        try:
            s = http_get(u, timeout=6).decode('utf-8', 'replace').strip()
            if s.count('.') == 3:
                return s
        except Exception:
            pass
    return None


def geo(ip):
    try:
        d = json.loads(http_get(f'https://ip.net.coffee/api/geoip/{ip}', timeout=8))
        return d
    except Exception:
        return {}


def trigger_dns(token, rounds):
    """访问随机子域名，触发递归查询。
    用 urllib 而不是 <img> —— 我们只要 DNS 被解析，HTTP 层失败无所谓。
    """
    for i in range(1, rounds + 1):
        url = f'https://{token}-{i}.d.ip.net.coffee/pixel.gif?_={int(time.time() * 1000)}'
        sys.stdout.write(f'\r  触发 DNS 解析 ({i}/{rounds})  ')
        sys.stdout.flush()
        try:
            http_get(url, timeout=3)
        except Exception:
            # 解析成功但图片可能不存在 —— 这不影响服务端已记录
            pass
        if i < rounds:
            time.sleep(0.6)
    print()


def poll_result(token, attempts=3):
    for a in range(attempts):
        try:
            d = json.loads(http_get(f'https://ip.net.coffee/api/dns/result/{token}', timeout=8))
            servers = d.get('dns_servers') or []
            if servers:
                return servers
        except Exception:
            pass
        if a < attempts - 1:
            time.sleep(2)
    return []


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument('-e', '--extended', action='store_true', help='深度测试（8 轮）')
    args = ap.parse_args()

    rounds = 8 if args.extended else 5

    print('=' * 62)
    print(f'  DNS 泄露检测（{rounds} 轮，{"深度" if args.extended else "快速"}）')
    print('=' * 62)
    print()

    # 1. 出口 IP
    print('  [1/4] 查出口 IP')
    user_ip = get_user_ip()
    if not user_ip:
        print('    ✗ 取不到出口 IP')
        return 2
    user_geo = geo(user_ip)
    user_cc = (user_geo.get('country_code') or '').lower()
    print(f'    {user_ip}  {user_geo.get("country", "?")} {user_geo.get("city", "?")}')
    print()

    # 2. 触发
    token = ''.join(random.choices(string.ascii_lowercase + string.digits, k=24))
    print('  [2/4] 触发 DNS 解析')
    trigger_dns(token, rounds)

    # 3. 收集
    print('  [3/4] 读取解析器记录')
    time.sleep(2)
    servers = poll_result(token)
    if not servers:
        print('    未收集到解析器 —— DNS 可能已加密（DoH/DoT），或域名被拦截')
        print()
        print('  ✓ 未检测到 DNS 泄露')
        return 0
    print(f'    收集到 {len(servers)} 个:')
    for s in servers:
        print(f'      {s}')
    print()

    # 4. 判定
    print('  [4/4] 查询归属地并判定')
    results = []
    for ip in servers:
        g = geo(ip)
        cc = (g.get('country_code') or '').lower()
        results.append({
            'ip': ip,
            'country': g.get('country', '?'),
            'city': g.get('city', '?'),
            'isp': g.get('isp', '?'),
            'cc': cc,
        })

    has_cn = any(r['cc'] == 'cn' for r in results)
    user_not_cn = bool(user_cc) and user_cc != 'cn'

    print()
    print('  ' + '-' * 58)
    print(f'  {"IP":<18} {"国家":<12} {"城市":<14} {"ISP"}')
    print('  ' + '-' * 58)
    for r in results:
        mark = '  泄露' if (r['cc'] == 'cn' and user_not_cn) else ''
        print(f'  {r["ip"]:<18} {r["country"]:<12} {r["city"]:<14} {r["isp"]}{mark}')
    print('  ' + '-' * 58)
    print()

    leaked = has_cn and user_not_cn
    if leaked:
        print('  ⚠️  检测到 DNS 泄露！')
        print('     你的出口在境外，但 DNS 查询暴露了中国大陆的解析器。')
        print()
        print('  可能原因：')
        print('    · 物理网卡的 DNS 还是运营商下发的（Windows SMHNR 多网卡并发查询）')
        print('    · Clash 内核没重载配置，实际还在用旧 DNS')
        print('    · Clash 的 nameserver 上游本身是国内的')
        return 2
    elif user_cc == 'cn':
        print('  ✓ 出口在中国大陆，使用国内解析器属正常，不算泄露')
        return 0
    else:
        print('  ✓ 未检测到 DNS 泄露')
        return 0


if __name__ == '__main__':
    try:
        sys.exit(main())
    except KeyboardInterrupt:
        print('\n  已中断')
        sys.exit(130)
