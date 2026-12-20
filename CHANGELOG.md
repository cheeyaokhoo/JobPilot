# Changelog

按时间倒序记录主要变更。现况见 [README](README.md#current-status)，阶段验收见[开发历史](docs/development/development-history.md)。

## Unreleased — 首次部署与冒烟测试

负责人报告首次上传和 PostgreSQL 初始化完成，IIS 启动在证书导入时返回 500.30。新增明确的加密 PEM 加载选项并通过本地专项验证。托管环境复测、冒烟验收和稳定版发布仍待完成。[Phase 9C 证据](docs/development/phase-9c-preparation.md)

## 2026-12-19 — Phase 9C Visual Studio 发布准备

JobPilot.API 发布时自动构建并包含 React，PowerShell 复用同一流程。密钥默认存放在站点根目录旁的 private/keys，保留证书加密。修正 PostgreSQL 公司初始化 SQL 的两处语句终止符，验证 13 项幂等迁移、重复执行及中断续跑。未连接云端。[部署指南](docs/deployment/monsterasp-deployment-guide.md)

## 2026-12-18 — Phase 9B PostgreSQL 与生产准备

首次部署已确认采用 Option A，保留本地 SQLite 历史数据，不导入云端。新增本地 PostgreSQL 集成测试和同源 IIS 发布流程。修复邀请并发、非 UTC 时间写入与公司报告读取一致性问题。生产环境显式要求 PostgreSQL、主机名和受保护的持久化密钥目录。后端 637 项、前端 493 项、单独 PostgreSQL 131 项通过。已验证本地 HTTPS 与重启解密。未部署云端，未启动 Phase 9C。[验证报告](docs/development/phase-9b-production-readiness.md)。

## 2026-12-17 — Phase 8 — COMPLETE: SQLite Development Acceptance

已备份并独立验证 SQLite 开发库，应用唯一获批的 AddDailyDigest 迁移。34 张历史业务表内容不变，新增四张空表。API 启动及五个摘要操作的匿名访问检查通过。沿用 1,130 项通过的回归结果。调度仍关闭，生产部署待 Phase 9 验证。[验收记录](docs/development/phase-8-acceptance.md)

## 2026-12-17 — Phase 8D 每日摘要联调

等待页根据服务端 nextCheckSeconds 自动复查，退出后清除私人返回地址，保留未登录深链接。删除未使用的 HomePage。新增跨用户、跨周末调度和恢复验证，补充申请状态更正与账号切换测试。后端 637 项、前端 493 项通过。实际开发库未迁移。[离线验收与迁移申请](docs/development/phase-8-acceptance.md)。

## 2026-12-17 — Phase 8C 每日摘要前端

新增 `/daily-digest` 页面，并设为登录后的默认页；导航新增“每日摘要”，原占位首页不再挂载路由。页面包括首次开启说明、开关（固定时间仅作说明）、全部服务端状态、仅在准备中时轮询、待审阅/全部视图、评分快照与当前职位分开显示、往期摘要分页，以及按需计算摘要通勤（`mode: "Digest"`）。公司页可返回每日摘要，搜索档案页可返回原摘要地址。复用推荐页的评分与分析组件。新增 47 项测试，前端共 492 项通过，构建和 npm audit 通过。已在临时 SQLite 副本上用真实接口完成浏览器验证，修复未知状态被当成已关闭、无链接时的申请提示、打开往期摘要时的滚动位置和公司页返回四个问题。开发库未改动，未调用付费服务。见[前端说明](docs/api/phase-8c-daily-digest-frontend.md)。

## 2026-12-17 — Phase 8B 每日摘要后端

新增个人开关、工作日准备与发布、按用户去重、历史评分快照、实时审阅进度和手动通勤。复用匹配预算与缓存。635 项后端测试通过。仅升级临时库，开发库仍为 Phase 7，调度默认关闭。见[后端报告](docs/development/phase-8b-backend.md)。

## 2026-12-17 — Phase 7D 离线验收

新增临时库路径保护、含商号的雇主关联、公司身份状态与研究不可用原因。隔离浏览器联调及数据库副本升级通过。后端 618、前端 445 项通过。授权 B 已完成开发库备份、迁移及启动验证。29 张历史表指纹一致，130 个职位关联 89 家公司，219 条来源记录保留。Phase 7 离线 SQLite 开发验收完成，实时研究仍关闭。见[验收报告](docs/development/phase-7-acceptance.md)。

## 2026-12-17 — Phase 7C 公司情报前端

新增公司情报页、三处职位详情入口和公司职位分页。结论保留类型标签，来源引用可用键盘访问，外部链接仅限 https，研究内容一律按纯文本显示。研究仅由点击启动，轮询不重叠，离开页面不取消，取消按钮仅对发起者显示，刷新失败时保留原报告，不显示百分比进度。测试环境不再读取本地地图密钥（修复两项受 `.env.local` 影响的测试）。新增 47 项测试，前端共 444 项通过，构建和 npm audit 通过。已在临时 SQLite 副本上用真实接口完成浏览器验证，并修复登出后标签页标题残留公司名的问题。开发库哈希不变。未调用 DeepSeek，后端未改动。见[前端说明](docs/api/phase-7c-company-intelligence-frontend.md)。

## 2026-12-17 — Phase 7B 公司情报后端

新增保守公司关联、受控研究、来源与证据校验、共享报告、取消与缓存、五个认证接口和双数据库迁移。615 项后端测试通过。研究默认关闭，来源授权、实时验证与开发库升级待处理。见[验收报告](docs/development/phase-7b-backend.md)。

## 2026-12-16 — Phase 6D 复测通过

矩阵两项、真实估算、路线预览、地图加载、动画重播、资源清理和焦点恢复均通过。已备份并应用第 12 个迁移 AddCommuteIntelligence，原 24 张业务表指纹一致。后端 602、前端 397 项通过。生产部署仍需 PostgreSQL 运行时与环境验收。见[最终报告](docs/development/phase-6-acceptance.md)。

## 2026-12-16 — Phase 6D 综合验收（部分通过）

真实通勤估算、路线编码和预览接口通过。矩阵请求返回 404，地图提示 InvalidKey。已修正矩阵路径和关闭预览后的焦点恢复，离线回归通过，未重复付费调用。后端 602、前端 397 项通过。开发库未迁移。新增分层测试规则。见[验收报告](docs/development/phase-6-acceptance.md)。

## 2026-12-16 — Phase 6D 前端路线预览接入

路线预览改用后端 `route-preview` 接口：校验返回职位、状态、估算和路线编码，所有错误标题与结果状态均有说明，路线无效时保留文字估算，不使用合成路线代替。请求由点击发起（严格模式下也只一次），预览期间占用页面唯一的通勤操作；关闭、离开页面或设置变更时丢弃结果并请求取消已受理的运行。新增 `VITE_COMMUTE_ROUTE_PREVIEW_ENABLED` 开关，仅有浏览器密钥不会启用。设置页区分未保存、已保存未校验、已校验和位置已变更状态。修复对话框关闭时焦点可能无法回到按钮的问题。新增 42 项测试，前端共 396 项通过，构建和 npm audit 通过。未调用实时 Google 服务，后端未改动。见[前端说明](docs/api/phase-6d-route-preview-frontend.md)。

## 2026-12-16 — Phase 6B 单职位晨间路线预览

新增受身份验证和 CSRF 保护的路线预览 POST，默认关闭。仅当次响应返回精度 5 的路线编码。新增独立预览额度，保留原有总上限。后端 602 项通过，无数据库结构或前端改动。未调用实时服务。见[验收报告](docs/development/phase-6b-backend.md)。

## 2026-12-16 — Phase 6C 通勤前端

新增通勤设置页、推荐页批量计算（服务器前 20 个推荐）和三处详情中的单职位计算。显示进度、取消、部分结果、断线和中断状态，所有状态和原因码均译为易懂英文。估算只来自发起计算的 POST，仅存于页面内存，不进入浏览器存储或网址。路线预览（约 2 秒渐进动画、重播、减少动态效果）已实现但停用，等待后端路线接口。新增 61 项测试，前端共 354 项通过，构建和 npm audit 通过。临时 SQLite 副本上用真实接口验证，未调用 Google Maps、DeepSeek 或采集。开发库、后端和合约未改动。见[前端说明](docs/api/phase-6c-commute-intelligence-frontend.md)。

## 2026-12-16 — Phase 6B 矩阵验证

新增临时地点校验原因码，后端 588 项通过。两处商场均返回多个候选，未发送矩阵请求。累计 15 次请求，税前费用估算上限 0.098 美元。

## 2026-12-16 — Phase 6B 地点校验修正

区分门牌地址与地标，独立核对楼名和地区。实时单程驾车通过，第二个目的地未确认，未调用矩阵。累计 10 次请求，1 个路线元素。后端 585 项通过。

## 2026-12-16 — Phase 6B Google Maps 有限实测

在临时 SQLite 环境完成 5 次授权请求，HTTP 均为 200。KL Sentral 未满足屋顶级精度要求，Menara Maxis 名称未通过校验，Menara Kuala Lumpur 通过校验。未请求路线或矩阵。修复了城市名可能被当成楼名的问题，补充断开连接、刷新和结果生命周期测试及[前端交接说明](docs/api/phase-6-commute-intelligence-contract.md)。开发库与前端未变更。

## 2026-12-16 — Phase 6B 通勤后端离线验证

新增加密通勤起点、工作地点证据校验、工作日驾车路线和矩阵适配器、独立预算、取消和重启恢复。按确认后的方案，仅在发起计算的 POST 响应中返回距离和时长，不缓存路线，暂缓通勤排序和摘要复用。未更改匹配评分。后端 567 项测试通过。开发库未升级，未调用实时服务，未开始前端。见[后端报告](docs/development/phase-6b-backend.md)。

## 2026-12-15 — Phase 5D 个人匹配集成验收

SQLite 开发验收通过。后端 541 项、前端 293 项测试通过。一次 DeepSeek 请求返回 5 项有效结果，已在浏览器逐项核对。开发库备份后应用 AddPersonalMatching，原 22 张业务表内容一致。AI 和采集调度保持关闭。

修复档案保存和邀请码显示时的刷新保护时序，以及推荐页忽略提示。按路由拆分管理页和搜索档案页，入口 JS 从 522.52 降至 486.73 kB。PostgreSQL 运行时未验证，生产部署仍受阻。见[最终验收报告](docs/development/phase-5-acceptance.md)。

## 2026-12-15 — Phase 5C 回归修复：My Jobs 测试偶发失败

查明原因：备注的离开提示和申请状态草稿都在 React 被动效果（`useEffect`）中更新，比界面更新晚一个任务。测试或快速操作的用户可能在这个间隙内操作：页面已显示“Notes saved.”时刷新仍会提示；刚选的申请状态会被改回原值，导致不发送请求。后者是真实的应用竞态。

修复：备注提示改用 `useLayoutEffect`；申请状态草稿和两个关键词搜索框改为仅在来源值变化时于渲染中同步。新增 4 项回归测试，旧代码下每次都失败。前端共 291 项通过，连续 8 次完整运行和 8 次并发负载运行均无失败。未修改超时、重试或断言，未改动后端。见[前端说明](docs/api/phase-5c-personal-matching-frontend.md#regression-correction-intermittent-my-jobs-failures-2026-12-15)。

## 2026-12-15 — Phase 5C 个人匹配前端

新增 `/recommendations` 页面和导航链接：
- 匹配状态与进度：每 2.5 秒轮询且请求不重叠，离开页面不取消匹配；“已请求取消”与“已取消”分开显示；冷却、重复请求、队列已满和缺少档案均使用后端返回的结果，不自动重试。
- 推荐卡片与详情：分数、等级、证据覆盖率、分析方式，七项评分明细（证据不足不显示为 0），技能证据，安全的申请链接；AI 文本和职位描述一律以纯文本显示。
- 筛选（关键词、等级、最低分、分析方式）、分页和网址状态，全部由服务器处理。
- 收藏、忽略、标记申请沿用 Phase 4 接口；忽略或申请后的职位经服务器确认后移出列表。Search Profile 变更后提示结果已过期，不自动重新匹配。

新增 49 项测试，前端共 287 项通过，后端 528 项通过，类型检查和构建成功。在迁移到 AddPersonalMatching 的临时 SQLite 副本上，用真实接口和两个临时账户验证 RuleOnly 流程、数据隔离和三种宽度；验证中修复了两处显示问题。Hybrid 只用模拟数据测试，本阶段未调用 DeepSeek。开发库、后端和合约均未改动，PostgreSQL 未验证。见[前端说明](docs/api/phase-5c-personal-matching-frontend.md)。

## 2026-12-15 — Phase 5B 实时混合匹配验证通过

第三次获批的单职位 DeepSeek 验证成功。semantic-3 返回角色 82、技能 88、经验空值，后端 Hybrid 评分 84.93，覆盖率 55%。仅一次请求，无重试。见[验证报告](docs/development/phase-5b-backend.md)。

## 2026-12-15 — Phase 5B 空评分调查

更新评分提示，明确角色和技能独立评分、经验缺失及零分语义。校验完成原因和助手角色，更新语义缓存版本。528 项后端测试通过。未再次调用 DeepSeek，实时集成仍为部分验证。见[调查报告](docs/development/phase-5b-backend.md)。

## 2026-12-15 — Phase 5B 语义匹配可靠性修复

保留技术术语和岗位要求，修复 SQL Server 重复计分，优先条件按半权重计分。新增安全的逐字段校验诊断，更新缓存版本。后端 516 项测试通过。随后获批执行第二次 DeepSeek 单次实测，HTTP 200，角色及技能评分均为空（NoScore），规则回退成功，未重试。见[修复报告](docs/development/phase-5b-backend.md)。

## 2026-12-15 — Phase 5B 个人匹配后端

新增六个个人匹配接口、后台任务、七维规则评分、证据覆盖率、可选 DeepSeek 分析、持久化缓存和按马来西亚日历日计量的预算。AI 默认关闭。新增两个表及两套提供程序迁移。492 项后端测试通过。开发库未升级，未运行 PostgreSQL。随后获批进行一次 DeepSeek 实测，HTTP 200，返回项未通过校验，规则回退成功。见[验收记录](docs/development/phase-5b-backend.md)。

## 2026-12-15 — Phase 4D 个人职位管理验收

修复操作提示引起的卡片位移、页头导航丢失备注草稿、切换账户后的旧请求重试及小屏视图切换问题。补充生命周期、并发写入、旧库升级及前端回归测试。后端 459 项、前端 238 项通过。经批准备份并升级 SQLite 开发库，验证原有数据及 API 启动。PostgreSQL 运行时尚未验证。见[验收报告](docs/development/phase-4-acceptance.md)。

## 2026-12-15 — Phase 4C 个人职位管理前端

新增 `/my-jobs` 页面，包括：
- 统计卡片，以及全部、收藏、申请、面试、已忽略五个视图。
- 关键词与状态筛选、排序和分页，状态保存在网址里。
- 职位记录面板：申请状态及历史，改回“未申请”前需确认；私人备注以纯文本显示；多轮面试按本地时区录入，可改期、完成或取消。

Job Explorer 的卡片和详情可收藏、忽略、恢复和标记申请，“显示已忽略职位”对应 `includeIgnored=true`。

修改后显示内容重新从服务器加载，不做乐观更新；切换账户时清空个人状态。备注不写入浏览器存储。

新增 56 项测试，前端共 233 项通过，类型检查和构建成功。在迁移后的临时 SQLite 副本上用真实接口和两个临时账户完成浏览器流程和三种宽度检查；检查中修复了 390 px 宽度下 My Jobs 的横向溢出。开发库、后端和合约均未改动，PostgreSQL 未验证。见[前端说明](docs/api/phase-4c-personal-job-management-frontend.md)。

## 2026-12-15 — Phase 4B 个人职位管理后端

新增 14 个个人职位操作，支持收藏和忽略、独立备注、申请进度与历史、多轮面试、筛选分页和统计。职位浏览默认排除当前用户忽略的职位，可通过 includeIgnored=true 显示。新增 SQLite 和 PostgreSQL 的 AddPersonalJobs 迁移。临时 SQLite 库已验证升级、所有权隔离、并发及失败回滚。后端 457 项测试通过。开发库未升级，前端未改动，PostgreSQL 运行时未验证。见[接口合约](docs/api/phase-4-personal-job-management-contract.md)和[升级步骤](docs/architecture/phase-4-personal-job-management.md)。

## 2026-12-15 — Phase 3D Job Explorer 最终验收

修复非法职位标识与筛选接口路径冲突导致的空白页面，以及手机后退、前进后再次返回列表时滚动位置丢失。补充延迟响应、状态和薪资展示测试。记录 Windows 开发证书配置。后端 447 项、前端 177 项通过。SQLite 副本验收通过，可进入 Phase 4。见 [验收报告](docs/development/phase-3-acceptance.md)。

## 2026-12-15 — Phase 3C Job Explorer 前端

新增登录后 `/jobs` 页面：关键词与地点搜索（提交时才请求，`C#` 等安全编码）、快速筛选、全部筛选面板、筛选标签、排序、每页 20/50、分页、职位详情及申请链接。桌面双栏，手机单栏且返回保留筛选与滚动位置。全部状态在网址里，`/jobs?job=<id>` 可直接打开职位。处理 400、401、403、404、网络和 5xx 错误，无模拟数据。新增 34 项测试，前端共 162 项通过，构建成功。在开发库副本上对真实 API 手动验证，开发库未改动。未改后端或合约。见 [前端说明](docs/api/phase-3c-job-explorer-frontend.md)。

## 2026-12-15 — Phase 3B Job Explorer 后端

新增登录后只读职位列表、详情、筛选选项。共享职位独立于个人档案，按来源证据计算有效状态、薪资质量及申请资格。支持关键词、多条件筛选、六种排序及精确分页。新增 53 项测试，后端全部 447 项通过。未改前端、数据库结构或开发库。PostgreSQL 运行时待验证。见 [前端交接](docs/api/phase-3-job-explorer-contract.md)。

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
