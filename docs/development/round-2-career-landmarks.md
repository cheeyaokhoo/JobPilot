# JobPilot Round 2 · Matching V2 和公共地标实施记录

## Bug Tracker

|工单|状态|剩余验证|
|---|---|---|
|BUG-017|职业准入已实施。三个内容岗位在离线样本中全部排除|线上新报告抽样复核误报和漏报|
|BUG-014|公共地标缺名可按条件补验|真实车站是否返回同一 ID、精度、名称及地区仍未知|
|BUG-008|保留住宅拒绝策略|脱敏比较邮编与区域组件，不从地标案例推断住宅缺陷|
|BUG-004、007、011|保持现有调度、实例标识及诊断|对照托管事件，IIS idle 仍是假设|
|BUG-005、009|保留 Google ID 和工作地址修复|观察自然增量覆盖，不回填|
|BUG-010、012、013、015、016|保留前轮验证、切换和日志修复|发布后确认策略版本 3 和脱敏字段|

[原始审计和基线](round-2-remediation.md) · [只读 SQL](../deployment/round-2-readonly.sql)

## C · 职业准入和综合评分

CareerPolicy 使用当前用户档案的 Include 方向，按规范化短语和词边界匹配职位标题，处理资历修饰词、连字符和职业别名。没有方向、仅有技能或泛称而无可用方向时保守处理。多个目标任选有证据的方向。缺描述仍允许明确对应的标题，未知技能与经验不计入覆盖。Explorer 保留原有浏览和个人状态过滤。

- Relevant 才能获得最终分数。明确标题、已支持的同族职位、具备实际开发职责的相邻技术岗位可通过。
- Uncertain 没有默认等级。存在独立职责证据的模糊或相邻职位可在原有短名单、预算和输入过滤下进一步评估。本次选用已校验的 RoleMatch ≥ 80 作为补证条件。单独出现职业词或工具名不能满足这个条件。无 AI、超时、余额不足或未进入短名单时保持未决。
- Irrelevant 不进新 AI 请求，不给最终分、排名或等级。保留维度便于诊断，AI 高分不能推翻否决。
- Match Score 是已知维度的加权平均，权重依次 25/30/15/10/10/5/5。明确规则准入的职位按职业匹配 100 计，语义补证保留规则维度再按原 40/60 混合。Evidence Coverage 为已知权重之和除以 100，包含明确不符合项，与推荐准确率、概率无关。Career Relevance 单独决定资格，不增加公开响应字段。
- 新职位、历史补充池、手动推荐和发布复核使用同一准入。排除本人最近 30 天窗口内已发布职位，第 30 天重新可选。补充池没有新增年龄上限。先新后旧，各组按原 Ranking 排序，最多 20，可为空。
- 评分版本和语义键加入 CareerPolicy.Version，旧手动结果不再直接返回，需正常重新匹配。旧语义不能命中新键。草稿增加内部版本，旧草稿按原顺序复查仍有效的候选，仅用当前规则，无额外付费调用。不会重选草稿外的候选。已发布 SnapshotJson 不变。

### 确定性对照

MatchingPolicyTests.CareerComparison 使用软件工程目标、C#、Ipoh、Hybrid、FullTime、3 年经验、不设薪资，要求 2 年，覆盖 85%。沿用其他维度实际结果，重算原 Role 维度得到旧分，四舍五入显示。以下入选指有空位且满足其余资格。横线表示无最终分。生产原三条快照未读取。

|标题或场景|旧分|V2 分|职业判断与结果|
|---|---:|---:|---|
|Software Engineer，Build APIs|100|100|Relevant，入选|
|Backend Developer|71|100|Relevant，入选|
|.NET Developer|53|82|Relevant，入选。C# 未覆盖全部 .NET 技能证据|
|Full Stack Developer|71|100|Relevant，入选|
|Junior Software Developer|71|100|Relevant，入选|
|DevOps Engineer，Build APIs|71|100|Relevant，入选|
|QA Automation Engineer，编写自动化测试脚本|71|100|Relevant，入选|
|QA Automation Engineer，仅维护测试套件|71|—|Uncertain，无 AI 或 RoleMatch 50 不入选|
|同上，仅补充模拟 RoleMatch 90|规则 71|86|补证后 Relevant，可入选|
|Content Producer，采访软件工程师|88|—|Irrelevant，排除|
|Video Production Assistant，同上|88|—|Irrelevant，排除|
|Digital Content Producer，同上|88|—|Irrelevant，排除|
|Account Executive，管理客户|71|—|Irrelevant，排除|
|Software Engineer，实际剪辑视频|100|—|Irrelevant，排除|

