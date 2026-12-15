# JobPilot 项目状态

> 这是项目进度的**唯一来源**。各阶段的设计细节和验证证据在链接的文档里；这里只记录状态，不重复细节。更新任何阶段后，请同时更新本文件和 [CHANGELOG](../CHANGELOG.md)。

## 1. 概述

JobPilot 是一个小型、邀请制的多用户求职情报平台（最多 10 个 User 账户，由 Admin 发邀请码），用于收集马来西亚的职位、建立个人搜索条件，后续做个人匹配。技术栈：React + TypeScript + Vite + Tailwind（前端）；C# / .NET 10、ASP.NET Core、EF Core、Identity + cookie 认证（后端，模块化单体）；开发用 SQLite，生产计划用 PostgreSQL。

## 2. 最后更新与构建结果

**最后更新：2026-12-15**（本次基线为 `master` 的 `0ea1cd4`，Phase 2 最终验收前有 46 个已修改文件、32 个未跟踪文件，无暂存更改）

| 检查 | 命令 | 结果 |
|---|---|---|
| 构建 | `dotnet build JobPilot.slnx --no-restore` | 验收成功，0 警告，0 错误 |
| 后端测试 | `dotnet test backend/JobPilot.Tests --no-build` | **447 通过**，0 失败，0 跳过（Phase 3B 新增 53 项） |
| 前端测试 / 建置 | Phase 3B 未运行 | Phase 2 验收时 128 项通过，生产构建成功。Node 24.8.0 低于 jsdom 和 w3c-xmlserializer 要求的 24.15.0 |

## 3. 阶段状态

**Phase 3B — Job Explorer 后端已完成（SQLite 单实例开发范围）。** 可进入 Phase 3C 前端。生产部署前必须验证 PostgreSQL 及长期运行。登录登出、邀请管理与注册、个人档案创建编辑、权限隔离通过自动测试。七个项目 NuGet 直接和传递依赖审计无已知漏洞，两个提供程序模型快照一致。

- 开发库 `backend/JobPilot.API/App_Data/jobpilot.db` 已从 6 个迁移升级至 9 个。依次应用 `20261214072934_AddListingLifecycleEvidence`、`20261214105828_AddSalaryEvidence`、`20261214124353_AddApplicationUrls`。升级前备份在同目录 `backups/phase2-20261215-pre.db`，不含本次线上采集。升级前后原列逐行哈希一致。用户、邀请、档案各 0 条，职位 110、来源记录 179、运行 10 条。升级后新证据字段均为空。
- 受控线上采集顺序如下。调度器保持关闭，未改变来源开关。直接来源详情模板健康度均为 100%，四次均成功，错误数均为 0。请求数为程序计数，Google 单独计算搜索次数。

| 来源及运行 ID | 请求 | 候选 / 结果 | 新增 / 更新职位 | 新增 / 触及已有来源记录 | 备注 |
|---|---:|---:|---:|---:|---|
| Hiredly `87F730CD-3A58-4244-9281-4DF86DFC8229` | 3 | 30 | 2 / 0 | 2 / 3 | 1 页，3 条增量跳过 |
| Ricebowl `E783FCF8-6F9C-4FF6-B6DE-03EE1609A979` | 20 | 408 | 17 / 0 | 17 / 0 | 17 个详情 |
| MauKerja `65F1FE5E-8FB2-422F-88BD-2FEF8916608B` | 20 | 408 | 0 / 0 | 17 / 0 | 17 个共享职位 |
| Google Jobs `C2842909-D9A3-481A-9F61-DCBE4625FFDE` | 1 | 10 | 1 / 3 | 4 / 4 | 重复 4，跳过 6，排除链接 25，未触发配额停止 |

采集后共 130 个职位、219 条来源记录、14 条运行记录。数据库完整性通过，无外键错误、孤立职位或历史来源归属变化。54 对共享 ID 均保留独立网址。验收时动态计算职位 Active 19、Candidate 11、Unknown 100。延期、关闭、过期、多申请地址和薪资冲突等边界使用离线测试。薪资 Reliable 20、Suspicious 50、Unknown 24、NotDisclosed 36。65 个职位仍有历史缓存金额但缺少持久化薪资证据，浏览和匹配必须使用质量评估。8 条申请地址保留参数，24 个职位有结构合格的可选链接。没有访问申请目的地。

[Phase 2G.2B](architecture/phase-2g-2b-scheduler-reliability.md) 单实例实现已完成，新增 20 项离线测试。同一进程的手动、调度和 Google 烟雾测试共享来源执行保护。Google 每组职位独立提交，SQLite 故障回滚与取消验证通过。默认 180 分钟内（含边界）的 Running 记录阻止重复执行，超时记录保留原状。两个提供程序无待处理模型更改，未新增迁移。PostgreSQL 运行时和并发写入未验证。

