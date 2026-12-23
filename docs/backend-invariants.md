# 后端维护约束

按改动涉及的状态选择验证入口。表中的测试类都在 [backend/test](../backend/test/) 下。涉及数据库的用例应使用独立测试库，避免清表、迁移和播种影响其他用例。

## 身份与租户

| 修改入口 | 需要保持的行为与原因 | 相关回归测试 |
| --- | --- | --- |
| [`AccountProAppService`](../backend/framework-app/AbpAdmin.Application/Account/AccountProAppService.cs) | 邮件链接和短码共用一次登录机会，分开保存会让同一凭据兑换两次。打开邮件时浏览器可能没有租户状态，不能只靠当前请求头定位账号。 | [`PasswordlessLoginTests`](../backend/test/AbpAdmin.Application.Tests/Account/PasswordlessLoginTests.cs) |
| [`IdentitySessionManager`](../backend/framework-app/AbpAdmin.Domain/Identity/IdentitySessionManager.cs) | 刷新令牌只能延续原会话及设备分组。重新创建已撤销的会话会让被强制下线的账号恢复访问。并发登录时只撤销较早的会话，避免两端互踢。 | [`IdentitySessionAppServiceTests`](../backend/test/AbpAdmin.Application.Tests/Identity/IdentitySessionAppServiceTests.cs) |
| [`CurrentDataScopeProvider`](../backend/framework-app/AbpAdmin.Domain/DataScopes/CurrentDataScopeProvider.cs) | 每项敏感字段或操作单独计算范围。只合并同时持有员工查询权和该项权限的角色范围，否则全员查询权会把仅限本部门的明文权限扩大到全公司。调岗后按当前所属部门重算。 | [`CurrentDataScopeProviderTests`](../backend/test/AbpAdmin.Application.Tests/DataScopes/CurrentDataScopeProviderTests.cs)、[`EmployeeDirectoryEndpointTests`](../backend/test/AbpAdmin.HttpApi.Host.Tests/Authorization/EmployeeDirectoryEndpointTests.cs) |
| [`TenantAppService`](../backend/framework-app/AbpAdmin.Application/Tenants/TenantAppService.cs) | 新租户、管理员、版本和菜单在主库同一事务初始化。独立库连接串提交后再触发迁移，重复提交相同连接串也要能重试。掩码代表保留原值，明文不得进入审计参数。 | [`EfCoreTenantCreationSeedTests`](../backend/test/AbpAdmin.EntityFrameworkCore.Tests/EntityFrameworkCore/Applications/EfCoreTenantCreationSeedTests.cs)、[`EfCoreTenantConnectionStringTests`](../backend/test/AbpAdmin.EntityFrameworkCore.Tests/EntityFrameworkCore/Applications/EfCoreTenantConnectionStringTests.cs) |
| [`MenuManager`](../backend/framework-app/AbpAdmin.Domain/Menus/MenuManager.cs) | 套餐只复制所选节点和祖先。模板升级可以补齐目录，不能擅自增加叶节点或覆盖手工修改的权限，否则租户菜单会偏离套餐。 | [`EfCoreMenuAppServiceTests`](../backend/test/AbpAdmin.EntityFrameworkCore.Tests/EntityFrameworkCore/Applications/EfCoreMenuAppServiceTests.cs)、[`EfCoreMenuLazyCopyLockTimeoutTests`](../backend/test/AbpAdmin.EntityFrameworkCore.Tests/EntityFrameworkCore/Applications/EfCoreMenuLazyCopyLockTimeoutTests.cs) |

跨实例撤权时，先提交权限变更，再通知客户端刷新。事务回滚时不能让客户端收到未生效的授权，通知失败也不能逆转已提交的结果。详见[角色与员工可见范围](role-menu-authorization.md)和[员工、会员双实例验收](employee-member-docker-test.md)。

## 后台执行与数据保护

