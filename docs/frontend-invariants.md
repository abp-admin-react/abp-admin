# 管理端行为与回归检查

修改登录、权限、查询或资金操作时，用下列场景核对页面行为。文中链接指向对应实现或回归用例。

## 登录、租户与实时连接

- [租户解析](../web/src/abp/subdomain.test.ts)失败时停止登录。OIDC 入口的 `null` 明确选择宿主，`undefined` 沿用浏览器选择。合并这两种值会把宿主登录带入上次访问的租户。
- [OIDC 回调](../web/src/abp/oidc.test.ts)沿用发起授权的标签页保存的 PKCE 状态和租户。另一标签页可能已换号，读取令牌和主体时要使用同一条记录。切换账号后重新构建用户信息，避免页面显示旧身份。
- 多个标签页共享刷新令牌。取得续期锁后先重读结果，避免再次兑换已用过的令牌。[SignalR 重连](../web/src/abp/signalr.test.ts)要恢复订阅，换租户要重新握手。主动退出也会触发断开事件，此时不能安排重连。
- [管理端错误处理](../web/src/requestErrorConfig.test.ts)遇到 401 时保留手动重试入口，自动发起授权可能造成循环。客户请求按[公开错误契约](client-error-module-guide.md)显示提示，恢复登录后不自动重放写请求。

## 授权、列表与导出

1. 按页面及其当前按钮绑定判断操作入口。同一路由的不同查询参数可能指向不同栏目。菜单按钮传 `null` 恢复模块默认，传 `[]` 清空按钮。参见[按钮配置](../web/src/pages/menus/components/MenuButtonsModal.tsx)。
2. 员工列表先确认可见行，再判断该行的联系方式、安全信息和操作权限。列偏好、历史筛选和导出都受此限制。昵称缺失时若登录名是邮箱，回退显示登录名会泄露联系方式。详见[员工名单与字段可见性](role-menu-authorization.md#员工名单与字段可见性)。
3. [本人角色变更](../web/src/abp/rolePermissionSession.test.ts)可能只改变数据范围。即使账号、租户和权限名相同，也要使旧范围的查询失效。复测时保持原会话，再检查侧栏和名单。重新登录会掩盖漏发的权限通知。
4. [列表与导出](admin-web-grid-design.md)沿用最近一次成功查询的条件。抽屉草稿不能改变导出范围。提交新条件时立即取消旧查询，防止防抖期间旧响应重新开放导出。跨页返回、调岗和退出重登都应验证迟到响应不会覆盖当前视图。

## 写入、并发与回读

| 场景 | 必须保留的行为 | 回归入口 |
| --- | --- | --- |
| 角色授权 | 保存携带编辑时读到的版本。发生冲突后，先核对目标角色和授权范围，再处理本地草稿，避免跨角色覆盖。 | [角色授权编辑器](../web/src/pages/identity/roles/components/RolePermissionEditorBody.test.tsx) |
| 应用套餐 | 套餐覆盖租户菜单，角色授权单独管理。未选择时不能发送表示恢复全量菜单的 `null`。网络中断时先回读，避免重复应用已经生效的变更。 | [套餐确认](../web/src/pages/tenants/components/ApplyPackageModal.test.tsx) |
| 更新凭据 | 留空保留原值的字段应省略。掩码不能回传，部分接口收到空字符串会清除凭据。 | [OpenIddict 应用表单](../web/src/pages/openiddict/applications/components/AppFormModal.tsx) |
| 文件管理 | 移动文件也要发送原文件名。下载地址已带令牌时直接使用，重复拼接会导致校验失败。 | [文件服务](../web/src/services/fileManagement.test.ts) |

## 余额、调账与提现

- [用户余额](../web/src/abp/finance.balances.test.ts)按用户标识和币种合并可用、冻结等子户，再分页。子户可能跨页。平台和渠道科目分别保留，同名用户不能混算。
- [对账](../web/src/abp/finance.reconcile.test.ts)须保留差额原始精度。金额超出可表示范围时显示原始值，避免把舍入结果或缺失值当成零。[调账复核](../web/src/abp/finance.adjustmentReview.test.ts)应覆盖制单人与审批人分离、驳回重开和再次提交。
- [提现操作](../web/src/pages/collection/withdrawal-controls.test.tsx)同时检查全局停机、单币种熔断和目标钱包。停机限制新提交和审批。单笔与批量操作须共用提交锁，批次按原币精确合计，提交时由服务端复核状态和余额。退款前确认链上未付款，否则会重复出账。
