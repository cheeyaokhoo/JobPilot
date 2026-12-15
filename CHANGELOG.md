# Changelog

## 2026-12-15 — Phase 3B Job Explorer 后端

新增登录后只读职位列表、详情、筛选选项。共享职位独立于个人档案，按来源证据计算有效状态、薪资质量及申请资格。支持关键词、多条件筛选、六种排序及精确分页。新增 53 项测试，后端全部 447 项通过。未改前端、数据库结构或开发库。PostgreSQL 运行时待验证。见 [前端交接](docs/api/phase-3-job-explorer-contract.md)。

按阶段倒序。日期来自 migration 时间戳、文档里的日期或 git 提交日期；推断不出来的写“日期不详”。当前状态见 [docs/PROJECT_STATUS.md](docs/PROJECT_STATUS.md)。

## 2026-12-15 — Phase 2 最终验收

SQLite 单实例开发范围验收通过。后端 394 项、前端 128 项测试通过，两个构建成功，NuGet 审计及模型快照检查通过。开发库经备份和校验后应用 3 个现有迁移，原始记录逐行哈希一致。受控采集 Hiredly、Ricebowl、MauKerja 和 Google Jobs 全部成功，新增 20 个职位及 40 条来源记录。Google 使用一次搜索尝试。详见[项目状态](docs/PROJECT_STATUS.md)。

可进入 Phase 3 — Job Explorer，尚未实施。历史薪资缓存须经过质量评估。Node 依赖版本警告和 EF 工具版本待维护。PostgreSQL 运行时和长期调度未验收，暂不具备生产部署条件。

## 2026-12-15 — Phase 2G.2B 单实例实现完成

按来源共享执行保护，重复运行立即跳过。Google 烟雾测试和持久化发现先取得执行权再查额度。调度器提前唤醒会继续等待，错过的时段不补跑。无法判断归属的超时 Running 记录保留原状，不再阻塞后续运行。

Google 每组职位使用独立事务，保留已提交结果。SQLite 回滚、取消、旧上下文和跨作用域重叠测试通过。后端 394 项测试通过，新增 20 项。未新增迁移。PostgreSQL 运行时、跨进程互斥和长期调度未验证。

## 2026-12-14 — Phase 2G.2A 完成

SerpApi 每次运行先验证账户数据。默认月用量上限为 80%，向下取整。关键词、分页和重试共享预算，发送前计数。账户数据不可靠时跳过，HTTP 429 立即停止。手动、调度和烟雾测试共用配额规则。旧 PowerShell 探针改用受保护的烟雾测试，不再导出原始响应。调度和 run-all 补查 Google Jobs 数据库来源开关。

后端 374 项测试通过，含 43 项新增离线测试。未新增迁移，未验证线上计费或 PostgreSQL 运行时。2G.2B 未启动。

## 2026-12-14 — Phase 2G.1D 完成

SQLite 和 PostgreSQL 的 AddApplicationUrls 迁移只新增可空的 ApplicationUrlsJson。Hiredly 的明确外部地址和 Google Jobs 同一来源记录的多条申请路径可跨运行保留，默认最多 10 条。历史记录不回填。离线选择不代表链接可访问。后端 331 项测试通过，含 23 项收尾测试。SQLite 新库和升级验证通过。PostgreSQL 已验证 SQL 和快照，未运行数据库验证。

## 2026-12-14 — Phase 2G.1D 部分实施

新增离线申请链接分类与确定性选择。Google Jobs 保留原始导航参数，历史转贴链接不参与选择。只读报告只输出统计数字。同一来源记录的多个申请地址仍待批准存储方案，本阶段未生成迁移。

## 2026-12-14 — Phase 2G.1C 完成

新增 SQLite 与 PostgreSQL 的 AddSalaryEvidence 迁移。SalaryEvidenceJson 分开保存详情与搜索证据，跨运行重新计算薪资、来源和冲突原因。SQLite 升级验证通过，后端测试 277 项全部通过。PostgreSQL 仅验证 SQL 与快照。2G.1D 未启动。

## 2026-12-14 — Phase 2G.1C 首轮实现

统一直接采集、通用采集、Google Jobs 与详情补全的薪资四字段写入。新增质量判断、冲突处理和 SQLite 回归测试。后端 275 项通过。[证据存储提案](docs/architecture/phase-2g-1c-salary.md) 待批准，未新增迁移。产品负责人已接受 2G.1B 跨站详情复用暂缓。

## 2026-12-14 — Phase 2G.1A 收尾及 2G.1B 部分完成

验证时间变化不会修改内容哈希。Ricebowl 与 MauKerja 各读取最多两个职位子 sitemap，合并去重后应用候选上限，记录部分失败并保留封锁和预算停止规则。跨站详情复用暂缓，避免复制本地化内容和验证证据。后端测试 239 项全部通过，未新增迁移。

## 2026-12-14 — Phase 2G.1A 职位生命周期

新增来源级 LastVerifiedAt 和 SourceExpiresAt、可配置时效与动态职位状态。弱观察不再重新激活已确认结束的职位。SQLite 升级验证通过，PostgreSQL 仅验证迁移与 SQL，后端测试 220 项通过。见[生命周期设计](docs/architecture/phase-2g-1a-lifecycle.md)。

## 2026-12-14 — Phase 2G.0 与 2G.1 设计审计

Identity EF Core 升至 10.0.16，直接及传递依赖审计无已知漏洞。后端 194 项、前端 128 项测试通过。见[验证记录与设计提案](docs/development/phase-2g-1-design-audit.md)。未实施生命周期或采集行为变更。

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
