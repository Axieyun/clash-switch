# Scamalytics 逆向分析（2026-12-10）

> 目的：给 Clash-Switch 增加第二个**独立**的出口 IP 画像数据源，
> 用来交叉验证现有判定（ip-api + 本地 rDNS/ASN 规则）。
>
> 结论先给：**官方 API 要注册拿 key，但公开查询页 `/ip/{ip}` 免费、无鉴权、
> 已经把免费档的全部字段渲染在 HTML 里** —— 所以直接抓页面，不申请 key。

---

## 一、官方 API 的定价与分层

来源：<https://scamalytics.com/ip/api/pricing>

| 档位 | 月请求数 | 价格 |
|---|---|---|
| 免费档 | 5,000 | **免费**（但要注册） |
| 起步 | 25,000 | $25/月 |
| … | … | 线性递增 |
| 1 亿 | 100,000,000 | $5,500/月 |
| 私有化 | — | `bulk.scamalytics.com` / MMDB，联系销售 |

**免费档包含**（原文 "Included in Essential Plan"）：

- IP Fraud Score
- Open Source Geolocation
- Public Proxies
- Datacenter
- ASN
- External IP Blacklists
- Bulk IP Lookup Tool
- Open Source VPN and TOR

**付费加值项**（都是加钱才有）：

| 加值项 | 内容 | 价格 |
|---|---|---|
| Premium Proxy | 商用库增强的代理/VPN/匿名检测 | $80/月 |
| Premium Geolocation | 更高精度的地理位置 | $60/月 |
| Premium ISP/Org | 更准的 ISP / 组织归属 | $20/月 |
| Residential Proxy Data | 住宅代理供应商 / 首次出现 / 持续天数 / 专门的住宅代理分 | $100/月 |

关键点：**免费档的字段已经够我们用了**。我们真正需要的
「是不是机房 / 是不是代理 / 有没有被拉黑」全在免费档里。

---

## 二、API 入口探测（全部失败，记录在此避免重复试）

尝试过的路径，用 `curl -s -o NUL -w "%{http_code}"` 逐个探：

| 路径 | 结果 |
|---|---|
| `/ip/api/v1/{ip}` | 404 |
| `/ip/api/vip/{ip}` | 404 |
| `/ipv4/{ip}` | 404 |
| `/api/{ip}` | 404 |
| `/ip/api/docs` | 404 |
| `/ip/api/help` | 404 |
| `/ip/api/` | 301 → `/ip/api` → 404 |
| `Accept: application/json` 协商 | 无视，永远返回 `text/html` |

结论：API 走的是**独立的、带 key 的入口**，不在 `scamalytics.com` 网页域名下。
想用官方 API 只能去 `/ip/api/signup?monthly_api_calls=5000` 注册。

> 我们不需要它 —— 下面的公开页面给的东西一模一样。

---

## 三、可用入口：公开查询页

```
GET https://scamalytics.com/ip/{ip}
```

| 项目 | 实测结论 |
|---|---|
| 鉴权 | 不需要。无 key、无 cookie（服务端仍会发 `PHPSESSID`，但不校验） |
| User-Agent | 不需要。`curl/8.x` 默认 UA 也返回 200 |
| IPv4 | 支持 |
| IPv6 | 支持，**路径里直接写，不要加方括号**（`/ip/2606:4700:4700::1111` → 200） |
| 响应大小 | 约 35 KB |
| 响应头 | `Cache-Control: no-store` —— **没有 CDN 缓存，每次都打源站** |
| 私有地址 | 返回 200，但是一个 13.6 KB 的「无数据」页面，**没有 score 区块** |
| 单次耗时 | 1.1 ~ 2.4 秒，平均约 1.7 秒 |
| 限流 | 连续 8 次不同 IP、无间隔、共 14 秒 → 全部 200，无 429/403，无 `X-RateLimit-*` 头 |

1.7 秒是第三方延迟，跟我们的网络无关（同一时刻 curl 别的站点 1.4 秒）。

---

## 四、页面结构（改版时照这张表重建解析）

