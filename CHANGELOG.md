# Changelog

按阶段倒序。日期来自 migration 时间戳、文档里的日期或 git 提交日期；推断不出来的写“日期不详”。当前状态见 [docs/PROJECT_STATUS.md](docs/PROJECT_STATUS.md)。

## 2026-12-14 — 文档整理

- 新增 `docs/PROJECT_STATUS.md` 作为进度的唯一来源，新增本 CHANGELOG。
- README 加上 “Current status” 区块，修正 migration 指令（必须设置 `ConnectionStrings__Default`）。
- 更新 Phase 2F、SerpApi、solution architecture 和产品提案里过时的来源状态；2026-12-08 的来源审查保留为历史小节。
- `.gitignore` 加上 `App_Data/`、`node_modules/`、`probe-samples/` 和 `probe-output/` 原始响应的规则。

## Phase 2G — 直接来源爬虫和调度器（2026-12-12）

- 新增 Hiredly、Ricebowl / MauKerja（同一个 adapter）的直接爬虫，使用带版本的模板，并验证过（`verified: true`）。
- 礼貌抓取：每个网站同一时间只发一个请求，间隔 3–6 秒，每次运行最多 150 个请求；遇到 403、429、验证页或登录页就停止。
- 加入增量跳过、模板健康检查（低于 80% 就不写入）、Ricebowl ↔ MauKerja 按共享 id 合并。
- SerpApi 的转贴网站链接过滤（jobleads、bebee、glassdoor、linkedin 等），被排除的数量记在 `DiscoveryRun` 上。
- 新增 `BackgroundService` 调度器，每天 12:00 / 18:00（Asia/Kuala_Lumpur），默认关闭；新增 `--discovery-run-all` 等命令。
- MYFutureJobs 只做了探测，没有实现（Angular 单页应用）。Migration `AddDirectSourceCrawling`；后端测试 194 个全部通过。

## SerpApi Google Jobs 和 DeepSeek 补全（2026-12-12）

- Google Jobs（SerpApi）作为发现渠道，申请链接按域名归属到真实来源。
- 额度保护：每次运行最多 4 次搜索；每月额度用到 80% 就停止；遇到 429 就停止。
- DeepSeek Fetch 补全 JobStreet 详情：成功率 20–25%，默认停用。
- 离线模板和 `TemplateDrivenExtractor`；migration `AddGoogleJobsDiscoveryAndEnrichment`。

## JobStreet / Indeed 探测（2026-12-09）

- 两个网站对普通 `HttpClient` 都返回 Cloudflare 403，所以不实现直接爬虫。
- 探测报告和替代方案放在 `probe-output/`。

## Phase 2F — 全局职位模型（2026-12-08）

- 新增 `Job`、`JobSource`、`JobSourceListing`、`DiscoveryRun`，以及两个数据库各自的 migration（`AddGlobalJobDiscovery`）。
- 确定性的标准化：职位名称、公司、地点、薪资、URL。
- 保守的跨来源去重：名称、公司和地点都完全一致，而且只有一个候选才合并。
- 当时四个来源都是停用的占位。

## Phase 2E.2 / 2E.3 — Search Profile 前端和加固（2026-11-25 至 2026-11-27）

- 新增 `/search-profile` 页面和首页的状态卡片。
- 后端数值校验和前端一致；`409` 只表示并发冲突。
- 修复子集合替换时的 `409`，以及 SQLite 时间戳缺少 UTC 标记的问题。

## Phase 2E.1 — Search Profile API（2026-11-25）

- `GET` 和全量 `PUT` `/api/v1/search-profile`，每个用户一份。
- 五个子集合（关键词、地点、技能、职位类型、工作方式），外加求职偏好和专业背景。
- Migration `AddSearchProfiles`，SQLite 已验证。

## Phase 2D.3 — 安全加固（2026-11-25）

- 首个 Admin 的建立命令和 Admin 恢复命令，Admin 密码至少 12 个字符。
- 登录按 IP 限流（每 300 秒 20 次）；Admin 不会被锁定；未知 email 走 dummy hash。
- 前端对话框改用原生 `<dialog>`；一次性邀请码只能用 **Done** 关闭。

## Phase 2C / 2D.2 — 认证前端和 Admin 后台（日期不详，不晚于 2026-11-20）

- 登录、邀请注册、通过 `/auth/me` 恢复会话；集中式 API client 自动带上 CSRF header。
- `/admin`：邀请名额、邀请列表、生成邀请码（1–30 天有效）、撤销邀请。

## Phase 2A/B / 2B.1 — Identity 和邀请（2026-11-17 至 2026-11-19）

- Identity 持久化、Admin / User 角色、cookie 登录和登出、`/auth/me`。
- 邀请码：只保存 SHA-256、只能使用一次、默认 7 天过期、最多 10 个用户。
- SQLite 和 PostgreSQL 各一套 migration（`InitialIdentityAndInvitations`）。
- DB-001（2026-11-19）：SQLite 上的邀请时间戳改存 UTC ticks。

## Phase 1 — 项目骨架（2026-11-16）

- API / Application / Domain / Infrastructure 四层，加上 React + Vite + Tailwind 外壳。
- Identity 注册、HTTP-only cookie、防 CSRF、OpenAPI / Swagger、health 端点。
- 可以选择 SQLite 或 PostgreSQL。
