# 框架契约与升级指南（源码模板）

> 本仓库以**源码模板**分发：下游 fork 源码、随业务改造。本文是契约地图——改哪些区域
> 会踩到机器保证、ABP 旁路事实有哪些、部署身份怎么配、fork 时通常改什么。
> 阅读顺序建议：先看 §1（保证测试清单）再看 §3（ABP 旁路），改造前过一遍 §5。

## 1. 机器保证测试清单（碰这些区域，先跑对应测试）

契约只存在于两类地方：测试（机器钉住）与本文（导航）。注释里的"必须有红测试兜底"
均指下表条目；改了对应区域而这些测试不红，说明改的不是你以为的地方。

| 测试 | 钉住的契约 | 破坏后果 |
|---|---|---|
| `FrontendContractSnapshotTests`（Application.Tests） | 前端消费的 DTO 形状/可空性 ↔ `web/src/abp` 手写镜像 | 契约漂移静默上线；改契约必须同提交刷新快照（`FRONTEND_CONTRACT_SNAPSHOT_UPDATE=1`）并同步镜像 |
| `PublicErrorContractSnapshotTests`（Host.Tests） | 组装后的公开错误码/kind/字段/HTTP 组合 ↔ `web/src/abp/customer/public-error-catalog.json` | 客户前端接受未批准码或内部映射；刷新用 `UPDATE_PUBLIC_ERROR_CONTRACT=1` |
| `AllEndpointsHaveAudienceTests` / `ErrorResponseProducerInventoryTests` | 受控 MVC 受众元数据、写出点清单 | 新 API 未分类或手写错误出口漏登记 |
| `AbpAdmin.ClientError.HttpPipeline.Tests` | 真实 HTTP 投影（含 `CLIENT_ERROR_TEST_ENVIRONMENT=Production`） | 客户响应泄漏 details/堆栈/原文；开发异常页落到受控入口 |
| `HostServiceGraphValidationTests` / `HostInitializationLogTests`（HttpApi.Host.Tests） | 容器建图阶段零拨号、初始化日志清单 | 测试环境/慢网下建图卡死或误报 |
| `RedisStartupPostureTests` | 首用 fail-fast、失败冷却、`AbortOnConnectFail` 强制、关停闩锁、姿态告警纯判定（含缺省=启用口径）、非法 `Redis:IsEnabled` 启动即败、生产模板三件套（backplane/Redis/Quartz） | 多实例静默退化（进程内锁/令牌互验失败/重复触发） |
| `DataProtectionServiceRegistrationTests` | 密钥环 Redis 仓储、键名格式（env + 部署判别键）、`SetApplicationName`、证书加密出口 | 跨环境/跨部署令牌互验漏洞；密钥静默退回明文 |
| `DistributedCacheKeyShapeTests` | ABP 10.6.1 键规范化输出（`c:{Name},k:{Prefix}{key}`、租户 `t:{id},` 包裹） | 监控守卫/扫描锚定静默失配（漏键或越界） |
| `MonitoringAppServiceTests` / `CacheMonitorScanPaginationTests` | 缓存键空间硬边界（c:/t: + 隔离前缀）、SCAN 分页协议（溢出缓冲/合成游标/熔断/后置过滤）、删除守卫 | 共享 Redis 上误删/误读其它应用数据；翻页丢键 |
| `TenantRegionStoreTests`（Domain.Tests） | 租户地域归属：ExtraProperties 持久化往返、未标注回落 DefaultRegion | 方案二按租户分区搬迁时丢失归属标记（租户落错机房） |
| `ModuleBoundaryContractTests`（Ordering.Tests） | 收款契约工程传递闭包无 EasyAbp/Nethereum/收款实现/EF 工程；订单工程直接引用只含契约+框架；两个模块 DbContext 的 `ConnectionStringName` 都是 `Default`（Default 才有共享事务，否则扣款+标支付静默分家） | 模块边界被悄悄击穿；共享事务静默消失 |
| `ModuleBoundaryContractTests`（Ordering.Tests，提现 M2 扩充待办） | Collection → `AbpAdmin.Ledger.Integration.Contracts` 是新增合法引用（提现/充值过账 + ILedgerSeedProvider 播种，契约工程纯净无实现依赖）；提现专属边界锁（Collection 工程闭包不含 AbpAdmin.Ledger 实现）随 P1 对账作业一起补 | 过账接入变成对 Ledger 实现的整包引用 |
| `SharedTransactionRollbackTests`（Ordering.Tests） | 同一工作单元写两边模块的行，失败一起回滚（收款/订单计划 M1 第一条测试） | 扣款与订单状态分家提交 |
| `QuoteFeeMathTests`（平台功能模块测试） | X_min 表驱动（分母≤0 拒绝、分子≤0 无下限、CNY/USD 比较基准）；金额字段一律十进制字符串（`CollectionAmounts` 助手，业务代码不直接 decimal.Parse） | 费率下限算错货币基准；金额 JSON 数字精度丢失 |
| `.github/workflows/ci.yml` | 以上全部 + 前端 `tsc`/vitest，push/PR 必跑 | fork 后保留此文件即继承全部保证 |

