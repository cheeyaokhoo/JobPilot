# JobPilot 项目状态

> 这是项目进度的**唯一来源**。各阶段的设计细节和验证证据在链接的文档里；这里只记录状态，不重复细节。更新任何阶段后，请同时更新本文件和 [CHANGELOG](../CHANGELOG.md)。

## 1. 概述

JobPilot 是一个小型、邀请制的多用户求职情报平台（最多 10 个 User 账户，由 Admin 发邀请码），用于收集马来西亚的职位、建立个人搜索条件，后续做个人匹配。技术栈：React + TypeScript + Vite + Tailwind（前端）；C# / .NET 10、ASP.NET Core、EF Core、Identity + cookie 认证（后端，模块化单体）；开发用 SQLite，生产计划用 PostgreSQL。

## 2. 最后更新与构建结果

**最后更新：2026-12-14**（当天实际执行，`master` = `d9737db`，工作区在本次文档修改前无未提交改动）

| 检查 | 命令 | 结果 |
|---|---|---|
| 构建 | `dotnet build JobPilot.slnx` | 成功，0 个错误；只有 NuGet 安全警告 NU1902 / NU1903（见第 6 节），没有编译器（CS）警告 |
| 后端测试 | `dotnet test backend/JobPilot.Tests --no-build` | **194 通过**，0 失败，0 跳过 |
| 前端测试 / 建置 | `npm test`、`npm run build` | 本次**未执行**（⚠️ 未验证） |

## 3. 阶段状态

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
| Phase 3–10 | 产品提案里的后续阶段（职位 API、匹配、通勤、公司情报、每日摘要、前端、部署） | ❌ | [产品提案 §8](product/jobpilot-product-technical-proposal.md#8-development-phases) |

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
| SerpApi Google Jobs | SerpApi API（`google_jobs` 渠道） | 运行中（手动） | 每次运行最多 4 次搜索，每月额度用到 80% 就停；`google_jobs` 来源在开发库里是停用的，所以调度器不会跑它。 |
| DeepSeek Fetch | DeepSeek Fetch API（JobStreet 详情补全） | 停用 | 成功率只有 20–25%（低于 70% 门槛）。 |

## 5. 目前能用的功能和命令

**网页功能**：邀请注册、登录 / 登出、Admin 邀请管理后台（`/admin`）、个人 Search Profile（`/search-profile`）。还没有职位浏览页面或职位 API。

**后端命令**（PowerShell，在仓库根目录执行；也可以在 `backend/JobPilot.API` 里用 `dotnet run -- …`）：

| 命令 | 作用 |
|---|---|
| `dotnet run --project backend/JobPilot.API` | 启动 API（`https://localhost:7241`，Swagger 在 `/swagger`） |
| `… -- --bootstrap-admin --email <email>` | 建立首个 Admin（会交互式输入密码） |
| `… -- --recover-admin` | 重设现有 Admin 的密码并解除锁定 |
| `… -- --discovery-source --code <code> --enable` / `--disable` | 启用或停用一个来源 |
| `… -- --discovery-run-all [--sources a,b] [--max-requests N]` | 依次执行所有已启用的来源（只会降低请求上限，不会提高） |
| `… -- --aggregator-report` | 统计已有的转贴网站链接（只读，不删除） |
| `… -- --serpapi-account` | 查看 SerpApi 额度（不计费） |
| `… -- --google-jobs-smoke [--query … --location …]` | 一次 SerpApi 搜索，不写数据库 |
| `… -- --google-jobs-run` | 执行一次 Google Jobs 发现并写入数据库 |
| `… -- --deepseek-fetch-smoke --url-file <file> --limit N` | DeepSeek Fetch 试跑，不写数据库 |
| `… -- --enrich-jobstreet [--force] [--limit N]` | JobStreet 详情补全（默认停用，`--force` 只用于手动测试） |
| `… -- --import-jobstreet-sample --html <file>` | 把用户另存的 JobStreet 页面导入数据库 |

前端：`cd frontend; npm install; npm run dev`（`npm test` 执行单元测试）。

## 6. 已知限制和未验证项目

| 项目 | 状态 |
|---|---|
| PostgreSQL migration 执行和运行时（含序列化冲突 SQLSTATE 40001 处理） | ⚠️ 未验证：只验证过 SQL 生成和 model snapshot |
| NuGet 安全警告：`Microsoft.AspNetCore.Identity.EntityFrameworkCore` / `Microsoft.Extensions.Identity.Core` 10.0.15（NU1902 中等、NU1903 高） | 未处理 |
| 调度器长期运行的稳定性 | ⚠️ 未验证：只有单元测试，没有在长期运行的进程里跑过 |
| 调度器只支持单一实例 | 设计限制：防重叠靠数据库状态，没有分布式锁 |
| 前端的安装、建置和测试 | 本次 ⚠️ 未验证 |
| MYFutureJobs | 未实现 |
| 爬虫范围 | Hiredly 每次只看最新 3 页；Ricebowl / MauKerja 只读最新一个 sitemap |
| 时薪被网站标成月薪 | 原样保存，没有标记 |
| 职位过期 | 没有过期规则，来源没再出现的职位不会被关闭 |
| 只剩转贴网站链接的职位 | 已有 3 个，只统计，没处理 |
| 反向代理 | 没有启用 forwarded headers，登录限流按直接连接的 IP 计算 |

## 7. 路线图

阶段名称 2G.1 和 2H 是拟定的，`docs/` 里还没有对应文档。产品提案 §8 的编号是：Phase 3 = 全局职位 API，Phase 5 = 个人匹配。

1. **Phase 2G.1（拟定）**：加职位过期规则；MauKerja 不再重复抓 Ricebowl 已有的详情页；Ricebowl / MauKerja 读最新两个 sitemap；标记异常薪资（时薪标成月薪）；处理只剩转贴网站链接的职位。
2. **个人匹配**：用每个用户的 Search Profile 匹配全局职位，结果属于用户数据，由后端按登录身份隔离（提案编号 Phase 5）。
3. **Phase 2H（拟定）**：浏览器扩展，从用户自己的浏览器收录 JobStreet 职位，复用 `jobstreet.list.v1` 模板。
4. **其他**：升级有安全警告的 NuGet 套件；验证 PostgreSQL；前端职位浏览页面（需要先做职位 API）；部署。

## 8. 运维须知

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