[Phase 2G.2A](architecture/phase-2g-2a-serpapi-quota.md) 已完成。新增 43 项离线测试，NuGet 直接和传递依赖审计未报告漏洞，两个提供程序均无待处理模型更改。未新增迁移。未调用线上 SerpApi。跨进程配额预留没有实现。

Phase 2G.0 已完成。Phase 2G.1 已完成[设计审计](development/phase-2g-1-design-audit.md)。[Phase 2G.1A](architecture/phase-2g-1a-lifecycle.md) 已实施。SQLite 全新建库与升级验证通过，两个提供程序均无待处理模型更改。PostgreSQL 已生成迁移 SQL，未运行数据库验证。2G.1A 补充验证通过。[2G.1B](architecture/phase-2g-direct-sources-and-scheduler.md) 部分完成，已扩展 sitemap、站内去重并保留独立验证。产品负责人已接受跨站详情复用暂缓。[2G.1C](architecture/phase-2g-1c-salary.md) 已完成。薪资证据持久化、跨运行确定性选择及 SQLite 升级验证通过。PostgreSQL 迁移 SQL 和模型快照已验证，运行时未验证。[2G.1D](architecture/phase-2g-1d-application-links.md) 已完成。ApplicationUrlsJson 保存同一来源记录的多个申请地址。跨运行合并、离线选择、只读统计和 SQLite 全新建库及升级验证通过。两个提供程序均无待处理模型更改。PostgreSQL 已验证迁移 SQL，未验证运行时。

✅ 完成 · 🟡 部分完成 · ❌ 未开始 · ⚠️ 未验证

