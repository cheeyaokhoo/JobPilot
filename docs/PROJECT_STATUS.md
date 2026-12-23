# JobPilot 历史状态与运维参考

> 本页保留各阶段的验收记录、来源调查和运维命令。阶段结论以当时的环境为准。现况见 [README](../README.md#current-status)，实施顺序见[开发历史](development/development-history.md)，日期与变更见 [CHANGELOG](../CHANGELOG.md)。

## 1. 概述

JobPilot 是一个小型、邀请制的多用户求职情报平台（最多 10 个 User 账户，由 Admin 发邀请码），用于收集马来西亚的职位、建立个人搜索条件，按个人档案匹配职位。技术栈：React + TypeScript + Vite + Tailwind（前端）；C# / .NET 10、ASP.NET Core、EF Core、Identity + cookie 认证（后端，模块化单体）；开发用 SQLite，生产计划用 PostgreSQL。

## 2. 最后更新与构建结果

**历史基线：2026-12-19**（Phase 9C 本地发布准备）

负责人随后报告首次 Web Deploy 上传和 PostgreSQL 初始化已完成，但 IIS 在证书导入时返回 500.30。证书处理修正通过本地专项验证，云端启动与冒烟测试仍待确认。见 [Phase 9C 跟进记录](development/phase-9c-preparation.md)。

**Phase 9C 本地发布准备（部署前记录）。** 已验证 Release 文件夹发布、React 资源、外部密钥目录及本机 PostgreSQL 13 项幂等迁移。由项目负责人手动初始化空库、导入 Visual Studio 发布配置并申请 HTTPS。见[验证报告](development/phase-9c-preparation.md)和[操作指南](deployment/monsterasp-deployment-guide.md)。以下记录保留既往验收基线。

**Phase 9B 本地验证通过，云端部署仍受阻。** 本地 PostgreSQL 17.12 完成 13 项迁移和分段升级。后端 637 项、前端 493 项通过，另有 131 项 PostgreSQL 场景通过。已验证同源 HTTPS、登录、密钥持久化及重新发布。服务商已确认 PgBouncer 终止 TLS 及私有目录可持久化，网站 HTTPS 与实际云端配置仍待验证。已确认首次部署采用 Option A，使用空的 PostgreSQL 数据库，仅初始化结构和种子数据，不导入 SQLite 历史记录。云端操作由负责人执行。以下旧阶段的 PostgreSQL 标注保留当时的验证范围。

**Phase 8 — COMPLETE: SQLite Development Acceptance**

已验证开发库备份与第 14 项迁移 `20261217034127_AddDailyDigest`。34 张历史业务表指纹不变，四张新表为空，完整性、外键及 API 启动检查通过。 后端 637 项、前端 493 项通过。临时 SQLite 上完成定时生成与浏览器验证。等待页按服务端提示复查，退出后不传递私人返回地址。调度默认关闭，生产部署须等待 Phase 9 验证。

| 检查 | 命令 | 结果 |
|---|---|---|
| 构建 | `dotnet build JobPilot.slnx --no-restore` | 验收成功，0 警告，0 错误 |
| 后端测试 | `dotnet test backend/JobPilot.Tests --no-build` | **602 通过**，0 失败，0 跳过（Phase 6B 共新增 61 项，含路线预览 14 项） |
| 前端测试 / 构建 | `npm test`、`npm run build`（含 TypeScript） | **397 通过**（新增焦点回归测试），Vite 提示部分包超过 500 kB。npm audit 0 漏洞。未配置 lint。Node 24.8.0 低于部分测试依赖声明的版本。 |

## 3. 阶段状态

**Phase 8C 每日摘要前端已实现，离线测试通过。** 新增受保护页面 `/daily-digest`，无有效返回地址时作为登录后默认页，导航顺序为每日摘要、Job Explorer、Recommendations、My Jobs。包含首次开启说明与开关、全部服务端状态、仅在准备中时轮询（不重叠、页面隐藏时暂停、失败三次后停止）、待审阅/全部视图（保留原排名，忽略或标记已申请后自动选中下一项）、发布时的评分快照与当前职位信息分开显示、往期摘要分页、按需计算摘要通勤，以及公司页返回。前端 492 项通过，tsc、构建、npm audit 通过。已在迁移后的临时 SQLite 副本上用真实接口完成浏览器验证（1440/1024/390 宽度），修复四处问题。开发库哈希不变，后端未改动，未调用付费服务。见[前端说明](api/phase-8c-daily-digest-frontend.md)。

**Phase 8B 每日摘要后端离线通过。** 构建零警告，后端 635 项通过。临时 SQLite 副本升级保留全部 34 张历史业务表。开发库仍为 Phase 7。调度默认关闭，未调用付费服务，未修改前端。PostgreSQL 运行时未验证。见[接口交接](api/phase-8-daily-digest-contract.md)。

**Phase 7 离线 SQLite 开发验收完成。** 后端 618 项、前端 445 项通过。首次并行前端测试有两项失败，保持代码不变以三个工作进程重跑后全部通过。真实浏览器使用隔离模拟传输完成双账户研究与返回流程。副本升级后 130 个职位关联 89 家公司，29 张历史表一致。授权 B 已完成，开发库已备份并升级至第 13 个迁移 AddCompanyIntelligence。130 个职位、219 条来源记录及 29 张历史表内容保留，89 家公司、130 条关联，完整性、外键、API 启动检查通过。员工评价覆盖未验证。无已获许可的研究页面，实时验证受阻，付费调用为零。PostgreSQL 运行时未验证，禁止生产部署。

**Phase 7C 公司情报前端已实现，离线测试通过。** 新增受保护页面 `/companies/{companyId}`：公司概况、员工体验、正面反馈、顾虑、面试、业务与新闻、工作地点、来源与局限，保留每条结论的类型标签和可用键盘访问的 `[n]` 来源引用；只有 https 链接可点击。研究只在用户点击后启动，防重复提交，冷却期和停用时禁用，只在运行中轮询且不重叠，离开页面不会取消，取消仅对发起者显示，刷新失败时保留原报告。三处职位详情仅在后端提供 companyId 时显示公司入口，返回时保留列表状态和滚动位置。前端 444 项通过，tsc、构建、npm audit 通过。在已迁移的临时 SQLite 副本上用真实接口完成浏览器验证（报告、来源安全、受限/失败/过期状态、分页、返回与滚动、键盘、1440/1024/390 宽度、登出），修复登出后标签页标题残留公司名的问题。未调用 DeepSeek，后端和开发库未改动。见[前端说明](api/phase-7c-company-intelligence-frontend.md)。

**Phase 7B 公司情报后端离线通过。** 构建零警告，615 项后端测试通过，两个 EF 快照一致，临时 SQLite 升级及 PostgreSQL SQL 生成通过。前端未重跑。当时开发库为 Phase 6，后续已完成授权 B。公司研究默认关闭，尚无获准来源，未调用付费服务。见[后端验收](development/phase-7b-backend.md)。

**Phase 6 已通过 SQLite 开发验收。** 矩阵两项、KL Sentral 至 Menara Kuala Lumpur 真实估算与路线预览通过。地图仅创建一次，动画与重播、署名、清理及焦点恢复通过。复测共 9 次服务端请求及 1 次地图加载，税前估算上限 0.091 美元。开发库已备份并升级至第 12 个迁移 AddCommuteIntelligence，原 24 张业务表指纹一致，新增 5 张空表。999 项回归通过。付费服务默认关闭。见[综合验收报告](development/phase-6-acceptance.md)。

**Phase 6C 通勤前端已完成。** 新增通勤设置页 `/commute-settings`（起点、地址或地标、手动校验、08:00 默认出发时间、删除确认、未保存提示），推荐页的“计算通勤”（服务器前 20 个推荐，与匹配独立），以及推荐、Job Explorer、My Jobs 详情中共用的通勤信息。估算只来自发起计算的 POST，仅保存在页面内存，离开、刷新、登出、换账户或设置变更即清除，不写入浏览器存储或网址。路线预览已实现但停用，后端已新增[单职位路线预览接口](api/phase-6-commute-intelligence-contract.md#single-job-route-preview)，默认关闭，尚未接入真实前端；仅用合成数据测试，未加载实时 Google 地图。在临时 SQLite 副本上（Google Maps 关闭）用真实接口验证，开发库未变更。见[前端说明](api/phase-6c-commute-intelligence-frontend.md)。

**Phase 6B 离线通过，实时验证部分完成。** 在临时 SQLite 环境累计完成 15 次 Google Maps 请求，费用估算上限为税前 0.098 美元。最终矩阵验证中，两处商场均有多个候选，未发送矩阵请求。校验原因码只随发起请求返回。KL Sentral 至 Menara Kuala Lumpur 实时交通驾车路线通过，图书馆地址未确认，未调用矩阵，未进行实时公司检索。默认配置保持关闭。仅发起计算的 POST 可返回时长和距离，刷新后无法找回。开发库仍在第 11 个迁移。此处为 Phase 6B 历史记录。见[实测报告](development/phase-6b-backend.md)。

**Phase 5D 和 Phase 5 已通过 SQLite 开发验收。** 在独立临时库用一次 DeepSeek 请求验证 5 个模拟职位，全部通过校验，浏览器逐项核对。开发库已备份并升级至第 11 个迁移 AddPersonalMatching，原 22 张业务表内容一致。AI 和采集调度默认关闭。PostgreSQL 运行时未验证，不能生产部署。见[最终报告](development/phase-5-acceptance.md)。

**Phase 5C 个人匹配前端已完成。** 新增 `/recommendations` 页面：匹配状态与进度、取消、冷却提示、分数、证据覆盖率、七项评分明细、筛选和分页，以及收藏、忽略、标记申请。在已迁移的临时 SQLite 副本上用真实接口验证 RuleOnly 流程和两个账户的数据隔离。Hybrid 仅用模拟数据测试，本阶段未调用 DeepSeek。见[前端说明](api/phase-5c-personal-matching-frontend.md)。

**Phase 5B 个人匹配后端已通过离线验证和单职位实时混合匹配验证。** 第三次 DeepSeek 实测使用 semantic-3，HTTP 200，接受 1 项，拒绝 0 项，Hybrid 评分 84.93，证据覆盖率 55%。见[后端报告](development/phase-5b-backend.md)。

**Phase 4 已通过 SQLite 集成验收。** 后端及前端合计 697 项测试通过。真实 API 和 Chrome 已验证两个普通用户与管理员的数据隔离、备注保护、面试时间和统计。可在已迁移的 SQLite 环境开发 Phase 5。生产部署仍需验证 PostgreSQL、生产规模查询及长期调度。见[验收报告](development/phase-4-acceptance.md)。

- 经批准备份并升级开发库至 `20261215012321_AddPersonalJobs`（第 10 个迁移）。原有行逐项一致，新增四张空表。启动后仅初始化 Admin 和 User 角色，用户仍为 0，完整性和外键检查通过。备份为 `App_Data/backups/phase4-20261215-pre.db`。

- Phase 2 验收时，开发库 `backend/JobPilot.API/App_Data/jobpilot.db` 从 6 个迁移升级至 9 个。依次应用 `20261214072934_AddListingLifecycleEvidence`、`20261214105828_AddSalaryEvidence`、`20261214124353_AddApplicationUrls`。升级前备份在同目录 `backups/phase2-20261215-pre.db`，不含本次线上采集。升级前后原列逐行哈希一致。用户、邀请、档案各 0 条，职位 110、来源记录 179、运行 10 条。升级后新证据字段均为空。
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
| Phase 2C | 认证前端：登录、邀请注册、会话恢复 | ✅ | [认证前端交接](api/phase-2-authentication-frontend-contract.md) |
| Phase 2D.2 | Admin 后台：邀请名额、列表、生成、撤销 | ✅ | [开发历史](development/development-history.md) |
| Phase 2D.3 | 后端安全加固（首个 Admin 建立、Admin 恢复、登录限流）和前端对话框加固 | ✅（PostgreSQL 40001 处理 ⚠️） | [admin-operations](security/admin-operations.md) |
| Phase 2E.1 | Search Profile API（每个用户一份，`GET` / 全量 `PUT`） | ✅（PostgreSQL ⚠️） | [api-contract-guidelines](api/api-contract-guidelines.md) |
| Phase 2E.2 / 2E.3 | Search Profile 前端页面；后端数值校验与 409 规则 | ✅ | [phase-2e-search-profile-frontend](api/phase-2e-search-profile-frontend.md) |
| Phase 2F | 全局职位模型（Job / JobSource / JobSourceListing / DiscoveryRun）、标准化、保守跨来源去重 | ✅（PostgreSQL ⚠️） | [phase-2f-global-job-discovery](architecture/phase-2f-global-job-discovery.md) |
| SerpApi / DeepSeek（无阶段编号） | Google Jobs 发现渠道、来源归属、额度保护；DeepSeek Fetch 补全（已停用）；离线模板引擎 | ✅ | [设计](architecture/serpapi-google-jobs-and-deepseek-enrichment.md)、[报告](development/serpapi-google-jobs-deepseek-report.md) |
| Phase 2G | Hiredly、Ricebowl / MauKerja 直接爬虫；转贴网站过滤；12:00 / 18:00 调度器（默认关闭） | ✅（MYFutureJobs ❌；调度器长期运行 ⚠️） | [设计](architecture/phase-2g-direct-sources-and-scheduler.md)、[报告](development/phase-2g-direct-sources-report.md) |
| Phase 3B | 登录后共享职位列表、详情、筛选选项 | ✅ | [前端交接](api/phase-3-job-explorer-contract.md) · [查询设计](architecture/phase-3-job-explorer.md) |
| Phase 3C | Job Explorer 前端：`/jobs` 搜索、快速及全部筛选、筛选标签、排序、分页、详情面板、手机单栏 | ✅（已对真实 API 手动验证，使用开发库副本） | [前端说明](api/phase-3c-job-explorer-frontend.md) |
| Phase 3D | SQLite 副本、真实接口、Chrome 三种宽度、回归测试 | ✅ | [验收报告与截图](development/phase-3-acceptance.md) |
| Phase 4B | 收藏、忽略、私人备注、申请及历史、多轮面试、个人列表和统计、职位浏览集成 | ✅ 后端 | [前端合约](api/phase-4-personal-job-management-contract.md) · [架构](architecture/phase-4-personal-job-management.md) |
| Phase 4C | `/my-jobs` 统计、视图、筛选和记录面板（申请状态及历史、备注、多轮面试）；Job Explorer 收藏、忽略、显示已忽略职位、标记申请 | ✅（临时 SQLite 副本上对真实接口验证；PostgreSQL ⚠️） | [前端说明](api/phase-4c-personal-job-management-frontend.md) |
| Phase 4D | 个人职位管理集成验收 | ✅ SQLite，开发库已升级 | [验收报告](development/phase-4-acceptance.md) |
| Phase 5B | 个人匹配后端、混合评分、预算、缓存、后台任务 | ✅ 离线和单职位实时验证 | [接口合约](api/phase-5-personal-matching-contract.md) |
| Phase 5C | 推荐页面：匹配进度、取消与冷却、分数和覆盖率、评分明细、筛选分页、个人操作 | ✅（临时 SQLite 副本上对真实接口验证 RuleOnly；Hybrid 仅模拟；PostgreSQL ⚠️） | [前端说明](api/phase-5c-personal-matching-frontend.md) |
| Phase 5D | 匹配集成、实时批次、开发库升级 | ✅ SQLite | [验收](development/phase-5-acceptance.md) |
| Phase 6B | 通勤后端 | ✅ 实测通过，开发库已升级 | [接口](api/phase-6-commute-intelligence-contract.md) |
| Phase 6C | 通勤前端：设置页、按需计算、进度与取消、共用通勤信息、路线预览（停用） | ✅ 实时估算和地图已在 6D 验证 | [前端说明](api/phase-6c-commute-intelligence-frontend.md) |
| Phase 6D（前端接入） | 路线预览接入后端、可用性开关、取消与失效、地图生命周期 | ✅ 实时联调通过 | [前端说明](api/phase-6d-route-preview-frontend.md) |
| Phase 6D 实测 | 通勤、地图与开发库升级 | ✅ SQLite | [验收](development/phase-6-acceptance.md) |
| Phase 7D | 公司情报联调 | 离线及开发库通过，实时研究延期 | [验收](development/phase-7-acceptance.md) |
| Phase 7B | 公司情报后端 | 离线实现，实测待授权 | [接口说明](api/phase-7-company-intelligence-contract.md) |
| Phase 8B | 每日摘要后端 | 离线通过 | [后端报告](development/phase-8b-backend.md) |
| Phase 8C | 每日摘要前端 | 离线及临时库浏览器验证通过 | [前端说明](api/phase-8c-daily-digest-frontend.md) |
| Phase 8D | 每日摘要联调 | SQLite 开发验收完成 | [验收报告](development/phase-8-acceptance.md) |
| Phase 9B | PostgreSQL 与生产准备 | 本地通过，云端待验证 | [部署指南](deployment/monsterasp-deployment-guide.md) |
| Phase 9C | Visual Studio 发布准备 | 本机验证通过，云端未执行 | [操作指南](deployment/monsterasp-deployment-guide.md) |
| 后续 | 云端部署及验收 | 未执行 | [产品提案 §8](product/jobpilot-product-technical-proposal.md#8-development-phases) |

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

**网页功能**：邀请注册、登录 / 登出、Admin 邀请管理后台（`/admin`）、个人 Search Profile（`/search-profile`）、共享职位浏览 Job Explorer（`/jobs`，`/jobs?job=<id>` 直接打开职位）、个人职位管理 My Jobs（`/my-jobs`：收藏、忽略、备注、申请进度、面试）。My Jobs 需要已应用 AddPersonalJobs 的数据库。 推荐页 `/recommendations` 需要 AddPersonalMatching。通勤设置 `/commute-settings` 和通勤计算需要 AddCommuteIntelligence。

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
| PostgreSQL migration 执行和运行时（含序列化冲突 SQLSTATE 40001 处理） | 本地通过，已修复邀请并发冲突。云端代理及其他序列化冲突仍需验证 |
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

1. **Phase 5 已验收**。其他环境仍需手动应用各自的迁移。
2. **部署前**：本地 PostgreSQL 运行时已验证，云端待验证，生产环境密钥限制、额度和隐私配置需单独验收。公司研究尚无获准来源，实时研究保持关闭。
3. **Phase 2H（拟定）**：浏览器扩展，从用户自己的浏览器收录 JobStreet 职位，复用 `jobstreet.list.v1` 模板。
4. **其他**：对齐 EF 工具版本和 Node 版本；保留跨站详情复用、ATS 覆盖和历史数据限制的待办；生产前验证 PostgreSQL 迁移、登录、邀请、档案、职位证据、事务回滚、并发和序列化失败处理，并验证长期调度。

## 8. 运维须知

使用个人匹配前须显式应用对应提供程序的 AddPersonalMatching。启动时不自动迁移。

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

执行前先停止 API，并备份 `jobpilot.db`、`-wal` 和 `-shm`。PostgreSQL 用 `backend/JobPilot.Migrations.PostgreSql` 加 `--provider PostgreSQL`。本地验证与首次云端初始化的记录见 [Phase 9C](development/phase-9c-preparation.md)。

**调度器**：总开关 `Discovery:Scheduler:Enabled`（默认 `false`），每个来源一个开关 `Discovery:Scheduler:Sources[].Enabled`。一个来源要真正执行，还必须在数据库里启用（`--discovery-source --code <code> --enable`）。Google Jobs 另需开启 `Discovery:GoogleJobs:Enabled`。完成[调度升级](deployment/monsterasp-deployment-guide.md#discovery-and-digest-smoke-test)后，启动时只补跑容差内最近且尚未领取的时段，默认容差为 10 分钟。

**绝对不能提交的文件**：
- `*.db`、`*.db-wal`、`*.db-shm`、`App_Data/`
- `secrets.json`、`.env*`（`.env.example` 除外）、`*.pfx`、`*.key`
- `probe-samples/` 里另存的网页（含个人 email 和登录状态）
- `probe-output/` 的原始响应（HTML、sitemap、JS、页面 JSON）
- `bin/`、`obj/`、`backend/.tools/`、`node_modules/`

这些规则都在 [`.gitignore`](../.gitignore) 里。

### Node certificate setup

On Windows, trust the ASP.NET development certificate with `dotnet dev-certs https --trust`. Node 24.8.0 returned proxy errors (502) here with `--use-system-ca`, including when combined with an extra PEM. The following uses only the public certificate as an extra CA for this PowerShell session. Start the API first. Use a fresh PowerShell 7 terminal in `frontend` without `--use-system-ca` or custom CA settings. The API must be serving the matching certificate at https://localhost:7241.

```powershell
dotnet dev-certs https --check --verbose
# Enter the valid development certificate thumbprint shown above.
$thumb = Read-Host 'Development certificate thumbprint'
$cert = Get-Item -LiteralPath "Cert:\CurrentUser\My\$thumb" -ErrorAction Stop
if ($cert.Subject -ne 'CN=localhost' -or !(Test-Path -LiteralPath "Cert:\CurrentUser\Root\$thumb")) { throw 'Check localhost certificate trust' }
$pem = Join-Path $env:TEMP "jobpilot-$([guid]::NewGuid()).pem"
try {
    $cert.ExportCertificatePem() | Set-Content -LiteralPath $pem -Encoding ascii
    $env:NODE_EXTRA_CA_CERTS = $pem
    node -e "fetch('https://localhost:7241/api/v1/health').then(r=>{if(!r.ok)process.exitCode=1})"
    if ($LASTEXITCODE) { throw 'Check the API and certificate' }
    npm run dev
} finally {
    Remove-Item Env:NODE_EXTRA_CA_CERTS -ErrorAction SilentlyContinue
    Remove-Item -LiteralPath $pem -ErrorAction SilentlyContinue
}
```
