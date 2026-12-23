# 后端 Agent 说明

.NET 11 / ABP 11.0.1 分层模块化单体（Domain / Application / HttpApi.Host…），EF Core + PostgreSQL，
Quartz 承载后台作业与定时调度。Cursor rules：`../.cursor/rules/framework`。
全栈契约地图见仓库根 `docs/framework-contracts.md`，升级与回退见 `docs/abp-11-upgrade.md`，前端侧约定见 `web/AGENTS.md`。

## 工程分区

三分区（对齐 ABP 官方 framework/ + templates/ + modules/ 与 RuoYi framework/ + module-* 的口径）：
`framework/` 框架基础库——零 ProjectReference 裸类库，可独立复用（DynamicQueryable、Elasticsearch 引擎接入层）；
`framework-app/` 框架应用——宿主分层骨架（Domain/Application/EFCore/HttpApi/Host/DbMigrator，即 ABP app 模板那套）；
`modules/platform/` 平台功能模块——平台自带能力的自包含模块（收款/台账/订单/代币网关/Webhooks，自带迁移/本地化/设置）；
`modules/biz/` 业务模块——真实业务（自带迁移/本地化/设置）。
测试对称：宿主级在 `test/`，平台功能模块在 `test/modules/platform/`，业务模块在 `test/modules/biz/`。
新增业务模块 = 复制 `modules/biz/AbpAdmin.Biz.Template` 改名 + 测试工程一并复制进 `test/modules/biz/`，
规约见 `.cursor/rules/framework/common/biz-module.mdc`。

## 出站 HTTP（HttpAgent）

所有出站 HTTP 统一走 **HttpAgent**（独立包，非 Furion 本体）。编写 HttpAgent 相关代码前，**先读
`../docs/httpagent-llms-full.txt`**——官方全量文档单文件，API 签名与用法以它为准，不要凭记忆猜
方法名（例如 `SetRawStringContent` 会给文本包一层引号，原文发送要用 `SetContent(text, contentType)`；
重试策略是 `SetRetry(options => options.SetRetryIntervals(...))`，状态码触发与异常触发语义不同）。

- 文档索引：https://http.furion.net/llms.txt ；官方文档更新后刷新本地副本：
  `curl https://http.furion.net/llms-full.txt -o docs/httpagent-llms-full.txt`
- 项目内范式：`framework-app/AbpAdmin.Domain/ModuleConfigurators/HttpRemoteConfigurator.cs`——
  声明式接口（`IHttpDeclarative` + `[HttpClientName]`）绑定命名 HttpClient，**注册跟随消费方所在模块**；
  第三方 5xx 非 JSON 体的容错解析参照 `TolerantJsonContentConverter`（fail-closed，不炸穿）。
- 报文调试默认关闭。只有 `Development` 且 `HttpRemote:Profiler=true` 才在启动时通过
  `ConfigureHttpClientDefaults` 安装 HttpAgent 分析器。修改后重启。报文会进入日志，可能含凭据，
  仅在隔离环境使用合成数据。不要为命名客户端重复注册分析器。

## 员工可见性

- 沿用 [员工名单与字段可见性](../docs/role-menu-authorization.md#员工名单与字段可见性)。员工读取先查 `AbpIdentity.Users`，再按员工用途的范围限制查询。详情、成员、选人、反查、按 ID 操作和导出沿用同一边界。禁止给 `IdentityUser` 设置全局过滤。
- 读明文查 `AbpAdmin.Identity.Users.ViewContact`，读安全状态查 `AbpAdmin.Identity.Users.ViewSecurity`。对每项权限仅合并同时授予查询与该权限的角色范围，个人直授至多本人。禁止把账号级布尔授权套用到整个员工名单。修改、导出及关联查询同样逐行检查，批量请求使用集合查询。
- 响应脱敏沿用 MVC 的 JSON 配置。通过当前宿主的依赖注入取得权限检查器，检查结果只在当前请求内复用。缺少请求上下文时保持脱敏，禁止使用可变静态变量切换权限。
- 先在数据库中按行限制可搜索、筛选和排序的值，再计数和分页。覆盖邮箱登录名、派生状态和动态搜索。无权状态保留未知语义，写入端保留未授权字段原值。授权摘要要反映单项范围收窄。
- 排队导出执行时复核授权，下载按文件实际行与明文、安全字段复核。回归覆盖普通查询全员叠加本部门敏感角色、个人直授、部门继承、调岗后仍在名单内、撤权后的旧会话和历史文件。

## 命令

```bash
dotnet build backend/AbpAdmin.slnx
dotnet test backend/test/AbpAdmin.Application.Tests   # 宿主级测试在 backend/test/，平台功能模块测试在 backend/test/modules/platform/，业务模块测试在 backend/test/modules/biz/
```