## 2. 部署身份与共享 Redis 基线

- **`App:InstanceDiscriminator`**（可选，建议字符集 `[A-Za-z0-9._-]`）：同环境多套部署
  共用一台 Redis 时一处声明、三处生效——DataProtection 密钥环键名
  （`AbpAdmin:DataProtection-Keys:{env}:{判别键}`）、SignalR ChannelPrefix、缓存隔离前缀
  `DistributedCache:KeyPrefix` 的默认值（显式 KeyPrefix 优先）。独占实例/专属库保持空。
- **密钥环静态加密出口**：`DataProtection:CertificatePath` + `CertificatePassword` 配置后
  自动叠加 `ProtectKeysWithCertificate`（证书不可用启动即败）。共享 Redis 必须按敏感
  凭据存储对待（ACL/网络隔离）；明文 XML 是出厂默认，与文件系统同保护级别。
- **缓存监控硬边界**：配置隔离前缀后，键浏览/读值/删除只限含 `,k:{前缀}` 的本应用键
  （stamp/hash 全局键不在 `c:/t:` 结构内，监控不可见——既有取舍，见 §5）。
- **姿态自检**：backplane 开而 Redis 显式关、或非 Development 仍用出厂模板连接串，启动
  日志会告警（纯判定函数由 `RedisStartupPostureTests` 表驱动钉住）。

## 3. ABP 旁路清单（升级 ABP 时唯一需要重验的事实）

这些是框架绕开 ABP 官方 API 的地方，各自钉住或注明了依据的版本；ABP 大版本升级时
逐条重验，测试先红的就是真变了。

| 旁路 | 依据版本 | 机器钉住 |
|---|---|---|
| 键规范化形状（KeyPrefix 在 k: 段内、不在键首） | ABP 10.6.1 反编译 | `DistributedCacheKeyShapeTests` |
| `IServer.Info` 在部分实例被客户端 admin gate 拒 → raw `ExecuteAsync("INFO")` | 2026-09-29 实测 | 监控页 E2E + `ApplyInfoText` 白名单测试 |
| `IBatch` 只有同步 `Execute()`、无异步版 | SE.Redis 2.7.33/2.9.x 反编译 | 无（注释记录；批处理在 `HydrateKeysAsync`，单测缝短路） |
| 微软 `AddStackExchangeRedisCache` 的多路复用器不进 DI → 宿主自建四条连接各有归属（缓存/锁+DP/backplane/监控） | rel-10.6 源码核实 | `HostServiceGraphValidationTests` 按名钉住 |
| 前端代理生成器不可信（可空性丢失，abp#22798/#25176）→ 手写 `src/abp` 镜像 + 快照 | umi/ABP 官方代理均如此 | `FrontendContractSnapshotTests` |
| Schema 迁移走 EF Core 迁移：改实体 → `dotnet ef migrations add` → 提交迁移文件；启动时 `MigrateAsync` 应用（`Database:AutoMigrateOnStartup: true`，与 README 同口径） | 本仓库约定（框架 / Biz.Template / Webhooks / Collection / Ordering 五套独立迁移历史） | CI 五条 `has-pending-model-changes` + 测试 Testcontainers PG 空库自举 |

## 4. 本宿主的多实例姿态（出厂与生产模板）

- 开发默认（appsettings.json）：Redis 关（缓存走内存、锁进程内、DP 密钥文件系统）——单实例够用。
  Redis 显式关闭分支会移除无人能构造的 MedallionAbpDistributedLock 瞬态注册，并把
  IAbpDistributedLock 回切为 LocalAbpDistributedLock（进程内）——Redis-off 图自洽、可独立
  启动，由 `HostServiceGraphValidationTests` 钉住。