| 修改入口 | 需要保持的行为与原因 | 相关回归测试 |
| --- | --- | --- |
| [`ScheduledJobScheduler`](../backend/framework-app/AbpAdmin.Domain/ScheduledJobs/ScheduledJobScheduler.cs) | 注册回调只持有作业 ID，触发时重新加载配置。手工执行也经过 Quartz，直接调用处理器会跳过分布式锁、租户切换和执行记录。 | [`EfCoreScheduledJobAppServiceTests`](../backend/test/AbpAdmin.EntityFrameworkCore.Tests/EntityFrameworkCore/Applications/EfCoreScheduledJobAppServiceTests.cs) |
| [`WebhookDeliveryJob`](../backend/modules/platform/AbpAdmin.Webhooks/Delivery/WebhookDeliveryJob.cs) | 后台作业没有请求租户，查询投递记录前先恢复租户。探活失败时原事务可能回滚，失败通知的记录和作业需独立提交。 | [`EfCoreHttpProbeFailedWebhookBridgeTests`](../backend/test/AbpAdmin.EntityFrameworkCore.Tests/EntityFrameworkCore/Applications/EfCoreHttpProbeFailedWebhookBridgeTests.cs)、[`EfCoreWebhookDeliveryJobTests`](../backend/test/AbpAdmin.EntityFrameworkCore.Tests/EntityFrameworkCore/Applications/EfCoreWebhookDeliveryJobTests.cs) |
| [`CacheMonitorAppService`](../backend/framework-app/AbpAdmin.Application/Monitoring/CacheMonitorAppService.cs) | Redis 的 SCAN 可能返回重复键或超过请求数量的键。去重后保留未展示的余项，否则翻页会丢数据。匹配后仍需校验键的归属，防止展示其他应用的缓存。 | [`CacheMonitorScanPaginationTests`](../backend/test/AbpAdmin.Application.Tests/Monitoring/CacheMonitorScanPaginationTests.cs) |
| [`AbpAdminSettingUiAppService`](../backend/framework-app/AbpAdmin.Application/Settings/AbpAdminSettingUiAppService.cs) | 设置页只能写入已注册的项，避免绕过资金开关的专用权限。加密字段留空时保留原值，清除必须走显式重置。 | [`SettingUiWriteScopeTests`](../backend/test/AbpAdmin.Application.Tests/Settings/SettingUiWriteScopeTests.cs)、[`SettingUiMaskingTests`](../backend/test/AbpAdmin.Application.Tests/Notifications/SettingUiMaskingTests.cs) |
| [`FileUploadContentGuardMiddleware`](../backend/framework-app/AbpAdmin.HttpApi.Host/Files/FileUploadContentGuardMiddleware.cs) | 分块请求可能没有长度头。限制预读量，覆盖 multipart、JSON 字节和嵌套批量文件，避免漏检或在认证前耗尽内存。 | [`FileUploadContentGuardTests`](../backend/test/AbpAdmin.HttpApi.Host.Tests/Files/FileUploadContentGuardTests.cs) |
| [`GdprRequestAppService`](../backend/framework-app/AbpAdmin.Application/Gdpr/GdprRequestAppService.cs) | 预计完成时间不保证所有模块已提交数据。确认数据就绪后才消费一次性令牌，避免提前点击使链接失效。令牌不能写入审计或导出包。 | [`EfCoreGdprRequestAppServiceTests`](../backend/test/AbpAdmin.EntityFrameworkCore.Tests/EntityFrameworkCore/Applications/EfCoreGdprRequestAppServiceTests.cs) |

## 资金、订单与链上回执

