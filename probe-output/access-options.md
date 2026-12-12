# 抓取替代路线决策简报（2026-12-09）

> 目的：在 JobStreet / Indeed 的 Probe 被 Cloudflare 403 挡住之后，给出可选的数据获取路线、各自对现有架构的影响，以及需要用户提供什么。本文只是决策材料，不是已确认的架构决定。

## 一、已经确认的事实

- 从本机用普通 `HttpClient`（含与生产一致的 .NET 10）访问 `my.jobstreet.com` 和 `malaysia.indeed.com`，列表页一律 **HTTP 403 Cloudflare 托管验证**（`Cf-Mitigated: challenge`），从未返回职位 HTML。
- 因此**无法**判断职位数据在服务端 HTML、`application/ld+json` 还是内嵌 JSON，也无法确定字段选择器与分页规则。详见 [jobstreet/probe-report.md](jobstreet/probe-report.md) 与 [indeed/probe-report.md](indeed/probe-report.md)。
- 任务规则：不得使用代理轮换、stealth/指纹伪装、验证码破解、Cookie 注入、Playwright/Selenium；被挡就停止并如实报告。正式抓取逻辑必须复用 Phase 2F 的 adapter / `Job` / `JobSourceListing` / `DiscoveryRun` 架构。
- 生产抓取器被要求使用 `IHttpClientFactory`；这条约束与"改用第三方 Fetch / 商业数据 API"冲突，需要用户明确取舍。

## 二、可选路线

| # | 路线 | 是否官方/合规 | 与现有架构的契合度 | 现在缺什么 |
|---|---|---|---|---|
| A | **SEEK API**（JobStreet 的官方开发者接口） | 官方，但**需要 SEEK 审核批准** | 低：公开文档的用例是招聘方发布/管理职位、申请表导出、Apply with SEEK 等；没有看到面向求职者的公开职位搜索接口。适合"同步招聘广告"，不适合 JobPilot 的只读职位发现 | SEEK 合作方资质与 API 权限；确认是否有可用的职位读取接口 |
| B | **Indeed 官方 Partner API** | 官方，仅限合作方凭据 | 低：旧的 Publisher 职位搜索 API 已退役；现文档站点对非合作方直接 403（我们访问 `docs.indeed.com` 也被 Cloudflare 403）。现有 Partner API 面向发布职位/申请处理 | Indeed 合作方账号与凭据；确认是否有职位读取权限 |
| C | **Google Cloud Talent Solution（常被称作 "Google Jobs API"）** | 官方 | 低：它是对**你自己上传的职位库**做搜索，不是读取 Google 职位索引的公开数据源 | Google Cloud 项目与职位数据来源；仍需要先拿到职位数据 |
| D | **商业数据服务 / 第三方抓取 API**（如 Apify 的 SEEK/JobStreet actor、Scavio 等） | 第三方，付费，受各服务条款约束 | 中：拿到的是结构化 JSON，可映射到 `RawJobListing`；但引入外部服务与费用，且是否被允许需用户判断 | 用户选型、账号、预算、数据处理与条款确认 |
| E | **DeepSeek Fetch / harness fetch 作为传输** | 取决于用户实际拥有的能力与授权 | 中低：JobStreet 通过 harness fetch 返回过 200，Indeed 仍是 403；但这种方式绕开了 `IHttpClientFactory` 设计，也绕开了我们自己的限速/机器人规则，需要重新定义礼貌抓取边界 | 用户明确批准该传输；确认其限速、缓存、错误语义、可编程接口 |
| F | **离线 fixtures**：用户从普通浏览器导出列表页 + 3–5 个详情页 HTML | 用户自己的浏览器会话，不触碰站点 | **高**：可以完全按原任务实现"Probe → 模板 → TemplateDrivenExtractor → fixture 测试"，只是不产生真实定时抓取 | 每个来源 1–2 个列表页 + 3–5 个详情页的"网页另存为（完整 HTML）"文件 |
| G | **换网络/换部署环境重试** | 合规但不可预期 | 中：Cloudflare 托管验证主要按客户端 TLS/浏览器特征判定，换 IP 不一定解除；JobStreet 的 harness 200 说明可能有别的网络路径 | 一个能正常访问目标站的环境；仍需遵守低频礼貌规则 |

## 三、推荐

1. **最贴合本任务、风险最低：F（离线 fixtures）**。你把页面存下来，我按原计划实现版本化模板、`TemplateDrivenExtractor`、健康检查、关键字与迁移、fixture 测试，以及"将来拿到访问渠道即可直连"的 adapter 接线。这样不伪造数据、不绕过 Cloudflare，也保留现有架构。
2. **若你有官方合作渠道：A / B / D**。需要先确认是否真的提供"职位读取"，否则做出来也不是 JobPilot 需要的只读发现能力。
3. **C 需要先解决数据来源**：Talent Solution 只做自有职位库检索，不能替代职位采集。
4. **E 需要你明确批准并接受偏离 `IHttpClientFactory` 与现有礼貌抓取约束**；在批准前我不会使用。

## 四、需要你提供的最小输入

- 选 F：每个来源 1–2 个列表页 + 3–5 个详情页的完整 HTML（浏览器"另存为 → 网页，完整"），放到例如 `probe-samples/jobstreet/`、`probe-samples/indeed/` 下即可。
- 选 A/B/D/E：对应的账号/凭据/服务说明，以及对条款和费用的确认。
- 选 C：你的职位数据来源与 Google Cloud 项目信息。

## 五、参考链接

- SEEK 官方开发者站（需审批）：<https://developer.seek.com/>、<https://developer.seek.com/introduction>
- Google Cloud Talent Solution API 文档（自有职位库搜索）：<https://docs.cloud.google.com/talent-solution/job-search/v3/docs/reference/rest>
- Indeed 官方合作方文档：<https://docs.indeed.com/>（本机访问同样被 Cloudflare 403）
- 第三方资料（仅作背景，未独立验证）：
  - SEEK/JobStreet 第三方抓取 API：<https://apify.com/subimpact/seek-jobstreet-jobs-api>
  - Indeed Publisher API 退役的第三方说明：<https://scavio.dev/blog/is-the-indeed-api-still-available>