- 生产模板（appsettings.Production.json）：`SignalR:UseRedisBackplane` + `Redis:IsEnabled`
  + `Quartz:UsePersistentStore` 三件套全开，`Redis__Configuration` 由部署环境注入。
- 本机 Redis/ES 端点与凭据放在 Git 忽略的 `appsettings.secrets.json` 中。
  出厂配置测试使用仓库内的配置。
- 多机房（异地灾备）超出本节单集群范围：铁律见 §7，操作手册见 [dr-runbook.md](dr-runbook.md)。

## 5. 已知取舍登记（有意为之，勿当缺陷修）

- **身份管理使用 ABP 功能权限作为授权主线**：只保留用户、角色与部门三个业务概念。
  角色统一授予功能权限，用户维护账号并分配直接角色，部门维护归属与成员；
  部门统一角色是可选的批量授予。岗位模块及其菜单、权限、接口已移除，
  `20261110115501_RemovePosts` 迁移清理两张岗位表及精确匹配的旧菜单、权限记录。
  本次仅生成并在隔离库验证；后续升级仍按宿主的迁移开关执行，回滚只能恢复表结构。
  部门挂角色与 ABP 保持一致：只有 admin 可授予任意角色，
  其他操作者只能授予自己持有的角色；业务数据范围不再作为角色授予的豁免条件。
  管理表单通过 `POST /api/identity/users/by-nickname` 提交昵称、邮箱和密码。昵称可重名，限 1–64 个字符，禁止使用邮箱地址。账号持有独立的用户 ID 和由服务端生成的登录名，用户可在所属组织用邮箱登录。历史账号仍可使用原登录名。公开注册页使用相同的昵称规则。
  邮箱按 ABP 规范化值在单一租户内唯一，宿主独立计算。停用账号保留占用，软删除释放邮箱。不同租户可以用同一邮箱建立身份、密码和权限独立的账号。升级若发现同一范围存在多个未删除账号占用同一邮箱，迁移会终止并给出按账号 ID 核查冲突的查询。
  升级将未软删账号的有效历史昵称迁移到独立列。回滚将该列中的昵称写回扩展属性，供旧版读取。
  管理表单的昵称或邮箱校验失败返回 HTTP 400 和 `Client:ValidationFailed`，`validationErrors[].members` 标记 `nickname`、`email`。两项有误时分别返回。已有调用方可继续通过 `POST /api/identity/users` 按登录名创建账号，登录名冲突使用 `userName` 字段。
  兼容接口如果新设邮箱格式的登录名，该地址须与本账号邮箱一致，以免占用别人的邮箱登录入口。已有的邮箱形式登录名可继续用于登录；修改昵称不会更换登录名。
  角色功能权限弹窗按当前租户的菜单层级和顺序展示。`menuTree.permissionNames`（各节点字段）列出该页面实际展示的权限名，共用权限的页面共享一份授权草稿。`permissionUsages` 只说明本次 ABP 已返回的权限；角色、用户、客户端仍按各自的 provider 授权。
  模块实现 `IRolePermissionUsageContributor`。权限所属模块在 `GetUsages` 提供一份本地化说明、无可见页面时的业务分组、是否需单项选择及页面路径；其他模块在 `GetPageBindings` 追加自己的页面。归属按实际路由匹配，菜单改名或移动保留原操作，改指其他页面时按新路由解析。常规 ABP 子权限可复用页面模板的入口权限，第三方无声明的剩余权限沿用 ABP 分组。
  `individualOnly` 同时排除批量授予和撤销，单项操作仍受 ABP 可编辑性检查。隐藏菜单的现有权限仍可按业务分组核查；定义已停用或已卸载时，历史授权按模块退役流程处理。
  角色功能权限通过 `/api/identity/roles/{id}/permissions` 读写。GET 查询参数和 PUT 请求体均携带打开编辑器时的 `expectedRoleName`，PUT 的 `permissions` 只含实际增撤。
  服务端在当前租户按角色 ID 锁定记录，核对名称后在同一事务内处理授权。若改名先提交，旧草稿收到 409，客户端应重新选择角色；若授权先提交，授权随原角色迁移到新名称。
  改名事务提交后还会清理旧角色名的权限缓存，以覆盖并发鉴权在提交前读到旧值并回填缓存的情况。
  同租户存在历史重名时返回 409（`AbpAdmin:RolePermissionNameAmbiguous`）。旧通用接口的角色（`R`）按名写入返回 400（`AbpAdmin:RolePermissionIdRequired`），调用方须迁到上述 ID 端点。用户（`U`）和客户端（`C`）继续走 ABP 各自的 provider。
  本机隔离栈可从 `web` 目录运行 `node scripts/e2e-role-permission-concurrency.mjs`，用两个管理员的真实 HTTP 请求验证两种提交顺序、旧名复用和数据库最终授权。
  菜单只按启用/隐藏、结构与绑定的功能权限计算。角色菜单勾选的管理 API 和存储已移除。
  `MenuVisibilityCalculatorTests` 与 `MenuAppServiceTests` 钉住“有功能权限即可见、
  无功能权限不能靠旧菜单勾选获得可见性”。