| 阶段 | 内容 | 状态 | 文档 |
|---|---|---|---|
| Phase 1 | 解决方案骨架（API / Application / Domain / Infrastructure）、React 外壳、Identity 与 cookie、防 CSRF、OpenAPI / Swagger | ✅（当时前端建置因缺 npm 未验证） | [phase-1-checklist](development/phase-1-checklist.md) |
| Phase 2（整体） | Identity 与数据基础 | 🟡 **INCOMPLETE**：缺 PostgreSQL 部署检查 | [phase-2-identity-data-design](architecture/phase-2-identity-data-design.md)、[开发提示](development/phase-2-identity-data-foundation-prompt.md) |
| Phase 2A/B | Identity 与邀请的 migration；登录、登出、`/auth/me`、邀请 API | ✅（PostgreSQL ⚠️） | [认证 API 契约](api/phase-2-authentication-frontend-contract.md) |
| Phase 2B.1 | 认证 / 邀请的 SQLite 测试；DB-001 邀请时间戳改存 UTC ticks | ✅ | [phase-2-identity-data-design](architecture/phase-2-identity-data-design.md) |
| Phase 2C | 认证前端：登录、邀请注册、会话恢复 | ✅ | [README](../README.md#history) |
| Phase 2D.2 | Admin 后台：邀请名额、列表、生成、撤销 | ✅ | [README](../README.md#history) |
| Phase 2D.3 | 后端安全加固（首个 Admin 建立、Admin 恢复、登录限流）和前端对话框加固 | ✅（PostgreSQL 40001 处理 ⚠️） | [admin-operations](security/admin-operations.md) |
| Phase 2E.1 | Search Profile API（每个用户一份，`GET` / 全量 `PUT`） | ✅（PostgreSQL ⚠️） | [api-contract-guidelines](api/api-contract-guidelines.md) |
| Phase 2E.2 / 2E.3 | Search Profile 前端页面；后端数值校验与 409 规则 | ✅ | [phase-2e-search-profile-frontend](api/phase-2e-search-profile-frontend.md) |
| Phase 2F | 全局职位模型（Job / JobSource / JobSourceListing / DiscoveryRun）、标准化、保守跨来源去重 | ✅（PostgreSQL ⚠️） | [phase-2f-global-job-discovery](architecture/phase-2f-global-job-discovery.md) |
| SerpApi / DeepSeek（无阶段编号） | Google Jobs 发现渠道、来源归属、额度保护；DeepSeek Fetch 补全（已停用）；离线模板引擎 | ✅ | [设计](architecture/serpapi-google-jobs-and-deepseek-enrichment.md)、[报告](development/serpapi-google-jobs-deepseek-report.md) |
| Phase 2G | Hiredly、Ricebowl / MauKerja 直接爬虫；转贴网站过滤；12:00 / 18:00 调度器（默认关闭） | ✅（MYFutureJobs ❌；调度器长期运行 ⚠️） | [设计](architecture/phase-2g-direct-sources-and-scheduler.md)、[报告](development/phase-2g-direct-sources-report.md) |
| Phase 3B | 登录后共享职位列表、详情、筛选选项 | ✅ | [前端交接](api/phase-3-job-explorer-contract.md) · [查询设计](architecture/phase-3-job-explorer.md) |
| Phase 3C–10 | 职位浏览前端、个人管理、匹配、通勤、公司情报、每日摘要、部署 | ❌ | [产品提案 §8](product/jobpilot-product-technical-proposal.md#8-development-phases) |

## 4. 职位来源

种子数据里**所有来源默认停用**（`JobSource.IsEnabled = false`），调度器也默认关闭。“运行中”表示已实现、可以手动执行。

| 来源 | 获取方式 | 状态 | 原因 / 说明 |
|---|---|---|---|
| JobStreet | 只通过 SerpApi 的申请链接 | 被挡（直接抓取） | 直接请求会被 Cloudflare 返回 403；条款也限制自动抓取。`jobstreet.list.v1` 模板只用于离线页面。 |
| Indeed | 只通过 SerpApi 的申请链接 | 被挡（直接抓取） | 直接请求会被 Cloudflare 返回 403。 |
| Hiredly | 直接爬虫（列表页 + JSON-LD 详情页） | 运行中（手动；开发库已启用） | 2026-12-12 两次真实运行，模板健康度 100%。 |
| Ricebowl | 直接爬虫（job sitemap + JSON-LD） | 运行中（手动；开发库已启用） | 与 MauKerja 共用一个 adapter 和一个职位库。 |
| MauKerja | 直接爬虫（同上，马来文） | 运行中（手动；开发库已启用） | 以 10 位 id 和 Ricebowl 合并成同一个 Job。 |
| MYFutureJobs | 无 | 未实现（停用） | Angular 单页应用，数据要靠浏览器端带凭证的接口才能拿到。见 [探测报告](../probe-output/myfuturejobs/probe-report.md)。 |
| SerpApi Google Jobs | SerpApi API（`google_jobs` 渠道） | 运行中（手动） | 默认每次最多尝试 4 次，含分页和重试。月额度的 80% 向下取整，达到上限或账户数据不可靠时不搜索。调度和 run-all 检查数据库来源开关，显式手动运行仍受配额保护。 |
| DeepSeek Fetch | DeepSeek Fetch API（JobStreet 详情补全） | 停用 | 成功率只有 20–25%（低于 70% 门槛）。 |

## 5. 目前能用的功能和命令

**网页功能**：邀请注册、登录 / 登出、Admin 邀请管理后台（`/admin`）、个人 Search Profile（`/search-profile`）。职位浏览 API 已完成，页面尚未实施。

**后端命令**（PowerShell，在仓库根目录执行；也可以在 `backend/JobPilot.API` 里用 `dotnet run -- …`）：

| 命令 | 作用 |
|---|---|
| `dotnet run --project backend/JobPilot.API` | 启动 API（`https://localhost:7241`，Swagger 在 `/swagger`） |
| `… -- --bootstrap-admin --email <email>` | 建立首个 Admin（会交互式输入密码） |
| `… -- --recover-admin` | 重设现有 Admin 的密码并解除锁定 |
| `… -- --discovery-source --code <code> --enable` / `--disable` | 启用或停用一个来源 |
| `… -- --discovery-run-all [--sources a,b] [--max-requests N]` | 依次执行所有已启用的来源（只会降低请求上限，不会提高） |
| `… -- --aggregator-report` | 只读统计申请链接可用性和排除原因，不输出网址 |
| `… -- --serpapi-account` | 查看 SerpApi 额度（不计费） |
| `… -- --google-jobs-smoke [--query … --location …]` | 先检查额度，最多尝试一次搜索，不写数据库 |
| `… -- --google-jobs-run` | 执行一次 Google Jobs 发现并写入数据库 |
| `… -- --deepseek-fetch-smoke --url-file <file> --limit N` | DeepSeek Fetch 试跑，不写数据库 |
| `… -- --enrich-jobstreet [--force] [--limit N]` | JobStreet 详情补全（默认停用，`--force` 只用于手动测试） |
| `… -- --import-jobstreet-sample --html <file>` | 把用户另存的 JobStreet 页面导入数据库 |

前端：`cd frontend; npm install; npm run dev`（`npm test` 执行单元测试）。

## 6. 已知限制和未验证项目

| 项目 | 状态 |
|---|---|
| PostgreSQL migration 执行和运行时（含序列化冲突 SQLSTATE 40001 处理） | ⚠️ 未验证：只验证过 SQL 生成和 model snapshot |
| NU1902 / NU1903 | 已修复，Identity EF Core 与传递依赖 Identity.Core 均为 10.0.16，七个项目审计无已知漏洞 |
| 调度器长期运行的稳定性 | ⚠️ 未验证：只有单元测试，没有在长期运行的进程里跑过 |
| 调度器只支持单一实例 | 设计限制：进程内按来源互斥，数据库检查与创建记录分开，无法保证跨进程互斥 |
| 前端的安装、建置和测试 | 验收时测试与构建通过，建议更新 Node 至锁文件支持的版本 |
| MYFutureJobs | 未实现 |
| 爬虫范围 | Hiredly 每次只看最新 3 页；Ricebowl / MauKerja 各读取最多两个近期职位子 sitemap |
| 时薪被网站标成月薪 | 保留来源周期，结构与文本冲突会标记。低月薪复核阈值未启用 |
| 职位过期 | 已实现来源验证、明确到期及动态时效判断。缺席不会自动关闭职位 |
| 只剩转贴网站链接的职位 | 验收报告确认 3 个。保留记录，申请链接选择排除转贴网站。 |
| 反向代理 | 没有启用 forwarded headers，登录限流按直接连接的 IP 计算 |

## 7. 路线图

2G.1A 已完成，2G.1B 部分完成，2H 仍为拟定阶段。产品提案 §8 的编号是：Phase 3 = 全局职位 API，Phase 5 = 个人匹配。

1. **Phase 3C — Job Explorer 前端（未启动）** 按已验证的 [API 合约](api/phase-3-job-explorer-contract.md) 接入。
2. **个人匹配**：用每个用户的 Search Profile 匹配全局职位，结果属于用户数据，由后端按登录身份隔离（提案编号 Phase 5）。
3. **Phase 2H（拟定）**：浏览器扩展，从用户自己的浏览器收录 JobStreet 职位，复用 `jobstreet.list.v1` 模板。
4. **其他**：对齐 EF 工具版本和 Node 版本；保留跨站详情复用、ATS 覆盖和历史数据限制的待办；生产前验证 PostgreSQL 迁移、登录、邀请、档案、职位证据、事务回滚、并发和序列化失败处理，并验证长期调度。

## 8. 运维须知

部署本版后端前需在 AddSalaryEvidence 后显式应用对应提供程序的 AddApplicationUrls 迁移。启动时不自动迁移。历史记录保持空值，不能还原此前丢失的地址。

**Secrets**（开发用 User Secrets，生产用环境变量；只写名称，不写值）：

| 名称 | 开发（User Secrets） | 生产（环境变量） |
|---|---|---|
| 数据库连接 | `ConnectionStrings:Default`（可选，默认 SQLite） | `ConnectionStrings__Default` |
| 数据库类型 | — | `Database__Provider=PostgreSQL` |
| SerpApi | `SerpApi:ApiKey` | `SerpApi__ApiKey` |
| DeepSeek | `DeepSeek:ApiKey` | `DeepSeek__ApiKey` |

```powershell
dotnet user-secrets set "SerpApi:ApiKey" "<值>" --project backend/JobPilot.API
```

**Migration**：API 启动时不会自动执行。SQLite 开发库（在仓库根目录执行；不设 `ConnectionStrings__Default` 的话，EF 会改到临时目录里的 `design.db`）：

```powershell
$env:ConnectionStrings__Default = "Data Source=$PWD\backend\JobPilot.API\App_Data\jobpilot.db"; dotnet ef database update --project backend/JobPilot.Migrations.Sqlite --startup-project backend/JobPilot.API --context JobPilotDbContext -- --provider Sqlite; Remove-Item Env:ConnectionStrings__Default
```

执行前先停止 API，并备份 `jobpilot.db`、`-wal` 和 `-shm`。PostgreSQL 用 `backend/JobPilot.Migrations.PostgreSql` 加 `--provider PostgreSQL`（⚠️ 未验证）。

**调度器**：总开关 `Discovery:Scheduler:Enabled`（默认 `false`），每个来源一个开关 `Discovery:Scheduler:Sources[].Enabled`。一个来源要真正执行，还必须在数据库里启用（`--discovery-source --code <code> --enable`）。错过的时段不会补跑。

**绝对不能提交的文件**：
- `*.db`、`*.db-wal`、`*.db-shm`、`App_Data/`
- `secrets.json`、`.env*`（`.env.example` 除外）、`*.pfx`、`*.key`
- `probe-samples/` 里另存的网页（含个人 email 和登录状态）
- `probe-output/` 的原始响应（HTML、sitemap、JS、页面 JSON）
- `bin/`、`obj/`、`backend/.tools/`、`node_modules/`

这些规则都在 [`.gitignore`](../.gitignore) 里。