补充样本 MultipleCareersOwnerIsolationAndMissingFields 使用相同工作偏好，恢复可靠且符合的薪资，缺描述、无经验要求。下表为维度按公式折算。Staff Nurse 的已知权重 65，未设方向时只有 40。

|同一职位与用户条件|旧分|V2 分|决定|
|---|---:|---:|---|
|Staff Nurse，软件方向|62|—|Irrelevant，排除|
|Staff Nurse，软件和 Registered Nurse|62|100|Relevant，入选|
|Staff Nurse，仅 Registered Nurse，无技能|62|100|Relevant，入选|
|Staff Nurse，无方向|100|—|Uncertain，原本覆盖也不足，排除|
|Senior Architect，Architect 目标|100|100|Relevant，入选|
|Specialist，无描述，软件方向|62|—|Uncertain，排除|

**局限**：目前只内置有限英文职业族和动作短语，其他行业依赖标题短语。宽泛关键词、细分技术栈、否定语境、多语言或混合职责仍可能误判。同族如前后端会被视为相关，且职业满分可能拉高排名。阈值和别名尚未经线上标注校准。建议上线后按职业分组抽查误报、漏报、空报及平均条数，再决定是否调整。没有训练模型或改变权重。

## D · 公共地标和预算

选择 Geocoding 优先。现有一次成功就结束，可保留唯一性、非 PartialMatch、国家、地区及精度检查。Places 优先通常需 Search 和 Details，且这两步无法代替原精度检查。仅允许明确 Landmark、缺少支持名称、唯一有效马来西亚公开地标、所有地区匹配、ROOFTOP 或 GEOMETRIC_CENTER、可用 ID 时补验。Search 必须唯一、无下一页、ID 相同。Details 再验证 ID、公开类型、名称、国家和全部行政区限定。城市、政治区域、错误名称、多个候选、ID 不一致均不自动确认。地址及办公场所不进入此补验分支。

|单次起点验证|Geocode|Search|Details|最多请求|
|---|---:|---:|---:|---:|
|入口拦截、Geocode 预算不足|0|0|0|0|
|直接通过、无结果、部分匹配、名称矛盾、地区失败或 Search 无额度|1|0|0|1|
|Search 超时、限流、无候选、多候选、不同 ID 或 Details 无额度|1|1|0|2|
|同 ID 进入详情，成功或拒绝|1|1|1|3|

每次派发前分别预扣 1 单位，最坏共 3 单位，每项按 MYT 全局每天 30 单位，与其他路径共享。额度未被其他工作使用时最多 30 次完整三步验证。无自动重试。费用上界按一次 Geocoding、一次 Text Search 和一次带 displayName 的 Details 对应计费项合计，未核实账号价格。验证本身不调用 Routes。路线任务再次解析已保存地标时也可能产生同样成本，另计工作地及路线。未增加跨请求缓存。PlacesAttempted 表示进入补验，实际扣费以账本及提供商为准。模拟地名和行政区为测试数据，不证明真实车站会通过。带 Cheras 的地理冲突不会被补验绕过。

## 验证记录

|项目|结果|
|---|---|
|基线|后端 704 通过，前端 497 通过|
|回归起点|旧实现 16 项新增或修改用例中 14 项失败，证明旧评分和缺名路径问题。首次定向构建与基线进程争用文件，基线结束后重试成功|
|最终 .NET Release|测试项目及所引用的 API 等构建 0 警告、0 错误。全套 736 通过，0 跳过|
|最终前端|22 文件 497 通过。tsc 和 Vite 构建通过，主包 545.49 kB 有体积提示|
|Digest|新池 3 + 补充池 2，仅发布 5 条，重复 Tick 仍一份。旧草稿模拟分数被重算，历史快照不变。既有跨用户、日期边界、预算和回退测试通过|
|地标|16 个模拟场景，覆盖直接成功、缺名车站和商场、错误地区/国家/名称/两个阶段 ID、城市、零候选、多候选、部分匹配、超时、限流和本地 Search 额度耗尽|
|PostgreSQL|临时回环 17.12，使用 phase-9c-postgresql.sql、discovery-schedule-slots.sql、workplace-evidence.sql 建模板后按测试克隆。26 项通过，包括 3 项 Digest、16 项地标、4 项 GoogleIdentity 和 3 项 WorkplaceRediscovery。已停服并删除本次临时集群。没有连接线上|
|开发库|测试前后 immutable 只读检查一致。主库 2113536 字节，SHA-256 855be8abc68ac88bb44a40da1c2f514abfe6dbba150db7e5b125b5da7e39f10a。WAL 0 字节。SHM 32768 字节，SHA-256 fd4c9fda9cd3f9ae7c962b0ddf37232294d55580e1aa165aa06129b8549389eb。integrity_check ok，foreign_key_check 0|