- **重复管理入口已收敛**：角色与用户弹窗管理 ABP 权限授予，权限定义由模块维护。
  升级保留存量业务权限和授权记录。全局功能在功能管理页配置，默认语言在语言管理页设置，
  测试邮件从「平台管理 → 基础设置 → 系统设置」发送。「系统运维 → 登录与接入 → 登录会话」用于查看与撤销登录会话。
  `20261111022011_RemoveUnusedAdminFeatures` 升级时删除旧菜单授权、框架演示数据表，
  并按精确路径和名称清理退役菜单及权限。执行前应按宿主升级流程备份。
  仅依赖旧角色勾选的菜单会隐藏。需要重新展示时，在菜单管理中绑定功能权限并取消隐藏。
- **通用数据范围为业务扩展能力**：不作为新建角色的必配项，配置入口位于
  `/biz-template/data-scope` 业务示例。只影响实现 `IHasDataScope` 的实体，
  不会自动约束所有业务列表；已有范围配置与过滤行为保留。首次读取无配置返回
  已登记的 `Client:NotFound`（404），表单要求主动选择，不默认授予全部数据。
  业务模板保留一份可运行示例，框架筛选器由隔离测试覆盖。
- **404 全局静默（仅管理端 axios）**：`requestErrorConfig` 对 404 不弹全局错误（业务语义：不存在/未配置）。
  页面层读端点存在该语义时**必须**用 `isNotFound` 分流（对照实现：`dataScope.ts`）；
  开发期有 console 痕迹。改全局策略前先盘全仓 404 语义调用点。
  客户请求库 `web/src/abp/customer` 默认反馈 404，不继承管理端静默。
- **客户错误投影**：受控 HTTP 出口经 `ClientErrorExceptionFilter` / 异常中间件投影；
  不得替换全局 `IExceptionToErrorInfoConverter`。公开资源视图固定裁剪，管理专用入口为
  `/api/abp-admin/application-localization`。模块接入见 [client-error-module-guide.md](client-error-module-guide.md)。
- **`onRealTimeMessage`/`offRealTimeMessage` 暂无生产消费者**：页面级动态订阅的框架基建，
  契约（两层注册属主、合并不清空、重建重挂）由 `signalr.test.ts` 钉住；接入首个页面
  消费者时按测试里的用法接线，不新增并行机制。
- **监控页透出原始异常文本**（ConnectionError/InfoError）：排障工具取向，接受端点/超时
  信息对持 `CacheMonitor.Default` 权限者可见；React 转义，无 XSS 面。
- **HTTP 错误通知走 `AntdApp.useApp()` 注入桥**：渲染纯度约束（effect 注入、静态回退），
  见 `requestErrorConfig.ts` 注释。
- **数据范围筛选器存在两份同构实现**（框架 `AbpAdminDbContext` 与自包含模块样板
  `BizTemplateDbContext` 的复制体——模块自包含取舍，复制模块即带走数据权限能力）：
  框架侧语义变更时**必须同提交同步模块副本**，模块侧行为由
  `BizDataScopeDemoFilterTests`（读取/写入两侧 15 用例）钉住；框架原件的写入路径
  暂无直接用例，变更时以模块测试为准绳人工比对两侧。
- `FrontendContractSnapshotTests` 显式登记前端消费的框架、收款和总账 DTO。业务模块示例
  `web/src/abp/bizDataScopeDemo.ts` 的类型未登记，由模块测试与评审核对可空性。