```html
<h1>{ip} Fraud Risk</h1>
<div class="panel_title ..." style="background-color:#4aa84e">Low Risk</div>
<div class="score">Fraud Score: 5</div>
<div class="panel_body">…一段英文结论…</div>

<table>
  <tr><th class="title">Operator</th></tr>            <!-- 分区标题行：只有 th，没有 td -->
  <tr><th>Hostname</th><td>ec2-54-249-108-239.…</td></tr>
  <tr><th>ASN</th><td>16509</td></tr>
  <tr><th>ISP Name</th><td><a href="…">Amazon.com, Inc.</a></td></tr>
  <tr><th>Organization Name</th><td>Amazon Technologies Inc.</td></tr>
  <tr><th>Connection type</th><td>n/a</td></tr>

  <tr><th class="title">Location</th></tr>
  <tr><th>Country Name</th><td>Japan</td></tr>
  <tr><th>Country Code</th><td>JP</td></tr>
  <tr><th>State / Province</th><td>Tokyo</td></tr>
  <tr><th>District / County</th><td>Shibuya</td></tr>
  <tr><th>City</th><td>Shibuya City</td></tr>
  <tr><th>Postal Code</th><td>150-0000</td></tr>
  <tr><th>Latitude</th><td>35.6764</td></tr>
  <tr><th>Longitude</th><td>139.6500</td></tr>

  <tr><th class="title">Datacenter</th></tr>
  <tr><td colspan="2" class="subtitle">Does the connecting device reside in a datacenter?</td></tr>
  <tr><th>Datacenter</th><td>Yes</td></tr>            <!-- Yes / No / Unknown -->

  <tr><th class="title">External Blacklists</th></tr>
  <tr><th>Firehol</th><td>No</td></tr>
  <tr><th>IP2ProxyLite</th><td>No</td></tr>
  <tr><th>IPsum</th><td>No</td></tr>
  <tr><th>Spamhaus</th><td>No</td></tr>
  <tr><th>X4Bnet Spambot</th><td>No</td></tr>

  <tr><th class="title">Proxies</th></tr>
  <tr><th>Anonymizing VPN</th><td>No</td></tr>
  <tr><th>Tor Exit Node</th><td>No</td></tr>
  <tr><th>Server</th><td>Yes</td></tr>
  <tr><th>Public Proxy</th><td>No</td></tr>
  <tr><th>Web Proxy</th><td>No</td></tr>
  <tr><th>Search Engine Robot</th><td>No</td></tr>

  <tr><th class="title">Residential Proxy</th></tr>
  <tr><th>Residential Proxy</th><td>No</td></tr>       <!-- Yes / No / Unknown -->
  <!-- 以下是命中的才有 -->
  <tr><th>Last Proxy Provider</th><td>Tor exit nodes</td></tr>
  <tr><th>First Seen</th><td>2025-08-08T00:00:00Z</td></tr>
  <tr><th>Last Seen</th><td>2026-12-08T06:00:00Z</td></tr>
  <tr><th>Days Seen</th><td>486</td></tr>
  <tr><th>Score</th><td>100</td></tr>
</table>
```

### 被注释掉的部分（重要）

页面里有一段**注释掉**的代理分析表：

```html
<!-- tr>
  <th class="title" colspan="2">Scamalytics Proxy Analysis</th>
</tr>
<tr> <th>Datacenter</th>                  <td><div class="risk stretch"></div></td> </tr>
<tr> <th>VPN</th>                         <td><div class="risk stretch"></div></td> </tr>
<tr> <th>Apple iCloud Private Relay</th>  <td><div class="risk stretch"></div></td> </tr>
<tr> <th>AWS IP Address</th>              <td><div class="risk stretch"></div></td> </tr>
<tr> <th>Google IP Address</th>           <td><div class="risk stretch"></div></td> </tr --
```

这 5 个字段属于付费 API。**不要试图解析它们** —— 注释里的内容正则匹配不到，
这是刻意的加值分层，不是 bug。

### 还有一段 JSON 示例（是残缺的，别当数据源）

页面里会渲染一段「IP Fraud Risk API 示例」：

```
{
  "ip":"203.0.113.45",
  "score":"5",
  "risk":"low",
  "is_blacklisted_external": false,
  ...
}
```

末尾那个 `...` 是**服务端截断的**，不是 CSS 省略。所以拿不到完整 JSON。
`is_blacklisted_external` 可以由「五个黑名单里有任意一个 Yes」推出来，不用抓这段。

---

## 五、字段实测样本（判据基线）