## 本次文件清单

工作区已有未提交改动，本清单只列本轮触及文件。模拟时间、冷却和预算测试的职业标题改为明确符合目标的测试数据，保留原条数、去重和用户隔离断言，另测不合格职位。

- backend/JobPilot.Application/Matching/{CareerPolicy,MatchingPolicy}.cs
- backend/JobPilot.Infrastructure/Matching/{MatchingStore,DigestMatching,SemanticInput}.cs
- backend/JobPilot.Infrastructure/Commute/{GoogleMaps,ValidationDiagnostics}.cs
- backend/JobPilot.Infrastructure/RuntimeIdentity.cs
- backend/JobPilot.Tests/{MatchingPolicyTests,MatchingAcceptanceTests,MatchingIntegrationTests,DigestTests,DigestSimulationTests,CommuteIntegrationTests}.cs
- docs/architecture/{phase-5-personal-matching,phase-6-commute-intelligence,phase-8-daily-digest}.md
- docs/development/{round-2-remediation,round-2-career-landmarks}.md

## 部署与回滚（Owner 审核后）

1. 无新迁移、公开合约、依赖或配置项。保留现有开关、预算、密钥和持久化目录。确认现有 Google 凭据已有 Places Search/Details 权限及额度，本次没有自动启用服务。ValidationPolicyVersion 升至 3，调度策略不变。
2. 核对本轮和先前未提交文件的依赖，特别是新增 CareerPolicy 和既有未跟踪的 RuntimeIdentity、ValidationDiagnostics。保存上一版包、配置与发布前只读统计。避免准备中和运行中任务、发现时槽及其 10 分钟恢复窗口。按 [部署指南](../deployment/monsterasp-deployment-guide.md) 发布单实例后端。前端无代码变化。
3. 若出现错误地标确认、异常扣费、跨用户结果、持续空报或服务异常，停止人工验证，保留脱敏证据，恢复上一版后端包和配置。回滚会恢复旧评分行为，旧缓存可能重新可见。不要删领取行、清缓存表、回退既有迁移或重写已发布快照。

## Production Smoke Test Checklist

- [ ] 核对构建、实例、ValidationPolicyVersion=3、原时区和 12:00/18:00、恢复窗口及服务开关。绝不记录密钥、住宅、坐标、地点 ID、原始响应。
- [ ] 先用已有历史 Digest 比较快照不变。旧版手动推荐失效后，通过正常获授权的下一次匹配核实新结果，避免为测试反复付费。
- [ ] 抽样软件、护理及多方向账号。确认内容岗位只在适当方向入选，Explorer 仍能浏览。检查不足 20、补充池、AI 不可用及另一账号的独立结果。
- [ ] 另获真实调用授权后再测 KL Sentral、MRT Taman Connaught、具名商场及同名异区。比较事件 6810、PlacesAttempted、服务账本和实际请求数。验证带冲突区域、住宅 PartialMatch、城市中心、粗略办公地址均继续拒绝。
- [ ] 至少两个工作日不主动预热。事后对齐 07:45、08:00、12:00、18:00 附近的实例启动和停止时间、池回收事件、托管维护、时槽领取与 Digest 发布。区分进程未运行、资格不足、预算耗尽与任务失败。实例变化本身不能证明 IIS Idle Timeout。
- [ ] 观察正常 Google 与直接来源批次的错误、重复、地址覆盖。无强制重抓、历史回填、额外调度或外部保活。