## 6. 下游 fork 改造清单（源码模板专属）

通常要改：`App:SelfUrl`/`CorsOrigins`/`RedirectAllowedUrls`、OpenIddict 客户端清单
（appsettings `OpenIddict` 节）、菜单模板（`MenuTemplateDefinition.cs`）、Logo/标题、
业务模块（`AbpAdmin.Biz.*`）；部署时设 `App:InstanceDiscriminator`（共享 Redis 场景）。

后台支付记录（`/administration/payments`）从 `AbpAdmin.Collection` 查询，使用收款模块权限。渠道实现通过收款网关接入，订单通过收款契约调用。现有宿主库沿 EF Core 迁移链删除 EasyAbp PaymentService、Prepayment 和 WeChatPay 旧表及相关授权与设置。

渠道回调先由所配置的商户验签器验证原始请求。验签回调、主动查单和关单时发现已付共用收款确认入口，核对商户单号、渠道、商户、币种、金额及交易号。关单结果不明时保留原支付尝试。收款确认或退款成功与待投递事件同事务写入，宿主后台作业重试投递和查询未决渠道结果。

后台查单和退款使用独立的宿主权限。退款请求重试沿用同一 `RequestId`，按原收款币种和实付金额核算，处理中退款计入已占用额度。

别动：§1 表中的保证测试与被它们钉住的实现；守卫（`AssertAbpKey`/`IsAllowedKey`/
`BuildScanPattern`）、键名构造（`BuildDataProtectionKeyName`）、姿态判定——改这些先改
契约测试，让红测试带你走。

## 7. 多机房部署约定（方案一铁律）

> 定位：单主多备（A 省主库 + B 省流复制备库，写流量单点），灾备不是双活。操作面
> （流复制搭建/切换/回切/备份、升级方案二路径）见 [dr-runbook.md](dr-runbook.md)；
> 本节只登记会踩代码契约的硬约定。

- **issuer 单域名**：`AuthServer:Authority` 作为 issuer 签进所有 token，双机房共用一个
  对外域名；切机房只动 DNS，永不改 issuer（拆 issuer = 另一机房验签全挂）。
- **连接串 DNS 别名**：生产 `ConnectionStrings:Default`/`Redis:Configuration` 用别名不用
  裸 IP——切库改解析、应用零改动；这也是方案二（按租户分区）路由的前置习惯。
- **密钥材料一致**：`openiddict.pfx` 与 DataProtection 证书两机房同一份（离线分发 + 备份），
  生产打开密钥环静态加密（§2 出口）。
- **租户地域归属**：ExtraProperties 键 `AbpAdminTenantConsts.RegionPropertyName`（与
  PackageId 同机制，只存租户实体——ABP 10.6 的 TenantConfiguration 无 ExtraProperties，
  归属不进解析缓存项），新建租户默认写 `DefaultRegion`，读侧
  （`TenantRegionExtensions.GetRegion`）缺省回落——存量租户零迁移。方案一只标记不路由；
  方案二据此 + 每租户连接串（`TenantConfiguration.ConnectionStrings`，解析链路已就绪）
  做归属路由（持久化往返与回落由 `TenantRegionStoreTests` 钉住）。

## 后台导航与模块启停

模块管理页读取已装配模块在 `IDeploymentModuleDefinitionProvider` 中声明的站内地址，按目标 SPA 路由及其祖先的 `access` 显示配置和历史入口。若各栏目权限不同，在 `web/config/routes.ts` 的目标路由上用 `moduleEntries` 按完整查询串声明访问条件（空串代表页面本身）；兼容的旧查询串应保留，按角色选择不同页面时按优先级声明备选地址。模块暂停后仍可访问获准的历史入口。

宿主模块状态由 ABP Setting 的 `G` 层保存，后台使用 `/api/admin/module-management` 预览或变更，现有 Feature 继续表示租户功能。业务入口以服务端读取的部署状态为准，历史查询和已受理事项沿用原权限。版本化模板升级沿用原菜单 ID 并保留管理员定制，租户升级只搬移已存在的叶节点。模块可通过 `IMenuTemplateContributor` 提供默认菜单，工作区设置继续使用相应设置的读写权限和 provider 范围。[开发备忘](admin-navigation-module-development-plan.md)