| 修改入口 | 需要保持的行为与原因 | 相关回归测试 |
| --- | --- | --- |
| [`CollectionBalanceManager`](../backend/modules/platform/AbpAdmin.Collection/Balances/CollectionBalanceManager.cs) | 流水与余额在同一事务提交。余额不足时回滚流水，否则重试可能把孤立流水当成已扣款证据。 | [`CollectionBalanceManagerTests`](../backend/test/modules/platform/AbpAdmin.Collection.Tests/CollectionBalanceManagerTests.cs)、[`WalletOrderLedgerRollbackTests`](../backend/test/modules/platform/AbpAdmin.Collection.Tests/WalletOrderLedgerRollbackTests.cs) |
| [`OrderPaymentManager`](../backend/modules/platform/AbpAdmin.Ordering/Orders/OrderPaymentManager.cs) | 条件更新失败时先回滚扣款，释放工作单元后重读订单。支付回调和后台补偿可能同时到达，完成入口须锁定同一订单。错额到账只记录异常，保留正常付款机会。 | [`SharedTransactionRollbackTests`](../backend/test/modules/platform/AbpAdmin.Ordering.Tests/SharedTransactionRollbackTests.cs)、[`OrderStateMachineTests`](../backend/test/modules/platform/AbpAdmin.Ordering.Tests/OrderStateMachineTests.cs) |
| [`WithdrawManager`](../backend/modules/platform/AbpAdmin.Collection/Withdrawals/WithdrawManager.cs) | 每日笔数按用户跨币种、按 UTC 日期合计。按固定顺序锁定余额行，在锁内计算额度，冻结时再次校验可用额，避免并发超限和交叉加锁。 | [`WithdrawManagerTests`](../backend/test/modules/platform/AbpAdmin.Collection.Tests/WithdrawManagerTests.cs)、[`WithdrawBalancePrimitiveTests`](../backend/test/modules/platform/AbpAdmin.Collection.Tests/WithdrawBalancePrimitiveTests.cs) |
| [`DepositScanManager`](../backend/modules/platform/AbpAdmin.Collection/Chain/DepositScanManager.cs) 与 [`SweepManager`](../backend/modules/platform/AbpAdmin.Collection/Chain/SweepManager.cs) | 扫描游标只推进到完整读取的区块。广播前保存签名、交易哈希和 nonce，节点收单后响应可能丢失。重试沿用原批次，避免重复转账或改变结算金额。 | [`DepositScannerRegressionTests`](../backend/test/modules/platform/AbpAdmin.Collection.Tests/DepositScannerRegressionTests.cs)、[`SweepCrashWindowTests`](../backend/test/modules/platform/AbpAdmin.Collection.Tests/SweepCrashWindowTests.cs) |
| [`LedgerPostingEngine`](../backend/modules/platform/AbpAdmin.Ledger/Posting/LedgerPostingEngine.cs) 与 [`FinReconcileAppService`](../backend/modules/platform/AbpAdmin.Ledger/Services/FinReconcileAppService.cs) | 过账需要事务覆盖加锁和写入。对账使用独立的可重复读快照，避免并发过账让两次查询看到不同版本并产生虚假差异。 | [`PostingEngineTests`](../backend/test/modules/platform/AbpAdmin.Ledger.Tests/PostingEngineTests.cs)、[`ReconcileAndBizDocTests`](../backend/test/modules/platform/AbpAdmin.Ledger.Tests/ReconcileAndBizDocTests.cs) |
| [`Wallet`](../backend/modules/platform/AbpAdmin.TokenGateway/Core/Wallet.cs) | 对外余额包含冻结额，预占只能使用扣除冻结后的额度。回收和结算按同一预占单做条件更新，状态与流水一起提交，防止重复解冻。 | [`TokenGatewayTests`](../backend/test/modules/platform/AbpAdmin.TokenGateway.Tests/TokenGatewayTests.cs) |

提现状态转换见[提现运行手册](abp_admin-collection-withdraw.md)。升级和回退前核对 [ABP 升级说明](abp-11-upgrade.md)、[PostgreSQL 迁移手册](pg-migration-runbook.md)与[框架契约](framework-contracts.md)。