| IP | 分数 | 页面等级 | 机房 | 服务器 | VPN | Tor | 公开代理 | 黑名单 | 判定 |
|---|---|---|---|---|---|---|---|---|---|
| `203.0.113.45` JP | 5 | Low | Yes | Yes | No | No | No | — | 机房（AWS 东京） |
| `2606:4700:4700::1111` | 0 | Low | Yes | Yes | No | No | No | — | 机房（Cloudflare，v6 可用） |
| `8.8.8.8` US | 0 | Low | Yes | Yes | No | No | No | — | 机房（Google） |
| `203.0.113.77` CN | 0 | Low | Unknown | No | No | No | No | — | 住宅（某运营商 `wireless`） |
| `192.0.2.61` DE | 33 | Medium | Yes | No | No | **Yes** | No | Firehol、IPsum | **极高**（Tor 出口） |
| `192.0.2.63` | 50 | Medium | — | — | — | — | — | — | 高危段 |
| `192.0.2.62` | 25 | Medium | — | — | — | — | — | — | 中等 |
| `192.168.1.1` | — | — | — | — | — | — | — | — | 无 score 区块（13.6 KB 页面） |

### 两个反直觉的坑

1. **分数不等于等级。** 50 分仍然是 `Medium Risk`，33 分也是 `Medium Risk`。
   **不要自己按分数切等级**，直接读页面给的文字；分数只用于同等级内排序和兜底。

2. **欺诈分低 ≠ 能过 AI 风控。** AWS 东京只有 5/100，
   但它 `Datacenter=Yes` + `Server=Yes`，对 Claude/ChatGPT 来说仍然是机房。
   所以本项目的合成判定是：
   `机房/服务器 至少算「中风险」`，而不是照抄 Scamalytics 的「低风险」。

### `Connection type` 是个隐藏好料

`203.0.113.77` 的 `Connection type` 是 `wireless`（某运营商），
这是**强住宅信号**；机房 IP 基本都是 `n/a`。

---

## 六、我们怎么用它（`src/Scamalytics.cs`）

```
IpRisk.Query(ip)        ─┐
                          ├─ 并发跑（串行 4 秒 → 并发 2 秒）
Scamalytics.Query(ip)   ─┘
                          ↓
Scamalytics.Compare()   取两者里更保守的那个等级
```

工程约束（都是为了「绝不拖慢主流程」）：

| 约束 | 值 | 原因 |
|---|---|---|
| 单次抓取预算 | 6 秒 | 超时即放弃，不重试 |
| 内存缓存 | 10 分钟 | 启动自检 + 手动按钮会查同一个 IP，没必要打两次 |
| 私有地址 | 直接返回 null，不发请求 | 页面本来也没数据；也没必要把内网地址送到第三方 |
| 失败处理 | 只是「这个源不可用」 | 不抛异常、不影响本地判定、不参与退出码 |
| 并发方式 | `Task.Run` + `Task.WhenAll` | 和 DNS 自检并发，不额外增加总耗时 |

`--ip-risk` 的退出码从「本地判定高风险 = 2」改成
「**交叉验证综合等级 ≥ 高 = 2**」，这样 Scamalytics 单独发现的高风险也能被脚本感知。

新增 CLI：`ClashSwitch.exe --scamalytics [ip]` 只查这一家（调试用）。

---

## 七、他们改版了怎么办

按顺序检查这四件事：

1. `curl -s https://scamalytics.com/ip/8.8.8.8 | grep -c "Fraud Score"` → 应该是 1
2. `<div class="panel_title` 和 `<div class="score">` 还在不在
3. 表格是不是还是 `<th>标签</th><td>值</td>` 一对一的结构
   （本项目的解析器只吃「一个 th + 一个 td」的行，多了少了都会跳过而不是报错）
4. 用上表第五节那批样本 IP 回放，看字段有没有错位

解析失败时程序不会崩，只在日志里写
`Scamalytics 不可用（页面里没有欺诈分…）`，本地判定照常工作。

---

## 八、合规与礼貌

- 只查询**用户自己的出口 IP**，每次切线路最多 1 次，加 10 分钟缓存
- 不批量扫、不爬别人、不绕过任何鉴权（本来也没有鉴权）
- 页面里的结论是 Scamalytics 的**意见**（他们自己页面底部写得很清楚：
  「只覆盖网页流量，不覆盖 server-to-server」），我们只做参考，不做最终裁决
- 真要商用/高频，请去 `https://bulk.scamalytics.com/` 或买 MMDB —— 别刮页面
