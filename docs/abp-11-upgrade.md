# ABP 10.7.1 升级到 11.0.1

这次跨过了 11.0 大版本。最需要一起发布的是签发令牌的所有节点和管理前端。数据库只有文件管理的普通索引发生变化，发布前应在接近实际规模的库上测量锁等待。基座没有增加服务、消息队列或新的登录协议。

## 升级内容

[11.0.1 发布说明](https://github.com/abpframework/abp/releases/tag/11.0.1)列出 OpenIddict 7.10.0、并发兑换与批量撤销、权限缓存键、工作单元内的缓存删除、修改邮箱失败恢复、多个 DbContext 配置回调，以及登录页脚本和安全修复。跨版本合并还要看 [11.0 迁移指南](https://github.com/abpframework/abp/blob/11.0.1/docs/en/release-info/migration-guides/abp-11-0.md)。本项目用 PostgreSQL、Razor 登录页和 React 管理端，MongoDB、Blazor、CMS Kit 和商业版支付相关条目没有对应部署。

| 层次 | 本仓库落点 | 下游合并注意事项 |
| --- | --- | --- |
| .NET 及依赖 | 34 个项目改为 `net11.0`。ABP 11.0.1、EF Core 和 dotnet-ef 11.0.1、Npgsql 11.0.0、StackExchange.Redis 2.9.17。版本见 [集中依赖](../backend/Directory.Packages.props) | 包含会员宿主、迁移器、测试、独立模块和 C# 客户端契约。仍在 .NET 10 的调用方不能直接引用新目标程序集。合并前先升级工具链，不能同步升级的应用先保留原有 HTTP 边界 |
| 登录页 | LeptonX Lite 6.0.1、Studio 4.0.0、jQuery 4。11.0.1 默认移除 jQuery Migrate。Razor 改为构建时编译 | 手工覆盖的旧控件要在浏览器验证。用 `dotnet watch` 调试视图，参见[微软的 Razor 运行时编译说明](https://learn.microsoft.com/en-us/dotnet/core/compatibility/aspnet-core/10/razor-runtime-compilation-obsolete)。初始化脚本与 Docker 使用同版 CLI，无需覆盖机器的全局工具 |
| 管理端 | SignalR JS 升至 11，在 [signalr.ts](../web/src/abp/signalr.ts) 协调过期后的按需续期。锁文件中两条 ws 依赖分别升至 7.5.16 和 8.23.4，覆盖 [GHSA-37g9-w4hg-h9qr](https://github.com/advisories/GHSA-37g9-w4hg-h9qr) | 保留原 OIDC 存储前缀、授权码流程和手写 API。不要同时启用定时自动刷新。旧页面应重新加载新版静态资源 |
| 扩展包 | 同步 EasyAbp 文件、设置、字典、通知、短信、云存储、验证码组件及第三方登录适配器 | 本次文件索引来自配套的文件模块。保留 HTTP 标头稳定版约束，避免 HttpAgent 2.2.0 引入预览版。HealthChecks.UI 经 KubernetesClient 引入的 YamlDotNet 提升至 18.1.2，见[依赖通告](https://github.com/advisories/GHSA-r5w3-c3gf-w53h)。仓库未启用 K8s 自动发现 |

## 对使用者和维护者的连锁影响

| 变化 | 用户和其他模块会遇到什么 | 处理与后续验证 |
| --- | --- | --- |
| 同一个刷新令牌并发兑换可能失败，批量撤销同步更新并发状态 | 网络恢复时，多个同源页面可能同时重连。重复兑换可能导致部分页面要求重新登录。已打开的老前端也有这个风险 | 过期时通过浏览器 [Web Locks](https://developer.mozilla.org/en-US/docs/Web/API/Web_Locks_API) 排队，拿到锁再读共享登录态。有效令牌直接使用。无 Web Locks 的浏览器保持原有按需刷新，无法保证跨页互斥。检测到令牌重用后重新授权。所有签发节点升级后并发校验才完整生效，见 [ABP #26572](https://github.com/abpframework/abp/pull/26572) |
| 租户子域的通配回调校验更严格 | 普通宿主登录成功仍可能出现租户登录或退出失败。租户名、启用状态、协议、端口或路径不匹配都会影响跳转 | 同时核对实际域名、租户解析、父域客户端登记的 `/user/callback` 和 `/user/login`。保留本机 `*.localhost` 的范围。生产按实际域名配置，避免扩大通配范围 |
| 角色权限由 ABP 批量保存，类级权限和功能限制覆盖代理拦截的继承方法 | 下游只重写单项 `SetAsync` 的逻辑可能被跳过。原先可通过内部接口调用的继承方法可能返回拒绝。功能值未变时也不会重复触发写入 | 本项目保留角色 ID、旧名称校验、并发锁和差集，交由 ABP 批量保存。个人直授仍按原有路径处理。验证已改名角色、部门继承、非管理员和租户。下游定制检查批量重载、接口调用和依赖重复写入的事件处理 |
| 工作单元内删除后的读取得到修正，资源权限键顺序修复 | 同一事务读值与提交后其他节点的旧授权是两个时间点。已经建立的 SignalR 连接仍需单独复核 | 角色改名保留提交后旧键清理。员工撤权沿用提交后 Redis 通知、15 秒定期复核及站内信和资金发送前校验。会员会话保持独立。升级无需清空共享 Redis |
| 本地化服务新增请求文化解析器，找回密码包含多步跳转 | 若只修构造参数，匿名错误翻译、邮件链接或重置结果页可能仍然不可用 | 在现有本地化过滤服务转交 `AbpRequestCultureResolver`，保留敏感错误过滤。按实际路径开放重置链接和发件结果页，完成页沿用 ABP 自带匿名标记。失效链接不能显示改密表单，账户管理仍须登录 |
| [IdentityPasskeyData](https://github.com/abpframework/abp/blob/11.0.1/modules/identity/src/Volo.Abp.Identity.Domain/Volo/Abp/Identity/IdentityPasskeyData.cs) 增加可选的 `Aaguid` | 这是 `AbpUserPasskeys.Data` 的 JSON 字段，不产生新增列。实测旧前端手写的注册请求漏传 `clientExtensionResults`，10.7.1 和 11.0.1 均拒绝 | 注册和登录优先用 [PublicKeyCredential.toJSON()](https://developer.mozilla.org/en-US/docs/Web/API/PublicKeyCredential/toJSON)，兼容路径补齐扩展结果。保留原站点和 RP ID，旧记录无需统一重绑。会员注册仍由 Member.Host 明确写入 ID，快照去掉生成标记不影响现有主键 |
| EF 11 更换插值 SQL 方法名，Npgsql 版本升级 | 收款、余额、提现、订单、账务、网关和并发锁共用数据库提供程序。只验证启动无法覆盖事务和并发语义 | 改用参数化的 `ExecuteSqlAsync` 和 `FromSql`，保留 SQL、参数与锁顺序。参见 [EF SQL 参数说明](https://learn.microsoft.com/en-us/ef/core/querying/sql-queries) 和 [Npgsql 11 变更](https://www.npgsql.org/doc/release-notes/11.0.html)。检查部署注入的旧连接参数，特别是已移除的 `Multiplexing` |

## 发布与回退

1. **盘点部署。** 备份 PostgreSQL 和现有配置，记录发布物版本。核对 OIDC 签发者、签名和加密证书、Data Protection 密钥环、Redis 实例标识及租户回调。Docker 本机演示镜像在构建时生成自签证书，重建可能换证。升级与换证分开安排，保持所有副本能读取同一套有效密钥。生产挂载的文件应只允许宿主进程读取。需要轮换时参考 [OpenIddict 的证书配置](https://documentation.openiddict.com/configuration/encryption-and-signing-credentials.html) 和[灾备手册](dr-runbook.md)。
2. **评估锁等待。** [迁移 20261222093225](../backend/framework-app/AbpAdmin.EntityFrameworkCore/Migrations/20261222093225_UpgradeAbp11.cs) 只给 `EasyAbpFileManagementFiles` 的普通索引在 `FileName` 前加入 `FileType`。不改字段、记录或重名唯一索引。常规 [DROP INDEX](https://www.postgresql.org/docs/16/sql-dropindex.html) 会拿排他表锁，随后 [CREATE INDEX](https://www.postgresql.org/docs/16/sql-createindex.html) 重建索引。文件表大或有长事务时，先在副本测时，安排低峰维护。按文件名查找却不筛类型的自定义查询也应对比执行计划。
3. **先迁移，再切换。** 已有数据库使用 `Modules__InitializationMode=Upgrade`（Compose 文件读取 `MODULES_INITIALIZATION_MODE=Upgrade`）。只让一个 DbMigrator 执行迁移，宿主关闭自动迁移。核对宿主和独立租户库。更新 Host、会员宿主、管理前端及各副本，尽快排空旧签发节点。启用 `members` 配置的部署需单独确认会员镜像版本，默认自动更新脚本只覆盖管理栈。
4. **按用户行为验收。** 跑宿主与租户登录、退出、找回密码、两个窗口断网重连、角色批量保存与改名、员工撤权、会员独立访问、文件夹与文件列表。观察令牌刷新失败、401/403、数据库锁等待、重复发送和撤权延迟。不要记录令牌或凭据。
5. **回退。** 停止新旧节点接收写入，核对迁移历史。仅当上述迁移仍为最后一条且需要恢复旧索引时，使用本次 11 版工程生成并复核回退 SQL。它只回退索引和主库迁移记录，不能撤销种子变更、恢复过期或已撤销的会话。恢复配套版本的发布物和密钥，重新核验权限。发生数据问题另按备份恢复方案处理。

从仓库根目录生成供审核的 SQL，设计时提供有效格式的数据库配置。以下命令不执行 SQL。

```bash
dotnet tool restore
dotnet ef migrations script 20261222093225_UpgradeAbp11 20261221041509_SeparateEmployeeAndMemberAccess \
  -p backend/framework-app/AbpAdmin.EntityFrameworkCore \
  -s backend/framework-app/AbpAdmin.DbMigrator -c AbpAdminDbContext \
  -o abp11-down.sql
```

## 切页时的审计与提交顺序

10.7.1 和 11.0.1 的隔离实例都能复现这条路径。快速离开页面可能取消未完成的查询。ABP 仍会尝试审计异常，转换异常时要读取本地化文本。[本项目的本地化缓存](../backend/framework-app/AbpAdmin.Domain/Localization/DbExternalLocalizationStore.cs#L79) 使用已取消的请求令牌，可能在插入审计记录前再次抛出取消异常。网关记录 499 并不意味着审计一定缺失。

[ABP 默认配置](https://abp.io/docs/latest/framework/infrastructure/audit-logging) 会把保存失败写入应用日志。[10.7.1](https://github.com/abpframework/abp/blob/10.7.1/modules/audit-logging/src/Volo.Abp.AuditLogging.Domain/Volo/Abp/AuditLogging/AuditingStore.cs#L31-L60) 和 [11.0.1](https://github.com/abpframework/abp/blob/11.0.1/modules/audit-logging/src/Volo.Abp.AuditLogging.Domain/Volo/Abp/AuditLogging/AuditingStore.cs#L31-L60) 都用独立工作单元保存审计。当前管线中，[请求工作单元](https://github.com/abpframework/abp/blob/11.0.1/framework/src/Volo.Abp.AspNetCore/Volo/Abp/AspNetCore/Uow/AbpUnitOfWorkMiddleware.cs#L33-L69) 通常在审计之后才提交。已显式提交的独立业务事务有自己的完成时点。

| 验证情形 | 业务表 | 日志 |
| --- | --- | --- |
| Edge 提示套餐已创建后立即跳到功能版本 | 套餐存在 | 接口审计 200 |
| 在审计写入受阻期间关闭新建套餐的标签页，尚未看到成功提示 | 创建回滚 | 接口审计仍记 200 |
| 在同一时点取消删除临时套餐的请求 | 套餐仍存在 | 接口审计仍记 204。修复前误记删除成功，修复后无成功记录 |
| 数据库在提交时拒绝删除 | 套餐仍存在，客户端收到 500 | 接口审计仍记 204，无成功操作日志 |
| 删除已提交，操作日志写入受阻期间断连 | 删除已生效 | 解除阻塞后仅有一条成功操作日志 |
| 删除不存在的套餐，记录失败期间断连 | 业务未生效 | 失败操作日志独立保留，接口审计可能缺失 |
| 测试库拒绝写入操作日志 | 删除已生效，客户端收到 204 | 操作日志缺失，应用记录告警 |
| 已单独提交调账申请后断开请求 | 申请保留，未审批、未动账 | 本轮接口审计保留 |
| 测试库故意拒绝调账接口的审计插入 | 申请保留，未审批、未动账 | 接口审计缺失 |

保留查询取消和 ABP 默认审计。[操作日志过滤器](../backend/framework-app/AbpAdmin.HttpApi.Host/OperationLogs/OperationLogActionFilter.cs) 在方法返回时渲染模板，与角色删除和设置变更共用 [OperationLogCommitter](../backend/framework-app/AbpAdmin.Application/OperationLogs/OperationLogCommitter.cs)。

- 有当前工作单元时，成功记录在 `OnCompleted` 回调中保存。方法成功返回后发生回滚或提交失败，回调不会执行，也不会额外生成一条业务失败记录。
- 方法异常、管线异常和显式错误结果立即独立记录。没有工作单元时直接等待保存完成。模块启停已在内部提交独立事务，沿用其提交后的写入点。
- [写入器](../backend/framework-app/AbpAdmin.Application/OperationLogs/OperationLogWriter.cs) 仅在独立工作单元内隔离请求取消信号。写入失败只记录告警。业务提交到日志落库之间若进程中止或存储故障，仍可能缺少操作日志。

排查以业务记录和操作人、申请号为准，勿凭接口状态码或缺失的日志重试资金操作。必须与业务结果一起保存的凭据应随该业务事务写入。

## 长期维护

- 依据[微软支持周期](https://dotnet.microsoft.com/en-us/platform/support/policy/dotnet-core)，.NET 11 属于 STS，.NET 10 属于 LTS，两者支持期都到 2028 年 11 月 14 日。此次升级没有延长平台支持期限。下游应安排下一次运行时升级，持续更新安全补丁。
- 独立恢复共享契约项目时，EasyAbp 的最低版本会让部分 ABP 程序集解析为 11.0.0。集中保留 `Volo.Abp.Ddd.Domain.Shared` 和 `Volo.Abp.UI` 两项约束，后续升级按实际依赖图复查。已移除旧的全局 `NU1608` 抑制。
- 工作区顶栏后端版本由 `backend/common.props` 决定，独立于框架版本。下游核对框架版本应查集中依赖和实际发布物。若自建 C# 客户端代理，留意 11 版默认只生成用到的类型。若扩展了 ABP 远程服务，请检查请求期使用客户端凭据的显式授权要求，避免为恢复旧行为全局放宽授权。

## 本次隔离验证

- PostgreSQL 16 演示库从真实 10.7.1 镜像初始化，再以 `Upgrade` 连续执行迁移。抽查 21 张表，除 OIDC 客户端记录的维护字段外，逻辑内容一致。副本实跑索引回退与再升级，前后 21 张表摘要相同。用不同文件类型写入同路径同名记录，原唯一约束仍会拒绝。
- 在数据库副本保持一个文件表只读事务，测试连接临时设定 450 毫秒锁超时。升级 SQL 返回 `55P03`，旧索引、迁移历史、两条样本均保留。结束读事务后原脚本成功重试，数据摘要一致。这个超时值仅用于测试。
- 使用相同测试证书、签发者、数据库及 Redis，旧版已登录的宿主管理员可直接打开新版员工列表并续期，167 项已授权权限逐项相同。已撤销的员工访问返回 401，续期返回 `invalid_grant`。外部身份提供商、真实邮件投递和大库锁等待需在对应环境另验。
- 用相同口令重新签发证书的第三台宿主也能通过健康检查，但同一旧会话访问两台原证书实例、换证实例、原实例依次返回 200、200、401、200。切流前要逐台验证旧会话，避免用户间歇性掉线。
- 在修正了提交格式的前端用 Edge 虚拟认证器向 10.7.1 服务端注册通行密钥，旧记录没有 `Aaguid`。清除浏览器登录状态后升级，原认证器在 11.0.1 连续两次登录成功。新版新注册和模拟不支持 `toJSON()` 的兼容路径也通过。真实硬件和跨域迁移未覆盖。日常回归使用 [e2e-abp-modules.mjs](../web/scripts/e2e-abp-modules.mjs) 的临时员工。
- 两个 Edge 标签页模拟令牌过期并同时断开 WebSocket，两个连接均恢复，实际只发送一次刷新请求。双实例下，撤销员工准入后主节点、副本、关联切换连接分别在 44、53、53 毫秒关闭（首次验证为 47、59、58 毫秒）。这是本机观测，通知丢失仍按[准入复查机制](role-menu-authorization.md)处理。
- 干净新库显式关闭演示种子后仅初始化宿主 `superadmin`，没有租户和会员。七套上下文均通过模型漂移检查，详见 [PostgreSQL 运行手册](pg-migration-runbook.md)。
- 宿主管理员、租户管理员、财务、运营、部门授权、普通员工六种身份均完成浏览器验收。角色改名与保存权限交换先后顺序后，旧请求返回 409，同名新角色不继承旧授权。会员单设备登出不影响另一台设备。
- Debug、Release 全量后端测试各 2,243 项通过，均无跳过。生产错误响应测试 20 项通过，前端 107 个测试文件共 882 项通过，前端类型检查和生产构建通过。
- 2026-12-22 的依赖审计中，34 个 .NET 项目的直接和传递依赖、前端生产依赖没有报告已知漏洞。全量 pnpm 审计从 70 项降到 68 项，消除两条 ws 记录。开发工具仍有 3 项严重、20 项高危、38 项中危和 7 项低危记录。另行评估 Umi、Vite、Vitest 等工具链升级，避免把开发服务器对外开放。
